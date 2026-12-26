// Decodes terminal input bytes into keys, mouse events and pasted text (UTF-8, CSI/SS3, xterm modifiers,
// ESC as Alt prefix, SGR mouse 1006, bracketed paste).
using System;
using System.Text;

namespace NjTui {

    /// <summary>Key and event kinds.</summary>
    public enum KeyCode {
        /// <summary>An input sequence the decoder does not know.</summary>
        None,
        /// <summary>A character key: see KeyEvent.Ch.</summary>
        Char,
        /// <summary>Enter.</summary>
        Enter,
        /// <summary>Escape.</summary>
        Esc,
        /// <summary>Tab (Shift+Tab: with Shift set).</summary>
        Tab,
        /// <summary>Backspace.</summary>
        Backspace,
        /// <summary>Arrow up.</summary>
        Up,
        /// <summary>Arrow down.</summary>
        Down,
        /// <summary>Arrow left.</summary>
        Left,
        /// <summary>Arrow right.</summary>
        Right,
        /// <summary>Home.</summary>
        Home,
        /// <summary>End.</summary>
        End,
        /// <summary>Page up.</summary>
        PgUp,
        /// <summary>Page down.</summary>
        PgDn,
        /// <summary>Insert.</summary>
        Ins,
        /// <summary>Delete.</summary>
        Del,
        /// <summary>Function key F1.</summary>
        F1,
        /// <summary>Function key F2.</summary>
        F2,
        /// <summary>Function key F3.</summary>
        F3,
        /// <summary>Function key F4.</summary>
        F4,
        /// <summary>Function key F5.</summary>
        F5,
        /// <summary>Function key F6.</summary>
        F6,
        /// <summary>Function key F7.</summary>
        F7,
        /// <summary>Function key F8.</summary>
        F8,
        /// <summary>Function key F9.</summary>
        F9,
        /// <summary>Function key F10.</summary>
        F10,
        /// <summary>Function key F11.</summary>
        F11,
        /// <summary>Function key F12.</summary>
        F12,
        /// <summary>A mouse event: see KeyEvent.Mouse, Button, X and Y.</summary>
        Mouse,
        /// <summary>Pasted text (bracketed paste): see KeyEvent.Text.</summary>
        Paste,
        /// <summary>Nothing arrived within the wait time of Read.</summary>
        Timeout,
        /// <summary>The input ended (the terminal is gone).</summary>
        Closed
    }

    /// <summary>Mouse actions.</summary>
    public enum MouseKind {
        /// <summary>A button went down.</summary>
        Press,
        /// <summary>A button went up.</summary>
        Release,
        /// <summary>The pointer moved with a button down.</summary>
        Drag,
        /// <summary>The wheel turned up.</summary>
        WheelUp,
        /// <summary>The wheel turned down.</summary>
        WheelDown,
        /// <summary>The pointer moved with no button down.</summary>
        Move,
        /// <summary>The horizontal wheel turned left.</summary>
        WheelLeft,
        /// <summary>The horizontal wheel turned right.</summary>
        WheelRight
    }

    /// <summary>One input event.</summary>
    public sealed class KeyEvent {
        /// <summary>A KeyDown handler used the key up.</summary>
        public bool Handled { get; set; }
        /// <summary>The kind of key or event.</summary>
        public KeyCode Code { get; set; }
        /// <summary>Char: the character (Ctrl+letter: the upper-case letter with Ctrl set)</summary>
        public char Ch { get; set; }
        /// <summary>Ctrl was held.</summary>
        public bool Ctrl { get; set; }
        /// <summary>Alt was held (or ESC came before the key).</summary>
        public bool Alt { get; set; }
        /// <summary>Enter came as a line feed: Ctrl+J, or Ctrl+Enter in terminals that send it so.</summary>
        public bool LineFeed { get; set; }
        /// <summary>Shift was held.</summary>
        public bool Shift { get; set; }
        /// <summary>The mouse action (Code Mouse).</summary>
        public MouseKind Mouse { get; set; }
        /// <summary>0 left, 1 middle, 2 right</summary>
        public int Button { get; set; }
        /// <summary>Press: 1 for a first click, 2 for a double click, 3 for a triple click (same button and cell within half a second; set by UiApp)</summary>
        public int Clicks { get; set; } = 1;
        /// <summary>mouse column, 0-based</summary>
        public int X { get; set; }
        /// <summary>mouse row, 0-based</summary>
        public int Y { get; set; }
        /// <summary>Paste: the pasted text</summary>
        public string Text { get; set; }
        /// <summary>The key was let go (only with UiApp.EnhancedKeys on a terminal that knows the kitty keyboard protocol); the app gives such an event to OnKeyUp, never to OnKey.</summary>
        public bool Release { get; set; }

