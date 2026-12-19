// A link label (Windows SysLink): a text that does something when it is chosen, drawn like a link of the help
// (underlined, the link colour; the focus colour while it has the focus). Enter, Space, its hot letter or a click
// run Action, else the command; the status line shows Hint while the pointer is on it (Dialog hover).
using System;

namespace NjTui {

    // A clickable text in a dialog.
    public sealed class LinkLabel : Control {
        public string Text;
        public string Command;          // runs when chosen and there is no Action
        public Action Action;
        public string Hint = "";

        // Link at a position with its text ("~O~pen the manual") and command.
        public LinkLabel(int x, int y, string text, string command) {
            RX = x;
            RY = y;
            Text = text ?? "";
            Command = command;
            W = Hot.Length(Text);
            H = 1;
        }

        // Draws the text underlined in the link colour.
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            byte a = Focused ? t.HelpLinkSel : t.HelpLink;
            int end = s.HotText(Bounds.X, Bounds.Y, Text, a, a);
            for (int x = Bounds.X; x < end; x++) {
                s.SetStyle(x, Bounds.Y, Screen.StyleUnderline);
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        // Runs the link.
        public void Run() {
            if (Action != null) {
                Action();
            } else if (Command != null) {
                App.Execute(Command);
            }
        }

        // The hot letter of the text.
        public override char HotKey {
            get { return Hot.Letter(Text); }
        }

        // The hot letter chooses the link.
        public override void Press() {
            Owner.FocusOn(this);
            Run();
        }

        // Enter or Space chooses the link.
        public override bool OnKey(KeyEvent e) {
            if (!e.Ctrl && !e.Alt && (e.Code == KeyCode.Enter || (e.Code == KeyCode.Char && e.Ch == ' '))) {
                Run();
                return true;
            }
            return false;
        }

        // A click chooses the link.
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && e.Button == 0) {
                Run();
            }
            return true;
        }
    }
}
