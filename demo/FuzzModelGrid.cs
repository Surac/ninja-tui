// tui-demo --fuzz-model, the character grid of "Insert Character": the selected character is predicted from the keys,
// clicks and double clicks, and it has to be the one shown selected on the screen.
using System;
using NjTui;

namespace TuiDemo {

    /// <summary>Walks about a grid of characters of a random size.</summary>
    sealed class GridSubject : Subject {
        readonly Random _make;
        UiApp _app;
        CharGrid _grid;
        int _sel, _picked, _expectPicked;
        int _lastCell = -1;             // where the last click went
        int _lastAt = -1;               // and its place on the screen
        bool _resync;                   // a second click on the same cell: a double click or not by the clock

        /// <summary>The grid's size and content come from the random source.</summary>
        public GridSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "grid"; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            _grid = new CharGrid(3, 2, 4 + _make.Next(60), 1 + _make.Next(14));
            int count = _make.Next(8) == 0 ? _make.Next(3) : _make.Next(700);
            for (int i = 0; i < count; i++) {
                _grid.Chars.Add(0x21 + i % 94);
            }
            _grid.ItemActivate += delegate(object sender, EventArgs args) { _picked++; };
            _grid.Select(0);
            _sel = count == 0 ? -1 : 0;
            d.Add(_grid);
            d.FocusOn(_grid);
        }

        public override string Step(Random r, out string what) {
            int count = _grid.Chars.Count, c = _grid.Cols, page = c * Math.Max(1, _grid.Height - 1);
            int key = r.Next(12);
            int from = Math.Max(0, _sel);
            int to = from;
            string code;
            if (key >= 10) {
                // a click or double click on a visible cell: the first visible row is read from the screen's position
                Rect b = _grid.Bounds;
                int x = r.Next(c), y = r.Next(_grid.Height);
                int k = IndexAt(x, y);
                string press = "\x1b[<0;" + (b.X + 1 + 2 * x + 1) + ";" + (b.Y + y + 1) + "M";
                string release = "\x1b[<0;" + (b.X + 1 + 2 * x + 1) + ";" + (b.Y + y + 1) + "m";
                bool dbl = key == 11;
                what = (dbl ? "double click " : "click ") + x + "," + y + " (index " + k + ")";
                _resync = k >= 0 && (k == _lastCell || y * 1000 + x == _lastAt);
                _lastCell = k;
                _lastAt = y * 1000 + x;
                if (k >= 0) {
                    _sel = k;
                    if (dbl) {
                        _expectPicked++;
                    }
                }
                return dbl ? press + release + press + release : press + release;
            }
            string[] names = { "Left", "Right", "Up", "Down", "PgUp", "PgDn", "Home", "End", "Ctrl+Home", "Ctrl+End" };
            string[] codes = { "\x1b[D", "\x1b[C", "\x1b[A", "\x1b[B", "\x1b[5~", "\x1b[6~", "\x1b[H", "\x1b[F", "\x1b[1;5H", "\x1b[1;5F" };
            what = names[key];
            code = codes[key];
            switch (key) {
                case 0: to = from - 1; break;
                case 1: to = from + 1; break;
                case 2: to = from - c; break;
                case 3: to = from + c; break;
                case 4: to = from - page; break;
                case 5: to = from + page; break;
                case 6: to = from - from % c; break;
                case 7: to = from - from % c + c - 1; break;
                case 8: to = 0; break;
                case 9: to = count - 1; break;
            }
            _sel = count == 0 ? -1 : Math.Max(0, Math.Min(count - 1, to));
            return code;
        }

        /// <summary>The index of the character drawn at a cell of the grid, found from the selected one's place on the screen (-1: none).</summary>
        int IndexAt(int x, int y) {
            int c = _grid.Cols, rows = (_grid.Chars.Count + c - 1) / c;
            int top = Top();
            int k = (top + y) * c + x;
            return top < 0 || k >= _grid.Chars.Count || top + y >= rows ? -1 : k;
        }

        int _top;

        /// <summary>The first visible row as it has to be: kept, unless the selection left the view.</summary>
        int Top() {
            return _top;
        }

        public override string Check() {
            if (_grid.SelectedIndex != _sel) {
                return "selected: expected " + _sel + ", is " + _grid.SelectedIndex;
            }
            if (_resync) {
                _expectPicked = _picked;
                _resync = false;
            }
            if (_picked != _expectPicked) {
                return "picks: expected " + _expectPicked + ", are " + _picked;
            }
            int c = _grid.Cols;
            int rows = (_grid.Chars.Count + c - 1) / c;
            if (_sel >= 0) {
                int row = _sel / c;
                if (row < _top) {
                    _top = row;
                }
                if (row >= _top + _grid.Height) {
                    _top = row - _grid.Height + 1;
                }
            }
            _top = Math.Max(0, Math.Min(_top, Math.Max(0, rows - _grid.Height)));
            if (_sel < 0) {
                return null;
            }
            Rect b = _grid.Bounds;
            int px = b.X + 1 + 2 * (_sel % c), py = b.Y + _sel / c - _top;
            char want = (char)_grid.Chars[_sel];
            for (int tries = 0; tries < 3; tries++) {
                if (_app.Screen.CharAt(px, py) == want) {
                    return null;
                }
                System.Threading.Thread.Sleep(50);          // an idle redraw may be under way
            }
            return "screen: the selected character " + want + " is not at " + px + "," + py + ", is " + _app.Screen.CharAt(px, py) + " (grid " + _grid.Width + "x" + _grid.Height + ", top row " + _top + ")";
        }
    }
}
