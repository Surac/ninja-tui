// A control that shows a sample of the current theme: menu bar, code, a dialog with a button and the 16 colour slots.
using System;

namespace NjTui {

    /// <summary>Sample screen drawn in the colours of the theme in use (the Environment dialog applies a chosen theme live).</summary>
    public sealed class ThemePreview : Control {

        /// <summary>Preview control (not focusable).</summary>
        public ThemePreview(int w, int h) {
            W = w;
            H = h;
            Focusable = false;
        }

        /// <summary>Draws the sample.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            int x = Bounds.X;
            int y = Bounds.Y;
            s.Fill(Bounds, ' ', t.EditText);
            s.Fill(new Rect(x, y, W, 1), ' ', t.Menu);
            s.Text(x + 1, y, "File  Edit  Search  View  Project  Build  Debug  Tools", t.Menu);
            if (H > 2) {
                s.Text(x + 2, y + 2, "; sample.asm", t.EditComment);
            }
            if (H > 3) {
                s.Text(x + 2, y + 3, "start:", t.EditText);
                s.Text(x + 9, y + 3, "mov", t.EditKeyword);
                s.Text(x + 13, y + 3, "eax,", t.EditRegister);
                s.Text(x + 18, y + 3, "0x1000", t.EditNumber);
            }
            if (H > 4) {
                s.Text(x + 9, y + 4, "db", t.EditDirective);
                s.Text(x + 12, y + 4, "\"text\"", t.EditString);
            }
            if (H > 5 && W > 40) {
                int dw = Math.Min(30, W - 30);
                int dh = Math.Min(5, H - 3);
                if (dw >= 20 && dh >= 4) {
                    Rect r = new Rect(x + W - dw - 2, y + 2, dw, dh);
                    s.Fill(r, ' ', t.Dialog);
                    s.Frame(r, t.DialogFrame, true);
                    s.Text(r.X + 2, r.Y + 1, "[X] Sample check box", t.Dialog);
                    s.Text(r.X + 2, r.Y + 2, "[ OK ]", t.Button);
                }
            }
            if (H > 7) {
                for (int i = 0; i < 16 && 2 + i * 3 + 3 <= W; i++) {
                    s.Fill(new Rect(x + 2 + i * 3, y + H - 2, 3, 1), ' ', Color.Attr(i, i));
                }
                s.Text(x + 2, y + H - 1, "the 16 colour slots of the theme", t.EditComment);
            }
            s.CursorX = -1;
        }
    }
}
