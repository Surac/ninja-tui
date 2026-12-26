// A scroll bar as a control of its own (Windows SCROLLBAR): a value between Min and Max with arrows at both ends, a
// track and a thumb whose length shows the page. Horizontal or vertical. Keys: arrows step, PgUp/PgDn a page,
// Home/End the ends; mouse: a click on an arrow steps, on the track pages towards the click, the thumb drags, the
// wheel steps. Also used as a slider (Page 1).
using System;

namespace NjTui {

    /// <summary>A scroll bar as a control of its own: a value between Min and Max with arrows, a track and a thumb.</summary>
    public sealed class ScrollBar : RangeControl {
        /// <summary>Vertical (else horizontal).</summary>
        public bool Vertical { get; set; }
        int _grab = -1;                 // dragging: the cell of the thumb that was grabbed

        /// <summary>Bar at a position; len is its width (horizontal) or height (vertical).</summary>
        public ScrollBar(int x, int y, int len, bool vertical) {
            Left = x;
            Top = y;
            Vertical = vertical;
            Width = vertical ? 1 : len;
            Height = vertical ? len : 1;
        }

        /// <inheritdoc/>
        protected override int UpSign {
            get { return -1; }
        }

        /// <summary>Length of the bar in cells.</summary>
        int Len {
            get { return Vertical ? Height : Width; }
        }

        /// <summary>Thumb start and length within the track (the cells between the arrows).</summary>
        void ThumbOf(out int start, out int len) {
            int track = Math.Max(0, Len - 2);
            int range = Math.Max(0, Maximum - Minimum);
            int page = Math.Max(1, LargeChange);
            ScrollLane.Thumb(track, range + page, Current - Minimum, page, out start, out len);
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
                    if (i == 0 || i == n - 1) {
                        s.Picture(Bounds.X, Bounds.Y + i, 1, IconPicture.Of(c));
                    }
                } else {
                    s.Put(Bounds.X + i, Bounds.Y, c, a);
                    if (i == 0 || i == n - 1) {
                        s.Picture(Bounds.X + i, Bounds.Y, 1, IconPicture.Of(c));
                    }
                }
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>Arrows, track, thumb drag and wheel.</summary>
        public override bool OnMouse(KeyEvent e) {
            int i = Vertical ? e.Y - Bounds.Y : e.X - Bounds.X;
            int start, len;
            ThumbOf(out start, out len);
            if (Wheel(e)) {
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
                Value = Minimum + (int)((long)(Maximum - Minimum) * pos / track);
                return true;
            }
            if (e.Mouse != MouseKind.Press) {
                return true;
            }
            if (i <= 0) {
                Value = Current - SmallChange;
            } else if (i >= Len - 1) {
                Value = Current + SmallChange;
            } else if (i - 1 < start) {
                Value = Current - Math.Max(1, LargeChange);
            } else if (i - 1 >= start + len) {
                Value = Current + Math.Max(1, LargeChange);
            } else {
                _grab = i - 1 - start;
                App.Capture = this;
            }
            return true;
        }
    }
}
