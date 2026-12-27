// tui-demo --fuzz-model, the column selection of the editor (Alt+Shift+arrows): the model keeps the lines and the
// rectangle and predicts typing, deleting, copying and cutting in it.
using System;
using System.Collections.Generic;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>A rectangle over lines of different lengths.</summary>
    sealed class ColumnSubject : Subject {
        EditorBox _editor;
        readonly List<string> _lines = new List<string>();
        int _line, _col;                 // the caret
        bool _columns;                   // a column selection exists
        int _anchorLine, _anchorColumn, _column;

        public override string Name { get { return "columns"; } }

        public override void Build(UiApp app, Dialog d) {
            EditorOptions o = new EditorOptions();
            o.AutoIndent = false;
            o.AutoPairs = false;
            o.LineNumbers = false;
            _editor = new EditorBox(app, o);
            _editor.Left = 1;
            _editor.Top = 1;
            _editor.Width = 70;
            _editor.Height = 16;
            d.Add(_editor);
            d.FocusOn(_editor);
            _lines.Add("");
        }

        /// <summary>The rectangle's lines and columns.</summary>
        void Box(out int top, out int bottom, out int left, out int right) {
            top = Math.Min(_anchorLine, _line);
            bottom = Math.Max(_anchorLine, _line);
            left = Math.Min(_anchorColumn, _column);
            right = Math.Max(_anchorColumn, _column);
        }

        /// <summary>Removes the rectangle; a rectangle without width takes one character before or behind its column.</summary>
        void Remove(int before, int after) {
            int top, bottom, left, right;
            Box(out top, out bottom, out left, out right);
            for (int l = top; l <= bottom; l++) {
                string s = _lines[l];
                int from = Math.Min(left, s.Length), to = Math.Min(right, s.Length);
                if (left == right) {
                    if (s.Length < left) {
                        continue;           // the line ends before the column: nothing there to delete
                    }
                    from = Math.Max(0, left - before);
                    to = Math.Min(s.Length, left + after);
                }
                if (to > from) {
                    _lines[l] = s.Remove(from, to - from);
                }
            }
            SetColumn(left == right ? Math.Max(0, left - before) : left);
        }

        /// <summary>The rectangle shrinks to one column.</summary>
        void SetColumn(int column) {
            _anchorColumn = column;
            _column = column;
            _col = Math.Min(column, _lines[_line].Length);
        }

        /// <summary>The rectangle's text.</summary>
        string Text() {
            int top, bottom, left, right;
            Box(out top, out bottom, out left, out right);
            StringBuilder b = new StringBuilder();
            for (int l = top; l <= bottom; l++) {
                string s = _lines[l];
                int from = Math.Min(left, s.Length), to = Math.Min(right, s.Length);
                b.Append(s.Substring(from, Math.Max(0, to - from)));
                if (l < bottom) {
                    b.Append('\n');
                }
            }
            return b.ToString();
        }

        /// <summary>Home goes to the first character that is no blank, from there to column 0.</summary>
        void Home() {
            int indent = 0;
            while (indent < _lines[_line].Length && _lines[_line][indent] == ' ') {
                indent++;
            }
            _col = _col == indent ? 0 : indent;
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            if (!_columns) {
                if (pick < 35 && _lines[_line].Length < 30) {
                    char c = (char)('a' + r.Next(26));
                    what = "type " + c;
                    _lines[_line] = _lines[_line].Insert(_col, c.ToString());
                    _col++;
                    return c.ToString();
                }
                if (pick < 45 && _lines.Count < 8) {
                    what = "Enter";
                    _lines.Insert(_line + 1, _lines[_line].Substring(_col));
                    _lines[_line] = _lines[_line].Substring(0, _col);
                    _line++;
                    _col = 0;
                    return "\r";
                }
                if (pick < 60) {
                    bool home = r.Next(2) == 0;
                    what = home ? "Home" : "End";
                    if (home) {
                        Home();
                    } else {
                        _col = _lines[_line].Length;
                    }
                    return home ? "\x1b[H" : "\x1b[F";
                }
                if (pick < 70) {
                    bool left = r.Next(2) == 0;
                    what = left ? "Left" : "Right";
                    if (left && _col > 0) {
                        _col--;
                    } else if (left && _line > 0) {
                        _line--;
                        _col = _lines[_line].Length;
                    } else if (!left && _col < _lines[_line].Length) {
                        _col++;
                    } else if (!left && _line + 1 < _lines.Count) {
                        _line++;
                        _col = 0;
                    }
                    return left ? "\x1b[D" : "\x1b[C";
                }
            }
            if (!_columns || pick < 40) {
                int arrow = r.Next(4);
                string[] names = { "Up", "Down", "Right", "Left" };
                what = "Alt+Shift+" + names[arrow];
                if (!_columns) {
                    _columns = true;
                    _anchorLine = _line;
                    _anchorColumn = _col;
                    _column = _col;
                }
                _line = Math.Max(0, Math.Min(_lines.Count - 1, _line + (arrow == 0 ? -1 : arrow == 1 ? 1 : 0)));
                _column = Math.Max(0, _column + (arrow == 2 ? 1 : arrow == 3 ? -1 : 0));
                _col = Math.Min(_column, _lines[_line].Length);
                return "\x1b[1;4" + "ABCD"[arrow];
            }
            int top, bottom, first, last;
            Box(out top, out bottom, out first, out last);
            if (pick < 60) {
                int longest = 0;
                for (int l = top; l <= bottom; l++) {
                    longest = Math.Max(longest, _lines[l].Length);
                }
                if (longest > 40) {
                    what = "nothing";
                    return "";
                }
                char c = (char)('A' + r.Next(26));
                what = "type " + c + " in the rectangle";
                if (last > first) {
                    Remove(0, 0);
                }
                for (int l = top; l <= bottom; l++) {
                    string s = _lines[l];
                    _lines[l] = s.Length < first ? s + new string(' ', first - s.Length) + c : s.Insert(first, c.ToString());
                }
                SetColumn(first + 1);
                return c.ToString();
            }
            if (pick < 70) {
                what = "Backspace in the rectangle";
                Remove(1, 0);
                return "\x7f";
            }
            if (pick < 78) {
                what = "Del in the rectangle";
                Remove(0, 1);
                return "\x1b[3~";
            }
            if (pick < 86) {
                bool cut = r.Next(2) == 0;
                what = cut ? "Ctrl+X" : "Ctrl+C";
                string copied = Text();
                if (cut) {
                    Remove(0, 0);
                }
                what += " takes " + Quote(copied);
                return cut ? "\x18" : "\x03";
            }
            if (pick < 92) {
                what = "Esc";
                _columns = false;
                return "\x1b";
            }
            what = "Home ends the rectangle";
            _columns = false;
            Home();
            return "\x1b[H";
        }

        public override string Check() {
            if (_editor.Lines.Count != _lines.Count) {
                return "lines: expected " + _lines.Count + ", holds " + _editor.Lines.Count;
            }
            for (int i = 0; i < _lines.Count; i++) {
                if (_editor.Lines[i] != _lines[i]) {
                    return "line " + i + ": expected " + Quote(_lines[i]) + ", holds " + Quote(_editor.Lines[i]);
                }
            }
            if (_editor.CurL != _line || _editor.CurC != _col) {
                return "caret: expected " + _line + ":" + _col + ", is " + _editor.CurL + ":" + _editor.CurC;
            }
            return _editor.ColSel == _columns ? null : "column selection: expected " + _columns;
        }
    }
}
