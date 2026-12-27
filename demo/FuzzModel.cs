// tui-demo --fuzz-model: a cat on the keyboard with an oracle. For every random key, click or paste the expected state is
// worked out first, then the input goes in through the terminal, then the controls must hold exactly that state.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using NjTui;

namespace TuiDemo {

    /// <summary>The model of one subject: it builds the controls, predicts each input and compares.</summary>
    abstract class Subject {
        /// <summary>Name for the report.</summary>
        public abstract string Name { get; }
        /// <summary>The terminal of the run, for a subject that changes its size.</summary>
        public VirtualTerminal Term { get; set; }
        /// <summary>Adds the controls under test to the dialog.</summary>
        public abstract void Build(UiApp app, Dialog d);
        /// <summary>Picks a random input, updates the expected state and returns the terminal bytes; what describes it.</summary>
        public abstract string Step(Random r, out string what);
        /// <summary>False: the subject works on the workbench itself, not inside a dialog.</summary>
        public virtual bool Modal { get { return true; } }
        /// <summary>The loop of a subject that does not live in a dialog.</summary>
        public virtual void Run(UiApp app) {
            app.Run();
        }
        /// <summary>Null when the controls hold the expected state, else the difference.</summary>
        public abstract string Check();

        /// <summary>A printable character a cat might hit.</summary>
        protected static char Letter(Random r) {
            const string keys = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789     !\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~\u00e9\u00fc\u00df";
            return keys[r.Next(keys.Length)];
        }

        /// <summary>A left click at a screen cell.</summary>
        protected static string Click(int x, int y) {
            string at = "0;" + (x + 1) + ";" + (y + 1);
            return "\x1b[<" + at + "M\x1b[<" + at + "m";
        }

        /// <summary>The line in quotes with its length, for a report.</summary>
        protected static string Quote(string s) {
            return "\"" + s.Replace("\n", "\\n") + "\"(" + s.Length + ")";
        }
    }

    /// <summary>A form: an input line, check boxes, radio buttons, a spin box and a slider; Tab moves between them.</summary>
    sealed class FormSubject : Subject {
        InputLine _input;
        CheckGroup _check, _radio;
        SpinBox _spin;
        Slider _slider;
        Control[] _order;
        int _focus, _caret, _checkRow, _spinValue = 5, _slideValue = 50, _radioValue, _lastClick = -1;
        readonly bool[] _checked = new bool[3];
        string _text = "", _typed;
        bool _all = true;               // the input line has all of its text selected

        public override string Name { get { return "form"; } }

        public override void Build(UiApp app, Dialog d) {
            _input = new InputLine(2, 1, 60, "");
            _check = new CheckGroup(2, 3, 30, new string[] { "first", "second", "third" }, false);
            _radio = new CheckGroup(34, 3, 30, new string[] { "one", "two", "three" }, true);
            _spin = new SpinBox(2, 8, 12, 5);
            _spin.Minimum = 0;
            _spin.Maximum = 20;
            _slider = new Slider(2, 10, 40);
            _slider.Value = 50;
            _order = new Control[] { _input, _check, _radio, _spin, _slider };
            for (int i = 0; i < _order.Length; i++) {
                d.Add(_order[i]);
            }
            d.FocusOn(_input);
        }

