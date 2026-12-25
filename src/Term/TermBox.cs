// A terminal emulator as a control: the screen of a TermEmulator in any rectangle of a dialog or pane, read only or with
// the keys going to the program, with scrollback on the wheel, and a split form that shows a second stream below.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>Draws the cells of a terminal emulator.</summary>
    static class TermPaint {

        /// <summary>The palette slot (CGA order) of an ANSI colour 0-15.</summary>
        static int Slot(int ansi) {
            int[] map = { 0, 4, 2, 6, 1, 5, 3, 7 };
            return ansi < 8 ? map[ansi] : 8 + map[ansi - 8];
        }

        /// <summary>The RGB of a colour of the xterm 256 palette (16-255) or of an RGB colour.</summary>
        static int Rgb(int c) {
            if (c >= 0x1000000) {
                return c & 0xFFFFFF;
            }
            if (c >= 232) {
                int g = 8 + 10 * (c - 232);
                return (g << 16) | (g << 8) | g;
            }
            int k = c - 16;
            int[] level = { 0, 95, 135, 175, 215, 255 };
            return (level[k / 36] << 16) | (level[k / 6 % 6] << 8) | level[k % 6];
        }

        /// <summary>The emulator's rows (back rows of scrollback above them), with colours and styles; selected(line, column) inverts.</summary>
        public static void Rows(Screen s, Rect r, TermEmulator Emu, int rows, int _back, Func<int, int, bool> Selected) {
            int defFg = 7;
            int defBg = 0;
            for (int y = 0; y < rows; y++) {
                int k = y - _back;              // below 0: a scrollback row
                TermRow row = k >= 0 ? (k < Emu.Height ? Emu.Rows[k] : null) : Emu.Scrollback[Emu.Scrollback.Count + k];
                for (int x = 0; x < r.W; x++) {
                    if (row == null || x >= row.Ch.Length) {
                        byte blank = (byte)((defBg << 4) | defFg);     // scrollback rows end at their last character
                        if (row != null && Selected != null && Selected(Emu.Scrollback.Count + k, x)) {
                            blank = (byte)((blank << 4) | (blank >> 4));
                        }
                        s.Put(r.X + x, r.Y + y, ' ', blank);
                        continue;
                    }
                    int fg = row.Fg[x];
                    int bg = row.Bg[x];
                    byte st = row.St[x];
                    if ((st & TermEmulator.Reverse) != 0) {
                        int f = fg < 0 ? defFg : fg;
                        fg = bg < 0 ? defBg : bg;
                        bg = f;
                    }
                    if (fg >= 0 && fg < 8 && (st & TermEmulator.Bold) != 0) {
                        fg += 8;                // bold brightens the eight base colours, as the DEC and PC terminals did
                    }
                    int f16 = fg < 0 ? defFg : fg < 16 ? Slot(fg) : 7;
                    int b16 = bg < 0 ? defBg : bg < 16 ? Slot(bg) : 0;
                    byte a = (byte)((b16 << 4) | f16);
                    bool sel = Selected != null && Selected(Emu.Scrollback.Count + k, x);
                    if (sel) {
                        a = (byte)((a << 4) | (a >> 4));
                    }
                    if ((fg >= 16) || (bg >= 16)) {
                        int frgb = fg >= 16 ? Rgb(fg) : 0xC0C0C0;
                        int brgb = bg >= 16 ? Rgb(bg) : 0;
                        if (sel) {
                            int sw = frgb;
                            frgb = brgb;
                            brgb = sw;
                        }
                        s.PutRgb(r.X + x, r.Y + y, row.Ch[x], frgb, brgb, a);
                    } else {
                        s.Put(r.X + x, r.Y + y, row.Ch[x], a);
                    }
                    int bits = 0;
                    if ((st & (TermEmulator.Bold | TermEmulator.Blink)) != 0) {
                        bits |= Screen.StyleBold;
                    }
                    if ((st & TermEmulator.Underline) != 0) {
                        bits |= Screen.StyleUnderline;
                    }
                    if (bits != 0) {
                        s.SetStyle(r.X + x, r.Y + y, bits);
                    }
                }
            }
        }
    }

    /// <summary>
    /// A terminal in a rectangle. Feed gives it received text from any thread. Unless ReadOnly, the keys of the focused
    /// control go to Send. With Split the lower part shows a second stream (what was sent) under a line with its title.
    /// </summary>
    public sealed class TermBox : Control {
        /// <summary>The screen of the first stream.</summary>
        public readonly TermEmulator Emu = new TermEmulator(80, 24);
        /// <summary>The screen of the second stream (Split).</summary>
        public readonly TermEmulator Lower = new TermEmulator(80, 8);
        /// <summary>Two streams: the upper (received) and the lower (sent).</summary>
        public bool Split;
        /// <summary>The text on the line between the two streams.</summary>
        public string LowerTitle = "TX";
        /// <summary>Rows of the lower stream (0: a third of the control).</summary>
        public int LowerRows;
        /// <summary>No keys go anywhere.</summary>
        public bool ReadOnly;
        /// <summary>Tab and Esc go to the terminal too (else they move the focus and close the dialog).</summary>
        public bool AllKeys;
        /// <summary>What the terminal sends: typed keys, pasted text and its answers to the host.</summary>
        public Action<string> Send;
        /// <summary>What Enter sends.</summary>
        public string NewLine = "\r";
        readonly object _lock = new object();
        readonly StringBuilder _upper = new StringBuilder(), _lower = new StringBuilder();
        volatile bool _woken;           // a redraw is asked for and not yet run
        int _back;                      // rows scrolled into the scrollback of the upper stream
        const int MostPending = 1 << 20;    // characters kept until the next paint

        /// <summary>A terminal at a position with a size in cells.</summary>
        public TermBox(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>Received text for the upper stream, or (lower) for the lower one; any thread.</summary>
        public void Feed(string text, bool lower = false) {
            lock (_lock) {
                StringBuilder b = lower ? _lower : _upper;
                b.Append(text);
                if (b.Length > MostPending) {
                    b.Remove(0, b.Length - MostPending);
                }
            }
            UiApp app = App;
            if (app != null && !_woken) {
                _woken = true;
                app.Post(delegate() { _woken = false; });     // draws now, not at the next idle turn
            }
        }

        /// <summary>Sizes the emulators to the control and interprets the text that came in.</summary>
        public void Update() {
            int w = Math.Max(2, Width);
            int low = Split ? Math.Max(1, Math.Min(Height - 2, LowerRows > 0 ? LowerRows : Height / 3)) : 0;
            int up = Math.Max(1, Height - (Split ? low + 1 : 0));
            if (Emu.Width != w || Emu.Height != up) {
                Emu.Resize(w, up);
            }
            if (Split && (Lower.Width != w || Lower.Height != low)) {
                Lower.Resize(w, low);
            }
            string a, b;
            lock (_lock) {
                a = _upper.ToString();
                b = _lower.ToString();
                _upper.Clear();
                _lower.Clear();
            }
            if (a.Length > 0) {
                Emu.Feed(a);
            }
            if (b.Length > 0) {
                Lower.Feed(b);
            }
            if (Emu.Reply.Length > 0) {
                string r = Emu.Reply.ToString();
                Emu.Reply.Clear();
                if (!ReadOnly && Send != null) {
                    Send(r);
                }
            }
        }

        /// <summary>Draws the streams.</summary>
        public override void Draw(Screen s) {
            Update();
            Rect b = Bounds;
            _back = Math.Max(0, Math.Min(_back, Emu.Scrollback.Count));
            TermPaint.Rows(s, new Rect(b.X, b.Y, b.W, Math.Min(b.H, Emu.Height)), Emu, Math.Min(b.H, Emu.Height), _back, null);
            if (Split && b.H > Emu.Height) {
                int y = b.Y + Emu.Height;
                s.Fill(new Rect(b.X, y, b.W, 1), s.Ascii ? '-' : '─', App.Theme.Dialog);
                s.Text(b.X + 1, y, " " + LowerTitle + " ", App.Theme.Dialog);
                int rows = Math.Min(Lower.Height, b.Y + b.H - y - 1);
                TermPaint.Rows(s, new Rect(b.X, y + 1, b.W, rows), Lower, rows, 0, null);
            }
            if (Focused && !ReadOnly && _back == 0 && Emu.CursorVisible && Emu.CursorY < b.H) {
                s.CursorX = b.X + Emu.CursorX;
                s.CursorY = b.Y + Emu.CursorY;
            }
        }

        /// <summary>Keys go to Send; Shift+PgUp/PgDn scroll. Read only: PgUp/PgDn scroll.</summary>
        public override bool OnKey(KeyEvent e) {
            if ((e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) && (e.Shift || ReadOnly)) {
                _back = Math.Max(0, Math.Min(Emu.Scrollback.Count, _back + (e.Code == KeyCode.PgUp ? Emu.Height : -Emu.Height)));
                return true;
            }
            if (ReadOnly || !AllKeys && (e.Code == KeyCode.Tab || e.Code == KeyCode.Esc)) {
                return false;
            }
            string k = e.Code == KeyCode.Paste ? e.Text : Emu.KeyText(e, false, NewLine);
            if (k == null) {
                return false;
            }
            _back = 0;
            if (Send != null) {
                Send(k);
            }
            return true;
        }

        /// <summary>The wheel scrolls the upper stream.</summary>
        public override bool OnMouse(KeyEvent e) {
            if ((e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) && Bounds.Contains(e.X, e.Y)) {
                _back = Math.Max(0, Math.Min(Emu.Scrollback.Count, _back + (e.Mouse == MouseKind.WheelUp ? 3 : -3)));
                return true;
            }
            return e.Mouse == MouseKind.Press && Bounds.Contains(e.X, e.Y);
        }
    }
}
