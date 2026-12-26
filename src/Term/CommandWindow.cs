// The terminal pane of the library: a pane around a CommandBox (CommandBox.cs).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The terminal panel: a shell around a CommandBox.</summary>
    public sealed class CommandWindow : TextWindow {
        /// <summary>The command panel the pane shows.</summary>
        public readonly CommandBox Commands;

        /// <summary>Terminal panel starting in the current folder.</summary>
        public CommandWindow(UiApp app) : base(app, "Terminal", null) {
            Commands = new CommandBox(app, Box);
            Commands.Host = this;
            Site = DockSite.Bottom;
            HelpContext = "window:terminal";
        }

        /// <summary>Fuzzing: no programs are started</summary>
        public static ref bool NoProcesses {
            get { return ref CommandBox.NoProcesses; }
        }

        /// <summary>Lines the terminal keeps (setting terminallines)</summary>
        public static ref int MaxLines {
            get { return ref CommandBox.MaxLines; }
        }

        /// <summary>The command line at the bottom.</summary>
        public InputLine Cmd {
            get { return Commands.Cmd; }
        }

        /// <summary>The working folder of the commands.</summary>
        public string Folder {
            get { return Commands.Folder; }
            set { Commands.Folder = value; }
        }

        /// <summary>Number of jobs still running.</summary>
        public int Running {
            get { return Commands.Running; }
        }

        /// <summary>Empties the output.</summary>
        public void Clear() {
            Commands.Clear();
        }

        /// <summary>Ctrl+C: stops the newest running job.</summary>
        public void StopNewest() {
            Commands.StopNewest();
        }

        /// <summary>Stops every job (the IDE closes).</summary>
        public void StopAll() {
            Commands.StopAll();
        }

        /// <summary>One row less for the command line.</summary>
        protected override int TextRows {
            get { return Math.Max(1, Inner.H - 1); }
        }

        /// <summary>The panel, laid into the window as it is now.</summary>
        CommandBox Laid() {
            Commands.Bounds = Inner;
            return Commands;
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            int n = Running;
            Title = n > 0 ? "Terminal (" + n + " running)" : "Terminal";
            Laid().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Laid().OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Laid().OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Commands.FooterKeys();
        }
    }
}