        /// <summary>The spin box takes what was typed.</summary>
        void Commit() {
            if (_typed != null) {
                int v;
                if (int.TryParse(_typed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v)) {
                    _spinValue = Math.Max(0, Math.Min(20, v));
                }
                _typed = null;
            }
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            if (pick < 12) {
                bool back = r.Next(2) == 0;
                what = back ? "Shift+Tab" : "Tab";
                if (_focus == 3) {
                    Commit();
                }
                _focus = (_focus + (back ? 4 : 1)) % 5;
                _all = _all || _focus == 0;
                _lastClick = -1;
                return back ? "\x1b[Z" : "\t";
            }
            if (pick < 18) {                        // a click into a check or radio row
                bool radio = r.Next(2) == 0;
                int row = r.Next(3);
                Control c = radio ? _radio : _check;
                if (_focus == 3) {
                    Commit();
                }
                _focus = radio ? 2 : 1;
                if (radio) {
                    _radioValue = row;
                } else {
                    _checked[row] = !_checked[row];
                    _checkRow = row;
                }
                what = "click " + (radio ? "radio " : "check ") + row;
                _lastClick = -1;
                return Click(c.Bounds.X + 2, c.Bounds.Y + row);
            }
            if (_focus == 0) {
                return InputStep(r, out what);
            }
            _lastClick = -1;
            int key = r.Next(8);
            string[] names = { "Up", "Down", "Left", "Right", "Home", "End", "Space", "digit" };
            string[] codes = { "\x1b[A", "\x1b[B", "\x1b[D", "\x1b[C", "\x1b[H", "\x1b[F", " ", "" };
            char digit = (char)('0' + r.Next(10));
            what = names[key] + (key == 7 ? " " + digit : "");
            string send = key == 7 ? digit.ToString() : codes[key];
            if (_focus == 1) {
                if (key == 0 || key == 1) {
                    _checkRow = (_checkRow + (key == 0 ? 2 : 1)) % 3;
                } else if (key == 6) {
                    _checked[_checkRow] = !_checked[_checkRow];
                } else if (key == 2 || key == 3) {
                    what = "nothing";
                    return "";
                }
            } else if (_focus == 2) {
                if (key == 0 || key == 1) {
                    _radioValue = (_radioValue + (key == 0 ? 2 : 1)) % 3;
                } else if (key == 2 || key == 3) {
                    what = "nothing";
                    return "";
                }
            } else if (_focus == 3) {
                if (key == 7) {
                    _typed = (_typed ?? "") + digit;
                    if (_typed.Length > 6) {
                        _typed = _typed.Substring(0, 6);
                    }
                } else if (key == 2 || key == 3 || key == 6) {
                    what = "nothing";
                    return "";
                } else {
                    Commit();
                    _spinValue = key == 0 ? Math.Min(20, _spinValue + 1) : key == 1 ? Math.Max(0, _spinValue - 1) : key == 4 ? 0 : 20;
                }
            } else {
                if (key == 0 || key == 3) {
                    _slideValue = Math.Min(100, _slideValue + 1);
                } else if (key == 1 || key == 2) {
                    _slideValue = Math.Max(0, _slideValue - 1);
                } else if (key == 4) {
                    _slideValue = 0;
                } else if (key == 5) {
                    _slideValue = 100;
                }
            }
            return send;
        }

        /// <summary>A key, click or paste into the input line.</summary>
        /// <summary>Letters, digits, the underscore and $ make words, as in the editor.</summary>
        static bool Wordy(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '$';
        }

        string InputStep(Random r, out string what) {
            int pick = r.Next(100);
            if (_all && pick < 66) {                // typing, pasting and deleting replace the selection
                _text = "";
                _caret = 0;
            }
            if (pick < 45 && _text.Length < 50) {
                char c = Letter(r);
                _text = _text.Insert(_caret, c.ToString());
                _caret++;
                what = "type " + c;
                _lastClick = -1;
                _all = false;
                return c.ToString();
            }
            if (pick < 52 && _text.Length < 30) {
                string s = "ab" + Letter(r) + " cd";
                _text = _text.Insert(_caret, s);
                _caret += s.Length;
                what = "paste " + s;
                _lastClick = -1;
                _all = false;
                return "\x1b[200~" + s + "\x1b[201~";
            }
            if (pick < 60) {
                what = "Backspace";
                if (_caret > 0) {
                    _text = _text.Remove(--_caret, 1);
                }
                _lastClick = -1;
                _all = false;
                return "\x7f";
            }
            if (pick < 66) {
                what = "Del";
                if (_caret < _text.Length) {
                    _text = _text.Remove(_caret, 1);
                }
                _lastClick = -1;
                _all = false;
                return "\x1b[3~";
            }
            if (pick < 72) {
                int x = r.Next(55);
                if (x == _lastClick || x + 1 == _lastClick || x - 1 == _lastClick) {
                    what = "nothing";
                    return "";
                }
                _lastClick = x;
                _all = false;
                _caret = Math.Min(x, _text.Length);
                what = "click at column " + x;
                return Click(_input.Bounds.X + 1 + x, _input.Bounds.Y);       // the text starts one cell in
            }
            _all = false;
            if (pick < 86) {
                bool right = r.Next(2) == 0;
                what = right ? "Ctrl+Right" : "Ctrl+Left";
                _lastClick = -1;
                if (right) {
                    while (_caret < _text.Length && Wordy(_text[_caret])) {
                        _caret++;
                    }
                    while (_caret < _text.Length && !Wordy(_text[_caret])) {
                        _caret++;
                    }
                } else {
                    while (_caret > 0 && !Wordy(_text[_caret - 1])) {
                        _caret--;
                    }
                    while (_caret > 0 && Wordy(_text[_caret - 1])) {
                        _caret--;
                    }
                }
                return right ? "\x1b[1;5C" : "\x1b[1;5D";
            }
            int key = r.Next(4);
            bool shift = r.Next(3) == 0;            // the line has no partial selection: Shift changes nothing
            string[] names = { "Left", "Right", "Home", "End" };
            char final = "DCHF"[key];
            what = (shift ? "Shift+" : "") + names[key];
            _lastClick = -1;
            _caret = key == 0 ? Math.Max(0, _caret - 1) : key == 1 ? Math.Min(_text.Length, _caret + 1) : key == 2 ? 0 : _text.Length;
            return shift ? "\x1b[1;2" + final : "\x1b[" + final;
        }

