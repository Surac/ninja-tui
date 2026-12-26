// The memory of a debugged program as a control: address, hex bytes and characters, changed bytes fading, hex digits
// overwrite the byte at the cursor. MemoryWindow (DebugViews.cs) is a window around it.
using System;
using System.Globalization;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>
    /// Memory as address, hex bytes and characters (16, 8 or 4 bytes a row, as many as fit); changed bytes are marked and fade over the next
    /// stops, unreadable ones show "??". Hex digits overwrite the byte at the cursor, Ctrl+G goes to
    /// an address (or a register, a symbol).
    /// </summary>
    public sealed class MemoryBox : Control, ISplittable {
        readonly DebugKit _kit;
        /// <summary>The address of the first byte shown</summary>
        public ulong Address { get; set; }
        /// <summary>The address of the byte cursor</summary>
        public ulong Cursor { get; set; }
        bool _low;                      // the next hex digit is the low half of the byte
        readonly ChangeAges<ulong, byte> _ages = new ChangeAges<ulong, byte>();

        /// <summary>The memory of a kit at a position with a size in cells.</summary>
        public MemoryBox(DebugKit kit, int x, int y, int w, int h) {
            _kit = kit;
            App = kit.App;
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <inheritdoc/>
        public Control NewView() {
            MemoryBox second = new MemoryBox(_kit, 0, 0, 1, 1);
            second.Host = Host;
            second.Address = Address;
            second.Cursor = Cursor;
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect Rectangle {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>Bytes per row: 16, 8 or 4, whichever fits the width.</summary>
        public int PerRow {
            get {
                int digits = _kit.Session != null ? _kit.Session.AddressDigits : 8;
                int[] n = { 16, 8, 4 };
                for (int i = 0; i < n.Length; i++) {
                    if (digits + 2 + n[i] * 3 + 1 + n[i] + 1 <= Rectangle.W) {
                        return n[i];
                    }
                }
                return 4;
            }
        }

        /// <summary>Shows an address in the first row (aligned to the row) with the cursor on it.</summary>
        public void GoTo(ulong address) {
            int per = PerRow;
            Address = address - address % (ulong)per;
            Cursor = address;
            _low = false;
        }

        /// <summary>Keeps the cursor in view.</summary>
        void Fit() {
            int per = PerRow;
            ulong page = (ulong)(per * Math.Max(1, Rectangle.H));
            if (Cursor < Address) {
                Address = Cursor - Cursor % (ulong)per;
            } else if (Cursor >= Address + page) {
                ulong row = Cursor - Cursor % (ulong)per;
                Address = row >= page - (ulong)per ? row - (page - (ulong)per) : 0;
            }
        }

        /// <summary>Draws the rows; the cursor byte in the selection colour, changed bytes in the fading colour.</summary>
        public override void Draw(Screen s) {
            Rect r = Rectangle;
            Theme t = App.Theme;
            s.Fill(r, ' ', t.Tool);
            DebugSession ses = _kit.Session;
            if (ses == null || !ses.ShowsData) {
                List<string> why = _kit.EmptyText(ses, false, "memory");
                for (int i = 0; i < why.Count && i < r.H; i++) {
                    s.Text(r.X + 1, r.Y + i, why[i], t.Tool);
                }
                return;
            }
            int per = PerRow;
            byte[] buf = new byte[per * r.H];
            // bytes that are peripheral registers are not read here: reading them may change the device
            bool[] skip = Registers(ses, buf.Length);
            int got = 0;
            int from = 0;
            while (from < buf.Length) {
                if (skip[from]) {
                    from++;
                    got = from;
                    continue;
                }
                int to = from;
                while (to < buf.Length && !skip[to]) {
                    to++;
                }
                byte[] part = new byte[to - from];
                int n = ses.ReadMemory(Address + (ulong)from, part);
                Array.Copy(part, 0, buf, from, n);
                if (n < part.Length) {
                    got = from + n;
                    break;
                }
                got = to;
                from = to;
            }
            int hx = r.X + ses.AddressDigits + 2;
            int cx = hx + per * 3 + 1;
            for (int y = 0; y < r.H; y++) {
                ulong row = Address + (ulong)(y * per);
                if (row < Address) {
                    break;                                  // past the end of the address space
                }
                s.Text(r.X, r.Y + y, ses.Hex(row), t.Tool);
                for (int k = 0; k < per; k++) {
                    int i = y * per + k;
                    ulong a = row + (ulong)k;
                    bool cur = a == Cursor;
                    byte at = cur ? (Focused ? t.ListFocusSel : t.ListIdleSel) : t.Tool;
                    if (i >= got) {
                        s.Text(hx + k * 3, r.Y + y, "??", at);
                        s.Put(cx + k, r.Y + y, ' ', at);
                        continue;
                    }
                    if (skip[i]) {
                        s.Text(hx + k * 3, r.Y + y, "--", at);
                        s.Put(cx + k, r.Y + y, ' ', at);
                        continue;
                    }
                    byte b = buf[i];
                    int heat = _ages.Note(a, b, ses.Tick, _kit.FadeSteps);
                    s.Text(hx + k * 3, r.Y + y, b.ToString("X2"), at);
                    s.Put(cx + k, r.Y + y, b >= 32 && b < 127 ? (char)b : '.', at);
                    if (heat > 0) {
                        // the cursor keeps its colour; the marker shows its byte changed as well
                        if (!cur) {
                            NjTui.Heat.Paint(s, hx + k * 3, r.Y + y, 2, heat);
                            NjTui.Heat.Paint(s, cx + k, r.Y + y, 1, heat);
                        }
                        s.Put(hx + k * 3 - 1, r.Y + y, s.Ascii ? '*' : '•', t.Tool);
                    }
                }
            }
        }

        /// <summary>Which of the count bytes from Address belong to peripheral registers.</summary>
        bool[] Registers(DebugSession s, int count) {
            bool[] skip = new bool[count];
            List<DebugPeripheral> devices = s.Peripherals();
            for (int i = 0; devices != null && i < devices.Count; i++) {
                for (int k = 0; k < devices[i].Registers.Count; k++) {
                    DebugIoRegister g = devices[i].Registers[k];
                    for (int b = 0; !g.Io && b < g.Width; b++) {
                        ulong a = g.Address + (ulong)b;
                        if (a >= Address && a - Address < (ulong)count) {
                            skip[(int)(a - Address)] = true;
                        }
                    }
                }
            }
            return skip;
        }

        /// <summary>Moves the cursor by n bytes (no wrap below 0).</summary>
        void Move(long n) {
            if (n < 0 && (ulong)(-n) > Cursor) {
                Cursor = 0;
            } else {
                Cursor = (ulong)((long)Cursor + n);
            }
            _low = false;
            Fit();
        }

        /// <summary>Takes Ctrl+G (go to an address) before the program's key bindings.</summary>
        public bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                _kit.AskMemoryAddress();
                return true;
            }
            return false;
        }

        /// <summary>Arrows, PgUp/PgDn, Home/End move the cursor; hex digits overwrite the byte; Ctrl+G goes to an address.</summary>
        public override bool OnKey(KeyEvent e) {
            int per = PerRow;
            int page = per * Math.Max(1, Rectangle.H - 1);
            if (e.Ctrl && e.Code == KeyCode.Char && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                _kit.AskMemoryAddress();
                return true;
            }
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Left: Move(-1); return true;
                case KeyCode.Right: Move(1); return true;
                case KeyCode.Up: Move(-per); return true;
                case KeyCode.Down: Move(per); return true;
                case KeyCode.PgUp: Move(-page); return true;
                case KeyCode.PgDn: Move(page); return true;
                case KeyCode.Home: Move(-(long)(Cursor % (ulong)per)); return true;
                case KeyCode.End: Move(per - 1 - (long)(Cursor % (ulong)per)); return true;
                case KeyCode.Char:
                    int d = HexDigit(e.Ch);
                    if (d >= 0) {
                        Type(d);
                        return true;
                    }
                    break;
            }
            return false;
        }

        /// <summary>The value of a hex digit, -1 for another character.</summary>
        static int HexDigit(char c) {
            if (c >= '0' && c <= '9') {
                return c - '0';
            }
            if (c >= 'a' && c <= 'f') {
                return c - 'a' + 10;
            }
            if (c >= 'A' && c <= 'F') {
                return c - 'A' + 10;
            }
            return -1;
        }

        /// <summary>Writes one hex digit into the cursor byte (high half, then low half, then the next byte).</summary>
        void Type(int d) {
            DebugSession s = _kit.Session;
            if (s == null || s.State != DebugState.Paused) {
                return;
            }
            byte[] b = new byte[1];
            if (s.ReadMemory(Cursor, b) < 1) {
                App.Message = "Cannot read 0x" + s.Hex(Cursor);
                return;
            }
            b[0] = _low ? (byte)((b[0] & 0xF0) | d) : (byte)((b[0] & 0x0F) | (d << 4));
            if (!s.WriteMemory(Cursor, b)) {
                App.Message = "Cannot write 0x" + s.Hex(Cursor);
                return;
            }
            if (_low) {
                Move(1);
            } else {
                _low = true;
            }
            s.Changed();
        }

        /// <summary>A click puts the cursor on a byte, the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            int per = PerRow;
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                long n = (e.Mouse == MouseKind.WheelUp ? -3 : 3) * per;
                if (n < 0 && (ulong)(-n) > Address) {
                    Address = 0;
                } else {
                    Address = (ulong)((long)Address + n);
                }
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Rectangle.Contains(e.X, e.Y) && _kit.Session != null) {
                int hx = Rectangle.X + _kit.Session.AddressDigits + 2;
                int cx = hx + per * 3 + 1;
                int k = e.X >= cx ? e.X - cx : e.X >= hx ? (e.X - hx) / 3 : -1;      // left of the bytes (the address): no byte
                if (k >= 0 && k < per) {
                    Cursor = Address + (ulong)((e.Y - Rectangle.Y) * per + k);
                    _low = false;
                }
                return true;
            }
            return false;
        }

        /// <summary>The cursor's address and byte.</summary>
        public string StatusText() {
            DebugSession s = _kit.Session;
            byte[] b = new byte[1];
            if (s != null && s.Live && s.State == DebugState.Running) {
                return s.LiveNote;
            }
            if (s == null || s.State != DebugState.Paused || s.ReadMemory(Cursor, b) < 1) {
                return "";
            }
            return "0x" + s.Hex(Cursor) + " = 0x" + b[0].ToString("X2") + " (" + b[0] + ")";
        }
    }
}
