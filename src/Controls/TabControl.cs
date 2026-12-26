// A tab control (Windows WC_TABCONTROL): a frame whose top line holds the tab titles; each tab is a page of controls
// of the dialog. Only the front page's controls are in the dialog, the others wait in the control. Keys: Left/Right
// on the focused tab row, Ctrl+PgDn/Ctrl+PgUp (and Ctrl+Tab where the terminal passes it) anywhere in the dialog,
// Alt+the hot letter of a title; mouse: a click on a title. Titles are drawn like the tabs of the workbench.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A tab control: a frame whose top line holds the tab titles; each tab is a page of controls of the dialog.</summary>
    public sealed class TabControl : Control, IChoiceControl {
        /// <summary>The tab titles ("~" marks the hot letter).</summary>
        public List<string> Titles { get; set; } = new List<string>();
        /// <summary>The controls of each page.</summary>
        public List<List<Control>> Pages { get; set; } = new List<List<Control>>();
        /// <summary>no frame: the titles in the top row, a line under them (a tab control that fills a dialog)</summary>
        public bool Flat { get; set; }
        int _front;
        int[] _x;                       // start column of each title (relative), filled while drawing
        int[] _len;

        /// <summary>Tab control at a position with a size (the frame; page controls go inside it).</summary>
        public TabControl(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>Adds a tab with its page's controls (dialog coordinates); returns its index.</summary>
        public int AddPage(string title, params Control[] controls) {
            Titles.Add(title);
            Pages.Add(new List<Control>(controls));
            return Titles.Count - 1;
        }

        int IChoiceControl.Count {
            get { return Titles.Count; }
        }

        void IChoiceControl.Choose(int index) {
            if (index >= 0 && index < Titles.Count) {
                Show(index);
            }
        }

        /// <summary>The front tab is another one.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises SelectedIndexChanged.</summary>
        void OnSelectedIndexChanged() {
            if (SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>The front tab.</summary>
        public int SelectedIndex {
            get { return _front; }
            set { Show(value); }
        }

        /// <summary>Puts the control and its first page into a dialog and hooks the dialog's tab keys.</summary>
        public void AddTo(ControlSurface d) {
            d.Add(this);
            for (int i = 0; i < Pages.Count; i++) {
                for (int k = 0; k < Pages[i].Count; k++) {
                    Pages[i][k].Parent = d;
                    Pages[i][k].App = d.App;
                    d.Place(Pages[i][k]);
                }
            }
            if (Pages.Count > 0) {
                for (int k = 0; k < Pages[0].Count; k++) {
                    d.Add(Pages[0][k]);
                }
            }
            Func<KeyEvent, bool> before = d.KeyHook;
            d.KeyHook = delegate(KeyEvent e) {
                if (before != null && before(e)) {
                    return true;
                }
                return DialogKey(e);
            };
        }

        /// <summary>Ctrl+PgDn/PgUp, Ctrl+Tab and Alt+a title's hot letter switch tabs from anywhere in the dialog.</summary>
        bool DialogKey(KeyEvent e) {
            if (Titles.Count == 0) {
                return false;
            }
            if (e.Ctrl && !e.Alt && (e.Code == KeyCode.PgDn || e.Code == KeyCode.PgUp)) {
                Show((_front + (e.Code == KeyCode.PgDn ? 1 : Titles.Count - 1)) % Titles.Count);
                return true;
            }
            if (e.Ctrl && e.Code == KeyCode.Tab) {
                Show((_front + (e.Shift ? Titles.Count - 1 : 1)) % Titles.Count);
                return true;
            }
            if (e.Alt && !e.Ctrl && e.Code == KeyCode.Char) {
                char c = char.ToUpperInvariant(e.Ch);
                for (int i = 0; i < Titles.Count; i++) {
                    if (Hot.Letter(Titles[i]) == c) {
                        Show(i);
                        Parent.FocusOn(this);
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Brings a tab to the front: its page's controls replace the old page's in the dialog.</summary>
        public void Show(int i) {
            if (i < 0 || i >= Pages.Count || i == _front) {
                return;
            }
            ControlSurface d = Parent;
            bool lost = false;
            List<Control> old = Pages[_front];
            for (int k = 0; k < old.Count; k++) {
                lost = lost || d.Focus == old[k];
                d.ControlList.Remove(old[k]);
            }
            int at = d.ControlList.IndexOf(this) + 1;
            for (int k = 0; k < Pages[i].Count; k++) {
                d.ControlList.Insert(at + k, Pages[i][k]);
            }
            _front = i;
            if (lost) {
                d.FocusOn(this);
            }
            OnSelectedIndexChanged();
        }

        /// <summary>Draws the frame with the titles in its top line; the front title opens the line like a workbench tab.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            if (Flat) {
                for (int k = 0; k < Width; k++) {
                    s.Put(Bounds.X + k, Bounds.Y + 1, s.Ascii ? '-' : '─', t.Dialog);
                }
            } else {
                s.RoundFrame(Bounds, t.Dialog);
            }
            _x = new int[Titles.Count];
            _len = new int[Titles.Count];
            int x = 2;
            // too many titles for the width: every title but the front one is shortened equally ("Dra…"), so none is lost
            int maxLen = int.MaxValue;
            for (int cap = 40; cap >= 3; cap--) {
                int total = 2;
                for (int i = 0; i < Titles.Count; i++) {
                    total += Math.Min(Hot.Length(Titles[i]), i == _front ? 40 : cap) + 4;
                }
                maxLen = cap;
                if (total <= Width - 1) {
                    break;
                }
            }
            // titles would shrink below 5 characters: show the tabs in full instead, scrolled so that the front one is visible
            int first = 0;
            int last = Titles.Count - 1;
            if (maxLen < 5) {
                maxLen = 40;
                int total = 2;
                for (int i = 0; i < Titles.Count; i++) {
                    total += Hot.Length(Titles[i]) + 4;
                }
                int avail = Width - 5;
                last = _front;
                int used = Hot.Length(Titles[_front]) + 4;
                first = _front;
                while (true) {
                    bool grew = false;
                    if (first > 0 && used + Hot.Length(Titles[first - 1]) + 4 <= avail) {
                        first--;
                        used += Hot.Length(Titles[first]) + 4;
                        grew = true;
                    }
                    if (last + 1 < Titles.Count && used + Hot.Length(Titles[last + 1]) + 4 <= avail) {
                        last++;
                        used += Hot.Length(Titles[last]) + 4;
                        grew = true;
                    }
                    if (!grew) {
                        break;
                    }
                }
                if (first > 0) {
                    s.Put(Bounds.X + 1, Bounds.Y, s.Ascii ? '<' : '◄', t.DialogHot);
                    s.Picture(Bounds.X + 1, Bounds.Y, 1, IconPicture.Of('◄'));
                }
                if (last < Titles.Count - 1) {
                    s.Put(Bounds.X + Width - 2, Bounds.Y, s.Ascii ? '>' : '►', t.DialogHot);
                    s.Picture(Bounds.X + Width - 2, Bounds.Y, 1, IconPicture.Of('►'));
                }
                x = 3;
            }
            for (int i = 0; i < Titles.Count; i++) {
                if (i < first || i > last) {
                    _len[i] = 0;
                    continue;
                }
                int room = Math.Min(Width - x - 3, i == _front ? 40 : maxLen);
                string text = Hot.Length(Titles[i]) > room ? Hot.Shorten(Hot.Plain(Titles[i]), Math.Max(0, room)) : Titles[i];
                int len = Hot.Length(text);
                if (len < 1) {
                    _len[i] = 0;
                    continue;
                }
                bool front = i == _front;
                byte a = front ? (Focused ? t.ClusterFocus : t.TabActive) : t.Tab;
                if (Flat) {
                    s.Put(Bounds.X + x - 1, Bounds.Y, ' ', t.Dialog);
                } else {
                    s.Put(Bounds.X + x - 1, Bounds.Y, s.Ascii ? '|' : front ? '╡' : '┤', t.Dialog);
                }
                s.HotText(Bounds.X + x, Bounds.Y, " " + text + " ", a, front && Focused ? a : t.DialogHot);
                if (front) {
                    for (int k = 0; k < len + 2; k++) {
                        s.SetStyle(Bounds.X + x + k, Bounds.Y, Screen.StyleBold);
                    }
                }
                if (Flat) {
                    s.Put(Bounds.X + x + len + 2, Bounds.Y, ' ', t.Dialog);
                    for (int k = 0; front && k < len + 2; k++) {        // the front tab's line in the accent colour
                        s.Put(Bounds.X + x + k, Bounds.Y + 1, s.Ascii ? '=' : '━', Focused ? t.LabelFocus : t.DialogHot);
                    }
                } else {
                    s.Put(Bounds.X + x + len + 2, Bounds.Y, s.Ascii ? '|' : front ? '╞' : '├', t.Dialog);
                }
                int from = Bounds.X + x - 1, to = Bounds.X + x + len + 2;
                s.TabEnd(from, Bounds.Y, true, from + 1, from, front);
                s.TabEnd(to, Bounds.Y, false, from + 1, to, front);
                _x[i] = x;
                _len[i] = len + 2;
                x += len + 4;
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>Left/Right switch tabs while the tab row has the focus.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt || Titles.Count == 0) {
                return false;
            }
            if (e.Code == KeyCode.Left) {
                Show((_front + Titles.Count - 1) % Titles.Count);
                return true;
            }
            if (e.Code == KeyCode.Right) {
                Show((_front + 1) % Titles.Count);
                return true;
            }
            if (e.Code == KeyCode.Home) {
                Show(0);
                return true;
            }
            if (e.Code == KeyCode.End) {
                Show(Titles.Count - 1);
                return true;
            }
            return false;
        }

        /// <summary>A click on a title brings its tab to the front.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse != MouseKind.Press || e.Y != Bounds.Y || _x == null) {
                return false;
            }
            if (e.X == Bounds.X + Width - 2 && e.X > Bounds.X && Titles.Count > 1 && _len.Length > 0 && _len[Titles.Count - 1] == 0 && Bounds.Y == e.Y) {
                Show(Math.Min(Titles.Count - 1, _front + 1));      // the ► at the right: the next tab
                return true;
            }
            if (e.X == Bounds.X + 1 && _len.Length > 0 && _len[0] == 0) {
                Show(Math.Max(0, _front - 1));                     // the ◄ at the left: the previous tab
                return true;
            }
            for (int i = 0; i < _x.Length; i++) {
                int x0 = Bounds.X + _x[i];
                if (_len[i] > 0 && e.X >= x0 && e.X < x0 + _len[i]) {
                    Show(i);
                    return true;
                }
            }
            return false;
        }
    }
}
