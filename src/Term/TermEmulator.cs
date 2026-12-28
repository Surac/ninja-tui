// The screen model of a terminal emulator: characters received from a host are interpreted as one of five
// emulations and drawn into a grid of cells with a scrollback. Facts on the DEC terminals come from the VT100 User
// Guide, chapter 3 (vt100.net/docs/vt100-ug/chapter3.html): the VT52 compatible mode, DA (answer ESC [ ? 1 ; 2 c,
// a VT100 with the advanced video option), DSR 5 and 6, LNM, the control characters; the DEC Special Graphics table
// from the VT220 Programmer Reference Manual, chapter 2. "tty" is a plain teletype (printable characters, CR, LF,
// BS, HT, BEL); "vt52"; "vt100" (with the VT102 editing functions); "ansi" (VT100 plus the 16 ANSI colours and the
// ANSI.SYS cursor save, as BBS hosts send it); "xterm" (ansi plus 256 and RGB colours, the alternate screen, the
// window title and the scroll and erase functions of xterm's ctlseqs).
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>One row of the terminal: characters, colours (-1 default, 0-255 palette, 0x1000000 | RGB) and styles.</summary>
    public sealed class TermRow {
        /// <summary>The characters.</summary>
        public char[] Ch { get; set; }
        /// <summary>The foreground colours.</summary>
        public int[] Fg { get; set; }
        /// <summary>The background colours.</summary>
        public int[] Bg { get; set; }
        /// <summary>The styles (TermEmulator.Bold, Underline, Reverse, Blink, Dim).</summary>
        public byte[] St { get; set; }

        /// <summary>A blank row of a width.</summary>
        public TermRow(int w) {
            Ch = new char[w];
            Fg = new int[w];
            Bg = new int[w];
            St = new byte[w];
            Clear(0, w, -1, -1);
        }

        /// <summary>Blanks the cells from x for n cells in a background colour.</summary>
        public void Clear(int x, int n, int fg, int bg) {
            for (int i = Math.Max(0, x); i < Math.Min(Ch.Length, x + n); i++) {
                Ch[i] = ' ';
                Fg[i] = fg;
                Bg[i] = bg;
                St[i] = 0;
            }
        }

        /// <summary>The row without its blank cells of default colours at the end (the row itself when there are few).</summary>
        internal TermRow Trimmed() {
            int n = Ch.Length;
            while (n > 0 && Ch[n - 1] == ' ' && Fg[n - 1] == -1 && Bg[n - 1] == -1 && St[n - 1] == 0) {
                n--;
            }
            return Ch.Length - n < 8 ? this : Resized(n);
        }

        /// <summary>A copy of the row in another width (cut or blank-filled).</summary>
        public TermRow Resized(int w) {
            TermRow r = new TermRow(w);
            int n = Math.Min(w, Ch.Length);
            Array.Copy(Ch, r.Ch, n);
            Array.Copy(Fg, r.Fg, n);
            Array.Copy(Bg, r.Bg, n);
            Array.Copy(St, r.St, n);
            return r;
        }

        /// <summary>The text of the row without trailing blanks.</summary>
        public override string ToString() {
            return new string(Ch).TrimEnd();
        }
    }

    /// <summary>A terminal emulator: Feed interprets received characters, Rows holds the screen, Reply what it answers.</summary>
    public sealed class TermEmulator {
        /// <summary>Style bit: bold.</summary>
        public const byte Bold = 1;
        /// <summary>Style bit: underline.</summary>
        public const byte Underline = 2;
        /// <summary>Style bit: reverse video.</summary>
        public const byte Reverse = 4;
        /// <summary>Style bit: blink (shown as bold background-free text).</summary>
        public const byte Blink = 8;
        /// <summary>Style bit: dim (faint).</summary>
        public const byte Dim = 16;

        /// <summary>The emulations: tty, vt52, vt100, ansi, xterm.</summary>
        public static readonly string[] Emulations = { "tty", "vt52", "vt100", "ansi", "xterm" };
        /// <summary>The names of the emulations for menus.</summary>
        public static readonly string[] EmulationNames = { "TTY (teletype)", "VT52", "VT100 / VT102", "ANSI (BBS, 16 colours)", "xterm (256 and RGB colours)" };

        /// <summary>DEC Special Graphics for 0x5F-0x7E (VT220 Programmer Reference Manual, table 2-4).</summary>
        const string Graphics = " \u25C6\u2592\u2409\u240C\u240D\u240A\u00B0\u00B1\u2424\u240B\u2518\u2510\u250C\u2514\u253C" +
            "\u23BA\u23BB\u2500\u23BC\u23BD\u251C\u2524\u2534\u252C\u2502\u2264\u2265\u03C0\u2260\u00A3\u00B7";

        /// <summary>The character sets: the SCS final of each (ESC ( F), its name and its characters at
        /// 23 40 5B 5C 5D 5E 5F 60 7B 7C 7D 7E ('\0': as ASCII). The national sets are the VT220's (VT220 Programmer Reference
        /// Manual, tables 2-5 to 2-15; finals from table 4-4); Dutch 7C prints as an f, taken as the florin sign.</summary>
        public static readonly string[] SetFinals = { "B", "0", "A", "4", "C", "R", "Q", "K", "Y", "E", "Z", "H", "=" };
        /// <summary>The names of the character sets, in SetFinals order.</summary>
        public static readonly string[] SetNames = { "ASCII", "DEC Special Graphics", "British", "Dutch", "Finnish", "French",
            "French Canadian", "German", "Italian", "Norwegian/Danish", "Spanish", "Swedish", "Swiss" };
        static readonly string[] SetChars = {
            "\0\0\0\0\0\0\0\0\0\0\0\0",
            "",
            "\u00A3\0\0\0\0\0\0\0\0\0\0\0",
            "\u00A3\u00BE\u0133\u00BD|\0\0\0\u00A8\u0192\u00A3\u00BC",
            "\0\0\u00C4\u00D6\u00C5\u00DC\0\u00E9\u00E4\u00F6\u00E5\u00FC",
            "\u00A3\u00E0\u00B0\u00E7\u00A7\0\0\0\u00E9\u00F9\u00E8\u00A8",
            "\0\u00E0\u00E2\u00E7\u00EA\u00EE\0\u00F4\u00E9\u00F9\u00E8\u00FB",
            "\0\u00A7\u00C4\u00D6\u00DC\0\0\0\u00E4\u00F6\u00FC\u00DF",
            "\u00A3\u00A7\u00B0\u00E7\u00E9\0\0\u00F9\u00E0\u00F2\u00E8\u00EC",
            "\0\u00C4\u00C6\u00D8\u00C5\u00DC\0\u00E4\u00E6\u00F8\u00E5\u00FC",
            "\u00A3\u00A7\u00A1\u00D1\u00BF\0\0\0\u00B0\u00F1\u00E7\0",
            "\0\u00C9\u00C4\u00D6\u00C5\u00DC\0\u00E9\u00E4\u00F6\u00E5\u00FC",
            "\u00F9\u00E0\u00E9\u00E7\u00EA\u00EE\u00E8\u00F4\u00E4\u00F6\u00FC\u00FB",
        };
        const string SetPositions = "\u0023\u0040\u005B\u005C\u005D\u005E\u005F\u0060\u007B\u007C\u007D\u007E";

        /// <summary>The character set G0 starts with and returns to on reset (an SCS final of SetFinals).</summary>
        public char G0 { get; set; } = 'B';
        /// <summary>The character set G1 (shifted in by SO) starts with.</summary>
        public char G1 { get; set; } = 'B';
        /// <summary>The host may designate other sets (ESC ( F, ESC ) F); else G0 and G1 stay as set.</summary>
        public bool HostSets { get; set; } = true;

        /// <summary>The index of a set in SetFinals (the alternative finals 5, 6, 7 count as C, E, H); -1 when unknown.</summary>
        public static int SetIndex(char f) {
            if (f == '5') {
                f = 'C';
            } else if (f == '6') {
                f = 'E';
            } else if (f == '7') {
                f = 'H';
            }
            for (int i = 0; i < SetFinals.Length; i++) {
                if (SetFinals[i][0] == f) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>Sets G0 and G1 (SCS finals of SetFinals) as the start sets and the current ones.</summary>
        public void SetCharsets(char g0, char g1) {
            G0 = SetIndex(g0) >= 0 ? g0 : 'B';
            G1 = SetIndex(g1) >= 0 ? g1 : 'B';
            _g0Set = G0;
            _g1Set = G1;
            Dirty = true;
        }

        /// <summary>A received character through a character set.</summary>
        static char MapSet(char set, char c) {
            if (set == 'B' || c < '#' || c > '~') {
                return c;
            }
            if (set == '0') {
                return c >= '\u005F' ? Graphics[c - 0x5F] : c;
            }
            int k = SetIndex(set);
            int at = SetPositions.IndexOf(c);
            if (k < 0 || at < 0 || SetChars[k].Length != 12 || SetChars[k][at] == '\0') {
                return c;
            }
            return SetChars[k][at];
        }

        string _emu = "vt100";
        /// <summary>The screen rows (Height of them, Width cells each).</summary>
        public TermRow[] Rows { get; set; }
        /// <summary>Rows that scrolled off the top of the main screen, oldest first.</summary>
        public readonly List<TermRow> Scrollback = new List<TermRow>();
        /// <summary>Rows that left the front of Scrollback so far; a row's index plus this stays the same while it is kept.</summary>
        public long DroppedRows { get; private set; }
        /// <summary>The most rows Scrollback keeps.</summary>
        public int MaxScrollback { get; set; } = 2000;
        /// <summary>Columns.</summary>
        public int Width { get; private set; }
        /// <summary>Rows.</summary>
        public int Height { get; private set; }
        /// <summary>The cursor column (0-based).</summary>
        public int CursorX { get; set; }
        /// <summary>The cursor row (0-based).</summary>
        public int CursorY { get; set; }
        /// <summary>The host showed the cursor (DECTCEM, xterm).</summary>
        public bool CursorVisible { get; set; } = true;
        /// <summary>The window title the host set (OSC 0 or 2, xterm).</summary>
        public string Title { get; set; } = "";
        /// <summary>Answers to the host (DA, DSR, VT52 identify, ENQ answerback): the window sends and empties it.</summary>
        public readonly StringBuilder Reply = new StringBuilder();
        /// <summary>The answerback message ENQ sends.</summary>
        public string Answerback { get; set; } = "";
        /// <summary>A received LF also returns to the first column (as LNM does).</summary>
        public bool AutoCr { get; set; }
        /// <summary>Wrap at the right margin (DECAWM).</summary>
        public bool AutoWrap { get; set; } = true;
        /// <summary>Cursor keys send application codes (DECCKM).</summary>
        public bool AppCursor { get; set; }
        /// <summary>Line feed / new line mode (LNM): LF returns too, Return sends CR LF.</summary>
        public bool NewLineMode { get; set; }
        /// <summary>The bell rang since the window last looked (it resets it).</summary>
        public bool Bell { get; set; }
        /// <summary>A VT100 switched into its VT52 mode (DECANM reset); ESC &lt; leaves it.</summary>
        public bool Vt52Mode { get; set; }
        /// <summary>F1-F12 go to the host (F1-F4 as PF1-PF4, ESC O P..S; F5-F12 as ESC [ 15 ~ .. 24 ~ in ansi and xterm); off: they stay with the program.</summary>
        public bool FunctionKeys { get; set; } = true;
        /// <summary>xterm mouse tracking the host asked for: 0 off, 9 (X10), 1000 (press and release), 1002 (and drag), 1003 (all motion).</summary>
        public int MouseMode { get; set; }
        /// <summary>Mouse reports in the SGR form (mode 1006) instead of the X10 bytes.</summary>
        public bool SgrMouse { get; set; }
        /// <summary>Pasted text is framed by ESC [ 200 ~ and ESC [ 201 ~ (mode 2004).</summary>
        public bool BracketedPaste { get; set; }
        /// <summary>Rows changed since the window last drew (it resets it).</summary>
        public bool Dirty { get; set; } = true;

        int _top, _bottom;                      // scroll region (inclusive rows)
        bool _origin;                           // DECOM: rows count from the region
        bool _insert;                           // IRM
        bool _wrapNext;                         // the last column was written: the next character wraps first
        int _fg = -1, _bg = -1;
        byte _st;
        bool[] _tabs;
        char _g0Set = 'B', _g1Set = 'B';
        bool _shiftOut;
        char _last;                             // the last printed character (REP)
        int _savedX, _savedY, _savedFg = -1, _savedBg = -1;
        byte _savedSt;
        char _savedG0 = 'B', _savedG1 = 'B';
        bool _savedShift, _savedOrigin;
        TermRow[] _mainRows;                    // the main screen while the alternate one shows (xterm)
        int _mainX, _mainY;

        /// <summary>Where the parser stands: between sequences or inside one.</summary>
        enum Parser {
            Text,
            Escape,
            Csi,
            Osc,
            Intermediate,               // ESC with an intermediate: the final character follows
            Vt52Row,                    // VT52 ESC Y: the row follows
            Vt52Column,
            SkippedString,              // DCS, PM, APC: up to ST
            StringEscape                // ESC inside an OSC or a skipped string
        }

        Parser _state;
        readonly StringBuilder _seq = new StringBuilder();
        char _inter;
        int _vt52Row;

        /// <summary>An emulator of a size.</summary>
        public TermEmulator(int width, int height) {
            Width = Math.Max(2, width);
            Height = Math.Max(1, height);
            Rows = new TermRow[Height];
            for (int i = 0; i < Height; i++) {
                Rows[i] = new TermRow(Width);
            }
            Reset();
        }

        /// <summary>The emulation (one of Emulations); setting it resets the modes, not the screen.</summary>
        public string Emulation {
            get { return _emu; }
            set {
                _emu = Array.IndexOf(Emulations, value) >= 0 ? value : "vt100";
                Vt52Mode = false;
                _state = Parser.Text;
            }
        }

        /// <summary>True for the emulations that interpret ANSI control sequences.</summary>
        bool Ansi {
            get { return (_emu == "vt100" || _emu == "ansi" || _emu == "xterm") && !Vt52Mode; }
        }

        /// <summary>True for the emulations with colours.</summary>
        bool Colors {
            get { return _emu == "ansi" || _emu == "xterm"; }
        }

        /// <summary>Hard reset (RIS): modes, tabs, character sets, region; the screen is cleared.</summary>
        public void Reset() {
            _top = 0;
            _bottom = Height - 1;
            _origin = false;
            _insert = false;
            _wrapNext = false;
            AutoWrap = true;
            AppCursor = false;
            NewLineMode = false;
            CursorVisible = true;
            Vt52Mode = false;
            MouseMode = 0;
            SgrMouse = false;
            BracketedPaste = false;
            _fg = -1;
            _bg = -1;
            _st = 0;
            _g0Set = G0;
            _g1Set = G1;
            _shiftOut = false;
            _last = '\0';
            _state = Parser.Text;
            ResetTabs();
            for (int i = 0; i < Height; i++) {
                Rows[i].Clear(0, Width, -1, -1);
            }
            CursorX = 0;
            CursorY = 0;
            Dirty = true;
        }

        /// <summary>A tab stop every 8 columns.</summary>
        void ResetTabs() {
            _tabs = new bool[Width];
            for (int i = 8; i < Width; i += 8) {
                _tabs[i] = true;
            }
        }

        /// <summary>A new size: rows keep their text (cut or padded); rows that no longer fit go to the scrollback.</summary>
        public void Resize(int width, int height) {
            width = Math.Max(2, width);
            height = Math.Max(1, height);
            if (width == Width && height == Height) {
                return;
            }
            int drop = Math.Max(0, CursorY - (height - 1));
            TermRow[] rows = new TermRow[height];
            for (int i = 0; i < height; i++) {
                int from = i + drop;
                rows[i] = from < Height ? Rows[from].Resized(width) : new TermRow(width);
            }
            if (_mainRows == null) {
                for (int i = 0; i < drop; i++) {
                    PushScrollback(Rows[i]);
                }
            } else {
                _mainRows = ResizeRows(_mainRows, width, height);
            }
            Rows = rows;
            Width = width;
            Height = height;
            CursorY -= drop;
            CursorX = Math.Min(CursorX, Width - 1);
            CursorY = Math.Max(0, Math.Min(CursorY, Height - 1));
            _top = 0;
            _bottom = Height - 1;
            _wrapNext = false;
            ResetTabs();
            Dirty = true;
        }

        /// <summary>Rows in another size (top rows kept).</summary>
        static TermRow[] ResizeRows(TermRow[] old, int width, int height) {
            TermRow[] r = new TermRow[height];
            for (int i = 0; i < height; i++) {
                r[i] = i < old.Length ? old[i].Resized(width) : new TermRow(width);
            }
            return r;
        }

        /// <summary>Adds a row to the scrollback, dropping the oldest beyond MaxScrollback.</summary>
        TermRow PushScrollback(TermRow r) {
            TermRow stored = r.Trimmed();
            Scrollback.Add(stored);
            if (Scrollback.Count > MaxScrollback) {
                DroppedRows += Scrollback.Count - MaxScrollback;
                Scrollback.RemoveRange(0, Scrollback.Count - MaxScrollback);
            }
            return stored;
        }

        /// <summary>The text of the screen, one line per row (tests, copy).</summary>
        public string ScreenText() {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Height; i++) {
                sb.Append(Rows[i].ToString());
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Interprets received characters.</summary>
        public void Feed(string text) {
            for (int i = 0; i < text.Length; i++) {
                Feed(text[i]);
            }
        }

        /// <summary>Interprets one received character.</summary>
        public void Feed(char c) {
            Dirty = true;
            if (_emu == "tty") {
                if (c >= ' ' && c != '\u007F') {
                    Print(c);
                } else {
                    Control(c);
                }
                return;
            }
            switch (_state) {
                case Parser.Text:
                    if (c == '\u001B') {
                        _state = Parser.Escape;
                        _seq.Clear();
                        _inter = '\0';
                    } else if (c < ' ' || c == '\u007F') {
                        Control(c);
                    } else if (c >= '\u0080' && c <= '\u009F') {
                        // C1 controls: not interpreted, not shown
                    } else {
                        Print(c);
                    }
                    return;
                case Parser.Escape:
                    Escape(c);
                    return;
                case Parser.Csi:
                    if (c == '\u0018' || c == '\u001A') {
                        _state = Parser.Text;             // CAN and SUB end a sequence without carrying it out
                        return;
                    }
                    if (c == '\u001B') {
                        _state = Parser.Escape;
                        _seq.Clear();
                        return;
                    }
                    if (c < ' ') {
                        Control(c);             // controls inside a sequence act at once
                        return;
                    }
                    if (c >= '@' && c <= '~') {
                        _state = Parser.Text;
                        Csi(c);
                        return;
                    }
                    _seq.Append(c);
                    if (_seq.Length > 64) {
                        _state = Parser.Text;
                    }
                    return;
                case Parser.Osc:
                    if (c == '\u0007') {
                        Osc();
                        _state = Parser.Text;
                    } else if (c == '\u001B') {
                        _state = Parser.StringEscape;
                    } else if (_seq.Length < 512) {
                        _seq.Append(c);
                    }
                    return;
                case Parser.Intermediate:
                    EscInter(_inter, c);
                    _state = Parser.Text;
                    return;
                case Parser.Vt52Row:
                    _vt52Row = c - 32;
                    _state = Parser.Vt52Column;
                    return;
                case Parser.Vt52Column:
                    CursorY = Math.Max(0, Math.Min(Height - 1, _vt52Row));
                    CursorX = Math.Max(0, Math.Min(Width - 1, c - 32));
                    _wrapNext = false;
                    _state = Parser.Text;
                    return;
                case Parser.SkippedString:
                    if (c == '\u001B') {
                        _state = Parser.StringEscape;
                    } else if (c == '\u0007') {
                        _state = Parser.Text;
                    }
                    return;
                case Parser.StringEscape:
                    if (_seq.Length > 0 || c == '\\') {
                        Osc();
                    }
                    _state = c == '\\' ? Parser.Text : Parser.Escape;
                    if (_state == Parser.Escape) {
                        _seq.Clear();
                        Escape(c);
                    }
                    return;
            }
        }

        /// <summary>A control character (VT100 User Guide table 3-10).</summary>
        void Control(char c) {
            switch (c) {
                case '\u0005':
                    if (_emu != "tty") {
                        Reply.Append(Answerback);
                    }
                    break;
                case '\u0007':
                    Bell = true;
                    break;
                case '\b':
                    if (CursorX > 0) {
                        CursorX--;
                    }
                    _wrapNext = false;
                    break;
                case '\t':
                    Tab(1);
                    break;
                case '\n':
                case '\u000B':
                case '\u000C':
                    LineFeed();
                    if (NewLineMode || AutoCr) {
                        CursorX = 0;
                    }
                    break;
                case '\r':
                    CursorX = 0;
                    _wrapNext = false;
                    break;
                case '\u000E':
                    _shiftOut = true;
                    break;
                case '\u000F':
                    _shiftOut = false;
                    break;
                case '\u0018':
                case '\u001A':
                    _state = Parser.Text;
                    break;
            }
        }

        /// <summary>Moves to the next (or previous, n below 0) tab stop.</summary>
        void Tab(int n) {
            _wrapNext = false;
            while (n > 0) {
                int x = CursorX + 1;
                while (x < Width - 1 && !_tabs[x]) {
                    x++;
                }
                CursorX = Math.Min(Width - 1, x);
                n--;
            }
            while (n < 0) {
                int x = CursorX - 1;
                while (x > 0 && !_tabs[x]) {
                    x--;
                }
                CursorX = Math.Max(0, x);
                n++;
            }
        }

        /// <summary>Writes a printable character at the cursor and moves on (wrapping when DECAWM is on).</summary>
        void Print(char c) {
            _last = c;
            c = MapSet(_shiftOut ? _g1Set : _g0Set, c);
            if (_wrapNext) {
                _wrapNext = false;
                if (AutoWrap) {
                    CursorX = 0;
                    LineFeed();
                }
            }
            TermRow r = Rows[CursorY];
            if (_insert) {
                Array.Copy(r.Ch, CursorX, r.Ch, CursorX + 1, Width - CursorX - 1);
                Array.Copy(r.Fg, CursorX, r.Fg, CursorX + 1, Width - CursorX - 1);
                Array.Copy(r.Bg, CursorX, r.Bg, CursorX + 1, Width - CursorX - 1);
                Array.Copy(r.St, CursorX, r.St, CursorX + 1, Width - CursorX - 1);
            }
            r.Ch[CursorX] = c;
            r.Fg[CursorX] = _fg;
            r.Bg[CursorX] = _bg;
            r.St[CursorX] = _st;
            if (CursorX < Width - 1) {
                CursorX++;
            } else {
                _wrapNext = true;
            }
        }

        /// <summary>Down one row, scrolling the region at its bottom (IND).</summary>
        void LineFeed() {
            _wrapNext = false;
            if (CursorY == _bottom) {
                ScrollUp(_top, _bottom, 1);
            } else if (CursorY < Height - 1) {
                CursorY++;
            }
        }

        /// <summary>Up one row, scrolling the region down at its top (RI).</summary>
        void ReverseLineFeed() {
            _wrapNext = false;
            if (CursorY == _top) {
                ScrollDown(_top, _bottom, 1);
            } else if (CursorY > 0) {
                CursorY--;
            }
        }

        /// <summary>Scrolls rows top..bottom up by n (rows leaving the top of the main screen go to the scrollback).</summary>
        void ScrollUp(int top, int bottom, int n) {
            ScrollUp(top, bottom, n, true);
        }

        /// <summary>Scrolls rows top..bottom up by n; keep: rows leaving the top of the main screen go to the scrollback.</summary>
        void ScrollUp(int top, int bottom, int n, bool keep) {
            n = Math.Min(n, bottom - top + 1);
            for (int k = 0; k < n; k++) {
                TermRow gone = Rows[top];
                // the row that leaves becomes the new bottom row, unless the scrollback keeps that very object
                bool kept = keep && top == 0 && _mainRows == null && PushScrollback(gone) == gone;
                for (int i = top; i < bottom; i++) {
                    Rows[i] = Rows[i + 1];
                }
                TermRow fresh = !kept && gone.Ch.Length == Width ? gone : new TermRow(Width);
                fresh.Clear(0, Width, -1, _bg);
                Rows[bottom] = fresh;
            }
        }

        /// <summary>Scrolls rows top..bottom down by n.</summary>
        void ScrollDown(int top, int bottom, int n) {
            n = Math.Min(n, bottom - top + 1);
            for (int k = 0; k < n; k++) {
                for (int i = bottom; i > top; i--) {
                    Rows[i] = Rows[i - 1];
                }
                TermRow fresh = new TermRow(Width);
                fresh.Clear(0, Width, -1, _bg);
                Rows[top] = fresh;
            }
        }

        /// <summary>The character after ESC.</summary>
        void Escape(char c) {
            _state = Parser.Text;
            if (_emu == "vt52" || Vt52Mode) {
                Vt52(c);
                return;
            }
            switch (c) {
                case '[':
                    _state = Parser.Csi;
                    _seq.Clear();
                    return;
                case ']':
                    _state = Parser.Osc;
                    _seq.Clear();
                    return;
                case 'P':
                case '^':
                case '_':
                    _state = Parser.SkippedString;                 // DCS, PM, APC: skipped up to ST
                    _seq.Clear();
                    return;
                case '(':
                case ')':
                case '#':
                case '%':
                    _inter = c;
                    _state = Parser.Intermediate;
                    return;
                case '7':
                    Save();
                    return;
                case '8':
                    Restore();
                    return;
                case 'D':
                    LineFeed();
                    return;
                case 'E':
                    LineFeed();
                    CursorX = 0;
                    return;
                case 'M':
                    ReverseLineFeed();
                    return;
                case 'H':
                    _tabs[CursorX] = true;
                    return;
                case 'Z':
                    Reply.Append("\u001B[?1;2c");
                    return;
                case 'c':
                    Reset();
                    return;
                case '=':
                case '>':
                    return;                     // keypad modes: the window has no keypad
            }
        }

        /// <summary>ESC with an intermediate: character sets, DECALN.</summary>
        void EscInter(char inter, char c) {
            if (inter == '(') {
                _g0Set = HostSets && SetIndex(c) >= 0 ? c : _g0Set;
            } else if (inter == ')') {
                _g1Set = HostSets && SetIndex(c) >= 0 ? c : _g1Set;
            } else if (inter == '#' && c == '8') {
                for (int y = 0; y < Height; y++) {
                    for (int x = 0; x < Width; x++) {
                        Rows[y].Ch[x] = 'E';
                    }
                }
            }
        }

        /// <summary>A VT52 escape sequence (VT100 User Guide, VT52 compatible mode).</summary>
        void Vt52(char c) {
            _wrapNext = false;
            switch (c) {
                case 'A': CursorY = Math.Max(0, CursorY - 1); break;
                case 'B': CursorY = Math.Min(Height - 1, CursorY + 1); break;
                case 'C': CursorX = Math.Min(Width - 1, CursorX + 1); break;
                case 'D': CursorX = Math.Max(0, CursorX - 1); break;
                case 'F': _g0Set = '0'; break;
                case 'G': _g0Set = G0; break;
                case 'H': CursorX = 0; CursorY = 0; break;
                case 'I': ReverseLineFeed(); break;
                case 'J':
                    Rows[CursorY].Clear(CursorX, Width, -1, -1);
                    for (int y = CursorY + 1; y < Height; y++) {
                        Rows[y].Clear(0, Width, -1, -1);
                    }
                    break;
                case 'K': Rows[CursorY].Clear(CursorX, Width, -1, -1); break;
                case 'Y': _state = Parser.Vt52Row; break;
                case 'Z': Reply.Append("\u001B/Z"); break;
                case '<':
                    if (_emu != "vt52") {
                        Vt52Mode = false;
                    }
                    break;
            }
        }

        /// <summary>DECSC: cursor, attributes, character sets, origin mode.</summary>
        void Save() {
            _savedX = CursorX;
            _savedY = CursorY;
            _savedFg = _fg;
            _savedBg = _bg;
            _savedSt = _st;
            _savedG0 = _g0Set;
            _savedG1 = _g1Set;
            _savedShift = _shiftOut;
            _savedOrigin = _origin;
        }

        /// <summary>DECRC.</summary>
        void Restore() {
            CursorX = Math.Min(_savedX, Width - 1);
            CursorY = Math.Min(_savedY, Height - 1);
            _fg = _savedFg;
            _bg = _savedBg;
            _st = _savedSt;
            _g0Set = _savedG0;
            _g1Set = _savedG1;
            _shiftOut = _savedShift;
            _origin = _savedOrigin;
            _wrapNext = false;
        }

        /// <summary>The numbers of a CSI sequence (empty ones are -1).</summary>
        static List<int> Params(string s) {
            List<int> p = new List<int>();
            int v = -1;
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (c >= '0' && c <= '9') {
                    v = Math.Min(99999, (v < 0 ? 0 : v * 10) + (c - '0'));
                } else if (c == ';' || c == ':') {
                    p.Add(v);
                    v = -1;
                }
            }
            p.Add(v);
            return p;
        }

        /// <summary>A parameter with a default for an empty or zero one.</summary>
        static int P(List<int> p, int i, int def) {
            return i < p.Count && p[i] > 0 ? p[i] : def;
        }

        /// <summary>A CSI sequence ending in c.</summary>
        void Csi(char c) {
            if (!Ansi) {
                return;
            }
            string s = _seq.ToString();
            bool priv = s.Length > 0 && s[0] == '?';
            if (s.Length > 0 && (s[0] == '>' || s[0] == '=' || s[0] == '<')) {
                if (c == 'c' && s[0] == '>' && _emu == "xterm") {
                    Reply.Append("\u001B[>0;0;0c");
                }
                return;
            }
            bool xterm = _emu == "xterm";
            bool ansi = _emu == "ansi" || xterm;
            List<int> p = Params(priv ? s.Substring(1) : s);
            int n = P(p, 0, 1);
            int top = _origin ? _top : 0;
            int bottom = _origin ? _bottom : Height - 1;
            if (c != 'm') {
                _wrapNext = false;
            }
            switch (c) {
                case 'A': CursorY = Math.Max(CursorY >= _top ? _top : 0, CursorY - n); return;
                case 'B': CursorY = Math.Min(CursorY <= _bottom ? _bottom : Height - 1, CursorY + n); return;
                case 'C': CursorX = Math.Min(Width - 1, CursorX + n); return;
                case 'D': CursorX = Math.Max(0, CursorX - n); return;
                case 'H':
                case 'f':
                    CursorY = Math.Max(top, Math.Min(bottom, top + P(p, 0, 1) - 1));
                    CursorX = Math.Max(0, Math.Min(Width - 1, P(p, 1, 1) - 1));
                    return;
                case 'J': Erase(p.Count > 0 && p[0] > 0 ? p[0] : 0, true); return;
                case 'K': Erase(p.Count > 0 && p[0] > 0 ? p[0] : 0, false); return;
                case 'm': Sgr(p); return;
                case 'r':
                    int t = P(p, 0, 1) - 1;
                    int b = Math.Min(P(p, 1, Height), Height) - 1;      // beyond the last row: the last row (xterm)
                    if (t < b) {
                        _top = t;
                        _bottom = b;
                        CursorX = 0;
                        CursorY = _origin ? _top : 0;
                    }
                    return;
                case 'h':
                case 'l':
                    for (int i = 0; i < p.Count; i++) {
                        Mode(p[i], priv, c == 'h');
                    }
                    return;
                case 'n':
                    if (p[0] == 5) {
                        Reply.Append("\u001B[0n");
                    } else if (p[0] == 6) {
                        Reply.Append("\u001B[" + (CursorY - top + 1) + ";" + (CursorX + 1) + "R");
                    }
                    return;
                case 'c':
                    if (p[0] <= 0) {
                        Reply.Append("\u001B[?1;2c");
                    }
                    return;
                case 'g':
                    if (p[0] <= 0) {
                        _tabs[CursorX] = false;
                    } else if (p[0] == 3) {
                        _tabs = new bool[Width];
                    }
                    return;
                case 'L':
                    if (CursorY >= _top && CursorY <= _bottom) {
                        ScrollDown(CursorY, _bottom, n);
                        CursorX = 0;
                    }
                    return;
                case 'M':
                    if (CursorY >= _top && CursorY <= _bottom) {
                        ScrollUp(CursorY, _bottom, n, false);     // deleted rows do not go to the scrollback
                        CursorX = 0;
                    }
                    return;
                case 'P':
                    DeleteChars(n);
                    return;
                case '@':
                    InsertChars(n);
                    return;
                case 'x':
                    if (p[0] <= 1) {
                        Reply.Append("\u001B[" + (p[0] <= 0 ? 2 : 3) + ";1;1;112;112;1;0x");
                    }
                    return;
            }
            if (ansi) {
                switch (c) {
                    case 's': Save(); return;
                    case 'u': Restore(); return;
                    case 'E': CursorY = Math.Min(bottom, CursorY + n); CursorX = 0; return;
                    case 'F': CursorY = Math.Max(top, CursorY - n); CursorX = 0; return;
                    case 'G':
                    case '`':
                        CursorX = Math.Max(0, Math.Min(Width - 1, n - 1));
                        return;
                    case 'd': CursorY = Math.Max(top, Math.Min(bottom, top + n - 1)); return;
                    case 'Z': Tab(-n); return;
                    case 'I': Tab(n); return;
                }
            }
            if (xterm) {
                switch (c) {
                    case 'S': ScrollUp(_top, _bottom, n); return;
                    case 'T': ScrollDown(_top, _bottom, n); return;
                    case 'X': Rows[CursorY].Clear(CursorX, n, -1, _bg); return;
                    case 'b':
                        // REP (terminfo "rep" of xterm): the last printed character again
                        for (int i = 0; _last != '\0' && i < Math.Min(n, Width * Height); i++) {
                            Print(_last);
                        }
                        return;
                }
            }
        }

        /// <summary>ED (screen) or EL (line): 0 from the cursor, 1 up to it, 2 all (3: xterm, also the scrollback).</summary>
        void Erase(int how, bool screen) {
            TermRow r = Rows[CursorY];
            if (how == 0) {
                r.Clear(CursorX, Width, -1, _bg);
            } else if (how == 1) {
                r.Clear(0, CursorX + 1, -1, _bg);
            } else {
                r.Clear(0, Width, -1, _bg);
            }
            if (!screen) {
                return;
            }
            int from = how == 0 ? CursorY + 1 : 0;
            int to = how == 1 ? CursorY : Height;
            for (int y = from; y < to; y++) {
                if (y != CursorY) {
                    Rows[y].Clear(0, Width, -1, _bg);
                }
            }
            if (how == 3 && _emu == "xterm") {
                DroppedRows += Scrollback.Count;
                Scrollback.Clear();
            }
        }

        /// <summary>DCH: deletes n characters at the cursor; the rest of the row moves left.</summary>
        void DeleteChars(int n) {
            TermRow r = Rows[CursorY];
            n = Math.Min(n, Width - CursorX);
            int rest = Width - CursorX - n;
            Array.Copy(r.Ch, CursorX + n, r.Ch, CursorX, rest);
            Array.Copy(r.Fg, CursorX + n, r.Fg, CursorX, rest);
            Array.Copy(r.Bg, CursorX + n, r.Bg, CursorX, rest);
            Array.Copy(r.St, CursorX + n, r.St, CursorX, rest);
            r.Clear(Width - n, n, -1, _bg);
        }

        /// <summary>ICH: inserts n blanks at the cursor; the rest of the row moves right.</summary>
        void InsertChars(int n) {
            TermRow r = Rows[CursorY];
            n = Math.Min(n, Width - CursorX);
            int rest = Width - CursorX - n;
            Array.Copy(r.Ch, CursorX, r.Ch, CursorX + n, rest);
            Array.Copy(r.Fg, CursorX, r.Fg, CursorX + n, rest);
            Array.Copy(r.Bg, CursorX, r.Bg, CursorX + n, rest);
            Array.Copy(r.St, CursorX, r.St, CursorX + n, rest);
            r.Clear(CursorX, n, -1, _bg);
        }

        /// <summary>SM/RM and DECSET/DECRST.</summary>
        void Mode(int m, bool priv, bool on) {
            if (!priv) {
                if (m == 4) {
                    _insert = on;
                } else if (m == 20) {
                    NewLineMode = on;
                }
                return;
            }
            switch (m) {
                case 1: AppCursor = on; break;
                case 2:
                    if (!on && _emu == "vt100") {
                        Vt52Mode = true;        // DECANM reset: the VT100 acts as a VT52 until ESC <
                    }
                    break;
                case 6:
                    _origin = on;
                    CursorX = 0;
                    CursorY = on ? _top : 0;
                    break;
                case 7: AutoWrap = on; break;
                case 25: CursorVisible = on; break;
                case 9:
                case 1000:
                case 1002:
                case 1003:
                    if (_emu == "xterm") {
                        MouseMode = on ? m : 0;
                    }
                    break;
                case 1006: SgrMouse = on && _emu == "xterm"; break;
                case 2004: BracketedPaste = on && _emu == "xterm"; break;
                case 47:
                case 1047:
                case 1049:
                    if (_emu == "xterm") {
                        AltScreen(on, m == 1049);
                    }
                    break;
            }
        }

        /// <summary>xterm's alternate screen: on saves the main rows and clears; off brings them back.</summary>
        void AltScreen(bool on, bool cursor) {
            if (on && _mainRows == null) {
                if (cursor) {
                    _mainX = CursorX;
                    _mainY = CursorY;
                }
                _mainRows = Rows;
                Rows = new TermRow[Height];
                for (int i = 0; i < Height; i++) {
                    Rows[i] = new TermRow(Width);
                }
            } else if (!on && _mainRows != null) {
                Rows = _mainRows.Length == Height ? _mainRows : ResizeRows(_mainRows, Width, Height);
                _mainRows = null;
                if (cursor) {
                    CursorX = Math.Min(_mainX, Width - 1);
                    CursorY = Math.Min(_mainY, Height - 1);
                }
            }
        }

        /// <summary>SGR: styles; colours in the ansi and xterm emulations (256 and RGB in xterm).</summary>
        void Sgr(List<int> p) {
            for (int i = 0; i < p.Count; i++) {
                int v = Math.Max(0, p[i]);
                if (v == 0) {
                    _st = 0;
                    _fg = -1;
                    _bg = -1;
                } else if (v == 1) {
                    _st |= Bold;
                } else if (v == 2) {
                    _st |= Dim;
                } else if (v == 4) {
                    _st |= Underline;
                } else if (v == 5) {
                    _st |= Blink;
                } else if (v == 7) {
                    _st |= Reverse;
                } else if (v == 22) {
                    _st = (byte)(_st & ~(Bold | Dim));
                } else if (v == 24) {
                    _st = (byte)(_st & ~Underline);
                } else if (v == 25) {
                    _st = (byte)(_st & ~Blink);
                } else if (v == 27) {
                    _st = (byte)(_st & ~Reverse);
                } else if (!Colors) {
                    continue;
                } else if (v >= 30 && v <= 37) {
                    _fg = v - 30;
                } else if (v == 39) {
                    _fg = -1;
                } else if (v >= 40 && v <= 47) {
                    _bg = v - 40;
                } else if (v == 49) {
                    _bg = -1;
                } else if (v >= 90 && v <= 97) {
                    _fg = v - 90 + 8;
                } else if (v >= 100 && v <= 107) {
                    _bg = v - 100 + 8;
                } else if ((v == 38 || v == 48) && _emu == "xterm" && i + 1 < p.Count) {
                    int col = -1;
                    if (p[i + 1] == 5 && i + 2 < p.Count) {
                        col = Math.Max(0, Math.Min(255, p[i + 2]));
                        i += 2;
                    } else if (p[i + 1] == 2 && i + 4 < p.Count) {
                        col = 0x1000000 | (Math.Max(0, Math.Min(255, p[i + 2])) << 16) | (Math.Max(0, Math.Min(255, p[i + 3])) << 8) | Math.Max(0, Math.Min(255, p[i + 4]));
                        i += 4;
                    } else {
                        i = p.Count;
                    }
                    if (v == 38) {
                        _fg = col;
                    } else {
                        _bg = col;
                    }
                }
            }
        }

        /// <summary>An OSC string: 0 and 2 set the title (xterm).</summary>
        void Osc() {
            string s = _seq.ToString();
            _seq.Clear();
            if (_emu != "xterm") {
                return;
            }
            int semi = s.IndexOf(';');
            if (semi > 0 && (s.Substring(0, semi) == "0" || s.Substring(0, semi) == "2")) {
                Title = s.Substring(semi + 1);
            }
        }

        /// <summary>
        /// A mouse report for the host (null when it asked for none of this kind): button 0-2 (3 release in X10 form,
        /// 64/65 wheel), col and row 0-based, kind of event; SGR or X10 form as the host chose.
        /// </summary>
        public string MouseReport(int button, int col, int row, MouseKind kind, bool shift, bool alt, bool ctrl) {
            if (MouseMode == 0) {
                return null;
            }
            if (kind == MouseKind.Move && MouseMode != 1003) {
                return null;
            }
            if (kind == MouseKind.Drag && MouseMode < 1002) {
                return null;
            }
            if (kind == MouseKind.Release && MouseMode == 9) {
                return null;
            }
            int b = button;
            if (kind == MouseKind.WheelUp) {
                b = 64;
            } else if (kind == MouseKind.WheelDown) {
                b = 65;
            } else if (kind == MouseKind.Drag || kind == MouseKind.Move) {
                b = (kind == MouseKind.Move ? 3 : button) + 32;
            }
            if (MouseMode != 9) {
                b |= (shift ? 4 : 0) | (alt ? 8 : 0) | (ctrl ? 16 : 0);
            }
            if (SgrMouse) {
                return "\u001B[<" + b + ";" + (col + 1) + ";" + (row + 1) + (kind == MouseKind.Release ? "m" : "M");
            }
            if (kind == MouseKind.Release) {
                b = 3 | (b & ~3 & ~32);
            }
            if (col > 222 || row > 222) {
                return null;                    // the X10 form ends at column 223
            }
            return "\u001B[M" + (char)(32 + b) + (char)(33 + col) + (char)(33 + row);
        }

        /// <summary>
        /// What a key sends to the host in this emulation and its modes (null: the key sends nothing); backspaceDel picks
        /// DEL (0x7F) or BS for Backspace, newLine what Return sends (CR LF in line feed / new line mode).
        /// </summary>
        public string KeyText(KeyEvent e, bool backspaceDel, string newLine) {
            bool vt52 = _emu == "vt52" || Vt52Mode;
            bool app = AppCursor && !vt52 && _emu != "tty";
            string pre = vt52 ? "\u001B" : app ? "\u001BO" : "\u001B[";
            bool ext = _emu == "ansi" || _emu == "xterm";
            switch (e.Code) {
                case KeyCode.Enter: return NewLineMode ? "\r\n" : newLine;
                case KeyCode.Tab: return e.Shift && ext ? "\u001B[Z" : "\t";
                case KeyCode.Backspace: return backspaceDel ? "\u007F" : "\b";
                case KeyCode.Esc: return "\u001B";
                case KeyCode.Up: return _emu == "tty" ? null : pre + "A";
                case KeyCode.Down: return _emu == "tty" ? null : pre + "B";
                case KeyCode.Right: return _emu == "tty" ? null : pre + "C";
                case KeyCode.Left: return _emu == "tty" ? null : pre + "D";
                case KeyCode.Home: return ext ? (app ? "\u001BOH" : "\u001B[H") : null;
                case KeyCode.End: return ext ? (app ? "\u001BOF" : "\u001B[F") : null;
                case KeyCode.Ins: return ext ? "\u001B[2~" : null;
                case KeyCode.Del: return ext ? "\u001B[3~" : "\u007F";
                case KeyCode.PgUp: return ext ? "\u001B[5~" : null;
                case KeyCode.PgDn: return ext ? "\u001B[6~" : null;
            }
            if (e.Code >= KeyCode.F1 && e.Code <= KeyCode.F12) {
                int f = e.Code - KeyCode.F1;
                if (!FunctionKeys || e.Ctrl || e.Alt || e.Shift || _emu == "tty") {
                    return null;
                }
                if (f < 4) {
                    return (vt52 ? "\u001B" : "\u001BO") + (char)('P' + f);     // PF1-PF4
                }
                if (!ext) {
                    return null;
                }
                int[] codes = { 15, 17, 18, 19, 20, 21, 23, 24 };
                return "\u001B[" + codes[f - 4] + "~";
            }
            if (e.Code != KeyCode.Char) {
                return null;
            }
            char c = e.Ch;
            if (e.Ctrl && !e.Alt) {
                char u = char.ToUpperInvariant(c);
                if (u >= '@' && u <= '_') {
                    return ((char)(u - '@')).ToString();
                }
                if (c == ' ') {
                    return "\0";
                }
                return null;
            }
            if (e.Alt) {
                return null;
            }
            return c.ToString();
        }
    }
}
