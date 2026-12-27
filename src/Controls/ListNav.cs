// The one list behaviour of the whole library: every list (dialog lists, list views, trees, a program's side
// panes) moves, scrolls, selects, opens and paints its selection the same way.
//   Up/Down/PgUp/PgDn/Home/End  move the selection; the view follows
//   letters                     type-ahead: the next item starting with the typed text (the same letter again: the
//                               next item with that letter)
//   Enter, double click         open the item (Activate); a single click when ClickActivates
//   Del                         remove the item (Delete), Left/Right close/open a tree branch (Fold)
//   wheel                       scrolls the view by 3 lines, the selection stays
//   click on the scroll lane    moves the view there
// The selected row is ListFocusSel while the list has the focus, ListIdleSel otherwise.
using System;

namespace NjTui {

    /// <summary>Selection, scrolling, keys and mouse of a list with Count rows of which Rows are visible.</summary>
    public sealed class ListNav {
        /// <summary>Number of items</summary>
        public int Count { get; set; }
        /// <summary>Visible rows</summary>
        public int Rows { get; set; } = 1;
        /// <summary>Selected item (-1: none yet)</summary>
        public int Selected { get; set; } = -1;
        /// <summary>First visible item</summary>
        public int Top { get; set; }
        /// <summary>The text type-ahead compares (null: no type-ahead)</summary>
        public Func<int, string> Label { get; set; }
        /// <summary>The selection moved</summary>
        public event Action<int> Changed;
        /// <summary>Enter, double click</summary>
        public Action<int> Activate { get; set; }
        /// <summary>Del</summary>
        public Action<int> Delete { get; set; }
        /// <summary>Right (true) opens, Left (false) closes a tree branch</summary>
        public Action<int, bool> Fold { get; set; }
        /// <summary>One click opens</summary>
        public bool ClickActivates { get; set; }
        string _typed = "";
        DateTime _typedAt;
        int _lastClickItem = -1;

        /// <summary>Keeps Top in range and, when keep is set, the selection in view.</summary>
        public void Fit(bool keep) {
            if (Selected >= Count) {
                Selected = Count - 1;
            }
            if (keep && Selected >= 0) {
                if (Selected < Top) {
                    Top = Selected;
                }
                if (Selected >= Top + Rows) {
                    Top = Selected - Rows + 1;
                }
            }
            Top = Math.Max(0, Math.Min(Top, Math.Max(0, Count - Rows)));
        }

        int _seenSelected = -2, _seenRows, _seenCount;

        /// <summary>For drawing: scrolls the selection into view when it, the rows or the items changed since the last
        /// time; else the view stays where the wheel or the scroll lane put it.</summary>
        public void Follow() {
            bool changed = Selected != _seenSelected || Rows != _seenRows || Count != _seenCount;
            Fit(changed);
            _seenSelected = Selected;
            _seenRows = Rows;
            _seenCount = Count;
        }

        /// <summary>Selects an item (clamped) and scrolls it into view.</summary>
        public void Move(int to) {
            if (Count == 0) {
                Selected = -1;
                return;
            }
            int old = Selected;
            Selected = Math.Max(0, Math.Min(Count - 1, to));
            Fit(true);
            if (old != Selected && Changed != null) {
                Changed(Selected);
            }
        }

        /// <summary>Scrolls the view without moving the selection.</summary>
        public void Scroll(int by) {
            Top += by;
            Fit(false);
        }

