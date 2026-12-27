// tui-demo --fuzz-model, bold and underline in the rich text control: the model keeps the style of every character and
// what the next typed one gets.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Typing, selecting and switching bold and underline in a few short paragraphs.</summary>
    sealed class StyleSubject : Subject {
        const int Bold = 1, Underline = 2;
        RichMemo _memo;
        readonly List<string> _text = new List<string>();
        readonly List<List<int>> _style = new List<List<int>>();
        int _row, _col, _ar = -1, _ac, _pend;
        List<string> _clip;                         // what was copied, a line per paragraph, with its styles
        List<List<int>> _clipStyle;

        public override string Name { get { return "styles"; } }

        public override void Build(UiApp app, Dialog d) {
            _memo = new RichMemo(1, 1, 70, 16);
            _memo.Bar = RichBar.None;
            _memo.Features = RichFeatures.Bold | RichFeatures.Underline;
            d.Add(_memo);
            d.FocusOn(_memo);
            _text.Add("");
            _style.Add(new List<int>());
        }

        /// <summary>The selection in reading order; false without one.</summary>
        bool Selection(out int r0, out int c0, out int r1, out int c1) {
            r0 = _ar;
            c0 = _ac;
            r1 = _row;
            c1 = _col;
            if (_ar < 0 || (_ar == _row && _ac == _col)) {
                return false;
            }
            if (r0 > r1 || (r0 == r1 && c0 > c1)) {
                r0 = _row;
                c0 = _col;
                r1 = _ar;
                c1 = _ac;
            }
            return true;
        }

        /// <summary>Takes the selection out; true when there was one.</summary>
        bool Remove() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _ar = -1;
                return false;
            }
            if (c0 < _text[r0].Length) {
                _pend = _style[r0][c0];
            }
            string tail = _text[r1].Substring(c1);
            List<int> styles = _style[r1].GetRange(c1, _style[r1].Count - c1);
            _text[r0] = _text[r0].Substring(0, c0) + tail;
            _style[r0].RemoveRange(c0, _style[r0].Count - c0);
            _style[r0].AddRange(styles);
            _text.RemoveRange(r0 + 1, r1 - r0);
            _style.RemoveRange(r0 + 1, r1 - r0);
            _row = r0;
            _col = c0;
            _ar = -1;
            return true;
        }

        /// <summary>The caret goes to a place; typing continues like the character before it.</summary>
        void Go(int row, int col, bool shift) {
            if (shift) {
                if (_ar < 0) {
                    _ar = _row;
                    _ac = _col;
                }
            } else {
                _ar = -1;
            }
            _row = row;
            _col = col;
            int k = _col > 0 ? _col - 1 : 0;
            if (k < _text[_row].Length) {
                _pend = _style[_row][k];
            }
        }

        /// <summary>Takes the selection into the model's clipboard; true when there was one.</summary>
        bool Copy() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                return false;
            }
            _clip = new List<string>();
            _clipStyle = new List<List<int>>();
            for (int p = r0; p <= r1; p++) {
                int from = p == r0 ? c0 : 0, to = p == r1 ? c1 : _text[p].Length;
                _clip.Add(_text[p].Substring(from, to - from));
                _clipStyle.Add(_style[p].GetRange(from, to - from));
            }
            return true;
        }

        /// <summary>True when the paste would keep the text small enough to stay unwrapped.</summary>
        bool Fits() {
            int length = 0;
            for (int i = 0; i < _clip.Count; i++) {
                length += _clip[i].Length;
            }
            int longest = 0;
            for (int i = 0; i < _text.Count; i++) {
                longest = Math.Max(longest, _text[i].Length);
            }
            return _text.Count + _clip.Count <= 10 && longest + length <= 30;
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            if (pick >= 93 && pick < 100 && r.Next(2) == 0) {
                int which = r.Next(3);
                if (which == 0) {
                    what = "Ctrl+C";
                    Copy();
                    return "\x03";
                }
                if (which == 1) {
                    what = "Ctrl+X";
                    if (Copy()) {
                        Remove();
                    }
                    return "\x18";
                }
                if (_clip == null || !Fits()) {
                    what = "nothing";
                    return "";
                }
                what = "Ctrl+V";
                Remove();
                for (int i = 0; i < _clip.Count; i++) {
                    if (i > 0) {
                        _text.Insert(_row + 1, _text[_row].Substring(_col));
                        _style.Insert(_row + 1, _style[_row].GetRange(_col, _style[_row].Count - _col));
                        _text[_row] = _text[_row].Substring(0, _col);
                        _style[_row].RemoveRange(_col, _style[_row].Count - _col);
                        _row++;
                        _col = 0;
                    }
                    _text[_row] = _text[_row].Insert(_col, _clip[i]);
                    _style[_row].InsertRange(_col, _clipStyle[i]);
                    _col += _clip[i].Length;
                }
                return "\x16";
            }
            int r0, c0, r1, c1;
            if (pick < 35) {
                if (_text[_row].Length >= 24) {
                    what = "nothing";
                    return "";
                }
                char c = "abcxyz .,"[r.Next(9)];
                what = "type " + c;
                Remove();
                _text[_row] = _text[_row].Insert(_col, c.ToString());
                _style[_row].Insert(_col++, _pend);
                return c.ToString();
            }
            if (pick < 40) {
                if (_text.Count >= 6) {
                    what = "nothing";
                    return "";
                }
                what = "Enter";
                Remove();
                _text.Insert(_row + 1, _text[_row].Substring(_col));
                _style.Insert(_row + 1, _style[_row].GetRange(_col, _style[_row].Count - _col));
                _text[_row] = _text[_row].Substring(0, _col);
                _style[_row].RemoveRange(_col, _style[_row].Count - _col);
                _row++;
                _col = 0;
                return "\r";
            }
            if (pick < 50) {
                bool del = r.Next(2) == 0;
                what = del ? "Del" : "Backspace";
                if (!Remove()) {
                    if (del ? _col >= _text[_row].Length && _row + 1 < _text.Count : _col == 0 && _row > 0) {
                        if (_text[del ? _row : _row - 1].Length + _text[del ? _row + 1 : _row].Length > 30) {
                            what = "nothing";
                            return "";
                        }
                        if (!del) {
                            _row--;
                            _col = _text[_row].Length;
                        }
                        _text[_row] += _text[_row + 1];
                        _style[_row].AddRange(_style[_row + 1]);
                        _text.RemoveAt(_row + 1);
                        _style.RemoveAt(_row + 1);
                    } else if (del && _col < _text[_row].Length) {
                        _text[_row] = _text[_row].Remove(_col, 1);
                        _style[_row].RemoveAt(_col);
                    } else if (!del && _col > 0) {
                        _text[_row] = _text[_row].Remove(--_col, 1);
                        _style[_row].RemoveAt(_col);
                    }
                }
                return del ? "\x1b[3~" : "\x7f";
            }
            if (pick < 72) {
                bool under = r.Next(2) == 0;
                int bit = under ? Underline : Bold;
                what = under ? "Ctrl+U" : "Ctrl+B";
                if (!Selection(out r0, out c0, out r1, out c1)) {
                    _pend ^= bit;
                } else {
                    bool all = true;
                    for (int pass = 0; pass < 2; pass++) {
                        for (int p = r0; p <= r1; p++) {
                            int to = p == r1 ? c1 : _text[p].Length;
                            for (int c = p == r0 ? c0 : 0; c < to; c++) {
                                if (pass == 0) {
                                    all = all && (_style[p][c] & bit) != 0;
                                } else {
                                    _style[p][c] = all ? _style[p][c] & ~bit : _style[p][c] | bit;
                                }
                            }
                        }
                    }
                }
                return under ? "\x15" : "\x02";
            }
            bool shift = r.Next(2) == 0;
            int key = r.Next(4);
            string[] names = { "Left", "Right", "Home", "End" };
            what = (shift ? "Shift+" : "") + names[key];
            if (key < 2 && !shift && Selection(out r0, out c0, out r1, out c1)) {
                Go(key == 0 ? r0 : r1, key == 0 ? c0 : c1, false);
            } else if (key == 0) {
                if (_col > 0) {
                    Go(_row, _col - 1, shift);
                } else if (_row > 0) {
                    Go(_row - 1, _text[_row - 1].Length, shift);
                }
            } else if (key == 1) {
                if (_col < _text[_row].Length) {
                    Go(_row, _col + 1, shift);
                } else if (_row + 1 < _text.Count) {
                    Go(_row + 1, 0, shift);
                }
            } else {
                Go(_row, key == 2 ? 0 : _text[_row].Length, shift);
            }
            return (shift ? "\x1b[1;2" : "\x1b[") + "DCHF"[key];
        }

        public override string Check() {
            if (_memo.ParagraphCount != _text.Count) {
                return "paragraphs: expected " + _text.Count + ", holds " + _memo.ParagraphCount;
            }
            for (int p = 0; p < _text.Count; p++) {
                string want = "", has = "";
                for (int i = 0; i < _text[p].Length; i++) {
                    want += _text[p][i].ToString() + _style[p][i];
                }
                List<RichRun> runs = _memo.Runs(p);
                for (int i = 0; i < runs.Count; i++) {
                    for (int k = 0; k < runs[i].Text.Length; k++) {
                        has += runs[i].Text[k].ToString() + ((runs[i].Bold ? Bold : 0) | (runs[i].Underline ? Underline : 0));
                    }
                }
                if (want != has) {
                    return "styles: paragraph " + p + " expected " + Quote(want) + ", holds " + Quote(has);
                }
            }
            if (_memo.CaretParagraph != _row || _memo.CaretColumn != _col) {
                return "caret: expected " + _row + ":" + _col + ", is " + _memo.CaretParagraph + ":" + _memo.CaretColumn;
            }
            return null;
        }
    }
}