        /// <summary>Short readable name such as "Ctrl+F9" or "Alt+X" (for tests and the status line).</summary>
        public override string ToString() {
            string m = (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "");
            if (Code == KeyCode.Char) {
                return m + Ch;
            }
            return m + Code;
        }

        /// <summary>True for this character with exactly these modifiers (letters compare case-insensitively).</summary>
        public bool Is(char c, bool ctrl, bool alt) {
            return Code == KeyCode.Char && char.ToUpperInvariant(Ch) == char.ToUpperInvariant(c) && Ctrl == ctrl && Alt == alt;
        }

        /// <summary>True for this key with exactly these modifiers.</summary>
        public bool Is(KeyCode k, bool ctrl, bool alt, bool shift) {
            return Code == k && Ctrl == ctrl && Alt == alt && Shift == shift;
        }
    }

    /// <summary>Reads events from a terminal.</summary>
    public sealed class InputDecoder {
        readonly ITerminal _t;
        /// <summary>how long a lone ESC waits for the rest of a sequence</summary>
        public int EscapeMs { get; set; } = 60;
        /// <summary>longest bracketed paste in bytes</summary>
        public int MaxPaste { get; set; } = 32 << 20;

        /// <summary>Decoder for this terminal.</summary>
        public InputDecoder(ITerminal t) {
            _t = t;
        }

        /// <summary>Next event, or a Timeout event when nothing arrives within ms milliseconds (negative: wait forever).</summary>
        public KeyEvent Read(int ms) {
            _t.EventStart();
            int b = _t.ReadByte(ms);
            KeyEvent e = new KeyEvent();
            if (b == -1) {
                e.Code = KeyCode.Timeout;
                return e;
            }
            if (b == -2) {
                e.Code = KeyCode.Closed;
                return e;
            }
            if (b == 27) {
                int c = _t.ReadByte(EscapeMs);
                if (c < 0) {
                    e.Code = KeyCode.Esc;
                    return e;
                }
                if (c == '[') {
                    return Csi(e);
                }
                if (c == 'O') {
                    int d = _t.ReadByte(EscapeMs);
                    if (d < 0) {
                        KeyEvent o = Plain(c);  // ESC O and nothing after it: Alt+Shift+O
                        o.Alt = true;
                        return o;
                    }
                    return Ss3(e, d, 1);
                }
                if (c == 27) {
                    e.Code = KeyCode.Esc;
                    e.Alt = true;
                    return e;
                }
                // Alt+key: ESC prefix
                KeyEvent k = Plain(c);
                k.Alt = true;
                return k;
            }
            return Plain(b);
        }

        /// <summary>A key from a single byte (or a UTF-8 sequence that starts with it).</summary>
        KeyEvent Plain(int b) {
            KeyEvent e = new KeyEvent();
            if (b == 13 || b == 10) {
                e.Code = KeyCode.Enter;
                e.LineFeed = b == 10;
            } else if (b == 9) {
                e.Code = KeyCode.Tab;
            } else if (b == 127 || b == 8) {
                e.Code = KeyCode.Backspace;
            } else if (b == 0) {
                e.Code = KeyCode.Char;
                e.Ch = ' ';
                e.Ctrl = true;
            } else if (b < 32) {
                e.Code = KeyCode.Char;
                e.Ch = (char)('A' + b - 1);
                e.Ctrl = true;
                if (b == 28 || b == 29 || b == 30 || b == 31) {
                    e.Ch = (char)('\\' + b - 28);
                }
            } else if (b < 0x80) {
                e.Code = KeyCode.Char;
                e.Ch = (char)b;
            } else if (b < 0xC2 || b > 0xF4) {
                e.Code = KeyCode.Char;      // not the first byte of a UTF-8 character: nothing more is read for it
                e.Ch = '\uFFFD';
            } else {
                int need = b >= 0xF0 ? 3 : b >= 0xE0 ? 2 : 1;
                byte[] u = new byte[need + 1];
                u[0] = (byte)b;
                for (int i = 1; i <= need; i++) {
                    int c = _t.ReadByte(EscapeMs);
                    u[i] = (byte)(c < 0 ? '?' : c);
                }
                string s = Encoding.UTF8.GetString(u);
                if (s.Length >= 2 && char.IsSurrogatePair(s[0], s[1])) {
                    // a character outside the Basic Multilingual Plane (emoji) needs two chars: inserted like a paste
                    e.Code = KeyCode.Paste;
                    e.Text = s.Substring(0, 2);
                    return e;
                }
                e.Code = KeyCode.Char;
                e.Ch = s.Length > 0 ? s[0] : '?';
            }
            return e;
        }

