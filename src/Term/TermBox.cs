// A terminal as a control: a TermEmulator in any rectangle of a dialog or pane, on a data link (ITermLink: loopback,
// TCP, a program, or one the program brings) or fed with text. Char mode sends every key at once; line mode edits a
// line at the bottom and sends it with Return. The hex display shows the bytes received (RX) and sent (TX) instead of
// the screen; a split form shows a second stream below. Received bytes are decoded in a file encoding of TextEncoding;
// they can be captured to a file, and text, hex bytes or a file can be sent. TermWindow (TermWindow.cs) is a window
// around it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

    /// <summary>One row of the hex display: sent or received, the offset in its direction, up to 16 bytes.</summary>
    sealed class HexLogRow {
        public bool Sent;
        public long Offset;
        public readonly List<byte> Bytes = new List<byte>(16);
    }

    /// <summary>A terminal emulator with a data link: emulations, char or line mode, hex display, capture.</summary>
    public sealed class TermBox : Control {
        /// <summary>The emulator (its Emulation, AutoCr, Answerback can be set directly).</summary>
        public readonly TermEmulator Emu = new TermEmulator(80, 24);
        /// <summary>The screen of the second stream (Split).</summary>
        public readonly TermEmulator Lower = new TermEmulator(80, 8);
        /// <summary>Two streams: the upper (received) and the lower (sent).</summary>
        public bool Split { get; set; }
        /// <summary>The text on the line between the two streams.</summary>
        public string LowerTitle { get; set; } = "TX";
        /// <summary>Rows of the lower stream (0: a third of the control).</summary>
        public int LowerRows { get; set; }
        /// <summary>No keys go anywhere.</summary>
        public bool ReadOnly { get; set; }
        /// <summary>Tab and Esc go to the terminal too (else they move the focus and close the dialog).</summary>
        public bool AllKeys { get; set; }
        /// <summary>Without a link: what the terminal sends (typed keys, pasted text and its answers to the host).</summary>
        public Action<string> Output { get; set; }
        /// <summary>The terminal's title changed (a link connected).</summary>
        public event Action<string> TitleChanged;
        /// <summary>Line mode: a line is edited at the bottom and sent with Return (else every key is sent at once).</summary>
        public bool LineMode { get; set; }
        /// <summary>What is sent is also shown (the host does not echo).</summary>
        public bool LocalEcho { get; set; }
        /// <summary>Show the bytes received and sent in hex instead of the screen.</summary>
        public bool HexDisplay { get; set; }
        /// <summary>Backspace sends DEL (0x7F); else BS (0x08).</summary>
        public bool BackspaceDel { get; set; }
        /// <summary>What Return sends: "\r", "\n" or "\r\n".</summary>
        public string NewLine { get; set; } = "\r";
        /// <summary>Bytes received.</summary>
        public long RxBytes { get; set; }
        /// <summary>Bytes sent.</summary>
        public long TxBytes { get; set; }
        /// <summary>The most rows the hex display keeps.</summary>
        public int MaxHexRows { get; set; } = 20000;
        /// <summary>The input line of line mode.</summary>
        public readonly InputLine Line;

        ITermLink _link;
        ITermLink _baseLink;            // _link without what LinkFilter put around it
        string _encoding = "utf-8";
        Decoder _decoder = TextEncoding.Utf8.GetDecoder();
        readonly List<byte[]> _pending = new List<byte[]>();
        bool _posted;
        string _closedWhy;
        readonly List<HexLogRow> _hex = new List<HexLogRow>();
        long _rxOffset, _txOffset;
        int _back;                      // terminal: rows scrolled back from the live screen
        int _hexTop = -1;               // hex display: first row shown (-1: follow the end)
        readonly object _lock = new object();
        readonly StringBuilder _upper = new StringBuilder(), _lower = new StringBuilder();
        volatile bool _woken;           // a redraw is asked for and not yet run
        const int MostPending = 1 << 20;    // characters kept until the next paint
        FileStream _capture;
        string _capturePath;
        readonly List<string> _history = new List<string>();

        /// <summary>A terminal at a position with a size in cells, not connected.</summary>
        public TermBox(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Line = new InputLine(0, 0, 10, "");
            Line.History = _history;
            Line.Placeholder = "A line to send (Return sends it)";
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
            FitEmulator();
            string a, b;
            lock (_lock) {
                a = _upper.ToString();
                b = _lower.ToString();
                _upper.Clear();
                _lower.Clear();
            }
            if (a.Length > 0) {
                Emu.Feed(a);
                FollowSelection();
            }
            if (b.Length > 0) {
                Lower.Feed(b);
            }
            SendReply();
        }

        /// <summary>Sends what the emulator answers to the host.</summary>
        void SendReply() {
            if (Emu.Reply.Length == 0) {
                return;
            }
            string r = Emu.Reply.ToString();
            Emu.Reply.Clear();
            if (!ReadOnly) {
                Send(System.Text.Encoding.ASCII.GetBytes(r), false);
            }
        }

        /// <summary>The control's rectangle: where it was drawn, else its size.</summary>
        Rect Area {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>True when the terminal has the keys (the cursor shows).</summary>
        bool Live {
            get { return Focused && App != null && !App.MenuActive && (Parent != null || App.Modal.Count == 0); }
        }

        /// <summary>A new title: told to whoever shows one.</summary>
        void Announce(string title) {
            if (TitleChanged != null) {
                TitleChanged(title);
            }
        }

        /// <summary>The data link (null: not connected); with a LinkFilter, what the filter gave.</summary>
        public ITermLink Link {
            get { return _link; }
        }

        /// <summary>The link as it was given to Connect, under what LinkFilter put around it (null: not connected); ask it for
        /// what only one kind of link has, a serial port's lines say.</summary>
        public ITermLink BaseLink {
            get { return _link != null ? _baseLink : null; }
        }

        /// <summary>Puts something around every link that is connected from now on, those of a profile and reconnected ones
        /// too (null: links as they are). What it returns stands for the link: it passes Name, ITermBinary and ITermSize
        /// through where the link has them, and its Close closes the link.</summary>
        public Func<ITermLink, ITermLink> LinkFilter { get; set; }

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
            _baseLink = link;
            link = LinkFilter != null ? LinkFilter(link) : link;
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
            Announce("Terminal: " + link.Name);
            TellSize();
        }

        /// <summary>The folder programs start in (null: the current one).</summary>
        public string Folder { get; set; }
        TermProfile _profile = new TermProfile();

        /// <summary>The window's settings as a profile (with the link of the last Connect(profile)).</summary>
        public TermProfile Profile() {
            TermProfile p = _profile.Clone();
            p.Emulation = Emu.Emulation;
            p.Encoding = _encoding;
            p.G0 = Emu.G0;
            p.G1 = Emu.G1;
            p.HostSets = Emu.HostSets;
            p.LineMode = LineMode;
            p.LocalEcho = LocalEcho;
            p.HexDisplay = HexDisplay;
            p.NewLine = NewLine;
            p.BackspaceDel = BackspaceDel;
            p.AutoCr = Emu.AutoCr;
            p.Answerback = Emu.Answerback;
            p.FunctionKeys = Emu.FunctionKeys;
            return p;
        }

        /// <summary>Takes the settings of a profile (not its link).</summary>
        public void Apply(TermProfile p) {
            Emu.Emulation = p.Emulation;
            Encoding = p.Encoding;
            Emu.HostSets = p.HostSets;
            Emu.SetCharsets(p.G0, p.G1);
            LineMode = p.LineMode;
            LocalEcho = p.LocalEcho;
            HexDisplay = p.HexDisplay;
            NewLine = p.NewLine;
            BackspaceDel = p.BackspaceDel;
            Emu.AutoCr = p.AutoCr;
            Emu.Answerback = p.Answerback;
            Emu.FunctionKeys = p.FunctionKeys;
            HexDisplay = p.HexDisplay;
            _hexTop = -1;
        }

        /// <summary>Takes a profile's settings and opens its link; false (with a message box) when the link fails.</summary>
        public bool Connect(TermProfile p) {
            Apply(p);
            _profile = p.Clone();
            FitEmulator();
            try {
                Connect(p.Open(Folder, Emu.Width, Emu.Height));
                if (p.Name.Length > 0) {
                    // a link that says the profile's name itself is not named twice ("tcp:host:1" and "tcp host:1")
                    bool said = _link.Name.Replace(':', ' ').Contains(p.Name.Replace(':', ' '), StringComparison.OrdinalIgnoreCase);
                    Announce(said ? _link.Name : p.Name + ": " + _link.Name);
                }
                return true;
            } catch (Exception ex) {
                Disconnect();
                _closedWhy = ex.Message;
                App.MessageBox("Connect", p.Summary() + ": " + ex.Message, "O~K~");
                return false;
            }
        }

        /// <summary>Tells a link that wants it the terminal's size and type.</summary>
        void TellSize() {
            ITermSize ts = _link as ITermSize;
            if (ts != null) {
                ts.SetSize(Emu.Width, Emu.Height, TermProfile.TermType(Emu.Emulation));
            }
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
            if (_transfer != null) {
                int used = _transfer.Input(data, Environment.TickCount64);
                if (!_transfer.Over || used >= data.Length) {
                    return;
                }
                byte[] rest = new byte[data.Length - used];         // the host's text after the transfer
                Array.Copy(data, used, rest, 0, rest.Length);
                data = rest;
                EndTransferLink();
            } else if (ZmodemAutostart && _link != null) {
                data = WatchZmodem(data);
            }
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
            SendReply();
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
            FollowSelection();
        }

        /// <summary>Sends bytes to the host (shown too when LocalEcho is on).</summary>
        public void Send(byte[] data) {
            Send(data, LocalEcho);
        }

        /// <summary>Sends bytes; echo shows them on the screen.</summary>
        void Send(byte[] data, bool echo) {
            if (data.Length == 0 || Transferring) {       // a key or a reply would land in the middle of a block
                return;
            }
            TxBytes += data.Length;
            Log(data, true);
            if (echo) {
                Show(data);
            }
            if (_link != null) {
                _link.Send(data);
            } else if (Output != null) {
                Output(TextEncoding.Of(_encoding).GetString(data));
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

        /// <summary>Rows of the lower stream and its title line (0 without Split).</summary>
        int LowerHeight {
            get { return Split ? Math.Max(1, Math.Min(Area.H - 2, LowerRows > 0 ? LowerRows : Area.H / 3)) + 1 : 0; }
        }

        /// <summary>Rows of the screen area (less in line mode and above the lower stream).</summary>
        int ScreenRows {
            get { return Math.Max(1, Area.H - (LineMode ? 1 : 0) - LowerHeight); }
        }

        /// <summary>The emulators follow the control's size.</summary>
        void FitEmulator() {
            Rect r = Area;
            if (r.W < 2 || r.H < 1) {
                return;
            }
            if (r.W != Emu.Width || ScreenRows != Emu.Height) {
                Emu.Resize(r.W, ScreenRows);
                TellSize();
            }
            if (Split && (Lower.Width != r.W || Lower.Height != LowerHeight - 1)) {
                Lower.Resize(r.W, LowerHeight - 1);
            }
        }

        /// <summary>Draws the streams, the hex display and the input line.</summary>
        public override void Draw(Screen s) {
            Update();
            Rect r = Area;
            if (HexDisplay) {
                DrawHex(s, r);
            } else {
                DrawScreen(s, r);
            }
            if (Split && r.H > ScreenRows) {
                int y = r.Y + ScreenRows;
                s.Fill(new Rect(r.X, y, r.W, 1), s.Ascii ? '-' : '─', App.Theme.Dialog);
                s.Text(r.X + 1, y, " " + LowerTitle + " ", App.Theme.Dialog);
                int rows = Math.Min(Lower.Height, r.Y + r.H - y - 1);
                TermPaint.Rows(s, new Rect(r.X, y + 1, r.W, rows), Lower, rows, 0, null);
            }
            if (LineMode) {
                int y = r.Y + r.H - 1;
                s.Fill(new Rect(r.X, y, r.W, 1), ' ', App.Theme.Tool);
                s.Text(r.X, y, ">", App.Theme.HelpHeading);
                Line.App = App;
                Line.Width = Math.Max(4, r.W - 2);
                Line.Bounds = new Rect(r.X + 2, y, Line.Width, 1);
                Dialog fake = new Dialog("", 0, 0);
                fake.Focus = Live ? Line : null;
                Line.Parent = fake;
                Line.DrawState(s);
            }
        }

        /// <summary>The emulator's screen, scrolled back by _back rows; the cursor when live.</summary>
        void DrawScreen(Screen s, Rect r) {
            _back = Math.Max(0, Math.Min(_back, Emu.Scrollback.Count));
            TermPaint.Rows(s, r, Emu, ScreenRows, _back, Selected);
            if (Live && !LineMode && !ReadOnly && _back == 0 && Emu.CursorVisible && Emu.CursorY < ScreenRows) {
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

        /// <summary>The rows there are, the first one shown and how many fit (a scroll bar).</summary>
        public void VScroll(out int total, out int top, out int visible) {
            visible = ScreenRows;
            if (HexDisplay) {
                total = Math.Max(visible, _hex.Count);
                top = _hexTop < 0 ? Math.Max(0, _hex.Count - visible) : _hexTop;
                return;
            }
            total = Emu.Scrollback.Count + Emu.Height;
            top = Emu.Scrollback.Count - _back;
        }

        /// <summary>Scrolls to a row.</summary>
        public void SetVTop(int top) {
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

        // ---- selection, copy and paste ----

        int _selL = -1, _selC, _endL, _endC;   // the selection: absolute rows (scrollback first) and columns
        bool _selecting;
        long _selDropped;                      // Emu.DroppedRows the selection's rows are counted from

        /// <summary>Moves the selection with its rows when the oldest leave the scrollback; gone when all of it has left.</summary>
        void FollowSelection() {
            long gone = Emu.DroppedRows - _selDropped;
            _selDropped = Emu.DroppedRows;
            if (_selL < 0 || gone <= 0) {
                return;
            }
            if (_selL < gone && _endL < gone) {
                _selL = -1;
                _selecting = false;
                return;
            }
            if (_selL < gone) {
                _selL = 0;
                _selC = 0;
            } else {
                _selL -= (int)gone;
            }
            if (_endL < gone) {
                _endL = 0;
                _endC = 0;
            } else {
                _endL -= (int)gone;
            }
        }

        /// <summary>True when a cell of an absolute row lies in the selection.</summary>
        bool Selected(int line, int col) {
            if (_selL < 0) {
                return false;
            }
            int aL = _selL, aC = _selC, bL = _endL, bC = _endC;
            if (bL < aL || (bL == aL && bC < aC)) {
                aL = _endL;
                aC = _endC;
                bL = _selL;
                bC = _selC;
            }
            if (line < aL || line > bL) {
                return false;
            }
            return (line > aL || col >= aC) && (line < bL || col <= bC);
        }

        /// <summary>An absolute row: the scrollback first, then the screen (null beyond).</summary>
        TermRow AbsRow(int line) {
            if (line < 0) {
                return null;
            }
            if (line < Emu.Scrollback.Count) {
                return Emu.Scrollback[line];
            }
            int k = line - Emu.Scrollback.Count;
            return k < Emu.Height ? Emu.Rows[k] : null;
        }

        /// <summary>The selected text (rows end without trailing blanks, joined by line ends); "" without a selection.</summary>
        public string SelectedText() {
            if (_selL < 0) {
                return "";
            }
            StringBuilder sb = new StringBuilder();
            int lo = Math.Min(_selL, _endL), hi = Math.Max(_selL, _endL);
            for (int l = lo; l <= hi; l++) {
                TermRow row = AbsRow(l);
                if (row == null) {
                    continue;
                }
                StringBuilder line = new StringBuilder();
                for (int c = 0; c < row.Ch.Length; c++) {
                    if (Selected(l, c)) {
                        line.Append(row.Ch[c]);
                    }
                }
                sb.Append(line.ToString().TrimEnd());
                if (l < hi) {
                    sb.Append('\n');
                }
            }
            return sb.ToString();
        }

        /// <summary>The whole screen and scrollback as text.</summary>
        public string AllText() {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Emu.Scrollback.Count; i++) {
                sb.Append(Emu.Scrollback[i].ToString());
                sb.Append('\n');
            }
            sb.Append(Emu.ScreenText().TrimEnd('\n'));
            return sb.ToString();
        }

        /// <summary>Copies the selection (or, without one, the screen) to the clipboard.</summary>
        public void Copy() {
            string text = _selL >= 0 ? SelectedText() : Emu.ScreenText().TrimEnd('\n');
            TextClipboard.Set(text);
            App.Message = "Copied " + text.Length + " characters";
        }

        /// <summary>Sends text as pasted: line ends as Return, in ESC [ 200 ~ ... ESC [ 201 ~ when the host asked for it.</summary>
        public void Paste(string text) {
            if (string.IsNullOrEmpty(text)) {
                return;
            }
            if (LineMode) {
                Line.Text = Line.Text.Insert(Math.Min(Line.Pos, Line.Text.Length), text.Replace("\r\n", " ").Replace('\n', ' '));
                Line.Pos = Math.Min(Line.Text.Length, Line.Pos + text.Length);
                return;
            }
            string body = text.Replace("\r\n", "\r").Replace('\n', '\r');
            if (Emu.BracketedPaste) {
                body = "\u001B[200~" + body + "\u001B[201~";
            }
            _back = 0;
            SendText(body);
        }

        /// <summary>A mouse position in the window to an absolute row and a column (false outside the text).</summary>
        bool CellAt(KeyEvent e, out int line, out int col) {
            Rect r = Area;
            line = Emu.Scrollback.Count + (e.Y - r.Y) - _back;
            col = Math.Max(0, Math.Min(Emu.Width - 1, e.X - r.X));
            return e.Y >= r.Y && e.Y < r.Y + ScreenRows;
        }

        /// <summary>A right click goes to the host when it tracks the mouse (Shift+right click opens the menu).</summary>
        public bool OwnsMouse() {
            return Emu.MouseMode != 0 && !HexDisplay && _back == 0 && _link != null;
        }

        /// <summary>Char mode: the keys for the host (Alt keys, Ctrl+F6 and F-keys with modifiers stay with the program; Shift+Ins pastes, Ctrl+Ins copies); a window gives them before the program's bindings.</summary>
        public bool KeyFirst(KeyEvent e) {
            if (ReadOnly) {
                return false;
            }
            if (e.Code == KeyCode.Paste) {
                Paste(e.Text);
                return true;
            }
            if ((e.Code == KeyCode.Ins && e.Shift) || (e.Code == KeyCode.Char && e.Ctrl && e.Shift && (e.Ch == 'V' || e.Ch == 'v'))) {
                Paste(TextClipboard.Get());
                return true;
            }
            if ((e.Code == KeyCode.Ins && e.Ctrl) || (e.Code == KeyCode.Char && e.Ctrl && e.Shift && (e.Ch == 'C' || e.Ch == 'c'))) {
                Copy();
                return true;
            }
            if (LineMode) {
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

        /// <summary>
        /// Line mode: Return sends the line, PgUp/PgDn scroll, the rest edits the line. Char mode: the keys go to the host.
        /// Read only: PgUp/PgDn scroll.
        /// </summary>
        public override bool OnKey(KeyEvent e) {
            if (ReadOnly) {
                if (e.Code != KeyCode.PgUp && e.Code != KeyCode.PgDn) {
                    return false;
                }
                ScrollBy(e.Code == KeyCode.PgUp ? -ScreenRows : ScreenRows);
                return true;
            }
            if (!AllKeys && (e.Code == KeyCode.Tab || e.Code == KeyCode.Esc) && !LineMode) {
                return false;
            }
            if (!LineMode) {
                return KeyFirst(e);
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
        public override Menu MenuAt(int x, int y) {
            return Bounds.Contains(x, y) && !OwnsMouse() ? OptionsMenu() : null;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Area;
            if (Emu.MouseMode != 0 && !e.Shift && !HexDisplay && _back == 0 && _link != null && e.Y >= r.Y && e.Y < r.Y + ScreenRows && e.X >= r.X && e.X < r.X + r.W) {
                string rep = Emu.MouseReport(e.Button, e.X - r.X, e.Y - r.Y, e.Mouse, false, e.Alt, e.Ctrl);
                if (rep != null) {
                    SendText(rep);
                }
                return true;                    // the host tracks the mouse: Shift selects and scrolls instead
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                ScrollBy(e.Mouse == MouseKind.WheelUp ? -3 : 3);
                return true;
            }
            if (!HexDisplay && e.Button == 0 && (e.Mouse == MouseKind.Press || e.Mouse == MouseKind.Drag || e.Mouse == MouseKind.Release)) {
                int line, col;
                bool inside = CellAt(e, out line, out col);
                if (e.Mouse == MouseKind.Press) {
                    if (!inside) {
                        return false;
                    }
                    _selL = line;
                    _selDropped = Emu.DroppedRows;
                    _selC = col;
                    _endL = line;
                    _endC = col;
                    _selecting = true;
                    return true;
                }
                if (_selecting) {
                    _endL = Math.Max(0, line);
                    _endC = col;
                    if (e.Y < r.Y) {
                        ScrollBy(-1);
                    } else if (e.Y >= r.Y + ScreenRows) {
                        ScrollBy(1);
                    }
                    if (e.Mouse == MouseKind.Release) {
                        _selecting = false;
                        if (_selL == _endL && _selC == _endC) {
                            _selL = -1;         // a click without a drag selects nothing
                        } else {
                            TextClipboard.Set(SelectedText());     // as in PuTTY and xterm: selecting copies
                        }
                    }
                    return true;
                }
            }
            return e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y);
        }

        /// <summary>The state in one line, for a status bar.</summary>
        public string StatusText() {
            string emu = Emu.Emulation.ToUpperInvariant() + (Emu.Vt52Mode ? " (VT52 mode)" : "");
            string link = _link != null ? _link.Name : "not connected" + (_closedWhy != null ? " (" + _closedWhy + ")" : "");
            return emu + (Emu.G0 != 'B' ? "  " + SetName(Emu.G0) : "") + "  " + (LineMode ? "Line" : "Char") + (HexDisplay ? "  Hex" : "") + "  " + TextEncoding.Label(_encoding) + "  " + link + "  RX " + RxBytes + " TX " + TxBytes + (_capture != null ? "  capturing" : "");
        }

        /// <summary>The keys that matter now, for a footer.</summary>
        public List<StatusItem> FooterItems() {
            List<StatusItem> k = new List<StatusItem>();
            if (LineMode || !Emu.FunctionKeys) {
                k.Add(new StatusItem("~F1~ Help", "help.context"));
            }
            k.Add(new StatusItem(LineMode ? "~Enter~ Send Line" : "Keys go to the host", LineMode ? "key:Enter" : ""));
            k.Add(new StatusItem(LineMode ? "~PgUp~ Scroll Back" : "~Shift+PgUp~ Scroll back", ""));
            k.Add(new StatusItem("Right click: options", ""));
            return k;
        }

        /// <summary>Ends the link and the capture (the terminal goes away).</summary>
        public void Close() {
            Disconnect();
            StopCapture();
        }

        /// <summary>The menu texts of the emulations with their hot letters.</summary>

        /// <summary>Adds a menu entry that runs an action; on gives the check mark (null: none).</summary>
        static void Opt(Menu m, string text, string hint, Func<bool> on, Action run) {
            MenuItem it = new MenuItem(text, "", null, hint);
            it.Checked = on;
            it.Run = run;
            m.Add(it);
        }

        /// <summary>The right-click menu: link, settings, copy and paste, serial lines, modes, sending, capture, clear and reset.</summary>
        public Menu OptionsMenu() {
            Menu m = new Menu("Terminal");
            Opt(m, "~C~onnect...", "loopback, a serial port, TCP, Telnet, a shell in a pseudo terminal or a program", null, AskConnect);
            Opt(m, "~D~isconnect", "close the link", null, Disconnect);
            Opt(m, "~S~ettings...", "connection, serial line, terminal, keyboard and saved sessions on tabs", null, AskSettings);
            m.Separator();
            Opt(m, "Co~p~y", "the selection, or the screen without one (Ctrl+Ins, Ctrl+Shift+C; dragging copies too)", null, Copy);
            Opt(m, "Paste", "the clipboard to the host (Shift+Ins, Ctrl+Shift+V)", null, delegate() { Paste(TextClipboard.Get()); });
            SerialLink serial = BaseLink as SerialLink;
            if (serial != null) {
                m.Separator();
                Opt(m, "DTR", "the Data Terminal Ready line", delegate() { return serial.Settings.Dtr; }, delegate() { serial.SetDtr(!serial.Settings.Dtr); });
                Opt(m, "RTS", "the Request To Send line (not with rtscts flow control)", delegate() { return serial.Settings.Rts; }, delegate() { serial.SetRts(!serial.Settings.Rts); });
                Opt(m, "Send Brea~k~", "hold the line at space for a quarter second", null, serial.SendBreak);
            }
            m.Separator();
            Opt(m, "~L~ine Mode", "edit a line at the bottom, Return sends it (else every key is sent at once)", delegate() { return LineMode; }, delegate() { LineMode = !LineMode; });
            Opt(m, "Local ~E~cho", "show what is sent (the host does not echo)", delegate() { return LocalEcho; }, delegate() { LocalEcho = !LocalEcho; });
            Opt(m, "He~x~ Display", "the bytes received (RX) and sent (TX) in hex", delegate() { return HexDisplay; }, delegate() { HexDisplay = !HexDisplay; _hexTop = -1; });
            m.Separator();
            Opt(m, "Send ~T~ext...", "a text with \\e \\r \\n \\t \\xNN escapes", null, AskSendText);
            Opt(m, "Send B~y~tes (Hex)...", "bytes written in hex, such as 1B 5B 41", null, AskSendHex);
            Opt(m, "Send ~F~ile...", "the bytes of a file", null, AskSendFile);
            Opt(m, "Send with ~M~odem Protocol...", "a file with XMODEM, YMODEM, ZMODEM or Kermit", null, AskTransferSend);
            Opt(m, "Recei~v~e with Modem Protocol...", "files with XMODEM, YMODEM, ZMODEM or Kermit, or from a Kermit server", null, AskTransferReceive);
            Opt(m, "~Z~MODEM Autostart", "start the transfer when sz or rz starts on the other side", delegate() { return ZmodemAutostart; }, delegate() { ZmodemAutostart = !ZmodemAutostart; });
            m.Separator();
            Opt(m, _capture == null ? "Capt~u~re to File..." : "Stop Capt~u~re", "write every received byte to a file", delegate() { return _capture != null; }, AskCapture);
            m.Separator();
            Opt(m, "Cle~a~r", "empty the screen, the scrollback and the hex rows", null, Clear);
            Opt(m, "Reset (P~o~wer On)", "the emulator's modes, tabs and screen as after power on", null, delegate() { Emu.Reset(); });
            return m;
        }

        /// <summary>The folder of saved sessions the Settings dialog shows on its Saved tab (null: no such tab).</summary>
        public string SessionFolder { get; set; }

        /// <summary>The Settings dialog (TermSettingsDialog) on the window's profile: applies on OK, (re)connects on Connect.</summary>
        public void AskSettings() {
            bool connect;
            TermProfile p = TermSettingsDialog.Ask(App, Profile(), SessionFolder, out connect);
            if (p == null) {
                return;
            }
            if (connect) {
                Connect(p);
            } else {
                Apply(p);
                KeepLink(p);
            }
        }

        /// <summary>Keeps a profile's link settings and name for the next Connect and Profile() (the open link stays).</summary>
        public void KeepLink(TermProfile p) {
            _profile.Name = p.Name;
            _profile.Kind = p.Kind;
            _profile.Address = p.Address;
            _profile.Serial = p.Clone().Serial;
        }

        /// <summary>Asks for the encoding of the bytes.</summary>
        public void AskEncoding() {
            string enc = EncodingDialog.Ask(App, "Terminal Encoding", _encoding);
            if (enc != null) {
                Encoding = enc;
            }
        }

        /// <summary>Asks for a text with escapes and sends it.</summary>
        public void AskSendText() {
            string t = App.InputBox("Send Text", "~T~ext (\\e \\r \\n \\t \\xNN)", "");
            if (t != null) {
                SendText(Unescape(t));
            }
        }

        /// <summary>Asks for bytes in hex and sends them.</summary>
        public void AskSendHex() {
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
        }

        /// <summary>Asks for a file and sends its bytes.</summary>
        public void AskSendFile() {
            string p = FileDialog.Ask(App, "Send File", "*", false);
            if (p == null) {
                return;
            }
            try {
                Send(File.ReadAllBytes(p));
            } catch (Exception ex) {
                App.MessageBox("Send File", ex.Message, "O~K~");
            }
        }

        FileTransfer _transfer;                 // the running transfer (null: none)
        ITermLink _transferLink;
        static readonly byte[] ZmodemStart = { (byte)'*', (byte)'*', 0x18, (byte)'B', (byte)'0' };
        int _zmodemSeen;                        // bytes of ZmodemStart in a row, then the header's type digit

        /// <summary>True while a file transfer has the link.</summary>
        public bool Transferring {
            get { return _transfer != null && !_transfer.Over; }
        }

        /// <summary>Stops the running transfer and tells the other side.</summary>
        public void CancelTransfer() {
            if (_transfer != null) {
                _transfer.Cancel();
            }
        }

        /// <summary>Starts a transfer when sz or rz starts on the other side.</summary>
        public bool ZmodemAutostart { get; set; } = true;

        /// <summary>
        /// Looks for the opening header of sz (receive into Folder) or of rz (asks for the file) in the host's text;
        /// returns the bytes that are still text.
        /// </summary>
        byte[] WatchZmodem(byte[] data) {
            for (int i = 0; i < data.Length; i++) {
                byte b = data[i];
                if (_zmodemSeen == ZmodemStart.Length) {
                    _zmodemSeen = 0;
                    if (b == '0' || b == '1') {
                        bool send = b == '1';
                        App.Post(delegate() {
                            if (send) {
                                AskZmodemSend();
                            } else if (CanTransfer("Receive with ZMODEM")) {
                                ReceiveZmodem(Folder ?? Environment.CurrentDirectory);
                            }
                        });
                        byte[] text = new byte[i];
                        Array.Copy(data, text, i);
                        return text;            // the sender repeats what is dropped here
                    }
                }
                if (b == ZmodemStart[_zmodemSeen]) {
                    _zmodemSeen++;
                } else if (!(_zmodemSeen == 2 && b == '*')) {
                    _zmodemSeen = b == '*' ? 1 : 0;
                }
            }
            return data;
        }

        /// <summary>rz waits on the other side: asks for the file, or tells rz to stop.</summary>
        void AskZmodemSend() {
            if (!CanTransfer("Send with ZMODEM")) {
                return;
            }
            string p = FileDialog.Ask(App, "Send with ZMODEM", "*", false, Folder);
            if (p != null) {
                SendZmodem(new string[] { p });
            } else if (_link != null) {
                Send(new byte[] { 0x18, 0x18, 0x18, 0x18, 0x18, 0x18, 0x18, 0x18, 8, 8, 8, 8, 8, 8, 8, 8 }, false);
            }
        }

        /// <summary>True when this serial line loses or changes the 8th bit, so Kermit has to prefix it.</summary>
        bool SevenBitLine() {
            SerialLink s = BaseLink as SerialLink;
            return s != null && (s.Settings.DataBits < 8 || s.Settings.Parity != 'N');
        }

        /// <summary>Asks for a protocol and a file and sends it.</summary>
        public void AskTransferSend() {
            if (!CanTransfer("Send Files")) {
                return;
            }
            List<FormField> fields = new List<FormField>();
            fields.Add(FormField.Choice("protocol", "~P~rotocol", 3, "XMODEM", "XMODEM-1K", "YMODEM", "ZMODEM", "Kermit"));
            if (!FormDialog.Ask(App, "Send Files", fields, null)) {
                return;
            }
            int protocol = fields[0].Value;
            string p = FileDialog.Ask(App, "Send with " + fields[0].Items[protocol], "*", false, Folder);
            if (p == null) {
                return;
            }
            switch (protocol) {
                case 0:
                case 1:
                    SendXmodem(p, protocol == 1);
                    break;
                case 2:
                    SendYmodem(new string[] { p });
                    break;
                case 3:
                    SendZmodem(new string[] { p });
                    break;
                default:
                    SendKermit(new string[] { p });
                    break;
            }
        }

        /// <summary>Asks for a protocol and where to, and receives.</summary>
        public void AskTransferReceive() {
            if (!CanTransfer("Receive Files")) {
                return;
            }
            List<FormField> fields = new List<FormField>();
            fields.Add(FormField.Choice("protocol", "~P~rotocol", 3, "XMODEM (CRC)", "XMODEM (Checksum)", "YMODEM", "ZMODEM", "Kermit",
                "Kermit: Get from Server", "Kermit: Finish Server"));
            if (!FormDialog.Ask(App, "Receive Files", fields, null)) {
                return;
            }
            int protocol = fields[0].Value;
            if (protocol == 6) {
                FinishKermitServer();
                return;
            }
            if (protocol <= 1) {
                string file = FileDialog.Ask(App, "Receive with XMODEM As", "*", true, Folder);
                if (file != null) {
                    ReceiveXmodem(file, protocol == 0);
                }
                return;
            }
            string name = null;
            if (protocol == 5) {
                name = App.InputBox("Get from Kermit Server", "~F~ile on the Server", "");
                if (name == null || name.Length == 0) {
                    return;
                }
            }
            string folder = FileDialog.AskFolder(App, "Receive Into", Folder);
            if (folder == null) {
                return;
            }
            switch (protocol) {
                case 2:
                    ReceiveYmodem(folder);
                    break;
                case 3:
                    ReceiveZmodem(folder);
                    break;
                case 4:
                    ReceiveKermit(folder);
                    break;
                default:
                    GetKermit(name, folder);
                    break;
            }
        }

        /// <summary>Asks for a file and sends it with YMODEM.</summary>
        public void AskYmodemSend() {
            if (!CanTransfer("Send with YMODEM")) {
                return;
            }
            string p = FileDialog.Ask(App, "Send with YMODEM", "*", false, Folder);
            if (p != null) {
                SendYmodem(new string[] { p });
            }
        }

        /// <summary>Asks for a folder and receives into it with YMODEM.</summary>
        public void AskYmodemReceive() {
            if (!CanTransfer("Receive with YMODEM")) {
                return;
            }
            string p = FileDialog.AskFolder(App, "Receive with YMODEM Into", Folder);
            if (p != null) {
                ReceiveYmodem(p);
            }
        }

        /// <summary>Sends files with YMODEM, showing the progress until it is over; true when all went through.</summary>
        public bool SendYmodem(IEnumerable<string> files) {
            return StartTransfer("Send with YMODEM", delegate() { return YmodemTransfer.Sending(files, SendRaw, Environment.TickCount64); });
        }

        /// <summary>Receives into a folder with YMODEM, showing the progress until it is over; true when it went well.</summary>
        public bool ReceiveYmodem(string folder) {
            return StartTransfer("Receive with YMODEM", delegate() { return YmodemTransfer.Receiving(folder, SendRaw, Environment.TickCount64); });
        }

        /// <summary>Sends one file with XMODEM (oneK: 1 KB blocks); true when it went through.</summary>
        public bool SendXmodem(string file, bool oneK) {
            return StartTransfer("Send with XMODEM", delegate() { return YmodemTransfer.XmodemSending(file, oneK, SendRaw, Environment.TickCount64); });
        }

        /// <summary>Receives one file with XMODEM into a path; true when it went well.</summary>
        public bool ReceiveXmodem(string path, bool crc) {
            return StartTransfer("Receive with XMODEM", delegate() { return YmodemTransfer.XmodemReceiving(path, crc, SendRaw, Environment.TickCount64); });
        }

        /// <summary>Sends files with ZMODEM; true when all went through.</summary>
        public bool SendZmodem(IEnumerable<string> files) {
            return StartTransfer("Send with ZMODEM", delegate() { return ZmodemTransfer.Sending(files, SendRaw, Environment.TickCount64); });
        }

        /// <summary>Receives into a folder with ZMODEM; true when it went well.</summary>
        public bool ReceiveZmodem(string folder) {
            return StartTransfer("Receive with ZMODEM", delegate() { return ZmodemTransfer.Receiving(folder, SendRaw, Environment.TickCount64); });
        }

        /// <summary>Sends files with Kermit; true when all went through.</summary>
        public bool SendKermit(IEnumerable<string> files) {
            return StartTransfer("Send with Kermit", delegate() { return KermitTransfer.Sending(files, SevenBitLine(), SendRaw, Environment.TickCount64); });
        }

        /// <summary>Receives into a folder with Kermit; true when it went well.</summary>
        public bool ReceiveKermit(string folder) {
            return StartTransfer("Receive with Kermit", delegate() { return KermitTransfer.Receiving(folder, SevenBitLine(), SendRaw, Environment.TickCount64); });
        }

        /// <summary>Fetches a file from a Kermit server into a folder; true when it went well.</summary>
        public bool GetKermit(string name, string folder) {
            return StartTransfer("Get from Kermit Server", delegate() { return KermitTransfer.Getting(name, folder, SevenBitLine(), SendRaw, Environment.TickCount64); });
        }

        /// <summary>Asks a Kermit server to finish its server mode; true when it answered.</summary>
        public bool FinishKermitServer() {
            return StartTransfer("Finish Kermit Server", delegate() { return KermitTransfer.Finishing(SendRaw, Environment.TickCount64); });
        }

        /// <summary>Gives the link to a new transfer and runs it.</summary>
        bool StartTransfer(string title, Func<FileTransfer> make) {
            if (!CanTransfer(title)) {
                return false;
            }
            BeginTransferLink();
            FileTransfer t;
            try {
                t = make();
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException) {
                EndTransferLink();
                App.MessageBox(title, ex.Message, "O~K~");
                return false;
            }
            return RunTransfer(title, t);
        }

        /// <summary>True when there is a link and no transfer yet, else says why not.</summary>
        bool CanTransfer(string title) {
            if (_link != null && !Transferring) {
                return true;
            }
            App.MessageBox(title, _link == null ? "The terminal is not connected." : "A transfer is running.", "O~K~");
            return false;
        }

        /// <summary>Makes the link pass every byte as it is.</summary>
        void BeginTransferLink() {
            _transferLink = _link;
            ITermBinary b = _transferLink as ITermBinary;
            if (b != null) {
                b.SetBinary(true);
            }
        }

        /// <summary>Sends a transfer's bytes: counted and logged, never echoed.</summary>
        void SendRaw(byte[] data) {
            if (_link == null || _link != _transferLink) {
                return;
            }
            TxBytes += data.Length;
            Log(data, true);
            _link.Send(data);
        }

        /// <summary>Gives the link back to the terminal.</summary>
        void EndTransferLink() {
            ITermBinary b = _transferLink as ITermBinary;
            if (b != null && _transferLink == _link) {
                b.SetBinary(false);
            }
            _transferLink = null;
            _transfer = null;
        }

        /// <summary>The progress box of a transfer: it runs the clock and closes itself when the transfer is over.</summary>
        bool RunTransfer(string title, FileTransfer t) {
            _transfer = t;
            int w = Math.Min(64, App.Screen.Width);
            Dialog d = new Dialog(title, 0, 0);
            d.Center(w, 9, App);
            d.Add(new ProgressBar(2, 2, w - 6, t));
            Button cancel = new Button(w / 2 - 5, 5, "Cancel", DialogResult.Cancelled);
            d.Add(cancel);
            d.FocusOn(cancel);
            UiTimer clock = App.Every(100, delegate() {
                t.Tick(Environment.TickCount64);
                if (_link != _transferLink) {
                    t.Cancel();                     // the connection went away
                }
                if (t.Over) {
                    d.Close(DialogResult.Ok);
                }
            });
            App.Exec(d);
            clock.Stop();
            t.Cancel();                             // the box was closed by hand
            if (_transfer == t) {
                EndTransferLink();
            }
            if (t.Succeeded) {
                App.Message = title + ": " + (t.Finished.Count == 1 ? t.Finished[0] : t.Finished.Count == 0 ? "server" : t.Finished.Count + " files") + " done";
                return true;
            }
            if (!t.CancelRequested) {
                App.MessageBox(title, t.Error + ".", "O~K~");
            }
            return false;
        }

        /// <summary>Stops a running capture, else asks for a file and starts one.</summary>
        public void AskCapture() {
            if (_capture != null) {
                StopCapture();
                return;
            }
            FileDialogOptions o = new FileDialogOptions();
            o.Mask = "*";
            o.Save = true;
            o.ConfirmOverwrite = false;     // the capture is appended to
            string p = FileDialog.Ask(App, "Capture to File", o);
            if (p != null) {
                StartCapture(p);
            }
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
            g0.SelectedIndex = Math.Max(0, TermEmulator.SetIndex(Emu.G0));
            g1.SelectedIndex = Math.Max(0, TermEmulator.SetIndex(Emu.G1));
            d.Add(new Label(2, 2, "G~0~ (Normal)", g0));
            d.Add(new Label(4 + lw, 2, "G~1~ (After SO)", g1));
            d.Add(g0);
            d.Add(g1);
            CheckGroup host = new CheckGroup(2, 4 + lh, w - 6, new string[] { "The ~H~ost May Switch Sets (ESC ( F, ESC ) F)" }, false);
            host.Checked[0] = Emu.HostSets;
            d.Add(host);
            Button ok = new Button(w / 2 - 12, h - 3, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(g0);
            App.Exec(d);
            if (d.Result != DialogResult.Ok) {
                return;
            }
            Emu.HostSets = host.Checked[0];
            Emu.SetCharsets(TermEmulator.SetFinals[Math.Max(0, g0.SelectedIndex)][0], TermEmulator.SetFinals[Math.Max(0, g1.SelectedIndex)][0]);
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
                FileGuard.Check(path);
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

        /// <summary>The Connect dialog (ConnectDialog) on the window's profile; connects on OK.</summary>
        public void AskConnect() {
            TermProfile p = ConnectDialog.Ask(App, Profile());
            if (p != null) {
                Connect(p);
            }
        }
    }
}
