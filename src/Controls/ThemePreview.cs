// A control that shows a sample of the current theme: menu bar, code, a dialog with a button and the 16 colour slots.
using System;

namespace NjTui {

    /// <summary>Sample screen drawn in the colours of the theme in use (the Environment dialog applies a chosen theme live).</summary>
    public sealed class ThemePreview : Control {

        /// <summary>Preview control (not focusable).</summary>
        public ThemePreview(int w, int h) {
            Width = w;
            Height = h;
            Focusable = false;
        }

        /// <summary>Draws the sample.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            int x = Bounds.X;
            int y = Bounds.Y;
            s.Fill(Bounds, ' ', t.EditText);
            s.Fill(new Rect(x, y, Width, 1), ' ', t.Menu);
            s.Text(x + 1, y, "File  Edit  Search  View  Help", t.Menu);
            if (Height > 2) {
                s.Text(x + 2, y + 2, "// sample", t.EditComment);
            }
            if (Height > 3) {
                s.Text(x + 2, y + 3, "#define", t.EditDirective);
                s.Text(x + 10, y + 3, "SIZE", t.EditText);
                s.Text(x + 15, y + 3, "0x1000", t.EditNumber);
                s.Text(x + 22, y + 3, "count", t.EditVariable);
            }
            if (Height > 4) {
                s.Text(x + 2, y + 4, "return", t.EditKeyword);
                s.Text(x + 9, y + 4, "self", t.EditRegister);
                s.Text(x + 14, y + 4, "\"text\"", t.EditString);
            }
            if (Height > 5 && Width > 40) {
                int dw = Math.Min(30, Width - 30);
                int dh = Math.Min(5, Height - 3);
                if (dw >= 20 && dh >= 4) {
                    Rect r = new Rect(x + Width - dw - 2, y + 2, dw, dh);
                    s.Fill(r, ' ', t.Dialog);
                    s.RoundFrame(r, t.DialogFrame);
                    s.Text(r.X + 2, r.Y + 1, "[X] Sample check box", t.Dialog);
                    s.Text(r.X + 2, r.Y + 2, "[ OK ]", t.Button);
                }
            }
            if (Height > 7) {
                for (int i = 0; i < 16 && 2 + i * 3 + 3 <= Width; i++) {
                    s.Fill(new Rect(x + 2 + i * 3, y + Height - 2, 3, 1), ' ', Color.Attr(i, i));
                }
                s.Text(x + 2, y + Height - 1, "the 16 colour slots of the theme", t.EditComment);
            }
            s.CursorX = -1;
        }
    }
}