        public override string Check() {
            if (!_order[_focus].Focused) {
                return "focus: expected control " + _focus;
            }
            if (_input.Text != _text) {
                return "input line: expected " + Quote(_text) + ", holds " + Quote(_input.Text);
            }
            for (int i = 0; i < 3; i++) {
                if (_check.Checked[i] != _checked[i]) {
                    return "check box " + i + ": expected " + _checked[i];
                }
            }
            if (_radio.Value != _radioValue) {
                return "radio: expected " + _radioValue + ", holds " + _radio.Value;
            }
            if (_typed == null && _spin.Value != _spinValue) {
                return "spin box: expected " + _spinValue + ", holds " + _spin.Value;
            }
            if (_slider.Value != _slideValue) {
                return "slider: expected " + _slideValue + ", holds " + _slider.Value;
            }
            return null;
        }
    }

    /// <summary>Lines of text with a caret: the code editor and the rich text control.</summary>
    sealed class TextSubject : Subject {
        readonly bool _rich;
        EditorBox _editor;
        RichMemo _memo;
        readonly List<string> _lines = new List<string> { "" };
        int _line, _col, _want = -1;
        List<string> _final;                     // set while everything is undone: the text to come back to

        public TextSubject(bool rich) {
            _rich = rich;
        }

        public override string Name { get { return _rich ? "rich text" : "editor"; } }

        public override void Build(UiApp app, Dialog d) {
            Control c;
            if (_rich) {
                _memo = new RichMemo(1, 1, 70, 16);
                _memo.Bar = RichBar.None;
                c = _memo;
            } else {
                EditorOptions o = new EditorOptions();
                o.AutoIndent = false;
                o.AutoPairs = false;
                o.LineNumbers = false;
                _editor = new EditorBox(app, o);
                _editor.Left = 1;
                _editor.Top = 1;
                _editor.Width = 70;
                _editor.Height = 16;
                c = _editor;
            }
            d.Add(c);
            d.FocusOn(c);
        }

        /// <summary>A line break at the caret.</summary>
        void Break() {
            _lines.Insert(_line + 1, _lines[_line].Substring(_col));
            _lines[_line] = _lines[_line].Substring(0, _col);
            _line++;
            _col = 0;
        }

        /// <summary>Text without line breaks at the caret.</summary>
        void Insert(string s) {
            _lines[_line] = _lines[_line].Insert(_col, s);
            _col += s.Length;
        }

        /// <summary>A selection made with Shift+Left or Shift+Right in the line and then one key: Left and Right close it up
        /// at its start or end, typing replaces it, Backspace and Del remove it.</summary>
        string Selected(Random r, out string what) {
            bool back = r.Next(2) == 0;
            int room = back ? _col : _lines[_line].Length - _col, n = Math.Min(room, r.Next(1, 4));
            if (n == 0) {
                what = "nothing";
                return "";
            }
            int from = back ? _col - n : _col, to = from + n;
            StringBuilder send = new StringBuilder();
            for (int i = 0; i < n; i++) {
                send.Append(back ? "\x1b[1;2D" : "\x1b[1;2C");
            }
            what = "select " + n + (back ? " left, " : " right, ");
            switch (r.Next(5)) {
                case 0:
                    what += "Left";
                    _col = from;
                    return send.Append("\x1b[D").ToString();
                case 1:
                    what += "Right";
                    _col = to;
                    return send.Append("\x1b[C").ToString();
                case 2:
                    what += "Backspace";
                    _lines[_line] = _lines[_line].Remove(from, n);
                    _col = from;
                    return send.Append("\x7f").ToString();
                case 3:
                    what += "Del";
                    _lines[_line] = _lines[_line].Remove(from, n);
                    _col = from;
                    return send.Append("\x1b[3~").ToString();
                default:
                    char c = Letter(r);
                    what += "type " + c;
                    _lines[_line] = _lines[_line].Remove(from, n);
                    _col = from;
                    Insert(c.ToString());
                    return send.Append(c).ToString();
            }
        }

