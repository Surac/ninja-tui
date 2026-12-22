// The screen of a program that runs inside the host program (a child process, a simulated machine's console): its output (UTF-8 bytes from
// another thread) becomes lines with a cursor (line feed, carriage return, backspace, tab; escape sequences are
// left out; a line wraps at the pane's width), and the keys typed while the pane has the focus go to the program one by one, without echo (the
// program echoes itself): Enter as a line feed, Backspace, Tab, Esc, Ctrl+letters as control codes, arrows as VT
// sequences. Ctrl+C calls Interrupt. PgUp/PgDn and the wheel scroll back.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>A pane that shows a program's console and sends it the keys.</summary>
    public sealed class ProgramView : TextView {
        /// <summary>a key for the program (a byte)</summary>
        public Action<int> KeyInput;
        /// <summary>Ctrl+C</summary>
        public Action Interrupt;
        /// <summary>the program runs: keys go to it</summary>
        public bool Running;
        /// <summary>Most output lines kept; older ones are dropped.</summary>
        public static int MaxLines = 5000;
        readonly List<string> _lines = new List<string>();
        readonly StringBuilder _cur = new StringBuilder();
        int _col;
        volatile int _columns = 80;         // a line wraps here, like a terminal (the pane's width as last drawn)
        int _esc;                           // 0 none, 1 after ESC, 2 inside a CSI, 3 inside an OSC, 4 the charset after ESC ( or ESC )
        readonly Decoder _utf8 = new UTF8Encoding(false).GetDecoder();
        readonly char[] _chars = new char[8192];

        /// <summary>Program pane with a title.</summary>
        public ProgramView(UiApp app, string title) : base(app, title, null) {
            Pick = false;
            Follow = true;
            AutoRefresh = true;
            Site = DockSite.Bottom;
            Source = Snapshot;
            HelpContext = "window:program";
        }

        /// <summary>The lines and the line being written.</summary>
        List<string> Snapshot() {
            lock (_lines) {
                List<string> l = new List<string>(_lines);
                l.Add(_cur.ToString());
                return l;
            }
        }

        /// <summary>Empties the pane.</summary>
        public void Clear() {
            lock (_lines) {
                _lines.Clear();
                _cur.Clear();
                _col = 0;
                _esc = 0;
            }
        }

        /// <summary>Adds a whole line of the IDE's own (a start or end note) after the output.</summary>
        public void Note(string text) {
            lock (_lines) {
                if (_cur.Length > 0) {
                    NewLine();
                }
                _cur.Append(text);
                NewLine();
            }
        }

        /// <summary>Output of the program (any thread).</summary>
        public void Append(byte[] data, int count) {
            lock (_lines) {
                int off = 0;
                while (off < count) {
                    int n = Math.Min(count - off, 2048);
                    int chars = _utf8.GetChars(data, off, n, _chars, 0, false);
                    for (int i = 0; i < chars; i++) {
                        Put(_chars[i]);
                    }
                    off += n;
                }
            }
        }

        /// <summary>One character at the cursor.</summary>
        void Put(char c) {
            if (_esc == 1) {
                _esc = c == '[' ? 2 : c == ']' ? 3 : c == '(' || c == ')' ? 4 : 0;
                return;
            }
            if (_esc == 2) {
                if ((c >= '@' && c <= '~' && c != '[') || c == '\a') {
                    _esc = 0;               // a CSI ends with its final byte
                }
                return;
            }
            if (_esc == 3) {
                if (c == '\a') {
                    _esc = 0;               // an OSC (a window title) ends with BEL or ESC \ only: its text has letters
                } else if (c == '\x1b') {
                    _esc = 1;
                }
                return;
            }
            if (_esc == 4) {
                _esc = 0;
                return;
            }
            switch (c) {
                case '\x1b': _esc = 1; return;
                case '\n': NewLine(); return;
                case '\r': _col = 0; return;
                case '\b': if (_col > 0) { _col--; } return;
                case '\a': return;
                case '\t':
                    do {
                        PutChar(' ');
                    } while (_col % 8 != 0);
                    return;
            }
            if (c < ' ') {
                return;
            }
            PutChar(c);
        }

        /// <summary>A printable character at the cursor (overwrites).</summary>
        void PutChar(char c) {
            if (_col >= _columns) {
                NewLine();
            }
            while (_cur.Length < _col) {
                _cur.Append(' ');
            }
            if (_col < _cur.Length) {
                _cur[_col] = c;
            } else {
                _cur.Append(c);
            }
            _col++;
        }

        /// <summary>Ends the current line.</summary>
        void NewLine() {
            _lines.Add(_cur.ToString());
            _cur.Clear();
            _col = 0;
            while (_lines.Count > Math.Max(100, MaxLines)) {
                _lines.RemoveAt(0);
            }
        }

        /// <summary>Draws the lines and, while the program runs and the pane is active, the cursor.</summary>
        public override void DrawContent(Screen s) {
            _columns = Math.Max(20, Inner.W - 3);
            base.DrawContent(s);
            if (Running && Active && Follow) {
                Rect r = Inner;
                int row = Lines.Count - 1 - Top;
                int col;
                lock (_lines) {
                    col = _col;
                }
                if (row >= 0 && row < r.H && col + 1 < r.W) {
                    s.CursorX = r.X + 1 + col;
                    s.CursorY = r.Y + row;
                }
            }
        }

        /// <summary>Sends a key to the program; false when it is not one.</summary>
        bool Send(KeyEvent e) {
            if (KeyInput == null) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Enter: KeyInput(10); return true;
                case KeyCode.Backspace: KeyInput(8); return true;
                case KeyCode.Tab: KeyInput(9); return true;
                case KeyCode.Esc: KeyInput(27); return true;
                case KeyCode.Up: SendText("\x1b[A"); return true;
                case KeyCode.Down: SendText("\x1b[B"); return true;
                case KeyCode.Right: SendText("\x1b[C"); return true;
                case KeyCode.Left: SendText("\x1b[D"); return true;
                case KeyCode.Del: KeyInput(127); return true;
            }
            if (e.Code == KeyCode.Char) {
                if (e.Ctrl && !e.Alt) {
                    char u = char.ToUpperInvariant(e.Ch);
                    if (u >= 'A' && u <= 'Z') {
                        KeyInput(u - 'A' + 1);
                        return true;
                    }
                    return false;
                }
                if (e.Alt) {
                    return false;
                }
                SendText(e.Ch.ToString());
                return true;
            }
            return false;
        }

        /// <summary>Sends the UTF-8 bytes of a text.</summary>
        void SendText(string t) {
            byte[] b = Encoding.UTF8.GetBytes(t);
            for (int i = 0; i < b.Length; i++) {
                KeyInput(b[i]);
            }
        }

        /// <summary>While the program runs: Ctrl+C interrupts, PgUp/PgDn scroll, the other keys go to the program.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) {
                Follow = e.Code == KeyCode.PgDn && Top >= Math.Max(0, Lines.Count - Inner.H);
                return base.OnKey(e);
            }
            if (Running) {
                if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'c' || e.Ch == 'C')) {
                    if (Interrupt != null) {
                        Interrupt();
                    }
                    return true;
                }
                Follow = true;
                return Send(e);
            }
            return base.OnKey(e);
        }

        /// <summary>Footer keys of the pane.</summary>
        public override List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~F1~ Help", "help.context"));
            if (Running) {
                k.Add(new StatusItem("~Ctrl+C~ Break", "program.interrupt"));
            }
            k.Add(new StatusItem("~PgUp~ Scroll back", "key:PgUp"));
            return k;
        }
    }
}
