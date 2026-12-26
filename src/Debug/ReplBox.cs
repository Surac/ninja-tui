// A read-eval-print panel as a control: output lines above, an input line with history and Tab completion at the bottom. The
// program decides what a line does (OnLine) and writes its answers with Write; NjTui knows nothing of the language.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A read-eval-print panel in a control: output lines above, an input line with history and Tab completion below.</summary>
    public sealed class ReplBox : Control {

        /// <summary>The input line at the bottom.</summary>
        public InputLine Input { get; set; }
        /// <summary>Shown before the input line.</summary>
        public string Prompt { get; set; } = "> ";
        /// <summary>A line was entered</summary>
        public Action<string> OnLine { get; set; }
        /// <summary>The names that start with a prefix (Tab)</summary>
        public Func<string, List<string>> Complete { get; set; }
        /// <summary>The language typed here: without Complete, Tab completes with the keywords of its language service (null: none).</summary>
        public SourceKind Kind { get; set; }
        /// <summary>Ctrl+C</summary>
        public Action OnInterrupt { get; set; }
        /// <summary>Most output lines kept; older ones are dropped.</summary>
        public static int MaxLines = 5000;
        /// <summary>The text box that shows the output.</summary>
        public readonly LineList Output;
        readonly List<string> _out = new List<string>();
        readonly List<string> _history = new List<string>();
        readonly StringBuilder _partial = new StringBuilder();

        /// <summary>A panel whose output goes into a text box (made by the host, or a new one).</summary>
        public ReplBox(UiApp app, LineList output) {
            App = app;
            Output = output;
            Output.Pick = false;
            Output.Source = Snapshot;
            Output.Follow = true;
            Output.AutoRefresh = true;
            Input = new InputLine(0, 0, 10, "");
            Input.App = app;
            Input.History = _history;
        }

        /// <summary>A copy of the output lines, the unfinished one last.</summary>
        List<string> Snapshot() {
            lock (_out) {
                List<string> l = new List<string>(_out);
                if (_partial.Length > 0) {
                    l.Add(_partial.ToString());
                }
                return l;
            }
        }

        /// <summary>Appends text; "\n" ends a line.</summary>
        public void Write(string text) {
            lock (_out) {
                for (int i = 0; i < text.Length; i++) {
                    char c = text[i];
                    if (c == '\n') {
                        _out.Add(_partial.ToString());
                        _partial.Clear();
                    } else if (c != '\r') {
                        _partial.Append(c);
                    }
                }
                while (_out.Count > Math.Max(100, MaxLines)) {
                    _out.RemoveAt(0);
                }
            }
        }

        /// <summary>A TextWriter that writes into the panel (for programs that print with a writer).</summary>
        public TextWriter Writer() {
            return new PanelWriter(this);
        }

        /// <summary>Removes all output.</summary>
        public void Clear() {
            lock (_out) {
                _out.Clear();
                _partial.Clear();
            }
            Output.FirstLine = 0;
        }

        /// <summary>The output and the input line with its prompt.</summary>
        public override void Draw(Screen s) {
            Output.Bounds = new Rect(Bounds.X, Bounds.Y, Bounds.W, Math.Max(1, Bounds.H - 1));
            Output.DrawState(s);
            Rect r = Bounds;
            int y = r.Y + r.H - 1;
            s.Fill(new Rect(r.X, y, r.W, 1), ' ', App.Theme.Tool);
            s.Text(r.X + 1, y, Prompt, App.Theme.HelpHeading);
            int cx = r.X + 1 + Prompt.Length;
            Input.Width = Math.Max(4, r.X + r.W - cx - 1);
            Input.Bounds = new Rect(cx, y, Input.Width, 1);
            Dialog fake = new Dialog("", 0, 0);
            fake.Focus = Focused && (Host == null || App.Modal.Count == 0) && !App.MenuActive ? Input : null;
            Input.Parent = fake;
            Input.DrawState(s);
        }

        /// <summary>Enter runs the line, Tab completes the word before the cursor, Ctrl+C interrupts, Ctrl+L clears.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Enter) {
                string line = Input.Text;
                Input.Text = "";
                Input.Pos = 0;
                if (line.Trim().Length > 0) {
                    _history.Remove(line);
                    _history.Add(line);
                }
                Output.Follow = true;
                lock (_out) {
                    if (_partial.Length > 0) {
                        _out.Add(_partial.ToString());
                        _partial.Clear();
                    }
                    _out.Add(Prompt + line);
                }
                if (OnLine != null) {
                    OnLine(line);
                }
                return true;
            }
            if (e.Code == KeyCode.Tab && !e.Shift && (Complete != null || Kind != null)) {
                CompleteWord();
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && (e.Ch == 'C' || e.Ch == 'c')) {
                if (OnInterrupt != null) {
                    OnInterrupt();
                }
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
            return Input.OnKey(e);
        }

        /// <summary>Completes the word before the cursor: one match is inserted, several are listed.</summary>
        void CompleteWord() {
            string t = Input.Text;
            int pos = Math.Min(Input.Pos, t.Length);
            int start = pos;
            while (start > 0 && t[start - 1] != ' ') {
                start--;
            }
            string prefix = t.Substring(start, pos - start);
            if (prefix.Length == 0) {
                return;
            }
            List<string> m = Complete != null ? Complete(prefix) : Keywords(prefix);
            if (m.Count == 0) {
                return;
            }
            string common = m[0];
            for (int i = 1; i < m.Count; i++) {
                int k = 0;
                while (k < common.Length && k < m[i].Length && char.ToUpperInvariant(common[k]) == char.ToUpperInvariant(m[i][k])) {
                    k++;
                }
                common = common.Substring(0, k);
            }
            if (m.Count > 1 && common.Length <= prefix.Length) {
                Write(string.Join(" ", m) + "\n");
                return;
            }
            string insert = m.Count == 1 ? m[0] + " " : common;
            Input.Text = t.Substring(0, start) + insert + t.Substring(pos);
            Input.Pos = start + insert.Length;
        }

        /// <summary>The keywords of Kind's language service that start with prefix.</summary>
        List<string> Keywords(string prefix) {
            List<string> all = LanguageServices.For(Kind).Keywords();
            List<string> m = new List<string>();
            for (int i = 0; i < all.Count; i++) {
                if (all[i].StartsWith(prefix, StringComparison.Ordinal)) {
                    m.Add(all[i]);
                }
            }
            return m;
        }

        /// <summary>The keys of the panel for the status line.</summary>
        public List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~Enter~ Run", "key:Enter"));
            k.Add(new StatusItem("~Tab~ Complete", "key:Tab"));
            k.Add(new StatusItem("~↑↓~ History", "key:Up"));
            k.Add(new StatusItem("~Ctrl+C~ Stop", "key:Ctrl+C"));
            k.Add(new StatusItem("~Ctrl+L~ Clear", "key:Ctrl+L"));
            return k;
        }

        /// <summary>Writes into a panel.</summary>
        sealed class PanelWriter : TextWriter {
            readonly ReplBox _view;

            /// <summary>A writer for a panel.</summary>
            public PanelWriter(ReplBox view) {
                _view = view;
            }

            public override Encoding Encoding { get { return Encoding.UTF8; } }

            /// <summary>One character.</summary>
            public override void Write(char value) {
                _view.Write(value.ToString());
            }

            /// <summary>A string.</summary>
            public override void Write(string value) {
                if (value != null) {
                    _view.Write(value);
                }
            }

            /// <summary>A string and a line break.</summary>
            public override void WriteLine(string value) {
                _view.Write((value ?? "") + "\n");
            }

            /// <summary>A line break.</summary>
            public override void WriteLine() {
                _view.Write("\n");
            }
        }
    
        /// <summary>The wheel and clicks of the output.</summary>
        public override bool OnMouse(KeyEvent e) {
            return Output.OnMouse(e);
        }
    }
}
