// A link label (Windows SysLink): a text that does something when it is chosen, drawn like a link of the help
// (underlined, the link colour; the focus colour while it has the focus). Enter, Space, its hot letter or a click
// run Action, else the command; the status line shows Hint while the pointer is on it (Dialog hover).
using System;

namespace NjTui {

    /// <summary>A clickable text in a dialog.</summary>
    public sealed class LinkLabel : Control {
        internal override bool ClicksItself {
            get { return true; }
        }

        /// <summary>runs when chosen and there is no Action</summary>
        public string Command;
        /// <summary>Runs when the link is chosen.</summary>
        public Action Action;
        /// <summary>Shown in the status line while the link has the focus.</summary>
        public string Hint = "";

        /// <summary>Link at a position with its text ("~O~pen the manual") and command.</summary>
        public LinkLabel(int x, int y, string text, string command) {
            RX = x;
            RY = y;
            Text = text ?? "";
            Command = command;
            W = Hot.Length(Text);
            H = 1;
        }

        /// <summary>Draws the text underlined in the link colour.</summary>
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

        /// <summary>Runs the link.</summary>
        public void Run() {
            if (Action != null) {
                Action();
            } else if (Command != null) {
                App.Execute(Command);
            }
        }

        /// <summary>The hot letter of the text.</summary>
        public override char HotKey {
            get { return Hot.Letter(Text); }
        }

        /// <summary>The hot letter chooses the link.</summary>
        public override void Press() {
            OnClick();
            Owner.FocusOn(this);
            Run();
        }

        /// <summary>Enter or Space chooses the link.</summary>
        public override bool OnKey(KeyEvent e) {
            if (!e.Ctrl && !e.Alt && (e.Code == KeyCode.Enter || (e.Code == KeyCode.Char && e.Ch == ' '))) {
                Run();
                return true;
            }
            return false;
        }

        /// <summary>A click chooses the link.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && e.Button == 0) {
                Run();
            }
            return true;
        }
    }
}