        /// <summary>Applies an xterm modifier parameter (1 + bit0 Shift, bit1 Alt, bit2 Ctrl).</summary>
        static void Modifiers(KeyEvent e, int m) {
            if (m < 2) {
                return;
            }
            m--;
            e.Shift = (m & 1) != 0;
            e.Alt = (m & 2) != 0;
            e.Ctrl = (m & 4) != 0;
        }

        /// <summary>ESC O x: cursor and F1-F4 keys (SS3).</summary>
        KeyEvent Ss3(KeyEvent e, int d, int mod) {
            Modifiers(e, mod);
            switch (d) {
                case 'A': e.Code = KeyCode.Up; break;
                case 'B': e.Code = KeyCode.Down; break;
                case 'C': e.Code = KeyCode.Right; break;
                case 'D': e.Code = KeyCode.Left; break;
                case 'H': e.Code = KeyCode.Home; break;
                case 'F': e.Code = KeyCode.End; break;
                case 'P': e.Code = KeyCode.F1; break;
                case 'Q': e.Code = KeyCode.F2; break;
                case 'R': e.Code = KeyCode.F3; break;
                case 'S': e.Code = KeyCode.F4; break;
                case 'M': e.Code = KeyCode.Enter; break;
                default:
                    e.Code = KeyCode.Esc;
                    break;
            }
            return e;
        }

        /// <summary>ESC [ ...: CSI sequences (keys, modifiers, mouse, paste).</summary>
        KeyEvent Csi(KeyEvent e) {
            StringBuilder p = new StringBuilder();
            int f;
            for (;;) {
                f = _t.ReadByte(EscapeMs * 4);
                if (f < 0) {
                    e.Code = KeyCode.Esc;
                    return e;
                }
                if (f >= 0x40 && f <= 0x7E && !(p.Length == 0 && f == '[')) {
                    break;
                }
                p.Append((char)f);
                if (p.Length > 64) {
                    e.Code = KeyCode.Esc;
                    return e;
                }
            }
            string ps = p.ToString();
            if (ps.StartsWith("<", StringComparison.Ordinal) && (f == 'M' || f == 'm')) {
                return MouseSgr(e, ps.Substring(1), f == 'm');
            }
            if (ps.StartsWith("?", StringComparison.Ordinal) || ps.StartsWith(">", StringComparison.Ordinal) || ps.IndexOf('$') >= 0) {
                e.Code = KeyCode.None;          // a terminal report (DA1, DECRQM) that came late: no key
                return e;
            }
            if (ps == "[") {
                // Linux console: ESC [ [ A..E = F1..F5
                e.Code = f >= 'A' && f <= 'E' ? (KeyCode)((int)KeyCode.F1 + (f - 'A')) : KeyCode.None;
                return e;
            }
            string[] parts = ps.Split(';');
            int a0 = Num(parts, 0, 1);
            string[] mp = parts.Length > 1 ? parts[1].Split(':') : new string[0];
            int mod = Num(mp, 0, 1);
            if (Num(mp, 1, 1) == 3) {
                e.Release = true;           // the kitty keyboard protocol: modifiers:event, 3 is the release
            }
            if (f == 'u') {
                return KittyKey(e, parts, mod);
            }
            if (f == '~') {
                if (a0 == 200) {
                    return Paste(e);
                }
                Modifiers(e, mod);
                switch (a0) {
                    case 1: case 7: e.Code = KeyCode.Home; break;
                    case 2: e.Code = KeyCode.Ins; break;
                    case 3: e.Code = KeyCode.Del; break;
                    case 4: case 8: e.Code = KeyCode.End; break;
                    case 5: e.Code = KeyCode.PgUp; break;
                    case 6: e.Code = KeyCode.PgDn; break;
                    case 11: e.Code = KeyCode.F1; break;
                    case 12: e.Code = KeyCode.F2; break;
                    case 13: e.Code = KeyCode.F3; break;
                    case 14: e.Code = KeyCode.F4; break;
                    case 15: e.Code = KeyCode.F5; break;
                    case 17: e.Code = KeyCode.F6; break;
                    case 18: e.Code = KeyCode.F7; break;
                    case 19: e.Code = KeyCode.F8; break;
                    case 20: e.Code = KeyCode.F9; break;
                    case 21: e.Code = KeyCode.F10; break;
                    case 23: e.Code = KeyCode.F11; break;
                    case 24: e.Code = KeyCode.F12; break;
                    // rxvt shifted F-keys
                    case 25: e.Code = KeyCode.F3; e.Shift = true; break;
                    case 26: e.Code = KeyCode.F4; e.Shift = true; break;
                    case 28: e.Code = KeyCode.F5; e.Shift = true; break;
                    case 29: e.Code = KeyCode.F6; e.Shift = true; break;
                    case 31: e.Code = KeyCode.F7; e.Shift = true; break;
                    case 32: e.Code = KeyCode.F8; e.Shift = true; break;
                    case 33: e.Code = KeyCode.F9; e.Shift = true; break;
                    case 34: e.Code = KeyCode.F10; e.Shift = true; break;
                    default: e.Code = KeyCode.None; break;
                }
                return e;
            }
            if (f == 'Z') {
                e.Code = KeyCode.Tab;
                e.Shift = true;
                return e;
            }
            return Ss3(e, f, parts.Length > 1 ? mod : 1);
        }

