// A pane around a ProgramBox (ProgramBox.cs): the console of a program that runs inside the host program.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A pane that shows a program's console and sends it the keys: a shell around a ProgramBox.</summary>
    public sealed class ProgramView : TextView {
        /// <summary>The console the pane shows.</summary>
        public readonly ProgramBox Program;

        /// <summary>Program pane with a title.</summary>
        public ProgramView(UiApp app, string title) : base(app, title, null) {
            Program = new ProgramBox(app, Box);
            Program.Host = this;
            Site = DockSite.Bottom;
            HelpContext = "window:program";
        }

        /// <summary>A key for the program (a byte)</summary>
        public Action<int> KeyInput {
            get { return Program.ToProgram; }
            set { Program.ToProgram = value; }
        }

        /// <summary>Ctrl+C</summary>
        public Action Interrupt {
            get { return Program.Interrupt; }
            set { Program.Interrupt = value; }
        }

        /// <summary>The program runs: keys go to it</summary>
        public bool Running {
            get { return Program.Running; }
            set { Program.Running = value; }
        }

        /// <summary>Most output lines kept; older ones are dropped.</summary>
        public static ref int MaxLines {
            get { return ref ProgramBox.MaxLines; }
        }

        /// <summary>Empties the pane.</summary>
        public void Clear() {
            Program.Clear();
        }

        /// <summary>Adds a whole line of the IDE's own (a start or end note) after the output.</summary>
        public void Note(string text) {
            Program.Note(text);
        }

        /// <summary>Output of the program (any thread).</summary>
        public void Append(byte[] data, int count) {
            Program.Append(data, count);
        }

        /// <summary>The console, laid into the window as it is now.</summary>
        ProgramBox Laid() {
            Program.Bounds = Inner;
            return Program;
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Laid().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Laid().OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Program.FooterKeys();
        }
    }
}
