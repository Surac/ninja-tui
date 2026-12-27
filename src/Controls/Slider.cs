// A slider (Windows trackbar): a value between Min and Max chosen by moving a knob ● along a line; the part before
// the knob is drawn heavy (━), the rest light (─). Left/Right (or Up/Down) step by Step, PgUp/PgDn by Page,
// Home/End go to the ends, the wheel steps, a click on the line moves the knob there, dragging moves it along.
using System;

namespace NjTui {

    /// <summary>A horizontal track bar.</summary>
    public sealed class Slider : RangeControl {
        bool _drag;

        /// <summary>Slider at a position, w columns long.</summary>
        public Slider(int x, int y, int w) {
            Left = x;
            Top = y;
            Width = Math.Max(3, w);
            Height = 1;
        }

        /// <summary>The column of the knob within the slider.</summary>
        int KnobAt() {
            int range = Math.Max(1, Maximum - Minimum);
            return (int)Math.Round((double)(Current - Minimum) * (Width - 1) / range);      // the column a click there gave
        }

        /// <summary>The value at a column within the slider.</summary>
        int ValueAt(int col) {
            col = Math.Max(0, Math.Min(Width - 1, col));
            int range = Maximum - Minimum;
            return Minimum + (int)Math.Round((double)range * col / Math.Max(1, Width - 1));
        }

        /// <summary>Draws the line and the knob; the knob in the focus colour while focused.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            int body = (t.Dialog >> 4) & 15;
            byte line = Color.Attr(t.ScrollThumb & 15, body);
            byte knob = Focused ? t.ListFocusSel : line;
            int k = KnobAt();
            for (int i = 0; i < Width; i++) {
                char c = i == k ? (s.Ascii ? 'O' : '●') : i < k ? (s.Ascii ? '=' : '━') : (s.Ascii ? '-' : '─');
                s.Put(Bounds.X + i, Bounds.Y, c, i == k ? knob : line);
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>A click moves the knob there, dragging moves it along, the wheel steps.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (Wheel(e)) {
                return true;
            }
            if (e.Mouse == MouseKind.Release) {
                _drag = false;
                if (App.Capture == this) {
                    App.Capture = null;
                }
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0) {
                Value = ValueAt(e.X - Bounds.X);
                _drag = true;
                App.Capture = this;
                return true;
            }
            if (e.Mouse == MouseKind.Drag && _drag) {
                Value = ValueAt(e.X - Bounds.X);
            }
            return true;
        }
    }
}
