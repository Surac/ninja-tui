// Tests of a program's screens without a terminal: UiDriver runs it on a VirtualTerminal on a thread of its own, sends
// keys and reads the screen; RunScript runs a script of such steps (keys, wait, resize, expect, absent, row, bg, fg,
// seen, dump), the same files tests/ide/drive.py runs in a pseudo terminal, on every system.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace NjTui.Testing {

    /// <summary>A program on a virtual terminal, driven and watched by a test.</summary>
    public sealed class UiDriver : IDisposable {
        /// <summary>Milliseconds Expect and Row wait for their text, and each step for the program to take its input.</summary>
        public int TimeoutMs { get; set; } = 10000;
        /// <summary>The terminal the program runs on.</summary>
        public readonly VirtualTerminal Terminal;
        /// <summary>The exception that ended the program, or the first it caught itself; null while all is well.</summary>
        public Exception Error { get; set; }

        readonly Thread _thread;
        UiApp _app;
        readonly StringBuilder _written = new StringBuilder();
        string[] _ch = new string[0];
        byte[][] _at = new byte[0][];

        // the SGR foreground codes of the console colours 0..15 (a background is 10 more)
        static readonly int[] Sgr = { 30, 34, 32, 36, 31, 35, 33, 37, 90, 94, 92, 96, 91, 95, 93, 97 };

        static readonly string[] KeyNames = {
            "F1", "\u001bOP", "F2", "\u001bOQ", "F3", "\u001bOR", "F4", "\u001bOS", "F5", "\u001b[15~", "F6", "\u001b[17~", "F7", "\u001b[18~", "F8", "\u001b[19~",
            "F9", "\u001b[20~", "F10", "\u001b[21~", "F11", "\u001b[23~", "F12", "\u001b[24~", "S-F1", "\u001b[1;2P", "S-F2", "\u001b[1;2Q", "S-F5", "\u001b[15;2~",
            "S-F8", "\u001b[19;2~", "S-F12", "\u001b[24;2~", "A-F5", "\u001b[15;3~", "A-F8", "\u001b[19;3~", "A-F9", "\u001b[20;3~", "C-F1", "\u001b[1;5P",
            "C-F2", "\u001b[1;5Q", "C-F3", "\u001b[1;5R", "C-F4", "\u001b[1;5S", "C-F5", "\u001b[15;5~", "C-F7", "\u001b[18;5~", "C-F8", "\u001b[19;5~",
            "C-F9", "\u001b[20;5~", "C-F12", "\u001b[24;5~", "Up", "\u001b[A", "Down", "\u001b[B", "Right", "\u001b[C", "Left", "\u001b[D", "Home", "\u001b[H",
            "End", "\u001b[F", "C-Home", "\u001b[1;5H", "C-End", "\u001b[1;5F", "A-Left", "\u001b[1;3D", "A-Right", "\u001b[1;3C", "PgUp", "\u001b[5~",
            "PgDn", "\u001b[6~", "S-F10", "\u001b[21;2~", "A-F1", "\u001b[1;3P", "A-F2", "\u001b[1;3Q", "A-Up", "\u001b[1;3A", "A-Down", "\u001b[1;3B",
            "Del", "\u001b[3~", "Ins", "\u001b[2~", "Enter", "\r", "Esc", "\u001b", "Tab", "\t", "BS", "\u007f"
        };

        /// <summary>Starts the program on a terminal of the given size and waits until it waits for input.</summary>
        public UiDriver(IFuzzTarget target, string[] args, int width, int height) {
            Terminal = new VirtualTerminal(width, height);
            Terminal.KeepOutput = true;
            _thread = new Thread(delegate() {
                try {
                    target.Run(Terminal, args ?? new string[0], delegate(UiApp a) {
                        _app = a;
                        a.ErrorSink = delegate(Exception ex) {
                            if (Error == null) {
                                Error = ex;
                            }
                        };
                    });
                } catch (Exception ex) {
                    Error = ex;
                }
                Terminal.Close();
            }, 16 << 20);
            _thread.IsBackground = true;
            _thread.Name = "driven-ui";
            _thread.Start();
            Terminal.WaitIdle(TimeoutMs);
        }

        /// <summary>Sends input text as a terminal would (keys, escape sequences, SGR mouse reports) and waits until it is taken.</summary>
        public bool Send(string text) {
            Terminal.Send(text);
            return Terminal.WaitIdle(TimeoutMs);
        }

        /// <summary>
        /// The control with this Name, or else with this caption (button, label, switch, lamp or push button text,
        /// without ~), in the dialogs from the top and then the windows; null if there is none. Read its state after Send.
        /// </summary>
        public Control Find(string nameOrText) {
            if (_app == null) {
                return null;
            }
            List<Control> all = new List<Control>();
            for (int i = _app.Modal.Count - 1; i >= 0; i--) {
                Collect(_app.Modal[i] as ControlSurface, all);
            }
            for (int i = 0; i < _app.Windows.Count; i++) {
                Collect(_app.Windows[i] as ControlSurface, all);
            }
            for (int i = 0; i < all.Count; i++) {
                if (all[i].Name == nameOrText) {
                    return all[i];
                }
            }
            for (int i = 0; i < all.Count; i++) {
                if (Caption(all[i]) == nameOrText) {
                    return all[i];
                }
            }
            return null;
        }

        /// <summary>A left click in the middle of the control Find gives; false when there is none or it was never drawn.</summary>
        public bool Click(string nameOrText) {
            Control c = Find(nameOrText);
            if (c == null || c.Bounds.W <= 0 || c.Bounds.H <= 0) {
                return false;
            }
            int x = c.Bounds.X + c.Bounds.W / 2 + 1, y = c.Bounds.Y + c.Bounds.H / 2 + 1;
            return Send("\u001b[<0;" + x + ";" + y + "M\u001b[<0;" + x + ";" + y + "m");
        }

        /// <summary>The controls of a surface, with those on the cards of a CardList.</summary>
        static void Collect(ControlSurface s, List<Control> to) {
            if (s == null) {
                return;
            }
            for (int i = 0; i < s.Controls.Count; i++) {
                to.Add(s.Controls[i]);
                CardList list = s.Controls[i] as CardList;
                for (int k = 0; list != null && k < list.Cards.Count; k++) {
                    to.AddRange(list.Cards[k].Controls);
                }
            }
        }

        /// <summary>The text a control shows as its name.</summary>
        static string Caption(Control c) {
            string t = c is Button ? ((Button)c).Text : c is Label ? ((Label)c).Text : c is Switch ? ((Switch)c).Text
                : c is Lamp ? ((Lamp)c).Text : c is HoldButton ? ((HoldButton)c).Text : null;
            return t == null ? null : t.Replace("~", "").Trim();
        }

        /// <summary>Changes the size of the terminal and waits until the program has drawn it.</summary>
        public bool Resize(int width, int height) {
            Terminal.Resize(width, height);
            return Terminal.WaitIdle(TimeoutMs);
        }

        /// <summary>Turns the escapes of a script line into input text: \e \r \n \t \\ \xNN and key names like {F5} or {C-Home}.</summary>
        public static string Keys(string text) {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length) {
                    char n = text[++i];
                    int hex;
                    if (n == 'x' && i + 2 < text.Length && int.TryParse(text.Substring(i + 1, 2), System.Globalization.NumberStyles.HexNumber, null, out hex)) {
                        b.Append((char)hex);
                        i += 2;
                    } else {
                        b.Append(n == 'e' ? '\u001b' : n == 'r' ? '\r' : n == 'n' ? '\n' : n == 't' ? '\t' : n);
                    }
                    continue;
                }
                int close = c == '{' ? text.IndexOf('}', i + 1) : -1;
                if (close > 0) {
                    int k = Array.IndexOf(KeyNames, text.Substring(i + 1, close - i - 1));
                    if (k >= 0 && k % 2 == 0) {
                        b.Append(KeyNames[k + 1]);
                        i = close;
                        continue;
                    }
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>Copies the screen on the program's own thread (or at once when the program has ended).</summary>
        void Look() {
            if (_app == null || _app.Screen == null) {
                return;
            }
            Action copy = delegate() {
                Screen s = _app.Screen;
                string[] ch = new string[s.Height];
                byte[][] at = new byte[s.Height][];
                for (int y = 0; y < s.Height; y++) {
                    StringBuilder line = new StringBuilder();
                    at[y] = new byte[s.Width];
                    for (int x = 0; x < s.Width; x++) {
                        int code = s.CodeAt(x, y);            // whole code points: sextants lie above U+FFFF
                        line.Append(code > 0xFFFF ? char.ConvertFromUtf32(code) : ((char)code).ToString());
                        at[y][x] = s.AttrAt(x, y);
                    }
                    ch[y] = line.ToString();
                }
                _ch = ch;
                _at = at;
            };
            if (!_thread.IsAlive) {
                copy();
                return;
            }
            using (ManualResetEventSlim done = new ManualResetEventSlim()) {
                _app.Post(delegate() {
                    copy();
                    done.Set();
                });
                if (!done.Wait(TimeoutMs) && !_thread.IsAlive) {
                    copy();
                }
            }
        }

        /// <summary>The characters of the screen, one line per row.</summary>
        public string Text() {
            Look();
            StringBuilder b = new StringBuilder();
            for (int y = 0; y < _ch.Length; y++) {
                b.Append(_ch[y].TrimEnd()).Append('\n');
            }
            return b.ToString();
        }

        /// <summary>True once the text is on the screen, waiting up to TimeoutMs.</summary>
        public bool Expect(string text) {
            long end = Environment.TickCount64 + TimeoutMs;
            while (true) {
                if (Text().Contains(text, StringComparison.Ordinal)) {
                    return true;
                }
                if (Environment.TickCount64 >= end || !_thread.IsAlive) {
                    return false;
                }
                Thread.Sleep(20);
            }
        }

        /// <summary>True once row n (1-based) holds the text ("-": blank between the frame columns), waiting up to TimeoutMs.</summary>
        public bool Row(int n, string text) {
            long end = Environment.TickCount64 + TimeoutMs;
            while (true) {
                Look();
                if (n >= 1 && n <= _ch.Length) {
                    string line = _ch[n - 1];
                    if (text == "-" ? line.Length <= 4 || line.Substring(2, line.Length - 4).Trim(' ', '│', '║').Length == 0 : line.Contains(text, StringComparison.Ordinal)) {
                        return true;
                    }
                }
                if (Environment.TickCount64 >= end || !_thread.IsAlive) {
                    return false;
                }
                Thread.Sleep(20);
            }
        }

        /// <summary>The SGR code of a cell's background (40..47, 100..107; row and column from 0), of the 16 colours; -1 outside the screen.</summary>
        public int Background(int row, int column) {
            Look();
            return row < 0 || row >= _at.Length || column < 0 || column >= _at[row].Length ? -1 : Sgr[(_at[row][column] >> 4) & 15] + 10;
        }

        /// <summary>The SGR code of the foreground of the first character of the first such text on the screen (30..37, 90..97); -1 when it is not there.</summary>
        public int Foreground(string text) {
            Look();
            for (int y = 0; y < _ch.Length; y++) {
                int x = _ch[y].IndexOf(text, StringComparison.Ordinal);
                if (x >= 0) {
                    for (int i = x - 1; i >= 0; i--) {          // a surrogate pair is one cell
                        if (char.IsLowSurrogate(_ch[y][i])) {
                            x--;
                        }
                    }
                    return Sgr[_at[y][x] & 15];
                }
            }
            return -1;
        }

        /// <summary>True when the program wrote the text at some time (escape sequences left out).</summary>
        public bool Seen(string text) {
            long end = Environment.TickCount64 + TimeoutMs;
            while (true) {
                _written.Append(Terminal.TakeOutput());
                StringBuilder plain = new StringBuilder();
                string s = _written.ToString();
                for (int i = 0; i < s.Length; i++) {
                    if (s[i] == '\u001b' && i + 1 < s.Length && s[i + 1] == '[') {
                        i += 2;
                        while (i < s.Length && (s[i] < '@' || s[i] > '~')) {
                            i++;
                        }
                    } else {
                        plain.Append(s[i]);
                    }
                }
                if (plain.ToString().Contains(text, StringComparison.Ordinal)) {
                    return true;
                }
                if (Environment.TickCount64 >= end || !_thread.IsAlive) {
                    return false;
                }
                Thread.Sleep(20);
            }
        }

        /// <summary>Ends the input and waits a moment for the program to leave.</summary>
        public void Dispose() {
            Terminal.Close();
            if (_app != null && _thread.IsAlive) {
                _app.Post(delegate() { _app.Quit = true; });
            }
            _thread.Join(2000);
        }

        /// <summary>Clicks the first cell of a text on the screen with a mouse button (0 left, 2 right); false when it is not there.</summary>
        public bool Click(string text, int button) {
            string[] rows = Text().Split('\n');
            for (int y = 0; y < rows.Length; y++) {
                int x = rows[y].IndexOf(text, StringComparison.Ordinal);
                if (x >= 0) {
                    string at = "\u001b[<" + button + ";" + (x + 1) + ";" + (y + 1);
                    return Send(Keys(at + "M" + at + "m"));
                }
            }
            return false;
        }

        /// <summary>
        /// Runs a test script against the program on a 100 x 30 terminal and writes each failed step to log; returns the number
        /// of failures. Lines: keys TEXT, press TEXT, click TEXT, rclick TEXT, wait MS, resize W H, expect TEXT, absent TEXT, row N TEXT, bg ROW COL SGR,
        /// fg TEXT SGR, seen TEXT, dump (bgrow too), file NAME and remove NAME (a file written or deleted
        /// behind the program's back, in the current folder); '#' starts a comment line. "early" and "late" need a real terminal and are refused.
        /// </summary>
        public static int RunScript(IFuzzTarget target, string[] args, string[] lines, TextWriter log) {
            int fails = 0;
            using (UiDriver d = new UiDriver(target, args, 100, 30)) {
                for (int i = 0; i < lines.Length; i++) {
                    string line = lines[i].TrimEnd('\r');
                    int space = line.IndexOf(' ');
                    string op = space < 0 ? line : line.Substring(0, space);
                    string arg = space < 0 ? "" : line.Substring(space + 1);
                    string[] p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    int a, b, want;
                    bool ok = true;
                    if (op.Length == 0 || op[0] == '#') {
                        continue;
                    } else if (op == "keys" || op == "press") {
                        ok = d.Send(Keys(arg));
                    } else if (op == "click" || op == "rclick") {
                        ok = d.Click(arg, op == "click" ? 0 : 2);
                    } else if (op == "wait" && int.TryParse(arg, out a)) {
                        Thread.Sleep(a);
                        ok = d.Terminal.WaitIdle(d.TimeoutMs);
                    } else if (op == "resize" && p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b)) {
                        ok = d.Resize(a, b);
                    } else if (op == "expect") {
                        ok = d.Expect(arg);
                    } else if (op == "absent") {
                        ok = !d.Text().Contains(arg, StringComparison.Ordinal);
                    } else if (op == "row" && p.Length >= 2 && int.TryParse(p[0], out a)) {
                        ok = d.Row(a, arg.Substring(arg.IndexOf(' ') + 1));
                    } else if (op == "bg" && p.Length == 3 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b) && int.TryParse(p[2], out want)) {
                        ok = d.Background(a, b) == want;
                    } else if (op == "fg" && arg.LastIndexOf(' ') > 0 && int.TryParse(arg.Substring(arg.LastIndexOf(' ') + 1), out want)) {
                        ok = d.Foreground(arg.Substring(0, arg.LastIndexOf(' '))) == want;
                    } else if (op == "seen") {
                        ok = d.Seen(arg);
                    } else if (op == "file" && arg.Length > 0) {
                        FileGuard.Check(arg);
                        File.WriteAllText(arg, "x\n");
                    } else if (op == "remove" && arg.Length > 0) {
                        FileGuard.Check(arg);
                        File.Delete(arg);
                    } else if (op == "dump" || op == "bgrow") {
                        log.Write(d.Text());
                    } else {
                        ok = false;
                    }
                    if (!ok) {
                        fails++;
                        log.WriteLine("FAIL line " + (i + 1) + ": " + line);
                        log.Write(d.Text());
                    }
                    if (d.Error != null) {
                        log.WriteLine("FAIL the program: " + d.Error);
                        return fails + 1;
                    }
                }
            }
            return fails;
        }
    }
}