        /// <summary>A key of the kitty keyboard protocol: CSI code ; modifiers:event ; text u (the terminal sends it after UiApp.EnhancedKeys; https://sw.kovidgoyal.net/kitty/keyboard-protocol/).</summary>
        static KeyEvent KittyKey(KeyEvent e, string[] parts, int mod) {
            string[] cp = parts[0].Split(':');
            int code = Num(cp, 0, 0);
            Modifiers(e, mod);
            switch (code) {
                case 13: e.Code = KeyCode.Enter; return e;
                case 9: e.Code = e.Shift ? KeyCode.Tab : KeyCode.Tab; return e;
                case 127: e.Code = KeyCode.Backspace; return e;
                case 27: e.Code = KeyCode.Esc; return e;
            }
            if (code < 32 || code >= 57344 || code > 0x10FFFF) {
                e.Code = KeyCode.None;      // modifier keys, media keys and other private ones
                return e;
            }
            e.Code = KeyCode.Char;
            int text = 0;
            if (parts.Length > 2) {
                text = Num(parts[2].Split(':'), 0, 0);
            }
            char ch = code < 0x10000 ? (char)code : '?';
            if (text >= 32 && text < 0x10000 && !e.Ctrl && !e.Alt) {
                ch = (char)text;            // what the key types with the keyboard layout
            } else if ((e.Ctrl || e.Shift && !e.Alt) && char.IsLetter(ch)) {
                ch = char.ToUpperInvariant(ch);
            }
            e.Ch = ch;
            return e;
        }

        /// <summary>Integer parameter i of a CSI sequence, or def.</summary>
        static int Num(string[] parts, int i, int def) {
            int v;
            if (i < parts.Length && int.TryParse(parts[i], out v)) {
                return v;
            }
            return def;
        }

        /// <summary>SGR mouse report: button;x;y with M (press/drag) or m (release).</summary>
        KeyEvent MouseSgr(KeyEvent e, string ps, bool release) {
            string[] parts = ps.Split(';');
            int b = Num(parts, 0, 0);
            e.Code = KeyCode.Mouse;
            e.X = Num(parts, 1, 1) - 1;
            e.Y = Num(parts, 2, 1) - 1;
            e.Shift = (b & 4) != 0;
            e.Alt = (b & 8) != 0;
            e.Ctrl = (b & 16) != 0;
            if ((b & 64) != 0) {
                if ((b & 2) != 0) {
                    e.Mouse = (b & 1) != 0 ? MouseKind.WheelRight : MouseKind.WheelLeft;    // the horizontal wheel (buttons 6 and 7)
                    return e;
                }
                e.Mouse = (b & 1) != 0 ? MouseKind.WheelDown : MouseKind.WheelUp;
                return e;
            }
            e.Button = b & 3;
            e.Mouse = release ? MouseKind.Release : (b & 32) != 0 ? ((b & 3) == 3 ? MouseKind.Move : MouseKind.Drag) : MouseKind.Press;
            return e;
        }

        /// <summary>Bracketed paste: the text up to ESC [ 201 ~.</summary>
        KeyEvent Paste(KeyEvent e) {
            StringBuilder sb = new StringBuilder();
            byte[] tail = { 27, (byte)'[', (byte)'2', (byte)'0', (byte)'1', (byte)'~' };
            System.Collections.Generic.List<byte> bytes = new System.Collections.Generic.List<byte>();
            for (;;) {
                int c = _t.ReadByte(2000);
                if (c < 0) {
                    break;
                }
                bytes.Add((byte)c);
                int n = bytes.Count;
                if (n >= MaxPaste) {
                    break;      // a paste without its end sequence must not swallow input forever
                }
                if (n >= tail.Length) {
                    bool end = true;
                    for (int i = 0; i < tail.Length; i++) {
                        if (bytes[n - tail.Length + i] != tail[i]) {
                            end = false;
                            break;
                        }
                    }
                    if (end) {
                        bytes.RemoveRange(n - tail.Length, tail.Length);
                        break;
                    }
                }
            }
            e.Code = KeyCode.Paste;
            e.Text = Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r\n", "\n").Replace('\r', '\n');
            return e;
        }
    }
}
