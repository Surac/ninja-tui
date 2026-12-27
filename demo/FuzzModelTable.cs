// tui-demo --fuzz-model, the table viewer (ColumnBox): the model knows the selected and first shown row, the sideways
// scroll and the column widths after keys, wheel, clicks, dragging a column edge, find and go to.
using System;
using System.Collections.Generic;
using System.Globalization;
using NjTui;

namespace TuiDemo {

    /// <summary>A table of numbered rows with a few columns.</summary>
    sealed class ColumnsViewSubject : Subject {
        ColumnBox _box;
        readonly int _count;
        readonly int[] _width;
        readonly bool _marks;
        long _selected, _top;
        bool _follow;
        int _left;
        int _clicked = -1;       // the row of the last click: the next one there would count as a double click
        string _find = "";
        readonly List<long> _activated = new List<long>(), _expected = new List<long>();

        /// <summary>Rows and columns come from the random source.</summary>
        public ColumnsViewSubject(Random r) {
            _count = r.Next(3) == 0 ? r.Next(0, 12) : r.Next(12, 3000);
            _width = new int[2 + r.Next(6)];
            for (int i = 0; i < _width.Length; i++) {
                _width[i] = 3 + r.Next(20);
            }
            _marks = r.Next(2) == 0;
        }

        public override string Name { get { return "table view"; } }

        /// <summary>The cell texts of a row.</summary>
        string[] Cells(long row) {
            string[] c = new string[_width.Length];
            for (int i = 0; i < c.Length; i++) {
                c[i] = (char)('a' + (row * 7 + i) % 9) + (row * (i + 1)).ToString(CultureInfo.InvariantCulture);
            }
            return c;
        }

        public override void Build(UiApp app, Dialog d) {
            TextColumn[] columns = new TextColumn[_width.Length];
            for (int i = 0; i < columns.Length; i++) {
                columns[i] = new TextColumn("Column " + i, _width[i], i % 2 == 1);
            }
            _box = new ColumnBox(1, 1, 60, 14, columns);
            _box.MarkMargin = _marks;
            _box.Count = delegate() { return _count; };
            _box.Rows = delegate(long first, int n) {
                List<ColumnRow> l = new List<ColumnRow>();
                for (long i = first; i < first + n && i < _count; i++) {
                    ColumnRow row = new ColumnRow(Cells(i));
                    row.Tag = i;
                    l.Add(row);
                }
                return l;
            };
            _box.Activate = delegate(ColumnRow row) { _activated.Add((long)row.Tag); };
            d.Add(_box);
            d.FocusOn(_box);
        }

        /// <summary>Rows in view.</summary>
        int Body {
            get { return 13; }
        }

        /// <summary>The first shown row follows the selected one.</summary>
        void Fetch() {
            if (_count <= 0) {
                _top = 0;
                _selected = 0;
                return;
            }
            if (_follow) {
                _selected = _count - 1;
            }
            _selected = Math.Max(0, Math.Min(_selected, _count - 1));
            if (_selected < _top) {
                _top = _selected;
            } else if (_selected >= _top + Body) {
                _top = _selected - Body + 1;
            }
            _top = Math.Max(0, Math.Min(_top, Math.Max(0, _count - Body)));
        }

        /// <summary>Selects a row.</summary>
        void Select(long row) {
            if (_count <= 0) {
                return;
            }
            _selected = Math.Max(0, Math.Min(row, _count - 1));
            _follow = _follow && _selected == _count - 1;
            Fetch();
        }

        /// <summary>The columns drawn: the first one stays, then those from the sideways scroll on.</summary>
        List<int> Shown() {
            List<int> l = new List<int>();
            l.Add(0);
            for (int c = 1 + _left; c < _width.Length; c++) {
                l.Add(c);
            }
            return l;
        }

        /// <summary>The next row holding the searched text, around the end.</summary>
        void Find(bool back) {
            for (long n = 1; n <= _count; n++) {
                long p = (((_selected + (back ? -n : n)) % _count) + _count) % _count;
                if (string.Join("  ", Cells(p)).IndexOf(_find, StringComparison.OrdinalIgnoreCase) >= 0) {
                    _follow = false;
                    Select(p);
                    return;
                }
            }
        }

        /// <summary>SGR mouse report.</summary>
        static string Report(int button, int x, int y, bool release) {
            return "\x1b[<" + button + ";" + (x + 1) + ";" + (y + 1) + (release ? "m" : "M");
        }