        /// <summary>The list keys; false for keys a list does not use.</summary>
        public bool Key(KeyEvent e) {
            int from = Selected < 0 ? Top - 1 : Selected;
            switch (e.Code) {
                case KeyCode.Up: Move(Selected < 0 ? Top : from - 1); return true;
                case KeyCode.Down: Move(from + 1); return true;
                case KeyCode.PgUp: Move((Selected < 0 ? Top : Selected) - Math.Max(1, Rows - 1)); return true;
                case KeyCode.PgDn: Move((Selected < 0 ? Top : Selected) + Math.Max(1, Rows - 1)); return true;
                case KeyCode.Home: Move(0); return true;
                case KeyCode.End: Move(Count - 1); return true;
                case KeyCode.Right:
                case KeyCode.Left:
                    if (Fold != null && Selected >= 0) {
                        Fold(Selected, e.Code == KeyCode.Right);
                        return true;
                    }
                    return false;
                case KeyCode.Enter:
                    if (Activate != null && Selected >= 0 && Count > 0) {
                        Activate(Selected);
                        return true;
                    }
                    return false;
                case KeyCode.Del:
                    if (Delete != null && Selected >= 0 && Count > 0) {
                        Delete(Selected);
                        return true;
                    }
                    return false;
            }
            if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt && e.Ch > ' ' && Label != null) {
                TypeAhead(e.Ch);
                return true;
            }
            return false;
        }

        /// <summary>Type-ahead: within a second the typed letters form a prefix; the same letter again goes to the next match.</summary>
        void TypeAhead(char c) {
            if ((DateTime.Now - _typedAt).TotalMilliseconds > 1000) {
                _typed = "";
            }
            _typedAt = DateTime.Now;
            bool repeat = _typed.Length == 1 && char.ToUpperInvariant(_typed[0]) == char.ToUpperInvariant(c);
            if (!repeat) {
                _typed += c;
            }
            int start = Selected < 0 ? Count - 1 : Selected;
            int first = _typed.Length > 1 ? 0 : 1;      // a longer prefix may still match the selected item
            for (int n = first; n < Count + first; n++) {
                int k = (start + n) % Count;
                if (Matches(k, _typed)) {
                    Move(k);
                    return;
                }
            }
        }