        /// <summary>Selected, keeping the column of Up and Down when no key is sent.</summary>
        string SelectionStep(Random r, int want, out string what) {
            string send = Selected(r, out what);
            if (send.Length == 0) {
                _want = want;
            }
            return send;
        }

        /// <summary>Ctrl+F with one letter in the rich text (the next place after the caret, else from the top), then
        /// Right: the caret stands behind what was found.</summary>
        string FindStep(Random r, out string what) {
            char c = "abcxy"[r.Next(5)];
            what = "find " + c + ", Right";
            bool found = false;
            for (int step = 0; step <= _lines.Count && !found; step++) {
                int line = (_line + step) % _lines.Count;
                int at = _lines[line].IndexOf(c.ToString(), step == 0 ? _col : 0, StringComparison.OrdinalIgnoreCase);
                if (at >= 0) {
                    _line = line;
                    _col = at + 1;
                    found = true;
                }
            }
            if (!found && _col < _lines[_line].Length) {
                _col++;                             // nothing selected: Right moves one on
            } else if (!found && _line + 1 < _lines.Count) {
                _line++;
                _col = 0;
            }
            return "\x06" + c + "\r\x1b[C";
        }

        /// <summary>One SGR mouse report on the text (line and column of the text).</summary>
        string Mouse(int button, int line, int column, bool release) {
            Control c = _rich ? (Control)_memo : _editor;
            int x = c.Bounds.X + (_rich ? 1 : 0) + column, y = c.Bounds.Y + line - (_rich ? 0 : _editor.TopL);      // the editor may be scrolled
            return "\x1b[<" + button + ";" + (x + 1) + ";" + (y + 1) + (release ? "m" : "M");
        }

        int _clickLine = -1, _clickColumn;

        /// <summary>A click sets the caret; a drag selects, and the key after it works on the selection.</summary>
        string MouseStep(Random r, out string what) {
            int line = r.Next(_lines.Count), column = r.Next(_lines[line].Length + 3), col = Math.Min(column, _lines[line].Length);
            if (!_rich && (line < _editor.TopL || _editor.LeftCol != 0)) {
                what = "nothing";
                return "";
            }
            if (line == _clickLine && Math.Abs(column - _clickColumn) < 3) {
                what = "nothing";               // near the last click: may count as a double click
                return "";
            }
            _clickLine = line;
            _clickColumn = column;
            if (r.Next(2) == 0) {
                what = "click " + line + ":" + column;
                _line = line;
                _col = col;
                return Mouse(0, line, column, false) + Mouse(0, line, column, true);
            }
            int column2 = r.Next(_lines[line].Length + 1);
            int from = Math.Min(col, column2), to = Math.Max(col, column2);
            string send = Mouse(0, line, column, false) + Mouse(32, line, column2, false) + Mouse(0, line, column2, true);
            what = "drag " + line + ":" + column + " to " + column2 + ", ";
            _line = line;
            _col = column2;
            if (from == to) {
                what += "nothing selected";
                return send;
            }
            switch (r.Next(4)) {
                case 0:
                    what += "Left";
                    _col = from;
                    return send + "\x1b[D";
                case 1:
                    what += "Right";
                    _col = to;
                    return send + "\x1b[C";
                case 2:
                    what += "Del";
                    _lines[line] = _lines[line].Remove(from, to - from);
                    _col = from;
                    return send + "\x1b[3~";
                default:
                    char ch = Letter(r);
                    what += "type " + ch;
                    _lines[line] = _lines[line].Remove(from, to - from);
                    _col = from;
                    Insert(ch.ToString());
                    return send + ch;
            }
        }

