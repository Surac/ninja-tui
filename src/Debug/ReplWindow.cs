// A pane around a ReplBox (ReplBox.cs): a read-eval-print panel.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>A read-eval-print pane: a shell around a ReplBox.</summary>
    public sealed class ReplWindow : TextWindow {
        /// <summary>The panel the pane shows.</summary>
        public readonly ReplBox Repl;

        /// <summary>An empty panel with a title, docked at the bottom.</summary>
        public ReplWindow(UiApp app, string title) : base(app, title, null) {
            Repl = new ReplBox(app, Box);
            Repl.Host = this;
            Site = DockSite.Bottom;
        }

        /// <summary>The input line at the bottom.</summary>
        public InputLine Input {
            get { return Repl.Input; }
        }

        /// <summary>Shown before the input line.</summary>
        public string Prompt {
            get { return Repl.Prompt; }
            set { Repl.Prompt = value; }
        }

        /// <summary>A line was entered</summary>
        public Action<string> OnLine {
            get { return Repl.OnLine; }
            set { Repl.OnLine = value; }
        }

        /// <summary>The names that start with a prefix (Tab)</summary>
        public Func<string, List<string>> Complete {
            get { return Repl.Complete; }
            set { Repl.Complete = value; }
        }

        /// <summary>The language typed here (see ReplBox.Kind).</summary>
        public SourceKind Kind {
            get { return Repl.Kind; }
            set { Repl.Kind = value; }
        }

        /// <summary>Ctrl+C</summary>
        public Action OnInterrupt {
            get { return Repl.OnInterrupt; }
            set { Repl.OnInterrupt = value; }
        }

        /// <summary>Most output lines kept; older ones are dropped.</summary>
        public static ref int MaxLines {
            get { return ref ReplBox.MaxLines; }
        }

        /// <summary>Appends text; "\n" ends a line.</summary>
        public void Write(string text) {
            Repl.Write(text);
        }

        /// <summary>A TextWriter that writes into the panel.</summary>
        public TextWriter Writer() {
            return Repl.Writer();
        }

        /// <summary>Removes all output.</summary>
        public void Clear() {
            Repl.Clear();
        }

        /// <summary>Rows for the output: all but the input row.</summary>
        protected override int TextRows {
            get { return Math.Max(1, Inner.H - 1); }
        }

        /// <summary>The panel, laid into the window as it is now.</summary>
        ReplBox Laid() {
            Repl.Bounds = Inner;
            return Repl;
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Laid().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Laid().OnKey(e);
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Repl.FooterKeys();
        }
    }
}
