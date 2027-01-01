// Terminal access for the text UI: raw mode, size, byte input with timeout and UTF-8 output, using only VT/xterm
// sequences on the data streams (works locally, in Windows Terminal, PuTTY and over ssh).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NjTui {

    /// <summary>The controlling terminal: switches raw mode on and off and moves bytes.</summary>
    public sealed class Terminal : ITerminal {
        Stream _in;
        Stream _out;
        byte[] _saved;                  // termios saved by tcgetattr (Unix)
        uint _savedIn;                  // console modes saved (Windows)
        uint _savedOut;
        bool _raw;
        bool _entered;                  // between Enter and Leave
        bool _hooked;

        /// <summary>A program that dies between Enter and Leave still gives the terminal back.</summary>
        void Hook() {
            if (_hooked) {
                return;
            }
            _hooked = true;
            AppDomain.CurrentDomain.ProcessExit += delegate(object sender, EventArgs e) {
                Leave();
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) {
                Leave();
            };
        }
        /// <summary>Report mouse events (SGR 1006)</summary>
        public bool Mouse { get; set; } = true;
        /// <summary>Ask for the kitty keyboard protocol (Ctrl+Shift and Ctrl+Enter keys, key release); terminals that do not know it ignore the request</summary>
        public bool EnhancedKeys { get; set; }
        /// <summary>Columns.</summary>
        public int Width { get; set; } = 80;
        /// <summary>Rows.</summary>
        public int Height { get; set; } = 25;
        byte[] _buf = new byte[4096];
        int _bufLen;
        int _bufPos;

        [DllImport("libc", SetLastError = true)]
        static extern int tcgetattr(int fd, byte[] termios);

        [DllImport("libc", SetLastError = true)]
        static extern int tcsetattr(int fd, int action, byte[] termios);

        [DllImport("libc")]
        static extern void cfmakeraw(byte[] termios);

        [DllImport("libc", SetLastError = true)]
        static extern nint read(int fd, byte[] buf, nint count);

        [DllImport("libc", SetLastError = true)]
        static extern int poll(byte[] fds, uint nfds, int timeout);

        [DllImport("libc", SetLastError = true)]
        static extern int ioctl(int fd, nuint request, ushort[] size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GetStdHandle(int which);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetConsoleMode(IntPtr handle, out uint mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetConsoleMode(IntPtr handle, uint mode);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr handle, uint ms);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool PeekConsoleInputW(IntPtr handle, [Out] InputRecord[] buffer, uint length, out uint read);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadConsoleInputW(IntPtr handle, [Out] InputRecord[] buffer, uint length, out uint read);

        /// <summary>INPUT_RECORD of the Windows console (only the fields of KEY_EVENT_RECORD that are needed).</summary>
        [StructLayout(LayoutKind.Explicit, Size = 20)]
        struct InputRecord {
            /// <summary>1 = KEY_EVENT</summary>
            [FieldOffset(0)] public ushort EventType;
            [FieldOffset(4)] public int KeyDown;
            [FieldOffset(10)] public ushort VirtualKeyCode;
            [FieldOffset(14)] public char UnicodeChar;
            [FieldOffset(16)] public uint ControlKeyState;
            /// <summary>MOUSE_EVENT (2): position, buttons, flags</summary>
            [FieldOffset(4)] public short MouseX;
            [FieldOffset(6)] public short MouseY;
            [FieldOffset(8)] public uint ButtonState;
            [FieldOffset(16)] public uint EventFlags;
        }

        /// <summary>Windows with KeyRecords and Mouse: the last mouse press read by ReadKeyRecord (vk -1): 1-based cell.</summary>
        public int MouseX { get; set; }
        /// <summary>Windows with KeyRecords and Mouse: the row of the last mouse press, 1-based.</summary>
        public int MouseY { get; set; }

        /// <summary>
        /// Windows: key presses and releases with virtual key codes instead of VT input (games need the releases);
        /// set before Enter. Read them with ReadKeyRecord.
        /// </summary>
        public bool KeyRecords { get; set; }

        /// <summary>KeyRecords is in effect (Windows console).</summary>
        public bool HasKeyRecords {
            get { return KeyRecords && OperatingSystem.IsWindows(); }
        }

        /// <summary>
        /// Windows with KeyRecords: the next key press or release within ms milliseconds (false: none). vk is the
        /// virtual key code, ch the character (0 for none), ctrl the control key state (bit 3 left Ctrl, 2 right Ctrl,
        /// 1 left Alt, 0 right Alt, 4 Shift; 8 enhanced key).
        /// </summary>
        public bool ReadKeyRecord(int ms, out int vk, out bool down, out char ch, out uint ctrl) {
            vk = 0;
            down = false;
            ch = '\0';
            ctrl = 0;
            IntPtr h = GetStdHandle(-10);
            long end = Environment.TickCount64 + Math.Max(0, ms);
            InputRecord[] one = new InputRecord[1];
            while (true) {
                if (_wake) {
                    _wake = false;
                    return false;
                }
                long left = end - Environment.TickCount64;
                if (WaitForSingleObject(h, (uint)Math.Max(0, Math.Min(50, left))) == 0) {
                    uint n;
                    if (ReadConsoleInputW(h, one, 1, out n) && n == 1 && one[0].EventType == 1) {
                        vk = one[0].VirtualKeyCode;
                        down = one[0].KeyDown != 0;
                        ch = one[0].UnicodeChar;
                        ctrl = one[0].ControlKeyState;
                        return true;
                    }
                    if (n == 1 && one[0].EventType == 2 && one[0].EventFlags == 0 && (one[0].ButtonState & 1) != 0) {
                        // a left button press (no move, no double click): vk -1, position in MouseX/MouseY
                        vk = -1;
                        down = true;
                        MouseX = one[0].MouseX + 1;
                        MouseY = one[0].MouseY - WindowTop() + 1;
                        return true;
                    }
                    continue;
                }
                if (left <= 0) {
                    return false;
                }
            }
        }

        InputRecord[] _records = new InputRecord[64];

        [StructLayout(LayoutKind.Sequential)]
        struct ScreenBufferInfo {
            public short SizeX, SizeY, CursorX, CursorY;
            public ushort Attributes;
            public short Left, Top, Right, Bottom;
            public short MaxX, MaxY;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetConsoleScreenBufferInfo(IntPtr h, out ScreenBufferInfo info);

        /// <summary>Windows: the first buffer line shown in the window (mouse records count from the buffer's top).</summary>
        static int WindowTop() {
            ScreenBufferInfo i;
            return GetConsoleScreenBufferInfo(GetStdHandle(-11), out i) ? i.Top : 0;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetConsoleOutputCP(uint cp);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetConsoleCP(uint cp);

        int ITerminal.Width {
            get { return Width; }
        }

        int ITerminal.Height {
            get { return Height; }
        }

        bool ITerminal.Mouse {
            get { return Mouse; }
            set { Mouse = value; }
        }

        /// <summary>Nothing to do for a real console.</summary>
        public void EventStart() {
        }

        Action _interrupt;
        bool _cancelHooked;

        /// <summary>Ctrl+C in cooked mode (the console's cancel key); the process is not ended while someone listens.</summary>
        public event Action Interrupt {
            add {
                _interrupt += value;
                if (!_cancelHooked) {
                    _cancelHooked = true;
                    Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e) {
                        Action a = _interrupt;
                        if (a != null) {
                            e.Cancel = true;
                            a();
                        }
                    };
                }
            }
            remove {
                _interrupt -= value;
            }
        }

        /// <summary>Opens the standard streams.</summary>
        public Terminal() {
            _in = Console.OpenStandardInput();
            _out = Console.OpenStandardOutput();
            // the runtime sets up its own terminal handling on first use of the console size; do that before raw mode
            UpdateSize();
        }

        /// <summary>True when both standard input and output are a terminal.</summary>
        public static bool IsInteractive {
            get { return !Console.IsInputRedirected && !Console.IsOutputRedirected; }
        }

        /// <summary>Pushes the kitty keyboard flags 1 (disambiguate), 2 (event types), 8 (all keys as codes) and 16 (their text).</summary>
        public const string KeysOn = "\u001b[>27u";
        /// <summary>Pops them again.</summary>
        public const string KeysOff = "\u001b[<u";

        /// <summary>The title of the window or tab while the program has the terminal ("": the title stays as it is).</summary>
        public string Title {
            get { return _title; }
            set {
                if (value != _title) {
                    _title = value ?? "";
                    if (_entered) {
                        ShowTitle();
                    }
                }
            }
        }
        string _title = "";
        bool _titled;                           // the title from before is saved
        string _titleBefore;                    // Windows: that title

        /// <summary>Writes Title, after saving the title from before.</summary>
        void ShowTitle() {
            if (_title.Length == 0) {
                return;
            }
            // OSC 0 sets the title (xterm control sequences; Microsoft Learn, "Console virtual terminal sequences"). The
            // terminal keeps the old one on its title stack (CSI 22;0t, xterm); the Windows console does not, so it is
            // read here and written back.
            if (!_titled) {
                _titled = true;
                if (OperatingSystem.IsWindows()) {
                    try {
                        _titleBefore = Console.Title;
                    } catch (IOException) {
                        _titleBefore = null;
                    }
                }
                Write("\u001b[22;0t");
            }
            Write("\u001b]0;" + _title + "\u0007");
        }

        /// <summary>Raw input, alternate screen, mouse and bracketed paste on.</summary>
        public void Enter() {
            _entered = true;
            Hook();
            SetRaw(true);
            string s = "\u001b[?1049h\u001b[?7l\u001b[?2004h\u001b[?25l";
            if (Mouse) {
                s += "\u001b[?1000h\u001b[?1002h\u001b[?1003h\u001b[?1006h";
            }
            if (EnhancedKeys) {
                s += KeysOn;
            }
            Write(s);
            ShowTitle();
            UpdateSize();
        }

        /// <summary>Everything back as it was: normal screen, cooked input.</summary>
        public void Leave() {
            if (!_entered) {
                return;
            }
            _entered = false;
            if (EnhancedKeys) {
                Write(KeysOff);
            }
            if (_titled) {
                _titled = false;
                Write((_titleBefore != null ? "\u001b]0;" + _titleBefore + "\u0007" : "") + "\u001b[23;0t");
            }
            Write("\u001b[?1000l\u001b[?1002l\u001b[?1003l\u001b[?1006l\u001b[?2004l\u001b[0m\u001b[?7h\u001b[?25h\u001b[?1049l");
            SetRaw(false);
        }

        /// <summary>Switches the terminal into or out of raw mode.</summary>
        public void SetRaw(bool on) {
            if (on == _raw) {
                return;
            }
            if (OperatingSystem.IsWindows()) {
                IntPtr hin = GetStdHandle(-10);
                IntPtr hout = GetStdHandle(-11);
                if (on) {
                    GetConsoleMode(hin, out _savedIn);
                    GetConsoleMode(hout, out _savedOut);
                    SetConsoleCP(65001);
                    SetConsoleOutputCP(65001);
                    // input: VT sequences, no line/echo/processed input, extended flags (quick edit off); mouse via VT;
                    // with KeyRecords plain key records (no VT translation)
                    SetConsoleMode(hin, KeyRecords ? (Mouse ? 0x0090u : 0x0080u) : 0x0200 | 0x0080);
                    // output: processed + VT processing + no auto return
                    SetConsoleMode(hout, 0x0001 | 0x0004 | 0x0008);
                } else {
                    SetConsoleMode(hin, _savedIn);
                    SetConsoleMode(hout, _savedOut);
                }
            } else {
                if (on) {
                    byte[] t = new byte[512];
                    if (tcgetattr(0, t) == 0) {
                        _saved = (byte[])t.Clone();
                        cfmakeraw(t);
                        tcsetattr(0, 0, t);
                    }
                } else if (_saved != null) {
                    tcsetattr(0, 0, _saved);
                }
            }
            _raw = on;
        }

        /// <summary>Reads the terminal size; true when it changed.</summary>
        public bool UpdateSize() {
            int w = 80;
            int h = 25;
            try {
                w = Console.WindowWidth;
                h = Console.WindowHeight;
            } catch (IOException) {
            } catch (InvalidOperationException) {
            }
            if (w < 20) {
                w = 20;
            }
            if (h < 6) {
                h = 6;
            }
            bool changed = w != Width || h != Height;
            Width = w;
            Height = h;
            return changed;
        }

        /// <summary>Writes text as UTF-8.</summary>
        public void Write(string s) {
            int n = Encoding.UTF8.GetMaxByteCount(s.Length);
            if (_outBuf.Length < n) {
                _outBuf = new byte[n];
            }
            n = Encoding.UTF8.GetBytes(s, 0, s.Length, _outBuf, 0);
            _out.Write(_outBuf, 0, n);
            _out.Flush();
        }

        byte[] _outBuf = new byte[65536];     // kept between frames: no new array per frame

        volatile bool _wake;

        /// <summary>True when bytes that were already read wait in the buffer (more input of a burst, such as a paste).</summary>
        internal bool Buffered {
            get { return _bufPos < _bufLen; }
        }

        /// <summary>Ends a running WaitInput early (from any thread): the UI loop then runs posted work.</summary>
        public void Wake() {
            _wake = true;
        }

        /// <summary>
        /// Waits up to ms milliseconds (negative: forever) for input; true when a byte can be read. Waits in slices
        /// of 50 ms so that Wake can end it.
        /// </summary>
        public bool WaitInput(int ms) {
            if (_bufPos < _bufLen) {
                return true;
            }
            long end = ms < 0 ? long.MaxValue : Environment.TickCount64 + ms;
            while (true) {
                if (_wake) {
                    _wake = false;
                    return false;
                }
                long left = end - Environment.TickCount64;
                if (left <= 0) {
                    return WaitSlice(0);
                }
                if (WaitSlice((int)Math.Min(50, left))) {
                    return true;
                }
            }
        }

        /// <summary>One wait for input of at most ms milliseconds.</summary>
        bool WaitSlice(int ms) {
            if (OperatingSystem.IsWindows()) {
                IntPtr h = GetStdHandle(-10);
                uint r = WaitForSingleObject(h, ms < 0 ? 0xFFFFFFFF : (uint)ms);
                if (r != 0) {
                    return false;
                }
                return HasTextInput(h);
            }
            byte[] fds = new byte[8];
            fds[4] = 1;                 // events = POLLIN (fd 0)
            int n = poll(fds, 1, ms);
            return n > 0;
        }

        /// <summary>
        /// Windows: the console handle is also signaled by records that carry no text (window size, focus, menu,
        /// key releases); ReadFile would then block until the next key. Such records are removed here, so the
        /// loop goes on (and notices a new window size); true when a record with text is waiting.
        /// </summary>
        bool HasTextInput(IntPtr h) {
            uint n;
            if (!PeekConsoleInputW(h, _records, (uint)_records.Length, out n)) {
                return true;                // not a console (pipe): the stream has data
            }
            if (n == 0) {
                return false;
            }
            for (int i = 0; i < n; i++) {
                if (_records[i].EventType == 1 && _records[i].KeyDown != 0 && _records[i].UnicodeChar != '\0') {
                    return true;
                }
            }
            uint done;
            ReadConsoleInputW(h, _records, n, out done);
            return false;
        }

        /// <summary>Next input byte, or -1 when none arrives within ms milliseconds (or the input ended).</summary>
        public int ReadByte(int ms) {
            if (_bufPos >= _bufLen) {
                if (!WaitInput(ms)) {
                    return -1;
                }
                // Unix: read the descriptor itself (the runtime's terminal stream edits lines and echoes)
                int n = OperatingSystem.IsWindows() ? _in.Read(_buf, 0, _buf.Length) : (int)read(0, _buf, _buf.Length);
                if (n < 0 && Marshal.GetLastPInvokeError() == 4) {
                    return -1;          // EINTR (resize signal)
                }
                if (n <= 0) {
                    return -2;
                }
                _bufLen = n;
                _bufPos = 0;
            }
            return _buf[_bufPos++];
        }

        string _answer;                 // the terminal's answer to DECRQM 69 and DA1 (null: not asked yet)

        /// <summary>
        /// Asks once whether left and right margins can be set (DECRQM for DECLRMM, mode 69) and for the terminal
        /// attributes (DA1, which every VT terminal answers, so the reading ends there).
        /// </summary>
        void Ask() {
            if (_answer != null) {
                return;
            }
            _answer = "";
            if (HasKeyRecords) {
                return;
            }
            Write("\x1b[16t\x1b[?69$p\x1b[c");
            // Keys typed meanwhile are kept: only the reports (ESC [ ? ... final byte) are taken out, the other
            // bytes go back to the input. A report that comes later is dropped by the key reader.
            StringBuilder r = new StringBuilder();
            List<byte> keys = new List<byte>();
            List<byte> seq = new List<byte>();
            long end = Environment.TickCount64 + 500;
            bool done = false;
            while (!done && Environment.TickCount64 < end) {
                int b = ReadByte(100);
                if (b < 0) {
                    continue;
                }
                if (seq.Count == 0) {
                    if (b == 27) {
                        seq.Add((byte)b);
                    } else {
                        keys.Add((byte)b);
                    }
                    continue;
                }
                seq.Add((byte)b);
                if ((seq.Count == 2 && b != '[') || (seq.Count == 3 && b != '?' && b != '6') || seq.Count > 64) {
                    keys.AddRange(seq);          // not a report: a key sequence
                    seq.Clear();
                    continue;
                }
                if (seq.Count >= 3 && b >= 0x40 && b <= 0x7E) {
                    if (seq[2] == '6' && b != 't') {
                        keys.AddRange(seq);      // PgDn (ESC [ 6 ~) and the like
                        seq.Clear();
                        continue;
                    }
                    for (int i = 0; i < seq.Count; i++) {
                        r.Append((char)seq[i]);
                    }
                    seq.Clear();
                    done = b == 'c';             // DA1 comes last: every VT terminal answers it
                }
            }
            keys.AddRange(seq);
            if (keys.Count > 0) {
                int rest = _bufLen - _bufPos;
                byte[] nb = new byte[Math.Max(_buf.Length, keys.Count + rest)];
                keys.CopyTo(nb);
                Array.Copy(_buf, _bufPos, nb, keys.Count, rest);
                _buf = nb;
                _bufPos = 0;
                _bufLen = keys.Count + rest;
            }
            _answer = r.ToString();
        }

        /// <summary>
        /// True when the terminal can scroll a part of the rows between left and right margins (DECLRMM and DECSLRM,
        /// VT420): it answered DECRQM for mode 69 with set (1) or reset (2), as xterm does.
        /// </summary>
        internal bool HasMargins() {
            Ask();
            return _answer.Contains("\x1b[?69;1$y") || _answer.Contains("\x1b[?69;2$y");
        }

        /// <summary>
        /// The pixel size of a character cell, as the terminal reports it to CSI 16 t (xterm control sequences, window
        /// operations: the answer is CSI 6 ; height ; width t), else on Linux from the window size of the tty
        /// (TIOCGWINSZ, ioctl_tty(2): xterm fills the pixel fields); false when neither tells it. A Windows key-record console in Windows Terminal has 10 x 20. NJTUI_CELL=WxH (e.g. 9x18) says it instead.
        /// </summary>
        public bool CellPixels(out int w, out int h) {
            w = 0;
            h = 0;
            string[] cell = (Environment.GetEnvironmentVariable("NJTUI_CELL") ?? "").Split('x');
            if (cell.Length == 2 && int.TryParse(cell[0], out w) && int.TryParse(cell[1], out h) && w > 0 && h > 0) {
                return true;
            }
            w = 0;
            h = 0;
            if (HasKeyRecords) {
                // no queries here: Windows Terminal draws Sixel on cells of 10 x 20 pixels, as a VT340 has them
                // (microsoft/terminal pull request 17421)
                if (Environment.GetEnvironmentVariable("WT_SESSION") == null) {
                    return false;
                }
                w = 10;
                h = 20;
                return true;
            }
            Ask();
            int at = _answer.IndexOf("\x1b[6;", StringComparison.Ordinal);
            if (at < 0) {
                // rows, columns, width and height in pixels
                ushort[] size = new ushort[4];
                const int TiocgWinsz = 0x5413;
                if (!OperatingSystem.IsLinux() || ioctl(1, TiocgWinsz, size) != 0 || size[0] == 0 || size[1] == 0) {
                    return false;
                }
                w = size[2] / size[1];
                h = size[3] / size[0];
                return w > 0 && h > 0;
            }
            int end = _answer.IndexOf('t', at);
            if (end < 0) {
                return false;
            }
            string[] p = _answer.Substring(at + 4, end - at - 4).Split(';');
            return p.Length == 2 && int.TryParse(p[0], out h) && int.TryParse(p[1], out w) && w > 0 && h > 0;
        }

        /// <summary>
        /// Asks the terminal for its attributes (DA1); true when it lists Sixel graphics (attribute 4). Windows key-record
        /// consoles cannot answer: there Windows Terminal (WT_SESSION, version 1.22 and later draws Sixel) counts.
        /// NJTUI_SIXEL=on or off says it instead (a terminal behind SSH that no query reaches).
        /// </summary>
        public bool HasSixel() {
            string set = Environment.GetEnvironmentVariable("NJTUI_SIXEL");
            if (set == "on" || set == "off") {
                return set == "on";
            }
            if (HasKeyRecords) {
                return Environment.GetEnvironmentVariable("WT_SESSION") != null;
            }
            Ask();
            string a = _answer;
            int q = a.LastIndexOf("\x1b[?", StringComparison.Ordinal);
            if (q < 0 || !a.EndsWith("c", StringComparison.Ordinal)) {
                return false;
            }
            q += 2;
            string[] p = a.Substring(q + 1, a.Length - q - 2).Split(';');
            for (int i = 1; i < p.Length; i++) {
                if (p[i] == "4") {
                    return true;
                }
            }
            return false;
        }
    }
}