        public override string Step(Random r, out string what) {
            if (_final != null) {
                // the editor's redo key is not one a plain terminal sends: the method does the same
                what = "redo all";
                for (int i = 0; i < 600; i++) {
                    if (_rich) {
                        _memo.Redo();
                    } else {
                        _editor.Redo();
                    }
                }
                _lines.Clear();
                _lines.AddRange(_final);
                _final = null;
                _line = _rich ? _memo.CaretParagraph : _editor.CurL;
                _col = _rich ? _memo.CaretColumn : _editor.CurC;
                _want = -1;
                return "\x1b[<35;1;1M";          // a pointer move: nothing, but the screen is drawn again
            }
            if (r.Next(60) == 0) {
                what = "undo all";
                _final = new List<string>(_lines);
                _lines.Clear();
                _lines.Add("");
                _line = 0;
                _col = 0;
                _want = -1;
                for (int i = 0; i < 600; i++) {
                    if (_rich) {
                        _memo.Undo();
                    } else {
                        _editor.Undo();
                    }
                }
                return "\x1b[<35;1;1M";
            }
            int pick = r.Next(100);
            int want = _want;
            _want = -1;
            if (_lines.Count <= 15 && r.Next(8) == 0) {
                string clicked = MouseStep(r, out what);
                if (clicked.Length == 0) {
                    _want = want;
                }
                return clicked;
            }
            if (_rich && r.Next(25) == 0) {
                return FindStep(r, out what);
            }
            if (pick >= 97 && r.Next(4) != 0) {
                return SelectionStep(r, want, out what);
            }
            if (pick >= 40 && pick < 45) {
                return SelectionStep(r, want, out what);
            }
            if (pick < 40 && _lines[_line].Length < 40) {
                char c = Letter(r);
                Insert(c.ToString());
                what = "type " + c;
                return c.ToString();
            }
            if (pick < 50 && _lines[_line].Length < 20 && _lines.Count < 40) {
                string a = "x" + Letter(r), b = Letter(r) + "y";
                Insert(a);
                Break();
                Insert(b);
                what = "paste " + a + "\\n" + b;
                return "\x1b[200~" + a + "\n" + b + "\x1b[201~";
            }
            if (pick < 57 && _lines.Count < 40) {
                what = "Enter";
                Break();
                return "\r";
            }
            if (pick < 66) {
                what = "Backspace";
                if (_col > 0) {
                    _lines[_line] = _lines[_line].Remove(--_col, 1);
                } else if (_line > 0 && _lines[_line - 1].Length + _lines[_line].Length <= 40) {
                    _col = _lines[_line - 1].Length;
                    _lines[_line - 1] += _lines[_line];
                    _lines.RemoveAt(_line--);
                } else if (_line > 0) {
                    _want = want;
                    what = "nothing";
                    return "";
                }
                return "\x7f";
            }
            if (pick < 72) {
                what = "Del";
                if (_col < _lines[_line].Length) {
                    _lines[_line] = _lines[_line].Remove(_col, 1);
                } else if (_line + 1 < _lines.Count && _lines[_line].Length + _lines[_line + 1].Length <= 40) {
                    _lines[_line] += _lines[_line + 1];
                    _lines.RemoveAt(_line + 1);
                } else if (_line + 1 < _lines.Count) {
                    _want = want;
                    what = "nothing";
                    return "";
                }
                return "\x1b[3~";
            }
            if (pick < 80) {
                what = "Left";
                if (_col > 0) {
                    _col--;
                } else if (_line > 0) {
                    _col = _lines[--_line].Length;
                }
                return "\x1b[D";
            }
            if (pick < 88) {
                what = "Right";
                if (_col < _lines[_line].Length) {
                    _col++;
                } else if (_line + 1 < _lines.Count) {
                    _line++;
                    _col = 0;
                }
                return "\x1b[C";
            }
            if (pick < 94) {
                bool up = r.Next(2) == 0;
                what = up ? "Up" : "Down";
                _want = want < 0 ? _col : want;     // up and down keep the column they started from
                int to = _line + (up ? -1 : 1);
                if (to >= 0 && to < _lines.Count) {
                    _line = to;
                    _col = Math.Min(_want, _lines[_line].Length);
                }
                return up ? "\x1b[A" : "\x1b[B";
            }
            if (pick < 97) {
                what = "Home";
                int indent = 0;
                while (indent < _lines[_line].Length && _lines[_line][indent] == ' ') {
                    indent++;
                }
                _col = !_rich && _col != indent ? indent : 0;    // the editor goes to the first non-blank first
                return "\x1b[H";
            }
            what = "End";
            _col = _lines[_line].Length;
            return "\x1b[F";
        }

        public override string Check() {
            List<string> got = new List<string>();
            if (_rich) {
                for (int i = 0; i < _memo.Document.ParagraphCount; i++) {
                    StringBuilder b = new StringBuilder();
                    List<RichRun> runs = _memo.Document.Runs(i);
                    for (int k = 0; k < runs.Count; k++) {
                        b.Append(runs[k].Text);
                    }
                    got.Add(b.ToString());
                }
            } else {
                got.AddRange(_editor.Lines);
            }
            for (int i = 0; i < Math.Max(got.Count, _lines.Count); i++) {
                string want = i < _lines.Count ? _lines[i] : "(no line)";
                string has = i < got.Count ? got[i] : "(no line)";
                if (want != has) {
                    return "line " + i + ": expected " + Quote(want) + ", holds " + Quote(has);
                }
            }
            if (!_rich && (_editor.CurL != _line || _editor.CurC != _col)) {
                return "caret: expected " + _line + ":" + _col + ", is " + _editor.CurL + ":" + _editor.CurC;
            }
            return null;
        }
    }

