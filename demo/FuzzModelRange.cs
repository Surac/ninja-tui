// tui-demo --fuzz-model, a slider and a spin box: both values are predicted from keys, clicks, drags and the wheel; a
// click on the slider's line has to put the knob into the clicked column whenever the line is shorter than the range.
using System;
using NjTui;

namespace TuiDemo {

    /// <summary>Moves a slider and a spin box with random limits.</summary>
    sealed class RangeSubject : Subject {
        readonly Random _make;
        UiApp _app;
        Slider _slider;
        SpinBox _spin;
        int _a, _b, _knob = -1;
        string _typed;
        bool _onSpin;

        /// <summary>The limits and sizes come from the random source.</summary>
        public RangeSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "range"; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            _slider = new Slider(2, 1, 3 + _make.Next(50));
            _spin = new SpinBox(2, 3, 8 + _make.Next(8), 0);
            _slider.Minimum = _make.Next(3) == 0 ? -_make.Next(100) : 0;
            _slider.Maximum = _slider.Minimum + _make.Next(_make.Next(2) == 0 ? 12 : 1000);
            _slider.SmallChange = 1 + _make.Next(5);
            _slider.LargeChange = 1 + _make.Next(20);
            _spin.Minimum = _make.Next(3) == 0 ? -_make.Next(100) : 0;
            _spin.Maximum = _spin.Minimum + 1 + _make.Next(1000);
            _spin.SmallChange = 1 + _make.Next(5);
            _spin.LargeChange = 1 + _make.Next(20);
            _slider.Value = _slider.Minimum;
            _spin.Value = _spin.Minimum;
            _a = _slider.Minimum;
            _b = _spin.Minimum;
            d.Add(_slider);
            d.Add(_spin);
            d.FocusOn(_slider);
        }

        /// <summary>A value kept within a control's limits.</summary>
        static int Keep(RangeControl c, int v) {
            return Math.Max(c.Minimum, Math.Min(c.Maximum, v));
        }

        /// <summary>Takes the digits typed into the spin box as its value, as leaving or any other input does.</summary>
        void Commit() {
            int v;
            if (_typed != null && int.TryParse(_typed, out v)) {
                _b = Keep(_spin, v);
            }
            _typed = null;
        }

        /// <summary>The value a column of the slider stands for.</summary>
        int ValueAt(int col) {
            col = Math.Max(0, Math.Min(_slider.Width - 1, col));
            return _slider.Minimum + (int)Math.Round((double)(_slider.Maximum - _slider.Minimum) * col / (_slider.Width - 1));
        }