        public override string Step(Random r, out string what) {
            Fetch();
            Rect b = _box.Bounds;
            int pick = r.Next(100);
            if (pick < 45) {
                int key = r.Next(8);
                string[] names = { "Up", "Down", "PgUp", "PgDn", "Home", "End", "Left", "Right" };
                string[] codes = { "\x1b[A", "\x1b[B", "\x1b[5~", "\x1b[6~", "\x1b[H", "\x1b[F", "\x1b[D", "\x1b[C" };
                what = names[key];
                switch (key) {
                    case 0: _follow = false; Select(_selected - 1); break;
                    case 1: Select(_selected + 1); break;
                    case 2: _follow = false; Select(_selected - (Body - 1)); break;
                    case 3: Select(_selected + (Body - 1)); break;
                    case 4: _follow = false; Select(0); break;
                    case 5: _follow = true; Fetch(); break;
                    case 6: _left = Math.Max(0, _left - 1); break;
                    default: {
                        List<int> shown = Shown();
                        int need = (_marks ? 1 : 0) - 1;
                        for (int i = 0; i < shown.Count; i++) {
                            need += _width[shown[i]] + 1;
                        }
                        if (need > b.W - 1 && _left < _width.Length - 2) {
                            _left++;
                        }
                        break;
                    }
                }
                return codes[key];
            }
            if (pick < 55) {
                bool up = r.Next(2) == 0;
                what = up ? "wheel up" : "wheel down";
                long off = _selected - _top;
                _follow = false;
                _top = Math.Max(0, Math.Min(_top + (up ? -3 : 3), Math.Max(0, _count - Body)));
                _selected = Math.Max(0, Math.Min(_count - 1, _top + off));
                Fetch();
                return Report(up ? 64 : 65, b.X + 3, b.Y + 3, false);
            }
            if (pick < 65) {
                int row = 1 + r.Next(Body);
                what = "click row " + row;
                if (row == _clicked) {
                    what = "nothing";
                    return "";
                }
                _clicked = row;
                long p = _top + row - 1;
                if (p < _count) {
                    _follow = false;
                    Select(p);
                }
                int x = b.X + r.Next(b.W - 1);
                return Report(0, x, b.Y + row, false) + Report(0, x, b.Y + row, true);
            }
            if (pick < 75) {
                List<int> shown = Shown();
                if (shown.Count < 2) {
                    what = "nothing";
                    return "";
                }
                int which = r.Next(shown.Count - 1);
                int x0 = b.X + (_marks ? 1 : 0);
                for (int i = 0; i < which; i++) {
                    x0 += _width[shown[i]] + 1;
                }
                int edge = x0 + _width[shown[which]];
                if (edge >= b.X + b.W - 1) {
                    what = "nothing";
                    return "";
                }
                int to = x0 + 2 + r.Next(30);
                if (to > b.X + b.W - 2) {
                    to = b.X + b.W - 2;
                }
                _width[shown[which]] = Math.Max(2, to - x0);
                what = "drag edge " + which + " from " + edge + " to " + to;
                return Report(0, edge, b.Y, false) + Report(32, to, b.Y, false) + Report(0, to, b.Y, true);
            }
            if (pick < 82) {
                what = "Enter";
                if (_count > 0) {
                    _expected.Add(_selected);
                }
                return "\r";
            }
            if (pick < 90 && _count > 0) {
                _find = ((char)('a' + r.Next(10))).ToString() + (r.Next(2) == 0 ? "" : r.Next(30).ToString(CultureInfo.InvariantCulture));
                what = "find " + _find;
                Find(false);
                return "\x06" + _find + "\r";
            }
            if (pick < 95 && _count > 0 && _find.Length > 0) {
                bool back = r.Next(2) == 0;
                what = back ? "Shift+F3" : "F3";
                Find(back);
                return back ? "\x1b[1;2R" : "\x1bOR";
            }
            if (_count > 0) {
                int n = r.Next(-5, _count + 20);
                what = "go to " + n;
                _follow = false;
                Select(n - 1);
                return "\x07" + n.ToString(CultureInfo.InvariantCulture) + "\r";
            }
            what = "nothing";
            return "";
        }

        public override string Check() {
            Fetch();
            if (_box.SelectedPlace != _selected) {
                return "row: expected " + _selected + ", is " + _box.SelectedPlace;
            }
            if (_count > 0) {
                ColumnRow row = _box.Selected;
                for (int tries = 0; tries < 3 && row == null; tries++) {
                    System.Threading.Thread.Sleep(50);          // the rows are fetched when drawn
                    row = _box.Selected;
                }
                if (row == null || (long)row.Tag != _selected) {
                    return "view: the selected row is not among the shown ones (expected first row " + _top + ")";
                }
            }
            for (int i = 0; i < _width.Length; i++) {
                if (_box.Columns[i].Width != _width[i]) {
                    return "width " + i + ": expected " + _width[i] + ", is " + _box.Columns[i].Width;
                }
            }
            return string.Join(",", _activated) == string.Join(",", _expected) ? null : "activated: expected " + string.Join(",", _expected) + ", got " + string.Join(",", _activated);
        }
    }
}