    /// <summary>The cells of the table under test.</summary>
    sealed class PlainCells : ISheetModel {
        public readonly Dictionary<long, string> Text = new Dictionary<long, string>();
        public int UsedRows { get { return 30; } }
        public int UsedColumns { get { return 8; } }
        public SheetCell Cell(int row, int column) {
            SheetCell c = new SheetCell();
            c.Text = EditText(row, column);
            return c;
        }
        public string EditText(int row, int column) {
            string s;
            return Text.TryGetValue((long)row << 32 | (uint)column, out s) ? s : "";
        }
        public bool SetText(int row, int column, string text) {
            Text[(long)row << 32 | (uint)column] = text;
            return true;
        }
        public void Clear(int firstRow, int firstColumn, int lastRow, int lastColumn) {
            for (int r = firstRow; r <= lastRow; r++) {
                for (int c = firstColumn; c <= lastColumn; c++) {
                    Text.Remove((long)r << 32 | (uint)c);
                }
            }
        }
    }

    /// <summary>The table: moving, typing into cells, Enter, Tab, Esc and Del.</summary>
    sealed class SheetSubject : Subject {
        SheetBox _box;
        readonly PlainCells _cells = new PlainCells();
        readonly Dictionary<long, string> _want = new Dictionary<long, string>();
        int _row, _col, _caret, _tabStart = -1;
        string _edit;       // null: no cell is edited
        int _ar, _ac;       // the other corner of the selection
        string[,] _clip;    // what was copied

        public override string Name { get { return "table"; } }

        public override void Build(UiApp app, Dialog d) {
            _box = new SheetBox(1, 1, 72, 16);
            _box.Model = _cells;
            d.Add(_box);
            d.FocusOn(_box);
        }

        /// <summary>The edited text goes into its cell.</summary>
        void Commit() {
            _want[(long)_row << 32 | (uint)_col] = _edit;
            _edit = null;
        }

        /// <summary>Selection, copy, cut and paste outside of editing a cell.</summary>
        string Clip(Random r, out string what) {
            int pick = r.Next(4);
            int top = Math.Min(_row, _ar), left = Math.Min(_col, _ac), bottom = Math.Max(_row, _ar), right = Math.Max(_col, _ac);
            if (pick == 0) {
                int key = r.Next(4);
                string[] names = { "Up", "Down", "Left", "Right" };
                what = "Shift+" + names[key];
                _row = Math.Max(0, _row + (key == 0 ? -1 : key == 1 ? 1 : 0));
                _col = Math.Max(0, _col + (key == 2 ? -1 : key == 3 ? 1 : 0));
                _tabStart = -1;
                return "\x1b[1;2" + "ABDC"[key];
            }
            if (pick == 3) {
                if (_clip == null || _clip.Length == 1 && (top != bottom || left != right)) {
                    what = "nothing";
                    return "";
                }
                what = "Ctrl+V";
                for (int y = 0; y < _clip.GetLength(0); y++) {
                    for (int x = 0; x < _clip.GetLength(1); x++) {
                        Put(top + y, left + x, _clip[y, x]);
                    }
                }
                _ar = top;
                _ac = left;
                _row = top + _clip.GetLength(0) - 1;
                _col = left + _clip.GetLength(1) - 1;
                _tabStart = -1;
                return "\x16";
            }
            what = pick == 1 ? "Ctrl+C" : "Ctrl+X";
            _clip = new string[bottom - top + 1, right - left + 1];
            for (int y = top; y <= bottom; y++) {
                for (int x = left; x <= right; x++) {
                    string text;
                    _clip[y - top, x - left] = _want.TryGetValue((long)y << 32 | (uint)x, out text) ? text : "";
                    if (pick == 2) {
                        Put(y, x, "");
                    }
                }
            }
            return pick == 1 ? "\x03" : "\x18";
        }

        /// <summary>A cell's expected text.</summary>
        void Put(int row, int column, string text) {
            if (text.Length == 0) {
                _want.Remove((long)row << 32 | (uint)column);
            } else {
                _want[(long)row << 32 | (uint)column] = text;
            }
        }

        /// <summary>Before a key that moves on or types: a selection's active cell is where it was started.</summary>
        void Activate() {
            int row = _row, column = _col;
            _row = _ar;
            _col = _ac;
            _ar = row;
            _ac = column;
        }

