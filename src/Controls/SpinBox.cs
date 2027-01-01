// A spin box (Windows up-down control with its buddy field): a number between Min and Max with ▴▾ at its right.
// Digits (and a leading minus) type the number, Up/Down step by Step, PgUp/PgDn by Page, Home/End go to Min/Max,
// the wheel steps, a click on ▴ or ▾ steps; a typed number outside the limits is kept inside them when the focus
// leaves or Enter is pressed. Changed gets every new value.
using System;

namespace NjTui {

    /// <summary>A number field with up and down arrows.</summary>
    public sealed class SpinBox : RangeControl {
        string _typed;                  // digits being typed (null: none)

        /// <summary>Spin box at a position, w columns wide (with the arrows), and its first value.</summary>
        public SpinBox(int x, int y, int w, int value) {
            Left = x;
            Top = y;
            Width = Math.Max(4, w);
            Height = 1;
            Current = value;
        }

        /// <inheritdoc/>
        public override int Value {
            get {
                Commit();
                return Current;
            }
            set {
                _typed = null;
                base.Value = value;
            }
        }

        /// <summary>Takes the typed digits as the value.</summary>
        internal void Commit() {
            if (_typed == null) {
                return;
            }
            int v;
            string t = _typed;
            _typed = null;
            if (int.TryParse(t, out v)) {
                base.Value = v;
            }
        }

        /// <summary>Draws the number right-aligned in the field and the arrows.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            if (!Focused) {
                Commit();
            }
            string text = _typed != null ? _typed : Current.ToString();
            int fw = Math.Max(1, Width - 2);                // a narrow dialog can cut the box below its own minimum
            if (text.Length > fw - 1) {
                text = text.Substring(text.Length - (fw - 1));
            }
            Rect row = new Rect(Bounds.X, Bounds.Y, fw, 1);
            FieldGround(s, row, t.Input, false);
            s.Text(Bounds.X + fw - 1 - text.Length, Bounds.Y, text, t.Input);
            TintField(s, row, Parent is Dialog ? t.DialogFieldRgb : t.FieldRgb);
            FieldEdges(s, row);
            byte arrow = Focused ? t.ListFocusSel : Color.Attr(t.ScrollThumb & 15, (t.List >> 4) & 15);
            s.Put(Bounds.X + fw, Bounds.Y, s.Ascii ? '^' : '▴', arrow);
            s.Put(Bounds.X + fw + 1, Bounds.Y, s.Ascii ? 'v' : '▾', arrow);
            s.Picture(Bounds.X + fw, Bounds.Y, 1, IconPicture.Of('▴'));
            s.Picture(Bounds.X + fw + 1, Bounds.Y, 1, IconPicture.Of('▾'));
            if (Focused) {
                s.CursorX = Bounds.X + fw - 1;
                s.CursorY = Bounds.Y;
            }
        }

        /// <summary>Digits, minus, Backspace type; Up/Down/PgUp/PgDn/Home/End change the value; Enter takes the typed number.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt || e.Code == KeyCode.Left || e.Code == KeyCode.Right) {
                return false;
            }
            if (e.Code == KeyCode.Char && (char.IsDigit(e.Ch) || (e.Ch == '-' && Minimum < 0 && (_typed == null || _typed.Length == 0)))) {
                _typed = (_typed ?? "") + e.Ch;
                return true;
            }
            if (e.Code == KeyCode.Backspace) {
                if (_typed == null) {
                    _typed = Current.ToString();
                }
                if (_typed.Length > 0) {
                    _typed = _typed.Substring(0, _typed.Length - 1);
                }
                return true;
            }
            Commit();
            return base.OnKey(e);
        }

        /// <summary>The wheel steps; a click on ▴ / ▾ steps.</summary>
        public override bool OnMouse(KeyEvent e) {
            Commit();
            if (!Wheel(e) && e.Mouse == MouseKind.Press && e.Button == 0) {
                if (e.X == Bounds.X + Width - 2) {
                    Value = Current + SmallChange;
                } else if (e.X == Bounds.X + Width - 1) {
                    Value = Current - SmallChange;
                }
            }
            return true;
        }
    }
}
