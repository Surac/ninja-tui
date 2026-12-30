// The row of sheet names under a sheet (SheetWindow.ShowTabs): click to change the sheet, a menu per tab on the right
// button, Ctrl+PgUp and Ctrl+PgDn. The row only holds names and says which one is chosen; what a sheet is belongs to
// the program, which swaps the model of the SheetBox when SelectionChanged comes.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>One tab of a row of sheet names.</summary>
    public sealed class SheetTab {
        /// <summary>The shown name.</summary>
        public string Name { get; set; } = "";
        /// <summary>A sheet of another kind, a pivot table: a mark stands before its name.</summary>
        public bool Pivot { get; set; }

        /// <summary>A tab with a name.</summary>
        public SheetTab(string name, bool pivot = false) {
            Name = name;
            Pivot = pivot;
        }
    }

    /// <summary>A row of sheet names.</summary>
    public sealed class SheetTabs : Control {
        const int LongestCut = 10;          // letters of a name when the row has to scroll

        /// <summary>The tabs, left to right.</summary>
        public List<SheetTab> Items { get; } = new List<SheetTab>();
        /// <summary>Asked before the sheet changes (a cell that is edited is taken over); false keeps the sheet.</summary>
        public Func<bool> Leaving { get; set; }
        /// <summary>Another tab was chosen by the user: its index.</summary>
        public event Action<int> SelectionChanged;
        /// <summary>A tab was double clicked (to rename it, say): its index.</summary>
        public event Action<int> TabActivated;
        /// <summary>The right-click menu of a tab; -1: the row beside the tabs (null: none).</summary>
        public Func<int, Menu> TabMenu { get; set; }

        int _selected;
        int _first;                         // the first tab drawn when not all fit
        readonly List<Rect> _hits = new List<Rect>();       // per tab, empty when not drawn
        Rect _back, _forth;                 // the scroll arrows

        /// <summary>A row of tabs at a position with a width.</summary>
        public SheetTabs(int x, int y, int w) {
            Left = x;
            Top = y;
            Width = w;
            Height = 1;
            Focusable = false;
        }

        /// <summary>The chosen tab; setting it raises no event.</summary>
        public int Selected {
            get { return Math.Max(0, Math.Min(_selected, Items.Count - 1)); }
            set { _selected = value; }
        }

        /// <summary>Chooses a tab as the user does; false when there is none or the sheet may not be left.</summary>
        public bool Choose(int index) {
            if (index < 0 || index >= Items.Count) {
                return false;
            }
            if (index == Selected) {
                return true;
            }
            if (Leaving != null && !Leaving()) {
                return false;
            }
            _selected = index;
            if (SelectionChanged != null) {
                SelectionChanged(index);
            }
            return true;
        }

        /// <summary>Ctrl+PgUp and Ctrl+PgDn go to the tab before and after; true when the key was one of them.</summary>
        public bool SwitchKey(KeyEvent e) {
            if (!e.Ctrl || e.Alt || (e.Code != KeyCode.PgUp && e.Code != KeyCode.PgDn)) {
                return false;
            }
            Choose(Selected + (e.Code == KeyCode.PgUp ? -1 : 1));
            return true;
        }

        /// <summary>Draws the names; the chosen one stands out, arrows show that there are more.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rect r = Bounds;
            s.Fill(r, ' ', t.TabRow);
            _hits.Clear();
            _back = new Rect(0, 0, 0, 0);
            _forth = new Rect(0, 0, 0, 0);
            if (Items.Count == 0 || r.W < 4) {
                return;
            }
            string[] names = new string[Items.Count];
            int cells = 0;
            for (int i = 0; i < Items.Count; i++) {
                names[i] = (Items[i].Pivot ? (s.Ascii ? "# " : "▦ ") : "") + Items[i].Name;
                _hits.Add(new Rect(0, 0, 0, 0));
                cells += Math.Min(names[i].Length, TabLabels.Fewest) + 3;
            }
            int x = r.X;
            int end = r.X + r.W;
            bool scroll = cells > r.W;
            string[] shown;
            if (scroll) {
                shown = new string[Items.Count];
                for (int i = 0; i < Items.Count; i++) {
                    shown[i] = names[i].Length > LongestCut ? Hot.Shorten(names[i], LongestCut) : names[i];
                }
                // the first drawn tab moves so that the chosen one is among those that fit between the arrows
                _first = Math.Max(0, Math.Min(_first, Selected));
                while (_first < Selected) {
                    int used = 0;
                    for (int i = _first; i <= Selected; i++) {
                        used += shown[i].Length + 3;
                    }
                    if (used <= r.W - 4) {
                        break;
                    }
                    _first++;
                }
                _back = new Rect(x, r.Y, 2, 1);
                s.Text(x, r.Y, s.Ascii ? "< " : "◄ ", t.RowButtons);
                x += 2;
                end -= 2;
                _forth = new Rect(end, r.Y, 2, 1);
                s.Text(end, r.Y, s.Ascii ? " >" : " ►", t.RowButtons);
            } else {
                _first = 0;
                shown = TabLabels.Fit(names, Selected, r.W, 3);
            }
            for (int i = _first; i < Items.Count; i++) {
                int len = shown[i].Length + 2;
                if (x + len > end) {
                    if (i != Selected || end - x < 3) {
                        break;
                    }
                    shown[i] = shown[i].Substring(0, end - x - 2);
                    len = end - x;
                }
                s.Text(x, r.Y, " " + shown[i] + " ", i == Selected ? t.TabActive : t.Tab);
                _hits[i] = new Rect(x, r.Y, len, 1);
                x += len;
                if (x < end) {
                    s.Put(x, r.Y, s.Ascii ? '|' : '│', t.TabRow);
                    x++;
                }
            }
        }

        /// <summary>The tab at a cell of the screen, -1 for none.</summary>
        int TabAt(int x, int y) {
            for (int i = 0; i < _hits.Count; i++) {
                if (_hits[i].Contains(x, y)) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>A click chooses a tab or scrolls, a double click activates, the wheel goes to the neighbours.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (!Bounds.Contains(e.X, e.Y)) {
                return false;
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Choose(Selected + (e.Mouse == MouseKind.WheelUp ? -1 : 1));
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0) {
                return true;
            }
            if (_back.Contains(e.X, e.Y)) {
                Choose(Selected - 1);
                return true;
            }
            if (_forth.Contains(e.X, e.Y)) {
                Choose(Selected + 1);
                return true;
            }
            int i = TabAt(e.X, e.Y);
            if (i >= 0 && Choose(i) && e.Clicks > 1 && TabActivated != null) {
                TabActivated(i);
            }
            return true;
        }

        /// <summary>The menu of the tab under the pointer (it is chosen first), or of the row.</summary>
        public override Menu MenuAt(int x, int y) {
            if (TabMenu == null || !Bounds.Contains(x, y)) {
                return null;
            }
            int i = TabAt(x, y);
            if (i >= 0 && !Choose(i)) {
                return null;
            }
            return TabMenu(i);
        }
    }
}