        public override string Step(Random r, out string what) {
            if (_edit == null && r.Next(5) == 0) {
                return Clip(r, out what);
            }
            int pick = r.Next(100);
            if (pick < 40) {
                char c = Letter(r);
                what = "type " + c;
                if (_edit == null) {
                    Activate();
                    _edit = "";
                    _caret = 0;
                }
                if (_edit.Length < 30) {
                    _edit = _edit.Insert(_caret++, c.ToString());
                } else {
                    what = "nothing";
                    return "";
                }
                return c.ToString();
            }
            if (pick < 55) {
                what = "Enter";
                if (_edit != null) {
                    Commit();
                } else {
                    Activate();
                }
                _row++;
                if (_tabStart >= 0) {
                    _col = _tabStart;
                    _tabStart = -1;
                }
                _ar = _row;
                _ac = _col;
                return "\r";
            }
            if (pick < 63) {
                what = "Tab";
                if (_edit != null) {
                    Commit();
                } else {
                    Activate();
                }
                if (_tabStart < 0) {
                    _tabStart = _col;
                }
                _col++;
                _ar = _row;
                _ac = _col;
                return "\t";
            }
            if (pick < 68) {
                if (_edit == null) {
                    what = "Del";
                    for (int y = Math.Min(_row, _ar); y <= Math.Max(_row, _ar); y++) {
                        for (int x = Math.Min(_col, _ac); x <= Math.Max(_col, _ac); x++) {
                            Put(y, x, "");
                        }
                    }
                } else {
                    what = "Del in the cell";
                    if (_caret < _edit.Length) {
                        _edit = _edit.Remove(_caret, 1);
                    }
                }
                return "\x1b[3~";
            }
            if (pick < 73 && _edit != null) {
                what = "Backspace";
                if (_caret > 0) {
                    _edit = _edit.Remove(--_caret, 1);
                }
                return "\x7f";
            }
            if (pick < 76 && _edit != null) {
                what = "Esc";
                _edit = null;
                return "\x1b";
            }
            int key = r.Next(4);
            string[] names = { "Up", "Down", "Left", "Right" };
            what = names[key];
            {                                   // an arrow takes a typed entry over and moves on
                if (_edit != null) {
                    Commit();
                } else {
                    Activate();
                }
                _tabStart = -1;
                _row = Math.Max(0, _row + (key == 0 ? -1 : key == 1 ? 1 : 0));
                _col = Math.Max(0, _col + (key == 2 ? -1 : key == 3 ? 1 : 0));
                _ar = _row;
                _ac = _col;
            }
            return "\x1b[" + "ABDC"[key];
        }

        public override string Check() {
            if (_box.CursorRow != _row || _box.CursorColumn != _col) {
                return "cell cursor: expected row " + _row + " column " + _col + ", is row " + _box.CursorRow + " column " + _box.CursorColumn;
            }
            foreach (KeyValuePair<long, string> w in _want) {
                string has = _cells.EditText((int)(w.Key >> 32), (int)w.Key);
                if (has != w.Value) {
                    return "cell " + (w.Key >> 32) + "," + (int)w.Key + ": expected " + Quote(w.Value) + ", holds " + Quote(has);
                }
            }
            foreach (KeyValuePair<long, string> h in _cells.Text) {
                if (h.Value.Length > 0 && !_want.ContainsKey(h.Key)) {
                    return "cell " + (h.Key >> 32) + "," + (int)h.Key + ": expected empty, holds " + Quote(h.Value);
                }
            }
            return null;
        }
    }

    /// <summary>Runs the subjects under random input.</summary>
    static class FuzzModel {
        const int Kinds = 30;

        /// <summary>The subject of a kind.</summary>
        static Subject Make(int kind, Random r) {
            switch (kind) {
                case 0: return new FormSubject();
                case 1: return new TextSubject(false);
                case 2: return new TextSubject(true);
                case 3: return new SheetSubject();
                case 4: return new ListSubject(r);
                case 5: return new TreeSubject(r);
                case 6: return new ComboSubject(r);
                case 7: return new TabSubject();
                case 8: return new HexSubject(r);
                case 9: return new PopupSubject(r);
                case 10: return new WindowSubject(r);
                case 11: return new FileSubject(r);
                case 12: return new BoxSubject(r);
                case 13: return new ColumnSubject();
                case 14: return new EmojiSubject(r);
                case 15: return new ColumnsViewSubject(r);
                case 16: return new SplitSubject();
                case 17: return new FormDialogSubject(r);
                case 18: return new FindSubject();
                case 19: return new StyleSubject();
                case 20: return new HelpSubject(r);
                case 21: return new DockSubject(r);
                case 22: return new PinnedSubject(r);
                case 23: return new HexFindSubject(r);
                case 24: return new GridSubject(r);
                case 25: return new TermSubject(r);
                case 26: return new RangeSubject(r);
                case 27: return new ChartSubject(r);
                case 28: return new FlowSubject(r);
                default: return new PageSubject(r);
            }
        }

