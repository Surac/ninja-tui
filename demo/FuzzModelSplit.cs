// tui-demo --fuzz-model, two views of one text (split editor): the caret of the view that is not typed in stays on its
// line of text.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Two editors on one text, side by side; typing goes to the clicked one.</summary>
    sealed class SplitSubject : Subject {
        readonly EditorBox[] _views = new EditorBox[2];
        readonly List<string> _lines = new List<string>();
        readonly int[] _line = new int[2], _col = new int[2];
        int _front, _clicks;

        public override string Name { get { return "two views"; } }

        public override void Build(UiApp app, Dialog d) {
            EditorOptions o = new EditorOptions();
            o.AutoIndent = false;
            o.AutoPairs = false;
            o.LineNumbers = false;
            _views[0] = new EditorBox(app, o);
            _views[0].Left = 1;
            _views[0].Top = 1;
            _views[0].Width = 35;
            _views[0].Height = 16;
            _views[1] = (EditorBox)_views[0].NewView();
            _views[1].Left = 38;
            _views[1].Top = 1;
            _views[1].Width = 35;
            _views[1].Height = 16;
            d.Add(_views[0]);
            d.Add(_views[1]);
            d.FocusOn(_views[0]);
            _lines.Add("");
        }

        public override string Step(Random r, out string what) {
            int f = _front, other = 1 - f;
            int pick = r.Next(100);
            if (pick < 8) {
                // a click into the other view; never two near each other (a double click selects a word)
                int line = r.Next(_lines.Count), column = (_clicks++ % 2) * 12 + r.Next(3);
                if (line < _views[other].TopL || _views[other].LeftCol != 0) {
                    what = "nothing";
                    return "";
                }
                _front = other;
                _line[other] = line;
                _col[other] = Math.Min(column, _lines[line].Length);
                what = "click view " + other + " at " + line + ":" + column;
                int x = _views[other].Bounds.X + column, y = _views[other].Bounds.Y + line - _views[other].TopL;
                string at = "0;" + (x + 1) + ";" + (y + 1);
                return "\x1b[<" + at + "M\x1b[<" + at + "m";
            }
            int l = _line[f], c = _col[f];
            if (pick < 45 && _lines[l].Length < 30) {
                char ch = (char)('a' + r.Next(26));
                what = "type " + ch;
                _lines[l] = _lines[l].Insert(c, ch.ToString());
                _col[f]++;
                return ch.ToString();
            }
            if (pick < 62 && _lines.Count < 14) {
                what = "Enter";
                _lines.Insert(l + 1, _lines[l].Substring(c));
                _lines[l] = _lines[l].Substring(0, c);
                _line[f]++;
                _col[f] = 0;
                if (_line[other] > l) {
                    _line[other]++;
                }
                Clamp(other);
                return "\r";
            }
            if (pick < 78) {
                what = "Backspace";
                if (c > 0) {
                    _lines[l] = _lines[l].Remove(c - 1, 1);
                    _col[f]--;
                } else if (l > 0) {
                    Join(l - 1, other);
                    _line[f] = l - 1;
                }
                Clamp(other);
                return "\x7f";
            }
            if (pick < 85) {
                what = "Home";
                int indent = 0;
                while (indent < _lines[l].Length && _lines[l][indent] == ' ') {
                    indent++;
                }
                _col[f] = c == indent ? 0 : indent;
                return "\x1b[H";
            }
            what = "End";
            _col[f] = _lines[l].Length;
            return "\x1b[F";
        }

        /// <summary>Line l takes the line behind it; the other view's line follows.</summary>
        void Join(int l, int other) {
            _col[_front] = _lines[l].Length;
            _lines[l] += _lines[l + 1];
            _lines.RemoveAt(l + 1);
            if (_line[other] > l) {
                _line[other] = Math.Max(l, _line[other] - 1);
            }
        }

        /// <summary>A column behind the end of its line goes back to the end.</summary>
        void Clamp(int view) {
            _col[view] = Math.Min(_col[view], _lines[_line[view]].Length);
        }

        public override string Check() {
            if (_views[0].Lines.Count != _lines.Count) {
                return "lines: expected " + _lines.Count + ", holds " + _views[0].Lines.Count;
            }
            for (int i = 0; i < _lines.Count; i++) {
                if (_views[0].Lines[i] != _lines[i] || _views[1].Lines[i] != _lines[i]) {
                    return "line " + i + ": expected " + Quote(_lines[i]) + ", holds " + Quote(_views[0].Lines[i]);
                }
            }
            for (int v = 0; v < 2; v++) {
                if (_views[v].CurL != _line[v] || Math.Min(_views[v].CurC, _lines[_line[v]].Length) != _col[v]) {
                    return "caret of view " + v + (v == _front ? " (typing)" : "") + ": expected " + _line[v] + ":" + _col[v] + ", is " + _views[v].CurL + ":" + _views[v].CurC;
                }
            }
            return null;
        }
    }
}
