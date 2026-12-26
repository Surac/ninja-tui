// A page with frames on it, for layout and drawing programs: frames are selected, moved, resized and put in front of
// each other with mouse and keys; what stands in a frame is drawn by the program.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>One frame on a FrameBoard: its place on the page, in cells.</summary>
    public sealed class FrameBox {
        /// <summary>Place and size on the page (0, 0 is its top left).</summary>
        public Rect Area { get; set; }
        /// <summary>Anything the program keeps with the frame.</summary>
        public object Tag { get; set; }
        /// <summary>A locked frame is selected but neither moved nor resized.</summary>
        public bool Locked { get; set; }

        /// <summary>A frame at a place of the page.</summary>
        public FrameBox(int x, int y, int w, int h) {
            Area = new Rect(x, y, w, h);
        }
    }

    /// <summary>
    /// A scrollable page of frames. Keys: Tab and Shift+Tab select, arrows move, Shift+arrows resize, + and - bring
    /// forward and send back, Enter activates, Del asks to delete, Esc selects none. Mouse: a click selects the frame on
    /// top, dragging it moves it, dragging the marks around the selected frame resizes it, a double click activates, the
    /// wheel scrolls.
    /// </summary>
    public sealed class FrameBoard : Control, ISplittable {
        /// <summary>The frames, the back one first.</summary>
        public List<FrameBox> Frames { get; private set; } = new List<FrameBox>();
        /// <summary>Columns of the page.</summary>
        public int PageWidth { get; set; } = 80;
        /// <summary>Rows of the page.</summary>
        public int PageHeight { get; set; } = 60;
        /// <summary>Draws what stands in a frame: the screen, the frame and its rectangle on the screen; drawing is
        /// clipped to the visible part of it.</summary>
        public Action<Screen, FrameBox, Rect> DrawContent { get; set; }
        /// <summary>Another frame is selected (or none).</summary>
        public event Action SelectionChanged;
        /// <summary>The user moved, resized or reordered a frame: the frame and its place before (for Undo).</summary>
        public event Action<FrameBox, Rect> FrameChanged;
        /// <summary>Enter or a double click on a frame.</summary>
        public event Action<FrameBox> FrameActivated;
        /// <summary>Del on a frame: the program takes it out of Frames when it wants to.</summary>
        public Action<FrameBox> DeleteRequested { get; set; }
        /// <summary>Further entries of a frame's right-click menu (null: none).</summary>
        public Action<FrameBox, Menu> FrameMenu { get; set; }

        int _scrollX, _scrollY;
        FrameBox _selected;
        FrameBoard _original;           // a second view: the board whose frames and selection it shows
        FrameBox _drag;                 // the frame the mouse moves or resizes
        int _dragX, _dragY;             // where the drag began, on the screen
        int _sideX, _sideY;             // which sides follow the mouse (-1 left or top, 1 right or bottom, both 0: the frame moves)
        Rect _before;

        /// <summary>A board at a position with a size in cells.</summary>
        public FrameBoard(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>The selected frame (null: none).</summary>
        public FrameBox Selected {
            get { return _original != null ? _original.Selected : _selected; }
            set {
                if (_original != null) {
                    _original.Selected = value;
                } else if (_selected != value) {
                    _selected = value;
                    if (SelectionChanged != null) {
                        SelectionChanged();
                    }
                }
            }
        }

        /// <inheritdoc/>
        public Control NewView() {
            FrameBoard second = new FrameBoard(0, 0, 1, 1);
            second.App = App;
            second.Host = Host;
            second._original = this;
            second._scrollX = _scrollX;
            second._scrollY = _scrollY;
            second.FrameChanged += delegate(FrameBox frame, Rect before) {
                Report(frame, before);
            };
            second.FrameActivated += delegate(FrameBox frame) {
                if (FrameActivated != null) {
                    FrameActivated(frame);
                }
            };
            second.SyncView(this);
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            FrameBoard f = (FrameBoard)first;
            Frames = f.Frames;
            PageWidth = f.PageWidth;
            PageHeight = f.PageHeight;
            DrawContent = f.DrawContent;
            DeleteRequested = f.DeleteRequested;
            FrameMenu = f.FrameMenu;
        }

        /// <inheritdoc/>
        public void LeaveView() {
            _drag = null;
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect View {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>A frame's rectangle on the screen (the page has one cell of room around it).</summary>
        public Rect OnScreen(FrameBox frame) {
            Rect v = View, a = frame.Area;
            return new Rect(v.X + 1 + a.X - _scrollX, v.Y + 1 + a.Y - _scrollY, a.W, a.H);
        }

        /// <summary>Scrolls so that a frame and its marks show (its top left when it is larger than the view).</summary>
        public void ScrollTo(FrameBox frame) {
            Rect v = View, a = frame.Area;
            _scrollX = Math.Max(0, Math.Min(a.X, Math.Max(_scrollX, a.X + a.W + 3 - v.W)));
            _scrollY = Math.Max(0, Math.Min(a.Y, Math.Max(_scrollY, a.Y + a.H + 3 - v.H)));
        }

        /// <summary>Puts a frame before (in front of) the others.</summary>
        public void ToFront(FrameBox frame) {
            Order(frame, Frames.Count - 1);
        }

        /// <summary>Puts a frame behind the others.</summary>
        public void ToBack(FrameBox frame) {
            Order(frame, 0);
        }

        /// <summary>Moves a frame to a place in the order.</summary>
        void Order(FrameBox frame, int at) {
            int now = Frames.IndexOf(frame);
            at = Math.Max(0, Math.Min(Frames.Count - 1, at));
            if (now < 0 || now == at) {
                return;
            }
            Frames.RemoveAt(now);
            Frames.Insert(at, frame);
            Report(frame, frame.Area);
        }

        /// <summary>Tells the program about a change.</summary>
        void Report(FrameBox frame, Rect before) {
            if (FrameChanged != null) {
                FrameChanged(frame, before);
            }
        }

        /// <summary>A rectangle kept on the page, one cell large at least.</summary>
        Rect Keep(int x, int y, int w, int h) {
            w = Math.Max(1, Math.Min(PageWidth, w));
            h = Math.Max(1, Math.Min(PageHeight, h));
            return new Rect(Math.Max(0, Math.Min(PageWidth - w, x)), Math.Max(0, Math.Min(PageHeight - h, y)), w, h);
        }

        /// <summary>Draws the page, the frames from back to front, the marks of the selected one and the scroll lanes.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rect v = View, clip = s.Clip;
            Rect inner = new Rect(v.X, v.Y, Math.Max(0, v.W - 1), Math.Max(0, v.H - 1));      // the lanes take the last column and row
            s.Fill(v, ' ', t.Dialog);
            s.Clip = Cut(clip, inner);
            s.Fill(new Rect(v.X + 1 - _scrollX, v.Y + 1 - _scrollY, PageWidth, PageHeight), ' ', t.Input);
            Rect page = s.Clip;
            for (int i = 0; i < Frames.Count; i++) {
                Rect r = OnScreen(Frames[i]);
                s.Clip = Cut(page, r);
                if (s.Clip.W > 0 && s.Clip.H > 0 && DrawContent != null) {
                    DrawContent(s, Frames[i], r);
                }
            }
            s.Clip = page;
            if (Selected != null && Frames.Contains(Selected)) {
                DrawMarks(s, OnScreen(Selected), Focused ? t.EditSel : t.Input);
            }
            s.Clip = clip;
            ScrollLane.DrawV(s, t, v.X + v.W - 1, v.Y, v.H - 1, t.Dialog >> 4, PageHeight + 2, _scrollY, v.H - 1);
            ScrollLane.DrawH(s, t, v.X, v.Y + v.H - 1, v.W - 1, t.Dialog >> 4, PageWidth + 2, _scrollX, v.W - 1);
        }

        /// <summary>The part two rectangles share.</summary>
        static Rect Cut(Rect a, Rect b) {
            int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y);
            return new Rect(x, y, Math.Max(0, Math.Min(a.X + a.W, b.X + b.W) - x), Math.Max(0, Math.Min(a.Y + a.H, b.Y + b.H) - y));
        }

        /// <summary>The outline around the selected frame with a mark at its corners and the middle of its sides.</summary>
        static void DrawMarks(Screen s, Rect r, byte a) {
            int left = r.X - 1, right = r.X + r.W, top = r.Y - 1, bottom = r.Y + r.H;
            for (int x = r.X; x < right; x++) {
                s.Put(x, top, s.Ascii ? '-' : '─', a);
                s.Put(x, bottom, s.Ascii ? '-' : '─', a);
            }
            for (int y = r.Y; y < bottom; y++) {
                s.Put(left, y, s.Ascii ? '|' : '│', a);
                s.Put(right, y, s.Ascii ? '|' : '│', a);
            }
            char mark = s.Ascii ? '#' : '■';
            int midX = r.X + r.W / 2, midY = r.Y + r.H / 2;
            int[] xs = new int[] { left, midX, right };
            int[] ys = new int[] { top, midY, bottom };
            for (int i = 0; i < 3; i++) {
                for (int k = 0; k < 3; k++) {
                    if (i != 1 || k != 1) {
                        s.Put(xs[i], ys[k], mark, a);
                    }
                }
            }
        }

        /// <summary>The front frame at a screen cell (null: none).</summary>
        FrameBox At(int x, int y) {
            for (int i = Frames.Count - 1; i >= 0; i--) {
                if (OnScreen(Frames[i]).Contains(x, y)) {
                    return Frames[i];
                }
            }
            return null;
        }

        /// <summary>Selecting, moving, resizing, ordering and activating by keys.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Alt || e.Ctrl) {
                return false;
            }
            if (e.Code == KeyCode.Tab) {
                int next = Frames.IndexOf(Selected) + (e.Shift ? -1 : 1);
                if (Selected == null) {
                    next = e.Shift ? Frames.Count - 1 : 0;
                }
                if (next < 0 || next >= Frames.Count) {
                    Selected = null;
                    return false;               // past the last frame: the focus moves on
                }
                Selected = Frames[next];
                ScrollTo(Selected);
                return true;
            }
            int dx = e.Code == KeyCode.Left ? -1 : e.Code == KeyCode.Right ? 1 : 0;
            int dy = e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : 0;
            if (dx != 0 || dy != 0) {
                if (Selected == null) {
                    _scrollX = Math.Max(0, Math.Min(PageWidth + 3 - View.W, _scrollX + dx));
                    _scrollY = Math.Max(0, Math.Min(PageHeight + 3 - View.H, _scrollY + dy));
                } else if (!Selected.Locked) {
                    Rect a = Selected.Area;
                    Rect to = e.Shift ? Keep(a.X, a.Y, Math.Min(a.W + dx, PageWidth - a.X), Math.Min(a.H + dy, PageHeight - a.Y)) : Keep(a.X + dx, a.Y + dy, a.W, a.H);
                    if (to.X != a.X || to.Y != a.Y || to.W != a.W || to.H != a.H) {
                        Selected.Area = to;
                        ScrollTo(Selected);
                        Report(Selected, a);
                    }
                }
                return true;
            }
            if (Selected == null) {
                return false;
            }
            if (e.Code == KeyCode.Esc) {
                Selected = null;
                return true;
            }
            if (e.Code == KeyCode.Enter) {
                if (FrameActivated != null) {
                    FrameActivated(Selected);
                }
                return true;
            }
            if (e.Code == KeyCode.Del) {
                if (DeleteRequested != null) {
                    DeleteRequested(Selected);
                }
                return true;
            }
            if (e.Code == KeyCode.Char && (e.Ch == '+' || e.Ch == '-')) {
                Order(Selected, Frames.IndexOf(Selected) + (e.Ch == '+' ? 1 : -1));
                return true;
            }
            return false;
        }

        /// <summary>Selecting, dragging, resizing and the wheel.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                int step = e.Mouse == MouseKind.WheelUp ? -3 : 3;
                if (e.Shift) {
                    _scrollX = Math.Max(0, Math.Min(PageWidth + 3 - View.W, _scrollX + step));
                } else {
                    _scrollY = Math.Max(0, Math.Min(PageHeight + 3 - View.H, _scrollY + step));
                }
                return true;
            }
            if (e.Mouse == MouseKind.Release) {
                if (_drag != null && (_drag.Area.X != _before.X || _drag.Area.Y != _before.Y || _drag.Area.W != _before.W || _drag.Area.H != _before.H)) {
                    Report(_drag, _before);
                }
                _drag = null;
                if (App.Capture == this) {
                    App.Capture = null;
                }
                return true;
            }
            if (e.Mouse == MouseKind.Drag && _drag != null) {
                int dx = e.X - _dragX, dy = e.Y - _dragY;
                Rect a = _before;
                if (_sideX == 0 && _sideY == 0) {
                    _drag.Area = Keep(a.X + dx, a.Y + dy, a.W, a.H);
                } else {
                    // the sides that are dragged follow the mouse, the others stay
                    int left = _sideX < 0 ? Math.Max(0, Math.Min(a.X + a.W - 1, a.X + dx)) : a.X;
                    int top = _sideY < 0 ? Math.Max(0, Math.Min(a.Y + a.H - 1, a.Y + dy)) : a.Y;
                    int right = _sideX > 0 ? Math.Max(a.X + 1, Math.Min(PageWidth, a.X + a.W + dx)) : a.X + a.W;
                    int bottom = _sideY > 0 ? Math.Max(a.Y + 1, Math.Min(PageHeight, a.Y + a.H + dy)) : a.Y + a.H;
                    _drag.Area = new Rect(left, top, right - left, bottom - top);
                }
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0) {
                return true;
            }
            int sideX = 0, sideY = 0;
            FrameBox hit = null;
            if (Selected != null && Frames.Contains(Selected)) {          // its outline first: it lies over the others
                Rect r = OnScreen(Selected);
                if (e.X >= r.X - 1 && e.X <= r.X + r.W && e.Y >= r.Y - 1 && e.Y <= r.Y + r.H && !r.Contains(e.X, e.Y)) {
                    sideX = e.X < r.X ? -1 : e.X >= r.X + r.W ? 1 : 0;
                    sideY = e.Y < r.Y ? -1 : e.Y >= r.Y + r.H ? 1 : 0;
                    hit = Selected;
                }
            }
            if (hit == null) {
                hit = At(e.X, e.Y);
            }
            bool twice = hit != null && hit == Selected && sideX == 0 && sideY == 0 && e.Clicks >= 2;
            Selected = hit;
            if (twice && FrameActivated != null) {
                FrameActivated(hit);
                return true;
            }
            if (hit != null && !hit.Locked) {
                _drag = hit;
                _before = hit.Area;
                _dragX = e.X;
                _dragY = e.Y;
                _sideX = sideX;
                _sideY = sideY;
                App.Capture = this;
            }
            return true;
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            FrameBox hit = At(x, y);
            if (!View.Contains(x, y) || hit == null) {
                return null;
            }
            Selected = hit;
            Menu m = new Menu("Frame");
            Entry(m, "Bring to ~F~ront", "+", delegate() { ToFront(hit); });
            Entry(m, "Send to ~B~ack", "-", delegate() { ToBack(hit); });
            if (DeleteRequested != null) {
                m.Separator();
                Entry(m, "~D~elete", "Del", delegate() { DeleteRequested(hit); });
            }
            if (FrameMenu != null) {
                FrameMenu(hit, m);
            }
            return m;
        }

        /// <summary>Adds an entry with its key to a menu.</summary>
        static void Entry(Menu m, string text, string key, Action run) {
            m.Add(text, key, null, "");
            m.All[m.All.Count - 1].Run = run;
        }
    }
}
