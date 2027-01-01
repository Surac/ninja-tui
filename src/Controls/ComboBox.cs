// A drop-down choice (combo box) for dialogs: one line showing the chosen item with a ▾ mark; Alt+Down, F4,
// Space or a click opens the list below it (above when there is no room), where typing filters the items, Enter or a
// click chooses and Esc or a click outside closes. Up/Down and the first letter change the choice without opening it.
// The drop-down with edit (a value of one's own or one from a list) is an InputLine with Choices (Dialogs.cs).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The drop-down control.</summary>
    public sealed class ComboBox : Control, IChoiceControl {
        /// <summary>The choices of the drop-down list.</summary>
        public List<string> Items { get; } = new List<string>();
        /// <summary>The open list's most rows</summary>
        public int MaxRows { get; set; } = 10;
        int _selected = -1;

        /// <summary>The chosen item (-1: none).</summary>
        public int SelectedIndex {
            get { return _selected; }
            set { _selected = value < -1 || value >= Items.Count ? -1 : value; }
        }

        /// <summary>The chosen item's text ("" when none).</summary>
        public override string Text {
            get { return _selected >= 0 && _selected < Items.Count ? Items[_selected] : ""; }
            set {
                int i = Items.IndexOf(value);
                if (i >= 0) {
                    SelectedIndex = i;      // a text that is not one of the items changes nothing
                }
            }
        }

        /// <summary>A drop-down at a position, one row high.</summary>
        public ComboBox(int x, int y, int w) {
            Left = x;
            Top = y;
            Width = w;
            Height = 1;
        }

        int IChoiceControl.Count {
            get { return Items.Count; }
        }

        /// <summary>The chosen item is another one.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises SelectedIndexChanged.</summary>
        void OnSelectedIndexChanged() {
            if (SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Chooses an item and raises SelectedIndexChanged when it is another one.</summary>
        public void Choose(int index) {
            if (index < 0 || index >= Items.Count) {
                return;
            }
            bool other = index != _selected;
            _selected = index;
            if (other) { OnSelectedIndexChanged(); }
        }

        /// <summary>The chosen text, cut with "…", and the ▾ mark at the right.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            byte a = Focused ? t.InputSel : t.Input;
            Rect row = new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), 1);
            FieldGround(s, row, t.Input, false);
            int room = Math.Max(0, Width - 4);
            string text = Text;
            if (text.Length > room) {
                text = room > 0 ? text.Substring(0, room - 1) + "…" : "";
            }
            s.Text(Bounds.X + 1, Bounds.Y, text, a);
            if (Width >= 3) {
                s.Put(Bounds.X + Width - 2, Bounds.Y, s.Ascii ? 'v' : '▾', t.Input);
                s.Picture(Bounds.X + Width - 2, Bounds.Y, 1, IconPicture.Of('▾'));
            }
            int ground = Parent is Dialog ? t.DialogFieldRgb : t.FieldRgb;
            TintField(s, new Rect(Bounds.X, Bounds.Y, 1, 1), ground);
            int used = 1 + (Focused ? text.Length : 0);
            TintField(s, new Rect(Bounds.X + used, Bounds.Y, Math.Max(0, Width - used), 1), ground);
            FieldEdges(s, row);
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>Keys: Alt+Down, F4, Space open the list (Enter too outside a dialog, where it has no OK); Up/Down, Home/End and a letter change the choice in place.</summary>
        public override bool OnKey(KeyEvent e) {
            if ((e.Code == KeyCode.Down && e.Alt) || e.Code == KeyCode.F4 || e.Code == KeyCode.Enter && !(Parent is Dialog) || (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Alt && !e.Ctrl)) {
                Open();
                return true;
            }
            if (e.Code == KeyCode.Down && !e.Alt) {
                Choose(Math.Min(Items.Count - 1, _selected + 1));
                return true;
            }
            if (e.Code == KeyCode.Up && !e.Alt) {
                Choose(Math.Max(0, _selected - 1));
                return true;
            }
            if (e.Code == KeyCode.Home) {
                Choose(0);
                return true;
            }
            if (e.Code == KeyCode.End) {
                Choose(Items.Count - 1);
                return true;
            }
            if (e.Code == KeyCode.Char && !e.Alt && !e.Ctrl && !char.IsControl(e.Ch)) {
                for (int n = 1; n <= Items.Count; n++) {        // the next item that starts with the letter
                    int k = (_selected + n + Items.Count) % Items.Count;
                    string it = Items[k].TrimStart();
                    if (it.Length > 0 && char.ToUpperInvariant(it[0]) == char.ToUpperInvariant(e.Ch)) {
                        Choose(k);
                        return true;
                    }
                }
                return true;
            }
            return false;
        }

        /// <summary>A click opens the list; the wheel changes the choice.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press) {
                Open();
            } else if (e.Mouse == MouseKind.WheelDown) {
                Choose(Math.Min(Items.Count - 1, _selected + 1));
            } else if (e.Mouse == MouseKind.WheelUp) {
                Choose(Math.Max(0, _selected - 1));
            }
            return true;
        }

        /// <summary>The hot key of the label that names this control opens the list too.</summary>
        public override void Press() {
            if (Parent != null) {
                Parent.FocusOn(this);
            }
        }

        /// <summary>Opens the list under the control and waits until it is closed.</summary>
        public void Open() {
            if (App == null || Items.Count == 0) {
                return;
            }
            DropList d = new DropList(App, Bounds, Items, _selected, MaxRows);
            App.Exec(d);
            if (d.Choice >= 0) {
                Choose(d.Choice);
            }
        }
    }

    /// <summary>
    /// The open list of a ComboBox or of an InputLine with Choices: a frame with the (filtered) items; the filter text
    /// shows in the top frame line. Result: the chosen item's index, -1 when closed without a choice.
    /// </summary>
    sealed class DropList : Dialog {
        readonly List<string> _items;
        readonly ListBox _list;
        readonly List<int> _map = new List<int>();     // list row -> item index
        string _filter = "";

        /// <summary>The list for a control at anchor (screen position), placed below it (above when the screen has no room below).</summary>
        public DropList(UiApp app, Rect anchor, List<string> items, int selected, int maxRows) : base("", 10, 3) {
            _items = items;
            App = app;
            UseTheme(App.Theme);
            int widest = anchor.W;
            for (int i = 0; i < items.Count; i++) {
                widest = Math.Max(widest, items[i].Length + 4);
            }
            int w = Math.Min(widest, App.Screen.Width);
            int rows = Math.Max(1, Math.Min(Math.Min(maxRows, App.Screen.Height - 4), items.Count));    // the list fits a tiny screen
            int h = rows + 2;
            int x = Math.Max(0, Math.Min(anchor.X - 1, App.Screen.Width - w));
            int y = anchor.Y + 1;
            if (y + h > App.Screen.Height - 1) {
                y = Math.Max(0, anchor.Y - h);
            }
            Bounds = new Rect(x, y, w, h);
            _list = new ListBox(1, 1, w - 2, rows);
            _list.ClickActivates = true;
            _list.ItemActivate += delegate(object sender, System.EventArgs args) {
                int k = ((NjTui.ListBox)sender).SelectedIndex;
                if (k >= 0 && k < _map.Count) {
                    Choose(_map[k]);
                }
            };
            Add(_list);
            Refill();
            for (int k = 0; k < _map.Count; k++) {
                if (_map[k] == selected) {
                    _list.SelectedIndex = k;
                }
            }
        }

        /// <inheritdoc/>
        internal override void ScreenResized() {
            Close(DialogResult.Cancelled);      // its control has moved
        }

        /// <summary>The items that contain the filter text (case ignored).</summary>
        void Refill() {
            _map.Clear();
            _list.Items.Clear();
            for (int i = 0; i < _items.Count; i++) {
                if (_filter.Length == 0 || _items[i].IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0) {
                    _map.Add(i);
                    _list.Items.Add(_items[i]);
                }
            }
            _list.SelectedIndex = 0;
            _list.TopIndex = 0;
        }

        /// <summary>A thin frame with the filter in its top line, and the list.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            s.Fill(Bounds, ' ', t.List);
            s.RoundFrame(Bounds, t.List);
            if (_filter.Length > 0) {
                string f = " " + _filter + " ";
                if (f.Length > Bounds.W - 2) {
                    f = f.Substring(f.Length - (Bounds.W - 2));
                }
                s.Text(Bounds.X + 1, Bounds.Y, f, t.InputSel);
            }
            _list.Layout();
            _list.DrawState(s);
        }

        /// <summary>Typing filters, Backspace takes a letter back, Enter chooses, Esc closes; the rest moves in the list.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Esc || (e.Code == KeyCode.Up && e.Alt) || e.Code == KeyCode.F4 || e.Code == KeyCode.Tab) {
                Close(DialogResult.Cancelled);
                return true;
            }
            if (e.Code == KeyCode.Enter) {
                int k = _list.SelectedIndex;
                Choose(k >= 0 && k < _map.Count ? _map[k] : -1);
                return true;
            }
            if (e.Code == KeyCode.Backspace) {
                if (_filter.Length > 0) {
                    _filter = _filter.Substring(0, _filter.Length - 1);
                    Refill();
                }
                return true;
            }
            if (e.Code == KeyCode.Char && !e.Alt && !e.Ctrl && !char.IsControl(e.Ch)) {
                _filter += e.Ch;
                Refill();
                return true;
            }
            return _list.OnKey(e);
        }

        /// <summary>A click outside closes; inside, the list takes it.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (!Bounds.Contains(e.X, e.Y)) {
                if (e.Mouse == MouseKind.Press) {
                    Close(DialogResult.Cancelled);
                }
                return true;
            }
            if (_list.Bounds.Contains(e.X, e.Y) || e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                return _list.OnMouse(e);
            }
            return true;
        }
    }
}
