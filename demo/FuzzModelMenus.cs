// tui-demo --fuzz-model, popup menus: the model knows which entry is selected and shown, and which one every key or
// click runs.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>A button that opens a popup menu with separators, grayed entries and more entries than the screen may hold.</summary>
    sealed class PopupSubject : Subject {
        UiApp _app;
        Button _button;
        Menu _menu;
        readonly List<bool> _separator = new List<bool>(), _disabled = new List<bool>();
        readonly List<char> _letter = new List<char>();
        readonly List<int> _ran = new List<int>(), _expected = new List<int>();
        bool _open;
        int _item, _top, _x, _y, _width;

        /// <summary>Builds the entries from the random source.</summary>
        public PopupSubject(Random r) {
            _menu = new Menu("Popup");
            int n = 1 + r.Next(r.Next(4) == 0 ? 45 : 9);
            string free = "abcdefghijklmnopqrstuvwxyz";
            for (int i = 0; i < n; i++) {
                bool separator = i > 0 && r.Next(6) == 0;
                bool disabled = !separator && r.Next(6) == 0;
                char letter = '\0';
                string text = "-";
                if (!separator) {
                    text = "Entry " + i;
                    if (free.Length > 0) {
                        letter = free[r.Next(free.Length)];
                        free = free.Replace(letter.ToString(), "");
                        text = "~" + letter + "~ " + text;
                    }
                }
                _separator.Add(separator);
                _disabled.Add(disabled);
                _letter.Add(letter);
                MenuItem item = new MenuItem(text, "", null, null);
                int index = i;
                item.Run = delegate() { _ran.Add(index); };
                if (disabled) {
                    item.Enabled = delegate() { return false; };
                }
                _menu.Add(item);
                int width = separator ? 1 : Hot.Length(text);
                _width = Math.Max(_width, width + 4);
            }
            _x = r.Next(70);
            _y = r.Next(20);
        }

        public override string Name { get { return "popup menu"; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            _button = new Button(2, 1, "~O~pen", DialogResult.Ok);
            _button.Click += delegate { app.OpenPopup(_menu, _x, _y, true); };
            d.Add(_button);
            d.FocusOn(_button);
        }

        /// <summary>The rectangle the menu must have: right of the point and below it, moved to stay on the screen.</summary>
        Rect Shown() {
            int n = _separator.Count, sw = _app.Screen.Width, sh = _app.Screen.Height;
            int x = Math.Max(0, Math.Min(_x, sw - _width));
            int y = _y + 1;
            if (y + n + 2 > sh - 1) {
                y = Math.Max(1, sh - 1 - n - 2);
            }
            return new Rect(x, y, _width, Math.Max(3, Math.Min(n + 2, sh - 1 - y)));
        }

        /// <summary>The first shown entry follows the selected one.</summary>
        void Follow() {
            int rows = Shown().H - 2;
            if (_item < _top) {
                _top = _item;
            }
            if (_item >= _top + rows) {
                _top = _item - rows + 1;
            }
            _top = Math.Max(0, Math.Min(_top, _separator.Count - rows));
        }

        /// <summary>The entry is chosen: the menu closes, an enabled entry runs.</summary>
        void Choose(int index) {
            _open = false;
            if (!_disabled[index]) {
                _expected.Add(index);
            }
        }

        public override string Step(Random r, out string what) {
            int n = _separator.Count;
            if (!_open) {
                bool space = r.Next(2) == 0;
                what = space ? "Space opens" : "Enter opens";
                _open = true;
                _item = 0;
                Follow();
                return space ? " " : "\r";
            }
            int pick = r.Next(100);
            if (pick < 40) {
                bool down = r.Next(2) == 0;
                what = down ? "Down" : "Up";
                for (int k = 0; k < n; k++) {
                    _item = (_item + (down ? 1 : n - 1)) % n;
                    if (!_separator[_item]) {
                        break;
                    }
                }
                Follow();
                return down ? "\x1b[B" : "\x1b[A";
            }
            if (pick < 50) {
                bool home = r.Next(2) == 0;
                what = home ? "Home" : "End";
                _item = home ? 0 : n - 1;
                while (_separator[_item]) {
                    _item += home ? 1 : -1;
                }
                Follow();
                return home ? "\x1b[H" : "\x1b[F";
            }
            if (pick < 56) {
                what = "Enter";
                Choose(_item);
                return "\r";
            }
            if (pick < 57) {
                what = "Esc";
                _open = false;
                return "\x1b";
            }
            if (pick < 63) {
                bool left = r.Next(2) == 0;
                what = left ? "Left" : "Right";
                _open = false;
                return left ? "\x1b[D" : "\x1b[C";
            }
            if (pick < 72) {
                char c = (char)('a' + r.Next(26));
                what = "letter " + c;
                int found = _letter.IndexOf(c);
                if (found >= 0) {
                    _item = found;
                    Choose(found);
                }
                return c.ToString();
            }
            Rect box = Shown();
            if (pick < 94) {                        // a click into the menu, frame rows included
                int row = r.Next(box.H);
                what = "click row " + row + " of " + box.H + " (top " + _top + ")";
                if (row > 0 && row < box.H - 1) {
                    int index = _top + row - 1;
                    if (index < n && !_separator[index]) {
                        _item = index;
                        Choose(index);
                    }
                }
                return Click(box.X + 1 + r.Next(box.W - 2), box.Y + row);
            }
            int ox = r.Next(_app.Screen.Width), oy = 1 + r.Next(_app.Screen.Height - 1);
            if (box.Contains(ox, oy)) {
                what = "nothing";
                return "";
            }
            what = "click outside at " + ox + "," + oy;
            _open = false;
            return Click(ox, oy);
        }

        public override string Check() {
            if (_app.MenuActive != _open) {
                return "menu: expected " + (_open ? "open" : "closed") + ", it is not";
            }
            if (string.Join(" ", _ran) != string.Join(" ", _expected)) {
                return "run entries: expected " + string.Join(" ", _expected) + ", ran " + string.Join(" ", _ran);
            }
            return null;
        }
    }
}