        /// <summary>True when the item's text (without tree marks and leading spaces) starts with the prefix.</summary>
        bool Matches(int k, string prefix) {
            string it = Label(k);
            if (it == null) {
                return false;
            }
            it = it.TrimStart(' ', '▸', '▾', '•', '●', '○');
            return it.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The mouse on the list: row is the screen row from the top of the list (any value outside 0..Rows-1 is
        /// outside); true when used.
        /// </summary>
        public bool Mouse(KeyEvent e, int row) {
            if (e.Mouse == MouseKind.WheelUp) {
                Scroll(-3);
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                Scroll(3);
                return true;
            }
            if (e.Mouse == MouseKind.Press && row >= 0 && row < Rows) {
                int k = Top + row;
                if (k >= Count) {
                    _lastClickItem = -1;        // the next click on an item is a first one
                    return true;
                }
                bool dbl = ClickActivates || k == _lastClickItem && e.Clicks >= 2;
                Move(k);
                _lastClickItem = k;
                if (dbl && Activate != null) {
                    _lastClickItem = -1;
                    Activate(k);
                }
                return true;
            }
            return false;
        }

        /// <summary>The attribute of a row: the selection colours, else the list's own.</summary>
        public static byte RowAttr(Theme t, bool selected, bool focused, byte normal) {
            if (!selected) {
                return normal;
            }
            return focused ? t.ListFocusSel : t.ListIdleSel;
        }
    }

    /// <summary>
    /// The one scroll lane of the program (windows, dialog lists, trees, tall dialogs): arrows at both ends, a track
    /// and a thumb of at least two cells (three on long lanes), drawn as a coloured lane with a block thumb (on an
    /// ASCII screen a : track with a # thumb). A lane whose content fits is not drawn unless always is set. Mouse
    /// (LaneGrip): a click on an arrow scrolls one line, on the track one page towards the click, the thumb is dragged.
    /// </summary>
    public static class ScrollLane {
        /// <summary>Hit test result: not on the lane.</summary>
        public const int HitNone = 0;
        /// <summary>The top (left) arrow</summary>
        public const int HitUp = 1;
        /// <summary>The bottom (right) arrow</summary>
        public const int HitDown = 2;
        /// <summary>The track before the thumb</summary>
        public const int HitPageUp = 3;
        /// <summary>The track after the thumb</summary>
        public const int HitPageDown = 4;
        /// <summary>The thumb</summary>
        public const int HitThumb = 5;

        /// <summary>The shortest thumb on a track of the given length.</summary>
        public static int MinThumb(int track) {
            if (track >= 12) {
                return 3;
            }
            if (track >= 5) {
                return 2;
            }
            return 1;
        }

        /// <summary>Thumb of a bar: start and length within the track.</summary>
        public static void Thumb(int track, int total, int pos, int visible, out int start, out int len) {
            if (track <= 0) {
                start = 0;
                len = 0;
                return;
            }
            if (total <= visible || total <= 0) {
                start = 0;
                len = track;
                return;
            }
            len = Math.Min(track, Math.Max(MinThumb(track), (int)((long)track * visible / total)));
            int range = Math.Max(1, total - visible);
            start = (int)((long)(track - len) * Math.Max(0, Math.Min(pos, range)) / range);
        }

        /// <summary>Draws a vertical lane of h rows at x, y over a background colour (0-15).</summary>
        public static void DrawV(Screen s, Theme t, int x, int y, int h, int body, int total, int top, int visible) {
            DrawV(s, t, x, y, h, body, total, top, visible, false);
        }

        /// <summary>Draws a vertical lane; always: also when everything fits.</summary>
        public static void DrawV(Screen s, Theme t, int x, int y, int h, int body, int total, int top, int visible, bool always) {
            byte a = Color.Attr(t.ScrollThumb & 15, body);
            byte tr = Color.Attr(t.ScrollTrack & 15, body);
            bool thin = !s.Ascii;
            bool block = thin && s.Color256 && t.ScrollThumbRgb >= 0 && t.ScrollLaneRgb >= 0;
            if (thin && !always && total <= visible && top <= 0) {
                return;                         // everything fits: no lane (bars show only when needed)
            }
            int track = h - 2;
            int start, len;
            Thumb(track, total, top, visible, out start, out len);
            for (int i = 0; i < h; i++) {
                char c;
                bool th = false;
                if (i == 0 && h >= 2) {
                    c = s.Ascii ? '^' : '▲';
                } else if (i == h - 1 && h >= 2) {
                    c = s.Ascii ? 'v' : '▼';
                } else {
                    th = i - 1 >= start && i - 1 < start + len;
                    if (block) {
                        c = ' ';
                    } else if (th) {
                        c = s.Ascii ? '#' : '█';
                    } else {
                        c = thin ? ' ' : ':';
                    }
                }
                bool arrow = c == '▲' || c == '▼' || c == '^' || c == 'v';
                s.Put(x, y + i, c, th || arrow ? a : tr);
                if (thin && t.ScrollLaneRgb >= 0) {
                    s.SetBgRgb(x, y + i, th && block ? t.ScrollThumbRgb : t.ScrollLaneRgb);
                }
                if (arrow) {
                    s.Picture(x, y + i, 1, IconPicture.Of(c));
                }
            }
        }

        /// <summary>Draws a horizontal lane of w columns at x, y (arrows ◄ ►, track, thumb).</summary>
        public static void DrawH(Screen s, Theme t, int x, int y, int w, int body, int total, int left, int visible) {
            DrawH(s, t, x, y, w, body, total, left, visible, false);
        }

        /// <summary>Draws a horizontal lane; always: also when everything fits.</summary>
        public static void DrawH(Screen s, Theme t, int x, int y, int w, int body, int total, int left, int visible, bool always) {
            byte a = Color.Attr(t.ScrollThumb & 15, body);
            byte tr = Color.Attr(t.ScrollTrack & 15, body);
            bool thin = !s.Ascii;
            bool block = thin && s.Color256 && t.ScrollThumbRgb >= 0 && t.ScrollLaneRgb >= 0;
            if (thin && !always && total <= visible && left <= 0) {
                return;
            }
            int start, len;
            Thumb(w - 2, total, left, visible, out start, out len);
            for (int i = 0; i < w; i++) {
                char c;
                bool th = false;
                if (i == 0 && w >= 2) {
                    c = s.Ascii ? '<' : '◄';
                } else if (i == w - 1 && w >= 2) {
                    c = s.Ascii ? '>' : '►';
                } else {
                    th = i - 1 >= start && i - 1 < start + len;
                    if (block) {
                        c = ' ';
                    } else if (th) {
                        c = s.Ascii ? '#' : '█';
                    } else {
                        c = thin ? ' ' : ':';
                    }
                }
                bool arrow = c == '◄' || c == '►' || c == '<' || c == '>';
                s.Put(x + i, y, c, th || arrow ? a : tr);
                if (thin && t.ScrollLaneRgb >= 0) {
                    s.SetBgRgb(x + i, y, th && block ? t.ScrollThumbRgb : t.ScrollLaneRgb);
                }
                if (arrow) {
                    s.Picture(x + i, y, 1, IconPicture.Of(c));
                }
            }
        }

        /// <summary>
        /// What cell i of a lane of h cells is: an arrow, the track before or after the thumb, or the thumb (grab: the
        /// cell of the thumb that was hit).
        /// </summary>
        public static int Hit(int i, int h, int total, int top, int visible, out int grab) {
            grab = 0;
            if (i < 0 || i >= h) {
                return HitNone;
            }
            if (i == 0) {
                return HitUp;
            }
            if (i == h - 1) {
                return HitDown;
            }
            int start, len;
            Thumb(h - 2, total, top, visible, out start, out len);
            int k = i - 1;
            if (k < start) {
                return HitPageUp;
            }
            if (k >= start + len) {
                return HitPageDown;
            }
            grab = k - start;
            return HitThumb;
        }

        /// <summary>The first visible item while the thumb is dragged: i is the pointer cell, grab the grabbed thumb cell.</summary>
        public static int DragTop(int i, int grab, int h, int total, int visible) {
            int start, len;
            Thumb(h - 2, total, 0, visible, out start, out len);
            int room = Math.Max(1, h - 2 - len);
            int want = Math.Max(0, Math.Min(room, i - 1 - grab));
            return (int)((long)want * Math.Max(0, total - visible) / room);
        }
    }

    /// <summary>
    /// The mouse on a scroll lane, shared by every list, tree and tall dialog: arrows step one line, the track pages,
    /// the thumb is dragged (the owner gets the mouse capture while dragging).
    /// </summary>
    public sealed class LaneGrip {
        int _grab = -1;

        /// <summary>True while the thumb is dragged.</summary>
        public bool Dragging {
            get { return _grab >= 0; }
        }

        /// <summary>
        /// A mouse event for the lane: i is the cell within the lane (row of a vertical lane), h its length, onLane
        /// whether the pointer is on the lane; top is the first visible item. True when the lane took the event.
        /// </summary>
        public bool Mouse(KeyEvent e, View owner, bool onLane, int i, int h, int total, int visible, ref int top) {
            if (_grab >= 0) {
                if (e.Mouse == MouseKind.Drag) {
                    top = ScrollLane.DragTop(i, _grab, h, total, visible);
                } else if (e.Mouse == MouseKind.Release) {
                    _grab = -1;
                    if (owner.App != null && owner.App.Capture == owner) {
                        owner.App.Capture = null;
                    }
                }
                Clamp(total, visible, ref top);
                return true;
            }
            if (!onLane || e.Mouse != MouseKind.Press || e.Button != 0) {
                return false;
            }
            int grab;
            switch (ScrollLane.Hit(i, h, total, top, visible, out grab)) {
                case ScrollLane.HitUp: top -= 1; break;
                case ScrollLane.HitDown: top += 1; break;
                case ScrollLane.HitPageUp: top -= Math.Max(1, visible - 1); break;
                case ScrollLane.HitPageDown: top += Math.Max(1, visible - 1); break;
                case ScrollLane.HitThumb:
                    _grab = grab;
                    if (owner.App != null) {
                        owner.App.Capture = owner;
                    }
                    break;
                default: return false;
            }
            Clamp(total, visible, ref top);
            return true;
        }

        /// <summary>Keeps the first visible item in range.</summary>
        static void Clamp(int total, int visible, ref int top) {
            top = Math.Max(0, Math.Min(top, Math.Max(0, total - visible)));
        }
    }
}
