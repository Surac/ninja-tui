// The common base of the controls that choose a number between Min and Max (SpinBox, Slider, ScrollBar): the same
// members, the same keys (arrows step, PgUp/PgDn page, Home/End go to the ends) and the same wheel.
using System;

namespace NjTui {

    /// <summary>A control with a number between Min and Max: the base of SpinBox, Slider and ScrollBar.</summary>
    public abstract class RangeControl : Control {
        /// <summary>Smallest value.</summary>
        public int Min;
        /// <summary>Largest value.</summary>
        public int Max = 100;
        /// <summary>Change of an arrow key and of the wheel.</summary>
        public int Step = 1;
        /// <summary>Change of PgUp/PgDn.</summary>
        public int Page = 10;
        /// <summary>Called with the new value.</summary>
        public Action<int> Changed;
        /// <summary>The value as it is, without what a subclass may still have to take over.</summary>
        protected int Current;

        /// <summary>Value is another one.</summary>
        public event EventHandler ValueChanged;

        /// <summary>Raises ValueChanged.</summary>
        void OnValueChanged() {
            if (ValueChanged != null) {
                ValueChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>The value, kept between Min and Max.</summary>
        public virtual int Value {
            get { return Current; }
            set {
                int v = Math.Max(Min, Math.Min(Max, value));
                if (v != Current) {
                    Current = v;
                    OnValueChanged();
                    if (Changed != null) {
                        Changed(v);
                    }
                }
            }
        }

        /// <summary>1 when Up, PgUp and the wheel turned up raise the value; -1 where they go back (a scroll bar).</summary>
        protected virtual int UpSign {
            get { return 1; }
        }

        /// <summary>Arrows step, PgUp/PgDn page, Home/End go to the ends.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Left: Value = Current - Step; return true;
                case KeyCode.Right: Value = Current + Step; return true;
                case KeyCode.Up: Value = Current + UpSign * Step; return true;
                case KeyCode.Down: Value = Current - UpSign * Step; return true;
                case KeyCode.PgUp: Value = Current + UpSign * Math.Max(1, Page); return true;
                case KeyCode.PgDn: Value = Current - UpSign * Math.Max(1, Page); return true;
                case KeyCode.Home: Value = Min; return true;
                case KeyCode.End: Value = Max; return true;
            }
            return false;
        }

        /// <summary>Steps for a turn of the wheel; false for another mouse event.</summary>
        protected bool Wheel(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp) {
                Value = Current + UpSign * Step;
            } else if (e.Mouse == MouseKind.WheelDown) {
                Value = Current - UpSign * Step;
            } else {
                return false;
            }
            return true;
        }
    }

    /// <summary>A control that holds a choice out of a number of items (lists, drop-down, grids, tabs, radio buttons).</summary>
    public interface IChoiceControl {
        /// <summary>The number of items.</summary>
        int Count { get; }
        /// <summary>The chosen item (-1: none).</summary>
        int Selected { get; }
        /// <summary>Chooses an item and reports it like a choice of the user.</summary>
        void Choose(int index);
    }
}
