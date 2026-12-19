// A spin box (Windows up-down control with its buddy field): a number between Min and Max with ▴▾ at its right.
// Digits (and a leading minus) type the number, Up/Down step by Step, PgUp/PgDn by Page, Home/End go to Min/Max,
// the wheel steps, a click on ▴ or ▾ steps; a typed number outside the limits is kept inside them when the focus
// leaves or Enter is pressed. Changed gets every new value.
using System;

namespace NjTui {

    /// <summary>A number field with up and down arrows.</summary>
    public sealed class SpinBox : Control {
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
        string _typed;                  // digits being typed (null: none)

        /// <summary>Spin box at a position, w columns wide (with the arrows), and its first value.</summary>
        public SpinBox(int x, int y, int w, int value) {
            RX = x;
            RY = y;
            W = Math.Max(4, w);
            H = 1;
            _value = value;
        }

        /// <summary>The value, kept between Min and Max.</summary>
        public int Value {
            get {
                Commit();
                return _value;
            }
            set {
                _typed = null;
                Set(value);
            }
        }

        /// <summary>Sets the value inside the limits and tells Changed.</summary>
        void Set(int v) {
            v = Math.Max(Min, Math.Min(Max, v));
            if (v != _value) {
                _value = v;
                if (Changed != null) {
                    Changed(v);
                }
            }
        }

        /// <summary>Takes the typed digits as the value.</summary>
        void Commit() {
            if (_typed == null) {
                return;
            }
            int v;
            string t = _typed;
            _typed = null;
            if (int.TryParse(t, out v)) {
                Set(v);
            }
        }

        /// <summary>Draws the number right-aligned in the field and the arrows.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            if (!Focused) {
                Commit();
            }
            string text = _typed != null ? _typed : _value.ToString();
            int fw = W - 2;
            if (text.Length > fw - 1) {
                text = text.Substring(text.Length - (fw - 1));
            }
            s.Fill(new Rect(Bounds.X, Bounds.Y, fw, 1), ' ', t.Input);
            s.Text(Bounds.X + fw - 1 - text.Length, Bounds.Y, text, t.Input);
            byte arrow = Focused ? t.ListFocusSel : Color.Attr(t.ScrollThumb & 15, (t.List >> 4) & 15);
            s.Put(Bounds.X + fw, Bounds.Y, s.Ascii ? '^' : '▴', arrow);
            s.Put(Bounds.X + fw + 1, Bounds.Y, s.Ascii ? 'v' : '▾', arrow);
            if (Focused) {
                s.CursorX = Bounds.X + fw - 1;
                s.CursorY = Bounds.Y;
            }
        }

        /// <summary>Digits, minus, Backspace type; Up/Down/PgUp/PgDn/Home/End change the value; Enter takes the typed number.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt) {
                return false;
            }
            if (e.Code == KeyCode.Char && (char.IsDigit(e.Ch) || (e.Ch == '-' && Min < 0 && (_typed == null || _typed.Length == 0)))) {
                _typed = (_typed ?? "") + e.Ch;
                return true;
            }
            if (e.Code == KeyCode.Backspace) {
                if (_typed == null) {
                    _typed = _value.ToString();
                }
                if (_typed.Length > 0) {
                    _typed = _typed.Substring(0, _typed.Length - 1);
                }
                return true;
            }
            Commit();
            switch (e.Code) {
                case KeyCode.Up: Set(_value + Step); return true;
                case KeyCode.Down: Set(_value - Step); return true;
                case KeyCode.PgUp: Set(_value + Page); return true;
                case KeyCode.PgDn: Set(_value - Page); return true;
                case KeyCode.Home: Set(Min); return true;
                case KeyCode.End: Set(Max); return true;
            }
            return false;
        }

        /// <summary>The wheel steps; a click on ▴ / ▾ steps.</summary>
        public override bool OnMouse(KeyEvent e) {
            Commit();
            if (e.Mouse == MouseKind.WheelUp) {
                Set(_value + Step);
            } else if (e.Mouse == MouseKind.WheelDown) {
                Set(_value - Step);
            } else if (e.Mouse == MouseKind.Press && e.Button == 0) {
                if (e.X == Bounds.X + W - 2) {
                    Set(_value + Step);
                } else if (e.X == Bounds.X + W - 1) {
                    Set(_value - Step);
                }
            }
            return true;
        }
    }
}
