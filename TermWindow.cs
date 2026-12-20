// The terminal window: a TermEmulator on a data link (ITermLink: loopback, TCP, a program, or one the program brings,
// such as a serial port or a simulator's UART). Char mode sends every key at once; line mode edits a line at the
// bottom and sends it with Return. The hex display shows the bytes received (RX) and sent (TX) instead of the screen.
// Received bytes are decoded in a file encoding of TextEncoding; they can be captured to a file, and text, hex bytes
// or a file can be sent. The right-click menu (OptionsMenu) holds every switch.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One row of the hex display: sent or received, the offset in its direction, up to 16 bytes.</summary>
    sealed class HexLogRow {
        public bool Sent;
        public long Offset;
        public readonly List<byte> Bytes = new List<byte>(16);
    }

    /// <summary>A terminal emulator window on a data link: emulations, char or line mode, hex display, capture.</summary>
    public sealed class TermWindow : Window {
        /// <summary>The emulator (its Emulation, AutoCr, Answerback can be set directly).</summary>
        public readonly TermEmulator Emu = new TermEmulator(80, 24);
        /// <summary>Line mode: a line is edited at the bottom and sent with Return (else every key is sent at once).</summary>
        public bool LineMode;
        /// <summary>What is sent is also shown (the host does not echo).</summary>
        public bool LocalEcho;
        /// <summary>Show the bytes received and sent in hex instead of the screen.</summary>
        public bool HexDisplay;
        /// <summary>Backspace sends DEL (0x7F); else BS (0x08).</summary>
        public bool BackspaceDel = true;
        /// <summary>What Return sends: "\r", "\n" or "\r\n".</summary>
        public string NewLine = "\r";
        /// <summary>Bytes received.</summary>
        public long RxBytes;
        /// <summary>Bytes sent.</summary>
        public long TxBytes;
        /// <summary>The most rows the hex display keeps.</summary>
        public int MaxHexRows = 20000;
        /// <summary>The input line of line mode.</summary>
        public readonly InputLine Line;

        ITermLink _link;
        string _encoding = "utf-8";
        Decoder _decoder = TextEncoding.Utf8.GetDecoder();
        readonly List<byte[]> _pending = new List<byte[]>();
        bool _posted;
        string _closedWhy;
        readonly List<HexLogRow> _hex = new List<HexLogRow>();
        long _rxOffset, _txOffset;
        int _back;                      // terminal: rows scrolled back from the live screen
        int _hexTop = -1;               // hex display: first row shown (-1: follow the end)
        FileStream _capture;
        string _capturePath;
        readonly List<string> _history = new List<string>();

        /// <summary>A terminal window, not connected yet.</summary>
        public TermWindow(UiApp app) {
            App = app;
            Title = "Terminal";
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "window:termwindow";
            VBar = true;
            Line = new InputLine(0, 0, 10, "");
            Line.App = app;
            Line.History = _history;
            Line.Placeholder = "A line to send (Return sends it)";
        }

        /// <summary>The data link (null: not connected).</summary>
        public ITermLink Link {
            get { return _link; }
        }

        /// <summary>The encoding received bytes are decoded in and typed text is sent in (a name of TextEncoding).</summary>
        public string Encoding {
            get { return _encoding; }
            set {
                _encoding = TextEncoding.Known(value) ? value : "utf-8";
                _decoder = TextEncoding.Of(_encoding).GetDecoder();
            }
        }

        /// <summary>Connects to a link (a link before it is closed).</summary>
        public void Connect(ITermLink link) {
            Disconnect();
            _link = link;
            _closedWhy = null;
            link.Received = OnReceived;
            link.Closed = delegate(string why) {
                App.Post(delegate() {
                    if (_link == link) {
                        _link = null;
                        _closedWhy = why;
                        App.Message = "Terminal: " + why;
                    }
                });
            };
            Title = "Terminal: " + link.Name;
        }

        /// <summary>Closes the link.</summary>
        public void Disconnect() {
            ITermLink l = _link;
            _link = null;
            if (l != null) {
                l.Closed = null;
                l.Received = null;
                l.Close();
                _closedWhy = "closed";
            }
        }

        /// <summary>Received bytes, on the link's thread: queued for the UI thread.</summary>
        void OnReceived(byte[] data) {
            bool post = false;
            lock (_pending) {
                _pending.Add(data);
                if (!_posted) {
                    _posted = true;
                    post = true;
                }
            }
            if (post) {
                App.Post(Drain);
            }
        }

        /// <summary>Interprets the queued received bytes and sends the emulator's answers.</summary>
        void Drain() {
            List<byte[]> got;
            lock (_pending) {
                got = new List<byte[]>(_pending);
                _pending.Clear();
                _posted = false;
            }
            for (int i = 0; i < got.Count; i++) {
                Receive(got[i]);
            }
        }

        /// <summary>Takes received bytes as if the link had delivered them (on the UI thread).</summary>
        public void Receive(byte[] data) {
            RxBytes += data.Length;
            Log(data, false);
            if (_capture != null) {
                try {
                    _capture.Write(data, 0, data.Length);
                    _capture.Flush();
                } catch (IOException ex) {
                    StopCapture();
                    App.Message = "Capture stopped: " + ex.Message;
                }
            }
            Show(data);
            if (Emu.Reply.Length > 0) {
                string r = Emu.Reply.ToString();
                Emu.Reply.Clear();
                Send(System.Text.Encoding.ASCII.GetBytes(r), false);
            }
            if (Emu.Bell) {
                Emu.Bell = false;
                App.Message = "Terminal: bell";
            }
        }

        /// <summary>Decodes bytes and feeds them to the emulator.</summary>
        void Show(byte[] data) {
            char[] chars = new char[_decoder.GetCharCount(data, 0, data.Length, false)];
            int n = _decoder.GetChars(data, 0, data.Length, chars, 0, false);
            for (int i = 0; i < n; i++) {
                Emu.Feed(chars[i]);
            }
        }

        /// <summary>Sends bytes to the host (shown too when LocalEcho is on).</summary>
        public void Send(byte[] data) {
            Send(data, LocalEcho);
        }

        /// <summary>Sends bytes; echo shows them on the screen.</summary>
        void Send(byte[] data, bool echo) {
            if (data.Length == 0) {
                return;
            }
            TxBytes += data.Length;
            Log(data, true);
            if (echo) {
                Show(data);
            }
            if (_link != null) {
                _link.Send(data);
            } else {
                App.Message = "Terminal: not connected (right click: Connect...)";
            }
        }

        /// <summary>Sends text in the window's encoding.</summary>
        public void SendText(string text) {
            Send(TextEncoding.EncodeBody(text, _encoding));
        }

        /// <summary>Adds bytes to the hex display: they fill the last row of the same direction, else new rows.</summary>
        void Log(byte[] data, bool sent) {
            for (int i = 0; i < data.Length; i++) {
                HexLogRow last = _hex.Count > 0 ? _hex[_hex.Count - 1] : null;
                if (last == null || last.Sent != sent || last.Bytes.Count >= 16) {
                    last = new HexLogRow();
                    last.Sent = sent;
                    last.Offset = sent ? _txOffset : _rxOffset;
                    _hex.Add(last);
                }
                last.Bytes.Add(data[i]);
                if (sent) {
                    _txOffset++;
                } else {
                    _rxOffset++;
                }
            }
            if (_hex.Count > MaxHexRows) {
                int drop = _hex.Count - MaxHexRows;
                _hex.RemoveRange(0, drop);
                if (_hexTop >= 0) {
                    _hexTop = Math.Max(0, _hexTop - drop);
                }
            }
        }

        /// <summary>Text with C escapes as characters: \e \r \n \t \0 \\ \xNN.</summary>
        public static string Unescape(string s) {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) {
                    sb.Append(c);
                    continue;
                }
                char n = s[++i];
                switch (n) {
                    case 'e': sb.Append('\u001B'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case '0': sb.Append('\0'); break;
                    case '\\': sb.Append('\\'); break;
                    case 'x':
                        int v;
                        if (i + 2 < s.Length && int.TryParse(s.Substring(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) {
                            sb.Append((char)v);
                            i += 2;
                        } else {
                            sb.Append("\\x");
                        }
                        break;
                    default:
                        sb.Append('\\');
                        sb.Append(n);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Bytes from hex text ("1B 5B 41", "1b5b41", "0x1B,0x5B"); null when it is not hex.</summary>
        public static byte[] ParseHex(string s) {
            List<byte> b = new List<byte>();
            string t = s.Replace("0x", " ").Replace("0X", " ");
            int digit = -1;
            for (int i = 0; i < t.Length; i++) {
                char c = t[i];
                int v = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                if (v >= 0) {
                    if (digit < 0) {
                        digit = v;
                    } else {
                        b.Add((byte)(digit * 16 + v));
                        digit = -1;
                    }
                } else if (c == ' ' || c == ',' || c == ';' || c == '\t') {
                    if (digit >= 0) {
                        b.Add((byte)digit);
                        digit = -1;
                    }
                } else {
                    return null;
                }
            }
            if (digit >= 0) {
                b.Add((byte)digit);
            }
            return b.ToArray();
        }

        /// <summary>Rows of the screen area (one less in line mode).</summary>
        int ScreenRows {
            get { return Math.Max(1, Inner.H - (LineMode ? 1 : 0)); }
        }

        /// <summary>The emulator follows the window's size.</summary>
        void FitEmulator() {
            Rect r = Inner;
            if (r.W >= 2 && r.H >= 1) {
                Emu.Resize(r.W, ScreenRows);
            }
        }

        /// <inheritdoc/>
        public override void Resized() {
            FitEmulator();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            FitEmulator();
            Rect r = Inner;
            if (HexDisplay) {
                DrawHex(s, r);
            } else {
                DrawScreen(s, r);
            }
            if (LineMode) {
                int y = r.Y + r.H - 1;
                s.Fill(new Rect(r.X, y, r.W, 1), ' ', App.Theme.Tool);
                s.Text(r.X, y, ">", App.Theme.HelpHeading);
                Line.W = Math.Max(4, r.W - 2);
                Line.Bounds = new Rect(r.X + 2, y, Line.W, 1);
                Dialog fake = new Dialog("", 0, 0);
                fake.Focus = Active && App.Modal.Count == 0 && !App.MenuActive ? Line : null;
                Line.Owner = fake;
                Line.Draw(s);
            }
        }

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

        /// <summary>The emulator's rows (or scrollback rows above them), with colours and styles; the cursor when live.</summary>
        void DrawScreen(Screen s, Rect r) {
            int rows = ScreenRows;
            _back = Math.Max(0, Math.Min(_back, Emu.Scrollback.Count));
            int defFg = 7;
            int defBg = 0;
            for (int y = 0; y < rows; y++) {
                int k = y - _back;              // below 0: a scrollback row
                TermRow row = k >= 0 ? (k < Emu.Height ? Emu.Rows[k] : null) : Emu.Scrollback[Emu.Scrollback.Count + k];
                for (int x = 0; x < r.W; x++) {
                    if (row == null || x >= row.Ch.Length) {
                        s.Put(r.X + x, r.Y + y, ' ', (byte)((defBg << 4) | defFg));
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
                    if ((fg >= 16) || (bg >= 16)) {
                        int frgb = fg >= 16 ? Rgb(fg) : 0xC0C0C0;
                        int brgb = bg >= 16 ? Rgb(bg) : 0;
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
            if (Active && !LineMode && _back == 0 && Emu.CursorVisible && App.Modal.Count == 0 && !App.MenuActive) {
                s.CursorX = r.X + Emu.CursorX;
                s.CursorY = r.Y + Emu.CursorY;
            }
        }

        /// <summary>The hex rows: direction, offset, bytes and their characters (Latin-1, dots for controls).</summary>
        void DrawHex(Screen s, Rect r) {
            int rows = ScreenRows;
            Theme t = App.Theme;
            byte normal = (byte)((0 << 4) | 7);
            int top = _hexTop < 0 ? Math.Max(0, _hex.Count - rows) : Math.Min(_hexTop, Math.Max(0, _hex.Count - rows));
            for (int y = 0; y < rows; y++) {
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', normal);
                int k = top + y;
                if (k >= _hex.Count) {
                    continue;
                }
                HexLogRow h = _hex[k];
                byte dir = h.Sent ? (byte)((0 << 4) | 14) : (byte)((0 << 4) | 10);
                StringBuilder sb = new StringBuilder();
                sb.Append(h.Offset.ToString("X6", CultureInfo.InvariantCulture));
                sb.Append("  ");
                StringBuilder chars = new StringBuilder();
                for (int i = 0; i < 16; i++) {
                    if (i < h.Bytes.Count) {
                        byte b = h.Bytes[i];
                        sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
                        chars.Append(b >= 0x20 && b < 0x7F ? (char)b : '.');
                    } else {
                        sb.Append("  ");
                    }
                    sb.Append(i == 7 ? "  " : " ");
                }
                sb.Append(' ');
                sb.Append(chars);
                s.Text(r.X, r.Y + y, h.Sent ? "TX" : "RX", dir);
                string line = sb.ToString();
                if (line.Length > r.W - 3) {
                    line = line.Substring(0, Math.Max(0, r.W - 3));
                }
                s.Text(r.X + 3, r.Y + y, line, normal);
            }
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            visible = ScreenRows;
            if (HexDisplay) {
                total = Math.Max(visible, _hex.Count);
                top = _hexTop < 0 ? Math.Max(0, _hex.Count - visible) : _hexTop;
                return;
            }
            total = Emu.Scrollback.Count + Emu.Height;
            top = Emu.Scrollback.Count - _back;
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            if (HexDisplay) {
                int last = Math.Max(0, _hex.Count - ScreenRows);
                _hexTop = top >= last ? -1 : Math.Max(0, top);
                return;
            }
            _back = Math.Max(0, Math.Min(Emu.Scrollback.Count, Emu.Scrollback.Count - top));
        }

        /// <summary>Scrolls the shown rows by n (below 0: back).</summary>
        void ScrollBy(int n) {
            int total, top, visible;
            VScroll(out total, out top, out visible);
            SetVTop(Math.Max(0, top + n));
        }

        /// <summary>Char mode: keys go to the host before the program's bindings (Alt, F-keys and Ctrl+F6 stay with the program).</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (LineMode || App.Modal.Count > 0) {
                return false;
            }
            if ((e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) && e.Shift) {
                ScrollBy(e.Code == KeyCode.PgUp ? -ScreenRows : ScreenRows);
                return true;
            }
            string k = Emu.KeyText(e, BackspaceDel, NewLine);
            if (k == null) {
                return false;
            }
            _back = 0;
            _hexTop = -1;
            SendText(k);
            return true;
        }

        /// <summary>Line mode: Return sends the line, PgUp/PgDn scroll, the rest edits the line.</summary>
        public override bool OnKey(KeyEvent e) {
            if (!LineMode) {
                return false;
            }
            if (e.Code == KeyCode.Enter) {
                string text = Line.Text;
                Line.Text = "";
                Line.Pos = 0;
                if (text.Length > 0) {
                    _history.Remove(text);
                    _history.Add(text);
                }
                _back = 0;
                _hexTop = -1;
                SendText(text + (Emu.NewLineMode ? "\r\n" : NewLine));
                return true;
            }
            if (e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) {
                ScrollBy(e.Code == KeyCode.PgUp ? -ScreenRows : ScreenRows);
                return true;
            }
            return Line.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                ScrollBy(e.Mouse == MouseKind.WheelUp ? -3 : 3);
                return true;
            }
            return base.OnMouse(e);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            string emu = Emu.Emulation.ToUpperInvariant() + (Emu.Vt52Mode ? " (VT52 mode)" : "");
            string link = _link != null ? _link.Name : "not connected" + (_closedWhy != null ? " (" + _closedWhy + ")" : "");
            return emu + (Emu.G0 != 'B' ? "  " + SetName(Emu.G0) : "") + "  " + (LineMode ? "Line" : "Char") + (HexDisplay ? "  Hex" : "") + "  " + TextEncoding.Label(_encoding) + "  " + link + "  RX " + RxBytes + " TX " + TxBytes + (_capture != null ? "  capturing" : "");
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~F1~ Help", "help.context"));
            k.Add(new StatusItem(LineMode ? "~Enter~ Send line" : "Keys go to the host", LineMode ? "key:Enter" : ""));
            k.Add(new StatusItem(LineMode ? "~PgUp~ Scroll back" : "~Shift+PgUp~ Scroll back", ""));
            k.Add(new StatusItem("Right click: options", ""));
            return k;
        }

        /// <inheritdoc/>
        public override bool CanClose() {
            Disconnect();
            StopCapture();
            return true;
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return OptionsMenu();
        }

        /// <summary>The menu texts of the emulations with their hot letters.</summary>
        static readonly string[] EmuHot = { "~T~T", "VT~5~", "VT~1~", "ANS~I~", "xter~m~" };

        /// <summary>Adds a menu entry that runs an action; on gives the check mark (null: none).</summary>
        static void Opt(Menu m, string text, string hint, Func<bool> on, Action run) {
            MenuItem it = new MenuItem(text, "", null, hint);
            it.Checked = on;
            it.Run = run;
            m.Items.Add(it);
            m.All.Add(it);
        }

        /// <summary>Every switch of the window: link, emulation, modes, display, keys, encoding, sending and capture.</summary>
        public Menu OptionsMenu() {
            Menu m = new Menu("Terminal");
            Opt(m, "~C~onnect...", "loopback, a TCP host or a program", null, AskConnect);
            Opt(m, "~D~isconnect", "close the link", null, Disconnect);
            m.Separator();
            for (int i = 0; i < TermEmulator.Emulations.Length; i++) {
                string e = TermEmulator.Emulations[i];
                Opt(m, EmuHot[i] + TermEmulator.EmulationNames[i].Substring(EmuHot[i].Length - 2), "interpret what the host sends as " + TermEmulator.EmulationNames[i], delegate() { return Emu.Emulation == e; }, delegate() { Emu.Emulation = e; });
            }
            m.Separator();
            Opt(m, "C~h~ar mode", "every key is sent at once", delegate() { return !LineMode; }, delegate() { LineMode = false; });
            Opt(m, "~L~ine mode", "edit a line at the bottom, Return sends it", delegate() { return LineMode; }, delegate() { LineMode = true; });
            Opt(m, "Local ~e~cho", "show what is sent (the host does not echo)", delegate() { return LocalEcho; }, delegate() { LocalEcho = !LocalEcho; });
            Opt(m, "He~x~ display", "the bytes received (RX) and sent (TX) in hex", delegate() { return HexDisplay; }, delegate() { HexDisplay = !HexDisplay; _hexTop = -1; });
            m.Separator();
            Opt(m, "Return sends CR", "carriage return (0x0D)", delegate() { return NewLine == "\r"; }, delegate() { NewLine = "\r"; });
            Opt(m, "Return sends LF", "line feed (0x0A)", delegate() { return NewLine == "\n"; }, delegate() { NewLine = "\n"; });
            Opt(m, "Return sends CR LF", "both", delegate() { return NewLine == "\r\n"; }, delegate() { NewLine = "\r\n"; });
            Opt(m, "~B~ackspace sends DEL", "0x7F (else BS, 0x08)", delegate() { return BackspaceDel; }, delegate() { BackspaceDel = !BackspaceDel; });
            Opt(m, "Received LF ~r~eturns too", "a line feed also goes to the first column", delegate() { return Emu.AutoCr; }, delegate() { Emu.AutoCr = !Emu.AutoCr; });
            Opt(m, "Character ~g~ets...", "G0 and G1: ASCII, DEC Special Graphics or a national set of the VT220 (" + SetName(Emu.G0) + ")", null, AskCharsets);
            Opt(m, "E~n~coding...", "the encoding of the bytes (" + TextEncoding.DisplayName(_encoding) + ")", null, delegate() {
                string enc = EncodingDialog.Ask(App, "Terminal Encoding", _encoding);
                if (enc != null) {
                    Encoding = enc;
                }
            });
            m.Separator();
            Opt(m, "~S~end text...", "a text with \\e \\r \\n \\t \\xNN escapes", null, delegate() {
                string t = App.InputBox("Send Text", "~T~ext (\\e \\r \\n \\t \\xNN)", "");
                if (t != null) {
                    SendText(Unescape(t));
                }
            });
            Opt(m, "Send b~y~tes (hex)...", "bytes written in hex, such as 1B 5B 41", null, delegate() {
                string t = App.InputBox("Send Hex Bytes", "~B~ytes", "");
                if (t == null) {
                    return;
                }
                byte[] b = ParseHex(t);
                if (b == null) {
                    App.MessageBox("Send Hex Bytes", "\"" + t + "\" is not hex: write bytes such as 1B 5B 41.", "O~K~");
                } else {
                    Send(b);
                }
            });
            Opt(m, "Send ~f~ile...", "the bytes of a file", null, delegate() {
                string p = FileDialog.Ask(App, "Send File", "*", false);
                if (p == null) {
                    return;
                }
                try {
                    Send(File.ReadAllBytes(p));
                } catch (Exception ex) {
                    App.MessageBox("Send File", ex.Message, "O~K~");
                }
            });
            Opt(m, _capture == null ? "Ca~p~ture to file..." : "Stop ca~p~ture", "write every received byte to a file", delegate() { return _capture != null; }, delegate() {
                if (_capture != null) {
                    StopCapture();
                    return;
                }
                string p = FileDialog.Ask(App, "Capture to File", "*", true);
                if (p != null) {
                    StartCapture(p);
                }
            });
            m.Separator();
            Opt(m, "Cle~a~r", "empty the screen, the scrollback and the hex rows", null, Clear);
            Opt(m, "Reset (p~o~wer on)", "the emulator's modes, tabs and screen as after power on", null, delegate() { Emu.Reset(); });
            return m;
        }

        /// <summary>The name of a character set by its SCS final.</summary>
        static string SetName(char f) {
            int i = TermEmulator.SetIndex(f);
            return i < 0 ? "ASCII" : TermEmulator.SetNames[i];
        }

        /// <summary>The Character sets dialog: G0 and G1 from lists, whether the host may switch them.</summary>
        public void AskCharsets() {
            Dialog d = new Dialog("Character Sets", 0, 0);
            int w = Math.Min(60, App.Screen.Width);
            int h = Math.Min(20, App.Screen.Height);
            d.Center(w, h, App);
            int lw = (w - 7) / 2;
            int lh = Math.Max(3, h - 9);
            ListBox g0 = new ListBox(2, 3, lw, lh);
            ListBox g1 = new ListBox(4 + lw, 3, lw, lh);
            for (int i = 0; i < TermEmulator.SetNames.Length; i++) {
                g0.Items.Add(TermEmulator.SetNames[i]);
                g1.Items.Add(TermEmulator.SetNames[i]);
            }
            g0.Selected = Math.Max(0, TermEmulator.SetIndex(Emu.G0));
            g1.Selected = Math.Max(0, TermEmulator.SetIndex(Emu.G1));
            d.Add(new Label(2, 2, "G~0~ (normal)", g0));
            d.Add(new Label(4 + lw, 2, "G~1~ (after SO)", g1));
            d.Add(g0);
            d.Add(g1);
            CheckGroup host = new CheckGroup(2, 4 + lh, w - 6, new string[] { "The ~h~ost may switch sets (ESC ( F, ESC ) F)" }, false);
            host.Checked[0] = Emu.HostSets;
            d.Add(host);
            Button ok = new Button(w / 2 - 12, h - 3, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(g0);
            App.Exec(d);
            if (d.Result != 1) {
                return;
            }
            Emu.HostSets = host.Checked[0];
            Emu.SetCharsets(TermEmulator.SetFinals[Math.Max(0, g0.Selected)][0], TermEmulator.SetFinals[Math.Max(0, g1.Selected)][0]);
        }

        /// <summary>Empties the screen, the scrollback and the hex display.</summary>
        public void Clear() {
            Emu.Reset();
            Emu.Scrollback.Clear();
            _hex.Clear();
            _back = 0;
            _hexTop = -1;
        }

        /// <summary>Writes every received byte to a file (appended).</summary>
        public void StartCapture(string path) {
            StopCapture();
            try {
                _capture = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                _capturePath = path;
            } catch (Exception ex) {
                App.MessageBox("Capture to File", ex.Message, "O~K~");
            }
        }

        /// <summary>Ends the capture.</summary>
        public void StopCapture() {
            if (_capture != null) {
                _capture.Dispose();
                _capture = null;
                App.Message = "Capture written to " + _capturePath;
            }
        }

        /// <summary>The Connect dialog: loopback, TCP host:port or a program; connects on OK.</summary>
        public void AskConnect() {
            Dialog d = new Dialog("Connect", 0, 0);
            int w = Math.Min(60, App.Screen.Width);
            d.Center(w, 13, App);
            CheckGroup kind = new CheckGroup(2, 2, w - 6, new string[] { "~L~oopback (what is sent comes back)", "~T~CP host:port", "~P~rogram (standard input and output)" }, true);
            d.Add(kind);
            InputLine addr = new InputLine(12, 6, w - 16, "");
            d.Add(new Label(2, 6, "~A~ddress", addr));
            d.Add(addr);
            Label hint = new Label(2, 8, "localhost:2323, or a command line such as: python3 -i", null);
            hint.W = w - 6;
            d.Add(hint);
            Button ok = new Button(w / 2 - 12, 10, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, 10, "Cancel", 0));
            d.FocusOn(kind);
            App.Exec(d);
            if (d.Result != 1) {
                return;
            }
            string a = addr.Text.Trim();
            try {
                if (kind.Value == 0) {
                    Connect(new LoopbackLink());
                } else if (TerminalView.NoProcesses) {
                    App.Message = "Terminal: no links while fuzzing";
                } else if (kind.Value == 1) {
                    int colon = a.LastIndexOf(':');
                    int port;
                    if (colon <= 0 || !int.TryParse(a.Substring(colon + 1), out port) || port <= 0 || port > 65535) {
                        App.MessageBox("Connect", "Write the address as host:port.", "O~K~");
                        return;
                    }
                    Connect(new TcpLink(a.Substring(0, colon), port, 5000));
                } else if (a.Length > 0) {
                    Connect(new ProcessLink(a, null));
                }
            } catch (Exception ex) {
                App.MessageBox("Connect", ex.Message, "O~K~");
            }
        }
    }
}
