// A shell command panel as a control: each command line runs in the background (sh -c on Unix, cmd /c on Windows) in the
// panel's folder; its output streams into the panel while the program stays usable, several jobs at once.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>One running command of the terminal.</summary>
    sealed class TerminalJob {
        public int Number;
        public string Command;
        public Process Proc;
    }

    /// <summary>Shell commands in a control: output above, the command line with the folder as prompt below.</summary>
    public sealed class CommandBox : Control {

        /// <summary>Fuzzing: no programs are started</summary>
        public static bool NoProcesses;
        /// <summary>The command line at the bottom.</summary>
        public InputLine Cmd { get; set; }
        /// <summary>The working folder of the commands.</summary>
        public string Folder { get; set; }
        /// <summary>Lines the terminal keeps (setting terminallines)</summary>
        public static int MaxLines = 5000;
        /// <summary>The text box that shows the output.</summary>
        public readonly LineList Output;
        readonly List<string> _out = new List<string>();
        readonly List<string> _history = new List<string>();
        readonly List<TerminalJob> _jobs = new List<TerminalJob>();
        int _nextJob = 1;
        static readonly Regex Escapes = new Regex("\u001b\\[[0-9;?]*[ -/]*[@-~]|\u001b\\][^\u0007\u001b]*(\u0007|\u001b\\\\)|\u001b[()][0-9A-B]");

        /// <summary>A command panel whose output goes into a text box; it starts in the current folder.</summary>
        public CommandBox(UiApp app, LineList output) {
            App = app;
            Output = output;
            Output.Pick = false;
            Output.Source = Snapshot;
            Output.Follow = true;
            Output.AutoRefresh = true;
            Folder = Directory.GetCurrentDirectory();
            Cmd = new InputLine(0, 0, 10, "");
            Cmd.Placeholder = "A shell command";
            Cmd.App = app;
            Cmd.History = _history;
            Add("Commands run in the background in " + Folder + "; Ctrl+C stops the newest job, jobs lists them.");
        }

        /// <summary>A copy of the output lines (filled by the jobs' threads).</summary>
        List<string> Snapshot() {
            lock (_out) {
                return new List<string>(_out);
            }
        }

        /// <summary>Appends one output line (escape sequences removed); the oldest lines go beyond MaxLines.</summary>
        void Add(string line) {
            string clean = Escapes.Replace(line, "").Replace("\r", "");
            lock (_out) {
                _out.Add(clean);
                while (_out.Count > Math.Max(100, MaxLines)) {
                    _out.RemoveAt(0);
                }
            }
        }

        /// <summary>Number of jobs still running.</summary>
        public int Running {
            get {
                lock (_jobs) {
                    return _jobs.Count;
                }
            }
        }

        /// <summary>The prompt: the last part of the folder.</summary>
        string Prompt {
            get {
                string name = Path.GetFileName(Folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                return (name.Length > 0 ? name : Folder) + "> ";
            }
        }

        /// <summary>Draws output and the command line.</summary>
        public override void Draw(Screen s) {
            Output.Bounds = new Rect(Bounds.X, Bounds.Y, Bounds.W, Math.Max(1, Bounds.H - 1));
            Output.DrawState(s);
            Rect r = Bounds;
            int y = r.Y + r.H - 1;
            string p = Prompt;
            if (p.Length > r.W / 2) {
                int keep = Math.Max(0, r.W / 2 - 1);        // the end of the folder stays, "…" stands for the rest
                p = "…" + p.Substring(p.Length - keep);
            }
            s.Fill(new Rect(r.X, y, r.W, 1), ' ', App.Theme.Tool);
            s.Text(r.X + 1, y, p, App.Theme.HelpHeading);
            int cx = r.X + 1 + p.Length;
            Cmd.Width = Math.Max(4, r.X + r.W - cx - 1);
            Cmd.Bounds = new Rect(cx, y, Cmd.Width, 1);
            Dialog fake = new Dialog("", 0, 0);
            fake.Focus = Focused && (Host == null || App.Modal.Count == 0) && !App.MenuActive ? Cmd : null;
            Cmd.Parent = fake;
            Cmd.DrawState(s);
        }

        /// <summary>Typing goes to the command line; Enter runs it, Ctrl+C stops the newest job, Ctrl+L clears.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Enter) {
                string c = Cmd.Text.Trim();
                Cmd.Text = "";
                Cmd.Pos = 0;
                if (c.Length > 0) {
                    _history.Remove(c);
                    _history.Add(c);
                }
                Output.Follow = true;
                Run(c);
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && (e.Ch == 'C' || e.Ch == 'c')) {
                StopNewest();
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && (e.Ch == 'L' || e.Ch == 'l')) {
                Clear();
                return true;
            }
            if (e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) {
                Output.Follow = false;
                return Output.OnKey(e);
            }
            if (e.Is(KeyCode.End, true, false, false)) {
                Output.Follow = true;
                return true;
            }
            return Cmd.OnKey(e);
        }

        /// <summary>The wheel scrolls back; scrolling to the end follows the output again.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp) {
                Output.Follow = false;
            }
            bool r = Output.OnMouse(e);
            if (e.Mouse == MouseKind.WheelDown && Output.FirstLine >= Math.Max(0, Output.Lines.Count - Output.Rows)) {
                Output.Follow = true;
            }
            return r;
        }

        /// <summary>Footer keys of the terminal.</summary>
        public List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~F1~ Help", "help.context"));
            k.Add(new StatusItem("~Enter~ Run", "key:Enter"));
            k.Add(new StatusItem("~↑↓~ History", "key:Up"));
            if (Running > 0) {
                k.Add(new StatusItem("~Ctrl+C~ Stop job", "key:Ctrl+C"));
            }
            k.Add(new StatusItem("~Ctrl+L~ Clear", "key:Ctrl+L"));
            k.Add(new StatusItem("~PgUp~ Scroll Back", "key:PgUp"));
            return k;
        }

        /// <summary>Empties the output.</summary>
        public void Clear() {
            lock (_out) {
                _out.Clear();
            }
            Output.FirstLine = 0;
        }

        /// <summary>Runs a command line: the built-ins cd, clear/cls, jobs and kill, else a background job.</summary>
        void Run(string c) {
            Add(Prompt + c);
            if (c.Length == 0) {
                return;
            }
            string word = c;
            string rest = "";
            int sp = c.IndexOf(' ');
            if (sp > 0) {
                word = c.Substring(0, sp);
                rest = c.Substring(sp + 1).Trim();
            }
            if (word == "cd") {
                ChangeFolder(rest);
                return;
            }
            if (word == "clear" || word == "cls") {
                Clear();
                return;
            }
            if (word == "jobs") {
                lock (_jobs) {
                    if (_jobs.Count == 0) {
                        Add("no jobs running");
                    }
                    for (int i = 0; i < _jobs.Count; i++) {
                        Add("[" + _jobs[i].Number + "] " + _jobs[i].Command);
                    }
                }
                return;
            }
            if (word == "kill" && rest.Length > 0) {
                int n;
                if (int.TryParse(rest.TrimStart('%'), out n)) {
                    Stop(n);
                    return;
                }
            }
            Start(c);
        }

        /// <summary>cd: changes the terminal's folder (no argument: the folder the program started in).</summary>
        void ChangeFolder(string arg) {
            string target = arg.Trim('"');
            if (target.Length == 0) {
                target = Directory.GetCurrentDirectory();
            } else if (target == "~") {
                target = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            } else if (!Path.IsPathRooted(target)) {
                target = Path.Combine(Folder, target);
            }
            target = Path.GetFullPath(target);
            if (!Directory.Exists(target)) {
                Add("cd: no such folder: " + arg);
                return;
            }
            Folder = target;
        }

        /// <summary>Starts a command as a background job whose output lines stream into the panel.</summary>
        void Start(string c) {
            if (CommandBox.NoProcesses) {
                Add("starting programs is off (fuzzing): " + c);
                return;
            }
            ProcessStartInfo psi;
            if (OperatingSystem.IsWindows()) {
                psi = new ProcessStartInfo(Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe");
                // UTF-8 code page first, so the output decodes like on the other systems
                psi.Arguments = "/d /s /c \"chcp 65001 >nul & " + c + "\"";
            } else {
                psi = new ProcessStartInfo("/bin/sh");
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add(c);
            }
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Folder;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            psi.Environment["TERM"] = "dumb";
            TerminalJob job = new TerminalJob();
            job.Command = c;
            job.Proc = new Process();
            job.Proc.StartInfo = psi;
            job.Proc.EnableRaisingEvents = true;
            job.Proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs a) {
                if (a.Data != null) {
                    Add(a.Data);
                }
            };
            job.Proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs a) {
                if (a.Data != null) {
                    Add(a.Data);
                }
            };
            job.Proc.Exited += delegate(object sender, EventArgs a) {
                Finished(job);
            };
            lock (_jobs) {
                job.Number = _nextJob++;    // listed before it starts: a command that ends at once must not stay "running"
                _jobs.Add(job);
            }
            try {
                job.Proc.Start();
            } catch (System.ComponentModel.Win32Exception ex) {
                lock (_jobs) {
                    _jobs.Remove(job);
                }
                Add("cannot start the shell: " + ex.Message);
                return;
            }
            job.Proc.StandardInput.Close();
            job.Proc.BeginOutputReadLine();
            job.Proc.BeginErrorReadLine();
        }

        /// <summary>A job ended: its exit status goes into the output.</summary>
        void Finished(TerminalJob job) {
            // the last output lines arrive before the end of the stream
            try {
                job.Proc.WaitForExit();
            } catch (InvalidOperationException) {
            }
            int code = -1;
            try {
                code = job.Proc.ExitCode;
            } catch (InvalidOperationException) {
            }
            bool others;
            lock (_jobs) {
                _jobs.Remove(job);
                others = _jobs.Count > 0;
            }
            if (code != 0 || others) {
                Add("[" + job.Number + "] " + (code == 0 ? "done" : "exit status " + code) + ": " + job.Command);
            }
        }

        /// <summary>Ctrl+C: stops the newest running job.</summary>
        public void StopNewest() {
            TerminalJob last = null;
            lock (_jobs) {
                if (_jobs.Count > 0) {
                    last = _jobs[_jobs.Count - 1];
                }
            }
            if (last == null) {
                Add("no job to stop");
                return;
            }
            Stop(last.Number);
        }

        /// <summary>Stops a job with all its child processes.</summary>
        void Stop(int number) {
            TerminalJob job = null;
            lock (_jobs) {
                for (int i = 0; i < _jobs.Count; i++) {
                    if (_jobs[i].Number == number) {
                        job = _jobs[i];
                    }
                }
            }
            if (job == null) {
                Add("kill: no job " + number);
                return;
            }
            try {
                job.Proc.Kill(true);
                Add("[" + number + "] stopped: " + job.Command);
            } catch (InvalidOperationException) {
            } catch (System.ComponentModel.Win32Exception ex) {
                Add("kill: " + ex.Message);
            }
        }

        /// <summary>Stops every job (the IDE closes).</summary>
        public void StopAll() {
            List<TerminalJob> all;
            lock (_jobs) {
                all = new List<TerminalJob>(_jobs);
            }
            for (int i = 0; i < all.Count; i++) {
                try {
                    all[i].Proc.Kill(true);
                } catch (InvalidOperationException) {
                } catch (System.ComponentModel.Win32Exception) {
                }
            }
        }
    }
}
