// A slider (Windows trackbar): a value between Min and Max chosen by moving a knob ● along a line; the part before
// the knob is drawn heavy (━), the rest light (─). Left/Right (or Up/Down) step by Step, PgUp/PgDn by Page,
// Home/End go to the ends, the wheel steps, a click on the line moves the knob there, dragging moves it along.
using System;

namespace NjTui {

    /// <summary>A horizontal track bar.</summary>
    public sealed class Slider : Control {
        /// <summary>Smallest value.</summary>
        public int Min;
        /// <summary>Largest value.</summary>
        public int Max = 100;
        /// <summary>Change of an arrow key.</summary>
        public int Step = 1;
        /// <summary>Change of PgUp/PgDn.</summary>
        public int Page = 10;
        /// <summary>Called with the new value.</summary>
        public Action<int> Changed;
        int _value;
        bool _drag;

        /// <summary>Slider at a position, w columns long.</summary>
        public Slider(int x, int y, int w) {
            RX = x;
            RY = y;
            W = Math.Max(3, w);
            H = 1;
        }

        /// <summary>The value, kept between Min and Max.</summary>
        public int Value {
            get { return _value; }
            set {
                int v = Math.Max(Min, Math.Min(Max, value));
                if (v != _value) {
                    _value = v;
                    if (Changed != null) {
                        Changed(v);
                    }
                }
            }
        }

        /// <summary>The column of the knob within the slider.</summary>
        int KnobAt() {
            int range = Math.Max(1, Max - Min);
            return (int)((long)(_value - Min) * (W - 1) / range);
        }

        /// <summary>The value at a column within the slider.</summary>
        int ValueAt(int col) {
            col = Math.Max(0, Math.Min(W - 1, col));
            int range = Max - Min;
            return Min + (int)Math.Round((double)range * col / Math.Max(1, W - 1));
        }

        /// <summary>Draws the line and the knob; the knob in the focus colour while focused.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            int body = (t.Dialog >> 4) & 15;
            byte line = Color.Attr(t.ScrollThumb & 15, body);
            byte knob = Focused ? t.ListFocusSel : line;
            int k = KnobAt();
            for (int i = 0; i < W; i++) {
                char c = i == k ? (s.Ascii ? 'O' : '●') : i < k ? (s.Ascii ? '=' : '━') : (s.Ascii ? '-' : '─');
                s.Put(Bounds.X + i, Bounds.Y, c, i == k ? knob : line);
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>Arrows step, PgUp/PgDn page, Home/End go to the ends.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Left:
                case KeyCode.Down:
                    Value = _value - Step;
                    return true;
                case KeyCode.Right:
                case KeyCode.Up:
                    Value = _value + Step;
                    return true;
                case KeyCode.PgDn: Value = _value - Page; return true;
                case KeyCode.PgUp: Value = _value + Page; return true;
                case KeyCode.Home: Value = Min; return true;
                case KeyCode.End: Value = Max; return true;
            }
            return false;
        }

        /// <summary>A click moves the knob there, dragging moves it along, the wheel steps.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp) {
                Value = _value + Step;
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                Value = _value - Step;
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
