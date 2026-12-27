// Input fuzzer for programs built on the text UI: runs the program on a VirtualTerminal in a thread of its own and sends
// random keys, mouse clicks, drags and wheel turns, bracketed pastes (also huge and unterminated ones), garbage bytes,
// broken UTF-8 and size changes. Every error the main loop catches, every crash of the program, every step that does
// not finish and memory growth is a finding; each finding is saved with the events that led to it (JSON lines), and
// the same file can be replayed. The pty fuzzer tests/ide/fuzz/fuzz.py writes and reads the same trace format.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace NjTui.Testing {

    /// <summary>The program under test: runs on the given terminal until it quits; attach is called with the UI once it exists.</summary>
    public interface IFuzzTarget {
        /// <summary>Runs the program (on the fuzzer's UI thread) on term with the arguments of the session.</summary>
        void Run(VirtualTerminal term, string[] args, Action<UiApp> attach);
    }

    /// <summary>One input event: bytes to send, or a new terminal size.</summary>
    public sealed class FuzzEvent {
        /// <summary>Null for a resize</summary>
        public byte[] Bytes { get; set; }
        /// <summary>New width (resize).</summary>
        public int Width { get; set; }
        /// <summary>New height (resize).</summary>
        public int Height { get; set; }

        /// <summary>Bytes to send.</summary>
        public FuzzEvent(byte[] bytes) {
            Bytes = bytes;
        }

        /// <summary>A resize.</summary>
        public FuzzEvent(int width, int height) {
            Width = width;
            Height = height;
        }
    }

    /// <summary>Settings of a fuzz run.</summary>
    public sealed class FuzzOptions {
        /// <summary>Seed of the random events (the same seed gives the same run).</summary>
        public int Seed { get; set; } = 1;
        /// <summary>How long the run lasts</summary>
        public double Seconds { get; set; } = 60;
        /// <summary>Events before the program is started again</summary>
        public int SessionEvents { get; set; } = 400;
        /// <summary>An event the program has not taken in this time is a hang</summary>
        public int StepTimeoutMs { get; set; } = 20000;
        /// <summary>Time the program may take to come up</summary>
        public int StartTimeoutMs { get; set; } = 30000;
        /// <summary>Managed heap limit</summary>
        public long MaxMemory { get; set; } = 2000L << 20;
        /// <summary>Folder for the findings (traces and reports).</summary>
        public string OutDir { get; set; } = "fuzz-findings";
        /// <summary>A trace file to replay instead of random events</summary>
        public string Replay { get; set; }
        /// <summary>Per session one of them is passed to the program (none: no argument)</summary>
        public string[] Args { get; set; } = new string[0];
        /// <summary>The Alt letters that open the program's menus (null: the generator's own).</summary>
        public string MenuLetters { get; set; }
        /// <summary>Terminal width in columns.</summary>
        public int Width { get; set; } = 100;
        /// <summary>Terminal height in rows.</summary>
        public int Height { get; set; } = 30;
        /// <summary>Where progress and findings are written.</summary>
        public TextWriter Log { get; set; } = Console.Out;
        /// <summary>Print the screen after a replay (and before a stop)</summary>
        public bool DumpScreen { get; set; }
        /// <summary>dotnet-stack: its report of this process goes into a hang finding</summary>
        public string StackTool { get; set; }
        /// <summary>Extra text for a finding (for example where the session's files are)</summary>
        public Func<string> Context { get; set; }
        /// <summary>Asked after every input what must hold in the program's state; a text is a finding.</summary>
        public Func<UiApp, string> Invariant { get; set; }
    }

    /// <summary>Counts of a fuzz run.</summary>
    public sealed class FuzzResult {
        /// <summary>Input events sent.</summary>
        public int Events { get; set; }
        /// <summary>Program sessions started.</summary>
        public int Sessions { get; set; }
        /// <summary>Sessions the program ended itself.</summary>
        public int Quits { get; set; }
        /// <summary>Findings written.</summary>
        public int Findings { get; set; }
        /// <summary>The run stopped at a hang (the program's thread is still stuck)</summary>
        public bool Hang { get; set; }
    }

    /// <summary>Random input events in the mix that finds most: keys and menus first, then mouse, text, pastes and garbage.</summary>
    public sealed class FuzzGenerator {
        static readonly string[] Keys = {
            "\x1bOP", "\x1bOQ", "\x1bOR", "\x1bOS", "\x1b[15~", "\x1b[17~", "\x1b[18~", "\x1b[19~", "\x1b[20~",
            "\x1b[21~", "\x1b[23~", "\x1b[24~", "\x1b[A", "\x1b[B", "\x1b[C", "\x1b[D", "\x1b[H", "\x1b[F", "\x1b[5~",
            "\x1b[6~", "\x1b[3~", "\x1b[2~", "\r", "\x1b", "\t", "\x7f", "\x1b[Z", "\x08", "\n", "\x1bOA", "\x1bOB",
            "\x1bOC", "\x1bOD", "\x1b[1~", "\x1b[4~", "\x1b[7~", "\x1b[8~",
        };
        static readonly int[] TildeCodes = { 2, 3, 5, 6, 15, 17, 18, 19, 20, 21, 23, 24 };
        static readonly string[] Samples = {
            "mov eax, 1", "jmp start", "; comment", "db \"hi\", 0", "label:", "org 0x100", "bits 64", "nop",
            "%define X 1", "times 512 db 0", "section .text", new string('x', 300), "äöüß",
            "中文字", "\U0001f600\U0001f680", "é", "​‍", "\t\t", "    ", "{}[]()",
            "\"unterminated", "\\", "%%", "$$", "‮", "﻿",
        };
        /// <summary>Alt+letter of the menu bar</summary>
        public string MenuLetters { get; set; } = "fevprdtwhbsoa";
        readonly Random _r;

        /// <summary>Generator with a seed.</summary>
        public FuzzGenerator(int seed) {
            _r = new Random(seed);
        }

        /// <summary>The random source (also used to pick session arguments).</summary>
        public Random Random {
            get { return _r; }
        }

        /// <summary>One character of a mix of ASCII, the Basic Multilingual Plane and emoji.</summary>
        string RandomChar() {
            int k = _r.Next(4);
            int cp = k < 2 ? _r.Next(32, 127) : k == 2 ? _r.Next(0xa0, 0x3000) : _r.Next(0x1f300, 0x1f650);
            if (cp >= 0xd800 && cp < 0xe000) {
                cp = 'x';
            }
            return char.ConvertFromUtf32(cp);
        }

        /// <summary>A short text.</summary>
        public string Text() {
            if (_r.Next(2) == 0) {
                return Samples[_r.Next(Samples.Length)];
            }
            StringBuilder sb = new StringBuilder();
            int n = _r.Next(1, 21);
            for (int i = 0; i < n; i++) {
                sb.Append(RandomChar());
            }
            return sb.ToString();
        }

        /// <summary>A key: plain, Ctrl+letter, Alt+key or with xterm modifiers.</summary>
        public string Key() {
            double p = _r.NextDouble();
            if (p < 0.4) {
                return Keys[_r.Next(Keys.Length)];
            }
            if (p < 0.6) {
                return ((char)_r.Next(1, 27)).ToString();
            }
            if (p < 0.75) {
                int k = _r.Next(3);
                char c = k == 0 ? (char)_r.Next('a', 'z' + 1) : k == 1 ? (char)_r.Next('0', '9' + 1) : (char)_r.Next('A', 'Z' + 1);
                return "\x1b" + c;
            }
            if (p < 0.9) {
                return "\x1b[1;" + _r.Next(2, 9) + "ABCDHFPQRS"[_r.Next(10)];
            }
            return "\x1b[" + TildeCodes[_r.Next(TildeCodes.Length)] + ";" + _r.Next(2, 9) + "~";
        }

        /// <summary>Opens a menu with Alt+letter and walks into it: reaches dialogs quickly.</summary>
        public string Menu() {
            StringBuilder sb = new StringBuilder();
            sb.Append('\x1b').Append(MenuLetters[_r.Next(MenuLetters.Length)]);
            string[] moves = { "\x1b[B", "\x1b[B", "\x1b[C", "\x1b[D", "\x1b[A" };
            int n = _r.Next(7);
            for (int i = 0; i < n; i++) {
                sb.Append(moves[_r.Next(moves.Length)]);
            }
            string[] ends = { "\r", "\r", "\x1b", "" };
            sb.Append(ends[_r.Next(ends.Length)]);
            return sb.ToString();
        }

        /// <summary>SGR mouse report: any button, wheel, motion, modifiers; positions also outside the screen.</summary>
        public string Mouse(int w, int h) {
            int[] buttons = { 0, 1, 2, 0, 0, 32, 34, 35, 35, 64, 65, 66, 67 };
            int[] mods = { 0, 0, 0, 4, 8, 16 };
            int b = buttons[_r.Next(buttons.Length)] | mods[_r.Next(mods.Length)];
            int x = _r.Next(2) == 0 ? _r.Next(1, w + 1) : _r.Next(0, w + 11);
            int y = _r.Next(2) == 0 ? _r.Next(1, h + 1) : _r.Next(0, h + 11);
            return "\x1b[<" + b + ";" + x + ";" + y + (_r.Next(3) == 2 ? "m" : "M");
        }

        /// <summary>Press and release at one point; sometimes twice (double click).</summary>
        public string Click(int w, int h) {
            int x = _r.Next(1, w + 1);
            int y = _r.Next(1, h + 1);
            int[] buttons = { 0, 0, 0, 2, 1 };
            int b = buttons[_r.Next(buttons.Length)];
            string s = "\x1b[<" + b + ";" + x + ";" + y + "M\x1b[<" + b + ";" + x + ";" + y + "m";
            return _r.NextDouble() < 0.2 ? s + s : s;
        }

        /// <summary>Press, a few moves and a release.</summary>
        public string Drag(int w, int h) {
            int x = _r.Next(1, w + 1);
            int y = _r.Next(1, h + 1);
            StringBuilder sb = new StringBuilder("\x1b[<0;" + x + ";" + y + "M");
            int n = _r.Next(1, 16);
            for (int i = 0; i < n; i++) {
                x = Math.Max(0, x + _r.Next(-6, 7));
                y = Math.Max(0, y + _r.Next(-3, 4));
                sb.Append("\x1b[<32;" + x + ";" + y + "M");
            }
            sb.Append("\x1b[<0;" + x + ";" + y + "m");
            return sb.ToString();
        }

        /// <summary>Bracketed paste of up to 100 kB (rarely 2 MB) of text, keys and control characters; one in ten unterminated.</summary>
        public string Paste() {
            int[] sizes = { 5, 50, 500, 5000, 100000 };
            int n = _r.NextDouble() < 0.95 ? sizes[_r.Next(sizes.Length)] : 2000000;
            StringBuilder sb = new StringBuilder("\x1b[200~");
            while (sb.Length < n + 6) {
                int k = _r.Next(8);
                sb.Append(k == 0 ? Text() : k == 1 ? "\n" : k == 2 ? "\r\n" : k == 3 ? "\t" : k == 4 ? "\x1b[A" : k == 5 ? "\0" : k == 6 ? "\x7f" : "x");
            }
            if (_r.NextDouble() < 0.9) {
                sb.Append("\x1b[201~");
            }
            return sb.ToString();
        }

        /// <summary>Bytes no terminal sends: random bytes, overlong numbers, cut sequences, broken UTF-8, focus reports.</summary>
        public byte[] Garbage() {
            double p = _r.NextDouble();
            if (p < 0.3) {
                byte[] b = new byte[_r.Next(1, 25)];
                _r.NextBytes(b);
                return b;
            }
            if (p < 0.5) {
                string[] nums = { "0", "1", "99999999999", "-1", "65535", "2147483648" };
                StringBuilder sb = new StringBuilder("\x1b[");
                int n = _r.Next(7);
                for (int i = 0; i < n; i++) {
                    sb.Append(i > 0 ? ";" : "").Append(nums[_r.Next(nums.Length)]);
                }
                sb.Append("~ABCDMmHFPQRSZu<?"[_r.Next(17)]);
                return Encoding.ASCII.GetBytes(sb.ToString());
            }
            if (p < 0.6) {
                string[] nums = { "0", "-5", "99999999", "255", "1099511627776" };
                StringBuilder sb = new StringBuilder("\x1b[<");
                int n = _r.Next(6);
                for (int i = 0; i < n; i++) {
                    sb.Append(i > 0 ? ";" : "").Append(nums[_r.Next(nums.Length)]);
                }
                string[] ends = { "M", "m", "" };
                sb.Append(ends[_r.Next(3)]);
                return Encoding.ASCII.GetBytes(sb.ToString());
            }
            if (p < 0.7) {
                string[] cut = { "\x1b", "\x1b[", "\x1bO", "\x1b[1;", "\x1b[<0;", "\x1b]0;x\x07", "\x1bP", "\x1b\x1b\x1b" };
                return Encoding.ASCII.GetBytes(cut[_r.Next(cut.Length)]);
            }
            if (p < 0.8) {
                byte[][] bad = {
                    new byte[] { 0xc3 }, new byte[] { 0xe2, 0x82 }, new byte[] { 0xf0, 0x9f, 0x98 }, new byte[] { 0xff, 0xfe },
                    new byte[] { 0xed, 0xa0, 0x80 }, new byte[] { 0xc0, 0xaf },
                };
                return bad[_r.Next(bad.Length)];
            }
            if (p < 0.9) {
                return Encoding.ASCII.GetBytes(_r.Next(2) == 0 ? "\x1b[I" : "\x1b[O");
            }
            byte[] x10 = { 0x1b, (byte)'[', (byte)'M', 0, 0, 0 };
            for (int i = 3; i < 6; i++) {
                x10[i] = (byte)_r.Next(32, 256);
            }
            return x10;
        }

        /// <summary>A new size: mostly usual, sometimes tiny or huge.</summary>
        public FuzzEvent Resize() {
            double p = _r.NextDouble();
            if (p < 0.1) {
                return new FuzzEvent(_r.Next(1, 13), _r.Next(1, 7));
            }
            if (p < 0.2) {
                return new FuzzEvent(_r.Next(200, 401), _r.Next(80, 201));
            }
            return new FuzzEvent(_r.Next(30, 161), _r.Next(10, 61));
        }

        /// <summary>The next random event for a terminal of w x h.</summary>
        public FuzzEvent Next(int w, int h) {
            string[] kinds = { "text", "key", "menu", "click", "mouse", "drag", "paste", "garbage", "resize" };
            int[] weights = { 14, 30, 10, 14, 8, 5, 3, 4, 2 };
            int total = 0;
            for (int i = 0; i < weights.Length; i++) {
                total += weights[i];
            }
            int v = _r.Next(total);
            int k = 0;
            while (v >= weights[k]) {
                v -= weights[k];
                k++;
            }
            switch (kinds[k]) {
                case "text": return Utf8(Text());
                case "key": return Utf8(Key());
                case "menu": return Utf8(Menu());
                case "click": return Utf8(Click(w, h));
                case "mouse": return Utf8(Mouse(w, h));
                case "drag": return Utf8(Drag(w, h));
                case "paste": return Utf8(Paste());
                case "garbage": return new FuzzEvent(Garbage());
                default: return Resize();
            }
        }

        /// <summary>An event of UTF-8 text.</summary>
        static FuzzEvent Utf8(string s) {
            return new FuzzEvent(Encoding.UTF8.GetBytes(s));
        }
    }

    /// <summary>Runs a program under random or replayed input and records what goes wrong.</summary>
    public sealed class UiFuzzer {
        readonly IFuzzTarget _target;
        readonly FuzzOptions _o;
        readonly HashSet<string> _seen = new HashSet<string>();
        readonly FuzzResult _result = new FuzzResult();

        /// <summary>Fuzzer for a program.</summary>
        public UiFuzzer(IFuzzTarget target, FuzzOptions options) {
            _target = target;
            _o = options;
        }

        /// <summary>Runs until the time is up (or the replay ends, or a hang); returns the counts.</summary>
        public FuzzResult Run() {
            if (FileGuard.Root == null) {
                FileGuard.Root = Directory.GetCurrentDirectory();     // random keys save only in the fuzz folder
            }
            Directory.CreateDirectory(_o.OutDir);
            FuzzGenerator gen = new FuzzGenerator(_o.Seed);
            if (!string.IsNullOrEmpty(_o.MenuLetters)) {
                gen.MenuLetters = _o.MenuLetters;
            }
            List<FuzzEvent> replay = null;
            string[] replayArgs = null;
            if (!string.IsNullOrEmpty(_o.Replay)) {
                replay = ReadTrace(_o.Replay, out replayArgs);
            }
            long end = Environment.TickCount64 + (long)(_o.Seconds * 1000);
            while (Environment.TickCount64 < end || replay != null) {
                string[] args = replayArgs;
                if (args == null) {
                    args = _o.Args.Length > 0 && gen.Random.NextDouble() < 0.9 ? new string[] { _o.Args[gen.Random.Next(_o.Args.Length)] } : new string[0];
                }
                bool more = Session(gen, replay, args, end);
                if (!more) {
                    break;
                }
            }
            return _result;
        }

        /// <summary>One run of the program; false when the whole fuzz run must stop.</summary>
        bool Session(FuzzGenerator gen, List<FuzzEvent> replay, string[] args, long end) {
            _result.Sessions++;
            VirtualTerminal term = new VirtualTerminal(_o.Width, _o.Height);
            List<FuzzEvent> trace = new List<FuzzEvent>();
            List<Exception> errors = new List<Exception>();
            Exception fatal = null;
            UiApp app = null;
            Thread t = new Thread(delegate() {
                try {
                    _target.Run(term, args, delegate(UiApp a) {
                        app = a;
                        a.Overflows = new HashSet<string>();
                        a.ErrorSink = delegate(Exception ex) {
                            lock (errors) {
                                errors.Add(ex);
                            }
                        };
                    });
                } catch (Exception ex) {
                    fatal = ex;
                }
                term.Close();       // a program that ended takes no more input: the fuzzer must not wait for it
            }, 16 << 20);
            t.IsBackground = true;
            t.Name = "fuzz-ui";
            t.Start();
            if (!term.WaitIdle(_o.StartTimeoutMs) && t.IsAlive) {
                Finding("hang", "the program did not come up within " + _o.StartTimeoutMs + " ms", trace, args);
                _result.Hang = true;
                return false;
            }
            int steps = 0;
            while (replay != null ? replay.Count > 0 : Environment.TickCount64 < end) {
                FuzzEvent e;
                if (replay != null) {
                    e = replay[0];
                    replay.RemoveAt(0);
                } else {
                    e = gen.Next(term.Width, term.Height);
                }
                trace.Add(e);
                _result.Events++;
                steps++;
                if (e.Bytes == null) {
                    term.Resize(e.Width, e.Height);
                } else {
                    term.Send(e.Bytes);
                }
                int extra = e.Bytes == null ? 0 : e.Bytes.Length / 20;      // big pastes take longer
                bool idle = term.WaitIdle(_o.StepTimeoutMs + extra);
                if (!idle && t.IsAlive) {
                    // a program that runs on (the debugger continues an endless loop) stops at Ctrl+C like on a console
                    term.Send(new byte[] { 3 });
                    idle = term.WaitIdle(_o.StepTimeoutMs);
                    if (idle) {
                        _o.Log.WriteLine("note: event " + _result.Events + " of session " + _result.Sessions + " needed Ctrl+C to end");
                    }
                }
                if (!idle && t.IsAlive) {
                    string first = "";
                    lock (errors) {
                        if (errors.Count > 0) {
                            first = "errors meanwhile: " + errors.Count + ", the first:\n" + errors[0] + "\n";
                        }
                    }
                    Finding("hang", "the program did not take its input within " + _o.StepTimeoutMs + " ms (" + term.Pending + " bytes waiting)\n" + first + Stacks(), trace, args);
                    _result.Hang = true;
                    return false;
                }
                List<Exception> got = new List<Exception>();
                lock (errors) {
                    got.AddRange(errors);
                    errors.Clear();
                }
                for (int i = 0; i < got.Count; i++) {
                    string key = Key(got[i]);
                    if (_seen.Add(key)) {
                        Finding("internal", got[i].ToString(), trace, args);
                    }
                }
                if (app != null && app.Overflows != null) {
                    List<string> cut = new List<string>();
                    lock (app.Overflows) {
                        cut.AddRange(app.Overflows);
                        app.Overflows.Clear();
                    }
                    for (int i = 0; i < cut.Count; i++) {
                        if (_seen.Add("overflow " + cut[i])) {
                            Finding("overflow", "text cut at the frame: " + cut[i], trace, args);
                        }
                    }
                }
                if (!t.IsAlive) {
                    if (fatal != null) {
                        if (_seen.Add(Key(fatal))) {
                            Finding("crash", fatal.ToString(), trace, args);
                        }
                    } else {
                        _result.Quits++;
                    }
                    return true;
                }
                if (app != null && _o.Invariant != null) {
                    string broken = _o.Invariant(app);
                    if (broken != null && _seen.Add("invariant " + broken.Split(':')[0])) {
                        Finding("invariant", broken, trace, args);
                    }
                }
                if (steps % 50 == 0 && GC.GetTotalMemory(false) > _o.MaxMemory) {
                    GC.Collect();
                    long mem = GC.GetTotalMemory(true);
                    if (mem > _o.MaxMemory && _seen.Add("memory")) {
                        Finding("memory", "managed heap " + (mem >> 20) + " MB", trace, args);
                    }
                }
                if (replay == null && steps >= _o.SessionEvents) {
                    break;
                }
            }
            if (_o.DumpScreen && app != null && app.Screen != null) {
                _o.Log.Write(app.Screen.GetText());
            }
            Stop(app, term, t);
            return replay == null || replay.Count > 0;
        }

        /// <summary>The thread stacks of this process from the stack tool (empty without one).</summary>
        string Stacks() {
            if (string.IsNullOrEmpty(_o.StackTool)) {
                return "";
            }
            try {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(_o.StackTool);
                psi.ArgumentList.Add("report");
                psi.ArgumentList.Add("-p");
                psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.UseShellExecute = false;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi)) {
                    string s = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(30000);
                    return s;
                }
            } catch (Exception ex) {
                return "(no stacks: " + ex.Message + ")";
            }
        }

        /// <summary>
        /// Runs the events once without saving anything; returns the keys of the errors (internal, crash) and "hang"
        /// when the program stopped taking input (its thread is then left behind).
        /// </summary>
        List<string> Probe(List<FuzzEvent> events, string[] args) {
            List<string> keys = new List<string>();
            VirtualTerminal term = new VirtualTerminal(_o.Width, _o.Height);
            List<Exception> errors = new List<Exception>();
            Exception fatal = null;
            UiApp app = null;
            Thread t = new Thread(delegate() {
                try {
                    _target.Run(term, args, delegate(UiApp a) {
                        app = a;
                        a.ErrorSink = delegate(Exception ex) {
                            lock (errors) {
                                errors.Add(ex);
                            }
                        };
                    });
                } catch (Exception ex) {
                    fatal = ex;
                }
                term.Close();       // a program that ended takes no more input: the fuzzer must not wait for it
            }, 16 << 20);
            t.IsBackground = true;
            t.Start();
            bool hang = !term.WaitIdle(_o.StartTimeoutMs) && t.IsAlive;
            for (int i = 0; i < events.Count && !hang && t.IsAlive; i++) {
                FuzzEvent e = events[i];
                if (e.Bytes == null) {
                    term.Resize(e.Width, e.Height);
                } else {
                    term.Send(e.Bytes);
                }
                int extra = e.Bytes == null ? 0 : e.Bytes.Length / 20;
                hang = !term.WaitIdle(_o.StepTimeoutMs + extra) && t.IsAlive;
                if (hang) {
                    term.Send(new byte[] { 3 });
                    hang = !term.WaitIdle(_o.StepTimeoutMs) && t.IsAlive;
                }
            }
            if (hang) {
                keys.Add("hang");
            } else {
                Stop(app, term, t);
            }
            lock (errors) {
                for (int i = 0; i < errors.Count; i++) {
                    string k = Key(errors[i]);
                    if (!keys.Contains(k)) {
                        keys.Add(k);
                    }
                }
            }
            if (fatal != null) {
                keys.Add(Key(fatal));
            }
            return keys;
        }

        /// <summary>
        /// Shrinks a trace to the fewest events that still give its first finding (delta debugging: drops chunks of
        /// events, then cuts long events); writes PATH.min.jsonl and returns its path, null when the trace finds nothing.
        /// </summary>
        public string Minimize(string path) {
            string[] args;
            List<FuzzEvent> events = ReadTrace(path, out args);
            List<string> first = Probe(events, args);
            if (first.Count == 0) {
                _o.Log.WriteLine("the trace gives no finding");
                return null;
            }
            string want = first[first.Count - 1] == "hang" && first.Count > 1 ? first[0] : first[first.Count - 1];
            if (first.Contains("hang")) {
                want = "hang";
            }
            _o.Log.WriteLine("minimizing " + events.Count + " events for: " + want);
            int n = 2;
            while (events.Count >= 2) {
                int chunk = (events.Count + n - 1) / n;
                bool removed = false;
                for (int start = 0; start < events.Count; start += chunk) {
                    List<FuzzEvent> rest = new List<FuzzEvent>();
                    for (int i = 0; i < events.Count; i++) {
                        if (i < start || i >= start + chunk) {
                            rest.Add(events[i]);
                        }
                    }
                    if (Probe(rest, args).Contains(want)) {
                        events = rest;
                        removed = true;
                        _o.Log.WriteLine("  " + events.Count + " events");
                        break;
                    }
                }
                if (removed) {
                    n = Math.Max(n - 1, 2);
                } else if (n >= events.Count) {
                    break;
                } else {
                    n = Math.Min(events.Count, n * 2);
                }
            }
            // long events (pastes, garbage): halve them while the finding stays
            for (int i = 0; i < events.Count; i++) {
                while (events[i].Bytes != null && events[i].Bytes.Length > 16) {
                    byte[] b = events[i].Bytes;
                    byte[] half = new byte[b.Length / 2];
                    Array.Copy(b, half, half.Length);
                    FuzzEvent keep = events[i];
                    events[i] = new FuzzEvent(half);
                    if (!Probe(events, args).Contains(want)) {
                        events[i] = keep;
                        break;
                    }
                }
            }
            string outPath = Path.ChangeExtension(path, null) + ".min.jsonl";
            WriteTrace(outPath, events, args, _o.Width, _o.Height);
            _o.Log.WriteLine("minimized to " + events.Count + " events: " + outPath);
            return outPath;
        }

        /// <summary>Ends the program: Quit on its thread, then the input ends.</summary>
        static void Stop(UiApp app, VirtualTerminal term, Thread t) {
            if (app != null) {
                app.Post(delegate() {
                    app.Quit = true;
                });
            }
            term.Close();
            t.Join(5000);
        }

        /// <summary>Key of an error for removing doubles: its type and the first frame of the program's own code.</summary>
        static string Key(Exception ex) {
            string frame = "?";
            string st = ex.StackTrace ?? "";
            string[] lines = st.Split('\n');
            for (int i = 0; i < lines.Length; i++) {
                string l = lines[i].Trim();
                if (l.StartsWith("at ", StringComparison.Ordinal) && !l.StartsWith("at System.", StringComparison.Ordinal) && !l.StartsWith("at Microsoft.", StringComparison.Ordinal)) {
                    int p = l.IndexOf(" in ", StringComparison.Ordinal);
                    frame = p > 0 ? l.Substring(0, p) : l;
                    break;
                }
            }
            return ex.GetType().FullName + " @ " + frame;
        }

        /// <summary>Saves a finding (text and replayable trace) and reports it.</summary>
        void Finding(string kind, string detail, List<FuzzEvent> trace, string[] args) {
            string name = "finding-" + _o.Seed + "-" + _result.Findings + "-" + kind;
            _result.Findings++;
            string context = _o.Context != null ? _o.Context() + "\n" : "";
            File.WriteAllText(Path.Combine(_o.OutDir, name + ".txt"), kind + "\n" + context + detail + "\n", TextEncoding.Utf8);
            WriteTrace(Path.Combine(_o.OutDir, name + ".jsonl"), trace, args, _o.Width, _o.Height);
            string first = detail.Split('\n')[0];
            _o.Log.WriteLine("FINDING " + kind + ": " + first + " (" + name + ")");
        }

        /// <summary>Writes a trace: a header with size and arguments, then one event per line.</summary>
        public static void WriteTrace(string path, List<FuzzEvent> trace, string[] args, int width, int height) {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"size\": [" + width + ", " + height + "], \"args\": " + JsonSerializer.Serialize(args) + "}\n");
            for (int i = 0; i < trace.Count; i++) {
                FuzzEvent e = trace[i];
                if (e.Bytes == null) {
                    sb.Append("{\"r\": [" + e.Width + ", " + e.Height + "]}\n");
                } else {
                    sb.Append("{\"k\": \"" + Convert.ToHexString(e.Bytes).ToLowerInvariant() + "\"}\n");
                }
            }
            File.WriteAllText(path, sb.ToString());
        }

        /// <summary>Reads a trace written by WriteTrace or by fuzz.py.</summary>
        public static List<FuzzEvent> ReadTrace(string path, out string[] args) {
            List<FuzzEvent> list = new List<FuzzEvent>();
            args = new string[0];
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++) {
                if (lines[i].Trim().Length == 0) {
                    continue;
                }
                using (JsonDocument d = JsonDocument.Parse(lines[i])) {
                    JsonElement r = d.RootElement;
                    JsonElement v;
                    if (r.TryGetProperty("k", out v)) {
                        list.Add(new FuzzEvent(Convert.FromHexString(v.GetString())));
                    } else if (r.TryGetProperty("r", out v)) {
                        list.Add(new FuzzEvent(v[0].GetInt32(), v[1].GetInt32()));
                    } else if (r.TryGetProperty("args", out v) && v.ValueKind == JsonValueKind.Array) {
                        List<string> a = new List<string>();
                        for (int j = 0; j < v.GetArrayLength(); j++) {
                            a.Add(v[j].GetString());
                        }
                        args = a.ToArray();
                    }
                }
            }
            return list;
        }
    }
}
