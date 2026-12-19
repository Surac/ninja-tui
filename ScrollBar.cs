// A scroll bar as a control of its own (Windows SCROLLBAR): a value between Min and Max with arrows at both ends, a
// track and a thumb whose length shows the page. Horizontal or vertical. Keys: arrows step, PgUp/PgDn a page,
// Home/End the ends; mouse: a click on an arrow steps, on the track pages towards the click, the thumb drags, the
// wheel steps. Also used as a slider (Page 1).
using System;

namespace NjTui {

    /// <summary>A scroll bar as a control of its own: a value between Min and Max with arrows, a track and a thumb.</summary>
    public sealed class ScrollBar : Control {
        /// <summary>Vertical (else horizontal).</summary>
        public bool Vertical;
        /// <summary>Smallest value.</summary>
        public int Min;
        /// <summary>Largest value.</summary>
        public int Max = 100;
        /// <summary>the visible part: thumb length and the step of PgUp/PgDn and track clicks</summary>
        public int Page = 10;
        /// <summary>the step of the arrows and the wheel</summary>
        public int Step = 1;
        /// <summary>called with the new value</summary>
        public Action<int> Changed;
        int _value;
        int _grab = -1;                 // dragging: the cell of the thumb that was grabbed

        /// <summary>Bar at a position; len is its width (horizontal) or height (vertical).</summary>
        public ScrollBar(int x, int y, int len, bool vertical) {
            RX = x;
            RY = y;
            Vertical = vertical;
            W = vertical ? 1 : len;
            H = vertical ? len : 1;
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

        /// <summary>Length of the bar in cells.</summary>
        int Len {
            get { return Vertical ? H : W; }
        }

        /// <summary>Thumb start and length within the track (the cells between the arrows).</summary>
        void ThumbOf(out int start, out int len) {
            int track = Math.Max(0, Len - 2);
            int range = Math.Max(0, Max - Min);
            int page = Math.Max(1, Page);
            ScrollLane.Thumb(track, range + page, _value - Min, page, out start, out len);
        }

        /// <summary>Draws arrows, track and thumb; the thumb in the focus colour while focused.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            int body = (t.List >> 4) & 15;
            byte arrow = Color.Attr(t.ScrollThumb & 15, body);
            byte track = Color.Attr(t.ScrollTrack & 15, body);
            byte thumb = Focused ? t.ListFocusSel : arrow;
            int start, len;
            ThumbOf(out start, out len);
            int n = Len;
            for (int i = 0; i < n; i++) {
                char c;
                byte a = track;
                if (i == 0) {
                    c = Vertical ? (s.Ascii ? '^' : '▴') : (s.Ascii ? '<' : '◂');
                    a = arrow;
                } else if (i == n - 1) {
                    c = Vertical ? (s.Ascii ? 'v' : '▾') : (s.Ascii ? '>' : '▸');
                    a = arrow;
                } else if (i - 1 >= start && i - 1 < start + len) {
                    c = s.Ascii ? '#' : '█';
                    a = thumb;
                } else {
                    c = s.Ascii ? ':' : '░';
                }
                if (Vertical) {
                    s.Put(Bounds.X, Bounds.Y + i, c, a);
                } else {
                    s.Put(Bounds.X + i, Bounds.Y, c, a);
                }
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
                case KeyCode.Up:
                    Value = _value - Step;
                    return true;
                case KeyCode.Right:
                case KeyCode.Down:
                    Value = _value + Step;
                    return true;
                case KeyCode.PgUp:
                    Value = _value - Math.Max(1, Page);
                    return true;
                case KeyCode.PgDn:
                    Value = _value + Math.Max(1, Page);
                    return true;
                case KeyCode.Home:
                    Value = Min;
                    return true;
                case KeyCode.End:
                    Value = Max;
                    return true;
            }
            return false;
        }

        /// <summary>Arrows, track, thumb drag and wheel.</summary>
        public override bool OnMouse(KeyEvent e) {
            int i = Vertical ? e.Y - Bounds.Y : e.X - Bounds.X;
            int start, len;
            ThumbOf(out start, out len);
            if (e.Mouse == MouseKind.WheelUp) {
                Value = _value - Step;
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                Value = _value + Step;
                return true;
            }
            if (e.Mouse == MouseKind.Release) {
                _grab = -1;
                if (App.Capture == this) {
                    App.Capture = null;
                }
                return true;
            }
            if (e.Mouse == MouseKind.Drag && _grab >= 0) {
                int track = Math.Max(1, Len - 2 - len);
                int pos = Math.Max(0, Math.Min(track, i - 1 - _grab));
                Value = Min + (int)((long)(Max - Min) * pos / track);
                return true;
            }
            if (e.Mouse != MouseKind.Press) {
                return true;
            }
            if (i <= 0) {
                Value = _value - Step;
            } else if (i >= Len - 1) {
                Value = _value + Step;
            } else if (i - 1 < start) {
                Value = _value - Math.Max(1, Page);
            } else if (i - 1 >= start + len) {
                Value = _value + Math.Max(1, Page);
            } else {
                _grab = i - 1 - start;
                App.Capture = this;
            }
            return true;
        }
    }
}