        /// <summary>Runs --fuzz-model [--seconds N] [--seed N] [--only KIND] [--session N]; every first mismatch of a subject and input kind is printed
        /// with the steps before it; exit status 1 when there was one.</summary>
        public static int Run(string[] args) {
            Environment.SetEnvironmentVariable("NJTUI_CLIPBOARD", "off");
            double seconds = 60;
            int seed = 1, only = -1, one = -1;
            for (int i = 1; i + 1 < args.Length; i += 2) {
                if (args[i] == "--session") {       // replays one session of a report
                    one = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                }
                if (args[i] == "--only") {
                    only = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                }
                if (args[i] == "--seconds") {
                    seconds = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
                } else if (args[i] == "--seed") {
                    seed = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                }
            }
            Environment.SetEnvironmentVariable("NJTUI_CLIPBOARD", "off");
            HashSet<string> seen = new HashSet<string>();
            long end = Environment.TickCount64 + (long)(seconds * 1000);
            int session = one >= 0 ? one : 0;
            long steps = 0;
            while (Environment.TickCount64 < end && (one < 0 || session == one)) {
                Random r = new Random(unchecked(seed * 1000003 + session));
                Subject subject = Make(only >= 0 ? only : session % Kinds, r);
                VirtualTerminal term = new VirtualTerminal(session / Kinds % 2 == 0 ? 80 : 160, session / Kinds % 2 == 0 ? 25 : 45);
                UiApp app = null;
                Dialog dialog = null;
                Exception fatal = null;
                subject.Term = term;
                Thread t = new Thread(delegate() {
                    try {
                        app = new WorkbenchApp();
                        app.ErrorSink = delegate(Exception ex) { fatal = ex; };
                        app.Open(term);
                        if (subject.Modal) {
                            dialog = new Dialog("Fuzz", 76, 21);
                            dialog.Center(76, 21, app);
                            subject.Build(app, dialog);
                            app.Exec(dialog);
                        } else {
                            subject.Build(app, null);
                            subject.Run(app);
                        }
                    } catch (Exception ex) {
                        fatal = ex;
                    }
                    term.Close();
                }, 16 << 20);
                t.IsBackground = true;
                t.Start();
                term.WaitIdle(20000);
                List<string> log = new List<string>();
                for (int k = 0; k < 300 && Environment.TickCount64 < end; k++) {
                    string what;
                    string send = subject.Step(r, out what);
                    if (send != null && send.Length == 0) {       // null: the step changed the terminal and types nothing
                        continue;
                    }
                    log.Add(what);
                    steps++;
                    if (send != null) {
                        term.Send(Encoding.UTF8.GetBytes(send));
                    }
                    string wrong = null;
                    if (!term.WaitIdle(20000)) {
                        wrong = "the input was not taken within 20 s";
                    } else if (send == "\x1b") {
                        Thread.Sleep(150);      // a lone Esc is told from a sequence by the time after it
                        term.WaitIdle(20000);
                    }
                    wrong = wrong ?? (fatal != null ? fatal.ToString() : !t.IsAlive ? "the dialog closed" : subject.Check());
                    if (wrong != null) {
                        string key = subject.Name + " " + what.Split(' ')[0] + " " + wrong.Split(':')[0];
                        if (seen.Add(key)) {
                            int first = one >= 0 ? 0 : Math.Max(0, log.Count - 12);
                            Stdio.Out.WriteLine("MISMATCH " + subject.Name + " (seed " + seed + " session " + session + " step " + k + "): " + wrong
                                + "\n  last inputs: " + string.Join(", ", log.GetRange(first, log.Count - first).ToArray()));
                        }
                        break;
                    }
                }
                term.Close();
                t.Join(3000);
                session++;
            }
            if (System.IO.Directory.Exists(FileSubject.Base)) {
                System.IO.Directory.Delete(FileSubject.Base, true);
            }
            Stdio.Out.WriteLine("steps " + steps + ", sessions " + session + ", mismatches " + seen.Count);
            return seen.Count > 0 ? 1 : 0;
        }
    }
}