        /// <summary>The SGR mouse report for a button at a cell of a control.</summary>
        static string Mouse(Control c, int button, int x, int y, bool release) {
            return "\x1b[<" + button + ";" + (c.Bounds.X + x + 1) + ";" + (c.Bounds.Y + y + 1) + (release ? "m" : "M");
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(14);
            _knob = -1;
            if (pick == 0) {
                what = "Tab";
                Commit();
                _onSpin = !_onSpin;
                return "\t";
            }
            if (pick == 1) {
                int col = r.Next(_slider.Width), to = r.Next(_slider.Width);
                bool drag = r.Next(2) == 0;
                what = drag ? "drag " + col + " to " + to : "click " + col;
                if (_onSpin) {
                    Commit();
                    _onSpin = false;
                }
                int last = drag ? to : col;
                _a = ValueAt(last);
                if (_slider.Maximum - _slider.Minimum >= _slider.Width - 1) {
                    _knob = last;
                }
                return Mouse(_slider, 0, col, 0, false) + (drag ? Mouse(_slider, 32, to, 0, false) : "") + Mouse(_slider, 0, last, 0, true);
            }
            if (pick == 2) {
                bool up = r.Next(2) == 0, spin = r.Next(2) == 0;
                what = "wheel " + (up ? "up" : "down") + (spin ? " spin" : " slider");
                if (spin) {
                    Commit();
                    _b = Keep(_spin, _b + (up ? 1 : -1) * _spin.SmallChange);
                    return Mouse(_spin, up ? 64 : 65, 1, 0, false);
                }
                _a = Keep(_slider, _a + (up ? 1 : -1) * _slider.SmallChange);
                return Mouse(_slider, up ? 64 : 65, 0, 0, false);
            }
            if (pick == 3) {
                bool up = r.Next(2) == 0;
                what = "click spin " + (up ? "up" : "down");
                Commit();
                _onSpin = true;
                _b = Keep(_spin, _b + (up ? 1 : -1) * _spin.SmallChange);
                int x = _spin.Width - (up ? 2 : 1);
                return Mouse(_spin, 0, x, 0, false) + Mouse(_spin, 0, x, 0, true);
            }
            if (pick < 8 && _onSpin) {
                if (pick == 4) {
                    what = "Backspace";
                    if (_typed == null) {
                        _typed = _b.ToString();
                    }
                    if (_typed.Length > 0) {
                        _typed = _typed.Substring(0, _typed.Length - 1);
                    }
                    return "\x7f";
                }
                char c = r.Next(8) == 0 ? '-' : (char)('0' + r.Next(10));
                what = "type " + c;
                if (c != '-' || (_spin.Minimum < 0 && (_typed == null || _typed.Length == 0))) {
                    if (_typed == null || _typed.Length < 8) {
                        _typed = (_typed ?? "") + c;
                    } else {
                        what = "nothing";
                        return "";
                    }
                } else {
                    Commit();                       // a minus that types nothing is a key like any other
                }
                return c.ToString();
            }
            string[] names = { "Left", "Right", "Up", "Down", "PgUp", "PgDn", "Home", "End" };
            string[] codes = { "\x1b[D", "\x1b[C", "\x1b[A", "\x1b[B", "\x1b[5~", "\x1b[6~", "\x1b[H", "\x1b[F" };
            int key = r.Next(_onSpin ? 6 : 8) + (_onSpin ? 2 : 0);
            what = names[key];
            RangeControl rc = _onSpin ? (RangeControl)_spin : _slider;
            if (_onSpin) {
                Commit();
            }
            int v = _onSpin ? _b : _a;
            switch (key) {
                case 0: v -= rc.SmallChange; break;
                case 1: v += rc.SmallChange; break;
                case 2: v += rc.SmallChange; break;
                case 3: v -= rc.SmallChange; break;
                case 4: v += rc.LargeChange; break;
                case 5: v -= rc.LargeChange; break;
                case 6: v = rc.Minimum; break;
                case 7: v = rc.Maximum; break;
            }
            if (_onSpin) {
                _b = Keep(rc, v);
            } else {
                _a = Keep(rc, v);
            }
            return codes[key];
        }

        public override string Check() {
            if (_slider.Value != _a) {
                return "slider: expected " + _a + ", is " + _slider.Value + " (" + _slider.Minimum + ".." + _slider.Maximum + ", width " + _slider.Width + ")";
            }
            // the spin box's Value takes over what is typed, so it is read only when nothing is being typed
            if (_typed == null && _spin.Value != _b) {
                return "spin: expected " + _b + ", is " + _spin.Value + " (" + _spin.Minimum + ".." + _spin.Maximum + ")";
            }
            string want = _typed != null ? _typed : _b.ToString();
            string shown = "";
            for (int tries = 0; tries < 3; tries++) {
                shown = "";
                for (int x = 0; x < _spin.Width - 2; x++) {
                    shown += _app.Screen.CharAt(_spin.Bounds.X + x, _spin.Bounds.Y);
                }
                bool knob = _knob < 0 || _app.Screen.CharAt(_slider.Bounds.X + _knob, _slider.Bounds.Y) == '●';
                if (shown.Trim() == Fit(want) && knob) {
                    return null;
                }
                System.Threading.Thread.Sleep(20);      // an idle redraw may be under way
            }
            return "screen: spin box shows \"" + shown + "\" for \"" + want + "\", knob expected in column " + _knob + " of " + _slider.Width + " (" + _slider.Minimum + ".." + _slider.Maximum + ", value " + _a + ")";
        }

        /// <summary>The end of a text that fits the spin box's field.</summary>
        string Fit(string text) {
            int room = _spin.Width - 3;
            return text.Length > room ? text.Substring(text.Length - room) : text;
        }
    }
}
