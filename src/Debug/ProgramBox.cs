// The screen of a program that runs inside the host program (a child process, a simulated machine's console) as a control:
// its output (UTF-8 bytes from another thread) becomes lines with a cursor (line feed, carriage return, backspace, tab;
// escape sequences are left out; a line wraps at the box's width), and the keys typed while it has the focus go to the
// program one by one, without echo (the program echoes itself): Enter as a line feed, Backspace, Tab, Esc, Ctrl+letters as
// control codes, arrows as VT sequences. Ctrl+C calls Interrupt. PgUp/PgDn and the wheel scroll back.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>A program's console in a control: output lines and the keys typed to the program.</summary>
    public sealed class ProgramBox : Control {

        /// <summary>A key for the program (a byte)</summary>
        public Action<int> ToProgram { get; set; }
        /// <summary>Ctrl+C</summary>
        public Action Interrupt { get; set; }
        /// <summary>The program runs: keys go to it</summary>
        public bool Running { get; set; }
        /// <summary>Most output lines kept; older ones are dropped.</summary>
        public static int MaxLines = 5000;
        /// <summary>The text box that shows the lines.</summary>
        public readonly LineList Output;
        readonly List<string> _lines = new List<string>();
        readonly StringBuilder _cur = new StringBuilder();
        int _col;
        volatile int _columns = 80;         // a line wraps here, like a terminal (the pane's width as last drawn)
        /// <summary>Where the output stands: in text or inside an escape sequence, which is left out.</summary>
        enum Sequence {
            None,
            Escape,
            Csi,
            Osc,
            Charset                             // the character after ESC ( or ESC )
        }

        Sequence _esc;
        readonly Decoder _utf8 = new UTF8Encoding(false).GetDecoder();
        readonly char[] _chars = new char[8192];

        /// <summary>The console in a text box (made by the host, or a new one).</summary>
        public ProgramBox(UiApp app, LineList output) {
            App = app;
            Output = output;
            Output.Pick = false;
            Output.Follow = true;
            Output.AutoRefresh = true;
            Output.Source = Snapshot;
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
                _esc = Sequence.None;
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
            switch (_esc) {
                case Sequence.Escape:
                    _esc = c == '[' ? Sequence.Csi : c == ']' ? Sequence.Osc : c == '(' || c == ')' ? Sequence.Charset : Sequence.None;
                    return;
                case Sequence.Csi:
                    if ((c >= '@' && c <= '~' && c != '[') || c == '\a') {
                        _esc = Sequence.None;   // a CSI ends with its final byte
                    }
                    return;
                case Sequence.Osc:
                    if (c == '\a') {
                        _esc = Sequence.None;   // an OSC (a window title) ends with BEL or ESC \ only: its text has letters
                    } else if (c == '\x1b') {
                        _esc = Sequence.Escape;
                    }
                    return;
                case Sequence.Charset:
                    _esc = Sequence.None;
                    return;
                case Sequence.None:
                    break;
            }
            switch (c) {
                case '\x1b': _esc = Sequence.Escape; return;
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
        public override void Draw(Screen s) {
            _columns = Math.Max(20, Bounds.W - 3);
            Output.Bounds = Bounds;
            Output.DrawState(s);
            if (Running && Focused && Output.Follow) {
                Rect r = Bounds;
                int row = Output.Lines.Count - 1 - Output.FirstLine;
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
            if (ToProgram == null) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Enter: ToProgram(10); return true;
                case KeyCode.Backspace: ToProgram(8); return true;
                case KeyCode.Tab: ToProgram(9); return true;
                case KeyCode.Esc: ToProgram(27); return true;
                case KeyCode.Up: SendText("\x1b[A"); return true;
                case KeyCode.Down: SendText("\x1b[B"); return true;
                case KeyCode.Right: SendText("\x1b[C"); return true;
                case KeyCode.Left: SendText("\x1b[D"); return true;
                case KeyCode.Del: ToProgram(127); return true;
            }
            if (e.Code == KeyCode.Char) {
                if (e.Ctrl && !e.Alt) {
                    char u = char.ToUpperInvariant(e.Ch);
                    if (u >= 'A' && u <= 'Z') {
                        ToProgram(u - 'A' + 1);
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
                ToProgram(b[i]);
            }
        }

        /// <summary>While the program runs: Ctrl+C interrupts, PgUp/PgDn scroll, the other keys go to the program.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) {
                Output.Follow = e.Code == KeyCode.PgDn && Output.FirstLine >= Math.Max(0, Output.Lines.Count - Bounds.H);
                return Output.OnKey(e);
            }
            if (Running) {
                if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'c' || e.Ch == 'C')) {
                    if (Interrupt != null) {
                        Interrupt();
                    }
                    return true;
                }
                Output.Follow = true;
                return Send(e);
            }
            return Output.OnKey(e);
        }

        /// <summary>Footer keys of the pane.</summary>
        public List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~F1~ Help", "help.context"));
            if (Running) {
                k.Add(new StatusItem("~Ctrl+C~ Break", "program.interrupt"));
            }
            k.Add(new StatusItem("~PgUp~ Scroll Back", "key:PgUp"));
            return k;
        }
    
        /// <summary>The wheel and clicks of the lines.</summary>
        public override bool OnMouse(KeyEvent e) {
            return Output.OnMouse(e);
        }
    }
}
