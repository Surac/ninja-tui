// Controls for device panels: a lamp, a latching switch, a push button that reports down and up, a 3 x 3 pad with a
// fire button, and a scrolling column of framed cards that hold such controls and their own drawing.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Shared drawing of the device controls.</summary>
    static class DevicePaint {
        /// <summary>A text in w columns with an attribute and, with rgb >= 0, its own background.</summary>
        public static void Text(Screen s, int x, int y, int w, string text, byte a, int back) {
            for (int i = 0; i < w; i++) {
                s.Put(x + i, y, i < text.Length ? text[i] : ' ', a);
                if (back >= 0) {
                    s.SetBgRgb(x + i, y, back);
                }
            }
        }
    }

    /// <summary>An LED with a caption: lit or dark in its colour.</summary>
    public sealed class Lamp : Control {
        /// <summary>Lit.</summary>
        public bool On { get; set; }
        /// <summary>The colour of the lit LED; dark it shows at a quarter of it.</summary>
        public int Color { get; set; } = 0x00E000;
        /// <summary>The background (-1: the dialog's).</summary>
        public int BackRgb { get; set; } = -1;

        /// <summary>A lamp at a position.</summary>
        public Lamp(int x, int y, string text) {
            Left = x;
            Top = y;
            Text = text;
            Width = text.Length + 2;
            Focusable = false;
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            DevicePaint.Text(s, b.X, b.Y, b.W, "  " + Text, App.Theme.Dialog, BackRgb);
            s.Put(b.X, b.Y, s.Ascii ? (On ? '*' : 'o') : (On ? '●' : '○'), App.Theme.Dialog);
            s.SetFgRgb(b.X, b.Y, On ? Color : (Color >> 2) & 0x3F3F3F);
            if (BackRgb >= 0) {
                s.SetBgRgb(b.X, b.Y, BackRgb);
            }
        }
    }

    /// <summary>A latching switch: a click, Space or Enter turns it on or off.</summary>
    public sealed class Switch : Control {
        internal override bool ClicksItself {
            get { return true; }
        }

        bool _checked;

        /// <summary>The switch is on; another value raises CheckedChanged.</summary>
        public bool Checked {
            get { return _checked; }
            set {
                if (_checked != value) {
                    _checked = value;
                    if (CheckedChanged != null) {
                        CheckedChanged(this, EventArgs.Empty);
                    }
                }
            }
        }
        /// <summary>Checked is another one.</summary>
        public event EventHandler CheckedChanged;
        /// <summary>The background (-1: the dialog's).</summary>
        public int BackRgb { get; set; } = -1;

        /// <summary>A switch at a position.</summary>
        public Switch(int x, int y, string text) {
            Left = x;
            Top = y;
            Text = text;
            Width = text.Length + 6;
        }

        /// <summary>Turns the switch and reports it.</summary>
        void Toggle() {
            Checked = !Checked;
            OnClick();
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            string knob = s.Ascii ? (Checked ? "[ #]" : "[# ]") : (Checked ? "[─█]" : "[█─]");
            DevicePaint.Text(s, b.X, b.Y, b.W, knob + " " + Text, Focused ? App.Theme.ButtonFocus : App.Theme.Dialog, Focused ? -1 : BackRgb);
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Enter || e.Code == KeyCode.Char && e.Ch == ' ') {
                Toggle();
                return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse != MouseKind.Press || e.Button != 0 || !Bounds.Contains(e.X, e.Y)) {
                return false;
            }
            Toggle();
            return true;
        }
    }

    /// <summary>A push button that is down while the mouse button is held on it; a key press is a down and an up.</summary>
    public sealed class HoldButton : Control {
        internal override bool ClicksItself {
            get { return true; }
        }

        /// <summary>Held down now.</summary>
        public bool IsDown { get; set; }
        /// <summary>It went down.</summary>
        public event EventHandler Down;
        /// <summary>It was let go.</summary>
        public event EventHandler Up;

        /// <summary>A button at a position.</summary>
        public HoldButton(int x, int y, string text) {
            Left = x;
            Top = y;
            Text = text;
            Width = text.Length + 4;
        }

        /// <summary>Moves the button and reports it.</summary>
        void Set(bool down) {
            if (IsDown == down) {
                return;
            }
            IsDown = down;
            if (!down) {
                OnClick();
            }
            EventHandler a = down ? Down : Up;
            if (a != null) {
                a(this, EventArgs.Empty);
            }
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            byte a = IsDown || Focused ? App.Theme.ButtonFocus : App.Theme.Button;     // looks like a Button
            DevicePaint.Text(s, b.X, b.Y, b.W, IsDown ? "[>" + Text + "<]" : "[ " + Text + " ]", a, -1);
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Enter || e.Code == KeyCode.Char && e.Ch == ' ') {
                Set(true);
                Set(false);
                return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Bounds.Contains(e.X, e.Y)) {
                App.Capture = this;
                Set(true);
                return true;
            }
            if (e.Mouse == MouseKind.Release && App.Capture == this) {
                App.Capture = null;
                Set(false);
                return true;
            }
            return App.Capture == this;
        }
    }

    /// <summary>The directions and the fire button of a HotPad.</summary>
    [Flags]
    public enum PadKeys {
        /// <summary>Nothing held.</summary>
        None = 0,
        /// <summary>Up.</summary>
        Up = 1,
        /// <summary>Down.</summary>
        Down = 2,
        /// <summary>Left.</summary>
        Left = 4,
        /// <summary>Right.</summary>
        Right = 8,
        /// <summary>The fire button (the middle area).</summary>
        Fire = 16
    }

    /// <summary>
    /// A pad of 3 x 3 areas (a joystick): the corners are two directions, the middle fires. Held keys follow the pressed
    /// mouse button over the areas; the arrows and Space tap them.
    /// </summary>
    public sealed class HotPad : Control {
        /// <summary>What is held now.</summary>
        public PadKeys Held { get; set; }
        /// <summary>Held is another one.</summary>
        public event EventHandler HeldChanged;

        /// <summary>A pad at a position: 9 columns and 3 rows.</summary>
        public HotPad(int x, int y) {
            Left = x;
            Top = y;
            Width = 9;
            Height = 3;
        }

        /// <summary>Sets the held keys and reports a change.</summary>
        void Set(PadKeys k) {
            if (k != Held) {
                Held = k;
                if (HeldChanged != null) {
                    HeldChanged(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>The keys of the area (column and row 0 to 2).</summary>
        static PadKeys Area(int c, int r) {
            if (c == 1 && r == 1) {
                return PadKeys.Fire;
            }
            PadKeys k = c == 0 ? PadKeys.Left : c == 2 ? PadKeys.Right : PadKeys.None;
            return k | (r == 0 ? PadKeys.Up : r == 2 ? PadKeys.Down : PadKeys.None);
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            string[] marks = s.Ascii ? new string[] { "\\", "^", "/", "<", "*", ">", "/", "v", "\\" } : new string[] { "↖", "▲", "↗", "◄", "●", "►", "↙", "▼", "↘" };
            for (int r = 0; r < 3 && r < b.H; r++) {
                for (int c = 0; c < 3; c++) {
                    PadKeys k = Area(c, r);
                    bool lit = k == PadKeys.Fire ? (Held & PadKeys.Fire) != 0 : (Held & ~PadKeys.Fire) == k;
                    byte a = lit || Focused && k == PadKeys.Fire ? App.Theme.ButtonFocus : App.Theme.Dialog;
                    DevicePaint.Text(s, b.X + 3 * c, b.Y + r, 3, " " + marks[3 * r + c], a, -1);
                }
            }
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            PadKeys k = e.Code == KeyCode.Up ? PadKeys.Up : e.Code == KeyCode.Down ? PadKeys.Down : e.Code == KeyCode.Left ? PadKeys.Left
                : e.Code == KeyCode.Right ? PadKeys.Right : e.Code == KeyCode.Char && e.Ch == ' ' ? PadKeys.Fire : PadKeys.None;
            if (k == PadKeys.None) {
                return false;
            }
            Set(k);
            Set(PadKeys.None);
            return true;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            bool inside = Bounds.Contains(e.X, e.Y);
            if (e.Mouse == MouseKind.Press && e.Button == 0 && inside) {
                App.Capture = this;
            }
            if (App.Capture != this) {
                return false;
            }
            if (e.Mouse == MouseKind.Release) {
                App.Capture = null;
                Set(PadKeys.None);
            } else {
                Set(inside ? Area((e.X - Bounds.X) / 3, e.Y - Bounds.Y) : PadKeys.None);
            }
            return true;
        }
    }

    /// <summary>One card of a CardList.</summary>
    public sealed class Card {
        /// <summary>The title in the top frame.</summary>
        public string Title { get; set; }
        /// <summary>The controls; their RX and RY count from the inside of the frame.</summary>
        public readonly List<Control> Controls = new List<Control>();
        /// <summary>The card's own drawing into the inside of the frame (before the controls).</summary>
        public Action<Screen, Rect> Paint { get; set; }
        /// <summary>The background of the card (-1: the dialog's).</summary>
        public int BackRgb { get; set; } = -1;

        /// <summary>A card with a title.</summary>
        public Card(string title) {
            Title = title;
        }

        /// <summary>Adds a control.</summary>
        public Control Add(Control c) {
            Controls.Add(c);
            return c;
        }
    }

    /// <summary>
    /// A column of framed cards of equal height with a scroll bar at the right and a fold strip at the left. Up and Down
    /// that the focused control does not use move to the next control.
    /// </summary>
    public sealed class CardList : Control {
        /// <summary>The cards, top to bottom.</summary>
        public readonly List<Card> Cards = new List<Card>();
        /// <summary>Rows of one card with its frame.</summary>
        public int CardHeight { get; set; } = 5;
        /// <summary>Only the fold strip shows.</summary>
        public bool Folded { get; set; }
        /// <summary>Folded or unfolded by the user.</summary>
        public Action FoldChanged { get; set; }
        /// <summary>Rows scrolled away above.</summary>
        public int TopIndex { get; set; }
        readonly Dialog _surface = new Dialog("", 0, 0);       // gives the focused card control its focus look
        readonly List<Control> _shown = new List<Control>();   // the controls of the last paint that lie in the view
        int _focus;                     // among the focusable controls of all cards

        /// <summary>A card list at a position with a size in cells.</summary>
        public CardList(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>The focusable controls of all cards.</summary>
        List<Control> Stops() {
            List<Control> r = new List<Control>();
            for (int i = 0; i < Cards.Count; i++) {
                for (int k = 0; k < Cards[i].Controls.Count; k++) {
                    if (Cards[i].Controls[k].CanFocus) {
                        r.Add(Cards[i].Controls[k]);
                    }
                }
            }
            return r;
        }

        /// <summary>Keeps Top within the cards.</summary>
        void Clamp() {
            TopIndex = Math.Max(0, Math.Min(Cards.Count * CardHeight - Height, TopIndex));
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            _shown.Clear();
            if (b.W < 1 || b.H < 1) {
                return;
            }
            Theme t = App.Theme;
            for (int y = 0; y < b.H; y++) {
                s.Put(b.X, b.Y + y, y == 0 ? (s.Ascii ? (Folded ? '>' : 'v') : (Folded ? '▶' : '▼')) : (s.Ascii ? '|' : '│'), t.Tool);
            }
            if (Folded || b.W < 8) {
                return;
            }
            Clamp();
            bool bar = Cards.Count * CardHeight > b.H;
            Rect view = new Rect(b.X + 1, b.Y, b.W - 1 - (bar ? 1 : 0), b.H);
            List<Control> stops = Stops();
            _focus = Math.Max(0, Math.Min(stops.Count - 1, _focus));
            _surface.Focus = Focused && stops.Count > 0 ? stops[_focus] : null;
            Rect clip = s.Clip;
            int cx0 = Math.Max(clip.X, view.X), cy0 = Math.Max(clip.Y, view.Y);
            s.Clip = new Rect(cx0, cy0, Math.Max(0, Math.Min(clip.X + clip.W, view.X + view.W) - cx0), Math.Max(0, Math.Min(clip.Y + clip.H, view.Y + view.H) - cy0));
            bool rowsScroll = s.RowsScroll;
            s.RowsScroll = true;                // cards scroll: rows outside the view are not cut text
            s.Fill(view, ' ', t.Dialog);
            for (int i = 0; i < Cards.Count; i++) {
                Card c = Cards[i];
                int y = view.Y + i * CardHeight - TopIndex;
                if (y + CardHeight <= view.Y || y >= view.Y + view.H) {
                    continue;
                }
                for (int r = 0; r < CardHeight; r++) {
                    for (int x = 0; x < view.W; x++) {
                        char ch = ' ';
                        if (r == 0 || r == CardHeight - 1) {
                            ch = x == 0 ? (r == 0 ? '╭' : '╰') : x == view.W - 1 ? (r == 0 ? '╮' : '╯') : '─';
                        } else if (x == 0 || x == view.W - 1) {
                            ch = '│';
                        }
                        if (s.Ascii && ch != ' ') {
                            ch = ch == '─' ? '-' : ch == '│' ? '|' : '+';
                        }
                        s.Put(view.X + x, y + r, ch, t.Dialog);
                        if (c.BackRgb >= 0) {
                            s.SetBgRgb(view.X + x, y + r, c.BackRgb);
                        }
                    }
                }
                string title = " " + c.Title + " ";
                DevicePaint.Text(s, view.X + 2, y, Math.Max(0, Math.Min(title.Length, view.W - 4)), title, t.Dialog, c.BackRgb);
                Rect inner = new Rect(view.X + 1, y + 1, view.W - 2, CardHeight - 2);
                if (c.Paint != null) {
                    c.Paint(s, inner);
                }
                for (int k = 0; k < c.Controls.Count; k++) {
                    Control o = c.Controls[k];
                    o.App = App;
                    o.Parent = _surface;
                    o.Bounds = new Rect(inner.X + o.Left, inner.Y + o.Top, o.Width, o.Height);
                    o.DrawState(s);
                    if (o.Bounds.Y + o.Bounds.H > view.Y && o.Bounds.Y < view.Y + view.H) {
                        _shown.Add(o);
                    }
                }
            }
            s.Clip = clip;
            s.RowsScroll = rowsScroll;
            if (bar) {
                int x = b.X + b.W - 1, total = Cards.Count * CardHeight;
                int track = Math.Max(1, b.H - 2), size = Math.Max(1, track * b.H / total);
                int at = (track - size) * TopIndex / Math.Max(1, total - b.H);
                for (int y = 0; y < b.H; y++) {
                    char ch = y == 0 ? '▲' : y == b.H - 1 ? '▼' : y - 1 >= at && y - 1 < at + size ? '█' : '░';
                    if (s.Ascii) {
                        ch = y == 0 ? '^' : y == b.H - 1 ? 'v' : ch == '█' ? '#' : '.';
                    }
                    s.Put(x, b.Y + y, ch, t.Tool);
                }
            }
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            Rect b = Bounds;
            if (!b.Contains(e.X, e.Y)) {
                return false;
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                TopIndex += e.Mouse == MouseKind.WheelUp ? -2 : 2;
                Clamp();
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0) {
                return true;
            }
            if (e.X == b.X) {
                Folded = !Folded;
                if (FoldChanged != null) {
                    FoldChanged();
                }
                return true;
            }
            if (e.X == b.X + b.W - 1 && Cards.Count * CardHeight > b.H) {
                int half = b.Y + b.H / 2;
                TopIndex += e.Y == b.Y ? -1 : e.Y == b.Y + b.H - 1 ? 1 : e.Y < half ? -b.H : b.H;
                Clamp();
                return true;
            }
            for (int i = 0; i < _shown.Count; i++) {
                if (_shown[i].Bounds.Contains(e.X, e.Y)) {
                    int stop = Stops().IndexOf(_shown[i]);
                    if (stop >= 0) {
                        _focus = stop;
                    }
                    if (_shown[i].Enabled && _shown[i].Visible) {
                        _shown[i].MouseInput(e);    // a held control takes the capture itself
                    }
                    break;
                }
            }
            return true;
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            if (Folded) {
                return false;
            }
            List<Control> stops = Stops();
            if (_focus < stops.Count && stops[_focus].KeyInput(e)) {
                return true;
            }
            if (e.Code == KeyCode.Up || e.Code == KeyCode.Down) {
                int to = _focus + (e.Code == KeyCode.Up ? -1 : 1);
                if (to < 0 || to >= stops.Count) {
                    return false;
                }
                _focus = to;
                for (int i = 0; i < Cards.Count; i++) {
                    if (Cards[i].Controls.Contains(stops[to])) {
                        TopIndex = Math.Max((i + 1) * CardHeight - Height, Math.Min(i * CardHeight, TopIndex));
                    }
                }
                Clamp();
                return true;
            }
            if (e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) {
                TopIndex += e.Code == KeyCode.PgUp ? -Height : Height;
                Clamp();
                return true;
            }
            return false;
        }
    }
}
