// Static frames of dialogs, as Windows' group box and static frame: a frame with a title in its top line around a
// group of controls (it follows them when Flow moves them), a frame at a fixed place, and a horizontal line.
using System;
using System.Collections.Generic;

namespace NjTui {

    // A frame with a title around controls; it is drawn under them, so add it before its members.
    public sealed class GroupBox : Control {
        public string Title;            // in the top frame line; a hot letter focuses the first member
        public List<Control> Members = new List<Control>();

        // A group box around controls: the frame lies one column left and right of them and one row above and below.
        public GroupBox(string title, params Control[] members) {
            Title = title ?? "";
            Members.AddRange(members);
            Focusable = false;
            Fit();
        }

        // A frame at a fixed place (dialog coordinates), without members.
        public GroupBox(int x, int y, int w, int h, string title) {
            Title = title ?? "";
            RX = x;
            RY = y;
            W = w;
            H = h;
            Focusable = false;
        }

        // True for a frame around members: its place follows them (the dialog does not scale or move it itself).
        public bool Follows {
            get { return Members.Count > 0; }
        }

        // Places the frame around the members where they are now.
        public void Fit() {
            if (Members.Count == 0) {
                return;
            }
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            for (int i = 0; i < Members.Count; i++) {
                Control c = Members[i];
                x0 = Math.Min(x0, c.RX);
                y0 = Math.Min(y0, c.RY);
                x1 = Math.Max(x1, c.RX + c.W);
                y1 = Math.Max(y1, c.RY + c.H);
            }
            RX = x0 - 1;
            RY = y0 - 1;
            W = x1 - x0 + 2;
            H = y1 - y0 + 2;
        }

        // The rows the frame needs (Flow): its size as placed; members that grow push the controls below themselves,
        // and the frame follows them when it is drawn.
        public override int Measure(int width) {
            return H;
        }

        // The frame and the title; the title is shown in the focus color while a member has the focus.
        public override void Draw(Screen s) {
            Fit();
            Layout();
            Theme t = App.Theme;
            if (App.Workbench) {
                s.RoundFrame(Bounds, t.Dialog);
            } else {
                s.Frame(Bounds, t.Dialog, false);
            }
            if (Title.Length > 0 && W > 4) {
                bool f = false;
                for (int i = 0; i < Members.Count; i++) {
                    f = f || Members[i].Focused;
                }
                string text = " " + Title + " ";
                if (Hot.Length(text) > W - 2) {
                    text = Hot.Shorten(text, W - 2);
                }
                s.HotText(Bounds.X + 1, Bounds.Y, text, f ? t.LabelFocus : t.Dialog, t.DialogHot);
            }
        }

        // The title's hot letter focuses the first member.
        public override char HotKey {
            get { return Members.Count > 0 ? Hot.Letter(Title) : '\0'; }
        }

        // Focuses the first focusable member.
        public override void Press() {
            for (int i = 0; i < Members.Count; i++) {
                if (Members[i].Focusable) {
                    Owner.FocusOn(Members[i]);
                    return;
                }
            }
        }
    }

    // A horizontal line across a dialog (a separator), with an optional text in it.
    public sealed class Rule : Control {
        public string Text;

        // A line at a row from a column over a width.
        public Rule(int x, int y, int w, string text) {
            RX = x;
            RY = y;
            W = w;
            H = 1;
            Text = text ?? "";
            Focusable = false;
        }

        // The line and the text after two line characters.
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            char c = s.Ascii ? '-' : '─';
            for (int i = 0; i < W; i++) {
                s.Put(Bounds.X + i, Bounds.Y, c, t.Dialog);
            }
            if (Text.Length > 0 && W > 6) {
                s.Text(Bounds.X + 2, Bounds.Y, " " + (Text.Length > W - 6 ? Text.Substring(0, W - 7) + "…" : Text) + " ", t.Dialog);
            }
        }
    }
}
