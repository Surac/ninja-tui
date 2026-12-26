// A pane around a ProgramBox (ProgramBox.cs): the console of a program that runs inside the host program.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A pane that shows a program's console and sends it the keys: a shell around a ProgramBox.</summary>
    public sealed class ProgramWindow : TextWindow {
        /// <summary>The console the pane shows.</summary>
        public readonly ProgramBox Program;

        /// <summary>Program pane with a title.</summary>
        public ProgramWindow(UiApp app, string title) : base(app, title, null) {
            Program = new ProgramBox(app, Box);
            Program.Host = this;
            Site = DockSite.Bottom;
            HelpContext = "window:program";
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
