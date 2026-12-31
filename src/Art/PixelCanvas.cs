// A window that shows a picture the program owns, zoomed, scrolled and edited with the mouse (art, katana's screen
// and sprite viewer, dojo's font and atlas viewer): two pixels per cell with the half block, a checker board where
// the picture is transparent, a grid, rulers with guides pulled out of them, frames over the picture (Overlay),
// zoom in whole steps and the pointer events in picture pixels. The picture comes from IPixelDocument, so a document
// with layers, effects or generated content can feed it; the canvas never owns a bitmap.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>What a PixelCanvas draws: a picture of Width x Height pixels the program supplies row by row.</summary>
    public interface IPixelDocument {
        /// <summary>Width in pixels.</summary>
        int Width { get; }
        /// <summary>Height in pixels.</summary>
        int Height { get; }
        /// <summary>Fills rgb (0xRRGGBB) and cover (0..255; below 128 the checker board shows through) with count pixels of row y from column x0.</summary>
        void Row(int y, int x0, int count, int[] rgb, byte[] cover);
        /// <summary>Raised when part of the picture changed (the canvas draws the whole picture again at the next paint anyway).</summary>
        event Action<Rect> Changed;
    }

    /// <summary>A pointer event of a PixelCanvas in picture pixels.</summary>
    public sealed class PixelPointer {
        /// <summary>Picture column; negative left of the picture (floor division), also beyond its right edge while a button is held.</summary>
        public int X;
        /// <summary>Picture row; one cell holds two pixel rows at 100 %, the upper one is taken.</summary>
        public int Y;
        /// <summary>0 left, 1 middle, 2 right</summary>
        public int Button;
        /// <summary>Shift was held.</summary>
        public bool Shift;
        /// <summary>Ctrl was held.</summary>
        public bool Ctrl;
        /// <summary>Alt was held.</summary>
        public bool Alt;
        /// <summary>1 for a click, 2 for a double click, 3 for a triple click (Press only)</summary>
        public int Clicks = 1;
        /// <summary>The pixel lies inside the picture.</summary>
        public bool Inside;
    }

    /// <summary>A line through points over the picture of a PixelCanvas (a lasso, a polygon being drawn, a selection's outline).</summary>
    public sealed class PixelPath {
        /// <summary>The points in picture pixels, X in Key and Y in Value.</summary>
        public List<KeyValuePair<int, int>> Points = new List<KeyValuePair<int, int>>();
        /// <summary>The last point joins the first.</summary>
        public bool Closed;

        /// <summary>Adds a point.</summary>
        public void Add(int x, int y) {
            Points.Add(new KeyValuePair<int, int>(x, y));
        }
    }

    /// <summary>A grip over the picture that can be dragged (move, resize, turn).</summary>
    public sealed class PixelHandle {
        /// <summary>The picture column it sits on.</summary>
        public int X;
        /// <summary>The picture row it sits on.</summary>
        public int Y;
        /// <summary>Its colour.</summary>
        public int Rgb = 0xFFD000;

        /// <summary>A grip at a picture pixel.</summary>
        public PixelHandle(int x, int y) {
            X = x;
            Y = y;
        }
    }

    /// <summary>A still frame over the picture, in its own colour.</summary>
    public sealed class PixelBox {
        /// <summary>The frame in picture pixels.</summary>
        public Rect Area;
        /// <summary>Its colour.</summary>
        public int Rgb;
        /// <summary>Squares mark the right edge, the bottom edge and the corner between them, where it can be sized.</summary>
        public bool Grips;

        /// <summary>A frame of a colour.</summary>
        public PixelBox(Rect area, int rgb, bool grips) {
            Area = area;
            Rgb = rgb;
            Grips = grips;
        }
    }

    /// <summary>A terminal character drawn over the picture at a picture pixel.</summary>
    public sealed class PixelText {
        /// <summary>The picture column.</summary>
        public int X;
        /// <summary>The picture row.</summary>
        public int Y;
        /// <summary>The character.</summary>
        public char Ch;
        /// <summary>Its colour (0xRRGGBB).</summary>
        public int Rgb = 0xFFFFFF;
        /// <summary>Its background (0xRRGGBB); -1: the picture below.</summary>
        public int Back = -1;
        /// <summary>Screen.StyleBold and the others.</summary>
        public int Style;
    }

    /// <summary>A window with a zoomable, scrollable picture of an IPixelDocument.</summary>
    public class PixelCanvas : Window, IPaneContent {
        /// <summary>The zoom steps in percent: 100 is one pixel per column and half row; below 100 the picture is sampled.</summary>
        public static readonly int[] ZoomSteps = { 25, 50, 75, 100, 200, 300, 400, 500, 600, 700, 800 };
        /// <summary>The picture; set it again after a new document was made.</summary>
        public IPixelDocument Document;
        /// <summary>The whole picture for a small view of it (the navigator); a canvas that leaves pixels out under its Texts gives them here.</summary>
        public virtual IPixelDocument Overview {
            get { return Document; }
        }
        /// <summary>The colour around and behind a small picture.</summary>
        public int Surround = 0x1E1E1E;
        /// <summary>Below 100 % a shown pixel is the average of the picture pixels it covers (false: one of them, sharp).</summary>
        public bool Smooth = true;
        /// <summary>This canvas's own raster; null follows the program's graphics setting. Texts are drawn in blocks.</summary>
        public PixelRaster? Raster;
        int _kx = 1, _ky = 2;           // samples per cell of the frame being drawn
        readonly string[] _sixel = new string[2];    // one per view
        readonly int[] _sixelHash = new int[2];

        /// <summary>A menu that chooses Mode and Cells.</summary>
        public Menu DisplayMenu() {
            return BlockCells.KindMenu("Display", delegate() { return Raster; }, delegate(PixelRaster? r) { Raster = r; });
        }

        /// <summary>Right click (where it does not paint): how the picture is drawn.</summary>
        public override Menu ContextMenu(int x, int y) {
            return CanvasRect.Contains(x, y) && !TakesRightButton ? DisplayMenu() : null;
        }
        /// <summary>Rulers along the top and left edge (pixel numbers every 10, 20 or 50 pixels, by the zoom).</summary>
        public bool ShowRulers;
        /// <summary>A grid at every GridStep pixels from the zoom GridMinZoom on.</summary>
        public bool ShowGrid;
        /// <summary>Distance of the grid lines in pixels.</summary>
        public int GridStep = 1;
        /// <summary>Column and row of a grid line (the others lie GridStep apart).</summary>
        public int GridOriginX, GridOriginY;
        /// <summary>The zoom in percent from which the grid shows.</summary>
        public int GridMinZoom = 300;
        /// <summary>Frames in picture pixels drawn over the picture with inverted colours (a selection, a tool outline).</summary>
        public readonly List<Rect> Overlay = new List<Rect>();
        /// <summary>Still frames over the picture (they do not move as marching ants).</summary>
        public readonly List<PixelBox> Boxes = new List<PixelBox>();
        /// <summary>The colour of the guide lines.</summary>
        public int GuideRgb = 0x00AFD7;
        /// <summary>Lines over the picture, drawn like the frames of Overlay.</summary>
        public readonly List<PixelPath> Paths = new List<PixelPath>();
        /// <summary>Grips over the picture; a left press on one starts a drag that goes to HandleDragged, not to Pressed.</summary>
        public readonly List<PixelHandle> Handles = new List<PixelHandle>();
        /// <summary>Characters over the picture (at 100 % one per column and two pixel rows).</summary>
        public readonly List<PixelText> Texts = new List<PixelText>();
        /// <summary>A grip is dragged: its index in Handles and the pointer. The program moves the grip.</summary>
        public Action<int, PixelPointer> HandleDragged;
        /// <summary>A dragged grip was let go.</summary>
        public Action<int, PixelPointer> HandleReleased;
        int _grip;                      // the index of the grip being dragged
        /// <summary>The frames of Overlay run as marching ants (a dashed line that moves about six steps a second).</summary>
        public bool Ants;
        int _antPhase;
        bool _antsRunning;
        /// <summary>Vertical guide lines (picture columns) pulled out of the left ruler; tools may snap to them.</summary>
        public readonly List<int> GuidesX = new List<int>();
        /// <summary>Horizontal guide lines (picture rows) pulled out of the top ruler.</summary>
        public readonly List<int> GuidesY = new List<int>();
        /// <summary>A button went down on the picture.</summary>
        public Action<PixelPointer> Pressed;
        /// <summary>The pointer moved with a button down (from the press on, also outside the picture).</summary>
        public Action<PixelPointer> Dragged;
        /// <summary>The button went up.</summary>
        public Action<PixelPointer> Released;
        /// <summary>The pointer moved over the picture with no button down.</summary>
        public Action<PixelPointer> Hovered;
        /// <summary>The pointer left the window.</summary>
        public Action Left;
        /// <summary>The view (zoom or position) changed: a navigator redraws.</summary>
        public Action ViewChanged;
        /// <summary>The middle button drags the picture (pan); false: it goes to Pressed like the others.</summary>
        public bool MiddlePans = true;
        /// <summary>The pixel under the pointer while it rests over the picture (HoverValid).</summary>
        public int HoverX, HoverY;
        /// <summary>The pointer is over the picture at HoverX, HoverY.</summary>
        public bool HoverValid;
        /// <summary>where the workbench docks the window</summary>
        public DockSite Site = DockSite.Editor;

        int _percent = 100;
        int _viewX, _viewY;
        // what the held button does: Pointer sends its events to Dragged and Released
        enum CanvasDrag { None, Pointer, Pan, Grip, GuideVertical, GuideHorizontal }

        CanvasDrag _drag;
        int _panX, _panY, _panViewX, _panViewY;
        int _guideIndex;
        const int RulerW = 5;
        PaneViews _views;                // made when the canvas is split: two views with one zoom
        int[] _rowRgb = new int[0];
        byte[] _rowCover = new byte[0];

        /// <summary>A canvas window with a title on a document.</summary>
        public PixelCanvas(UiApp app, string title, IPixelDocument document) {
            App = app;
            Title = title;
            Document = document;
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:" + title.ToLowerInvariant();
            VBar = true;
            HBar = true;
            BarsAlways = true;
        }

        /// <summary>The zoom in percent (one of ZoomSteps).</summary>
        public int Zoom {
            get { return _percent; }
        }

        /// <summary>The first visible picture column (negative while a small picture is centred).</summary>
        public int ViewX {
            get { return _viewX; }
        }

        /// <summary>The first visible picture row.</summary>
        public int ViewY {
            get { return _viewY; }
        }

        /// <summary>The number of picture columns that fit (rounded up).</summary>
        public int ViewW {
            get { return Math.Max(1, (CanvasRect.W * 100 + _percent - 1) / _percent); }
        }

        /// <summary>The number of picture rows that fit (rounded up).</summary>
        public int ViewH {
            get { return Math.Max(1, (CanvasRect.H * 200 + _percent - 1) / _percent); }
        }

        /// <summary>One row at the top for the ruler.</summary>
        public override int InnerTop {
            get { return ShowRulers ? 1 : 0; }
        }

        /// <summary>The cells of one view with its rulers: all of the inside, or half of it when the canvas is split.</summary>
        Rect PaneRect {
            get {
                Rect r = Inner;
                Rect all = new Rect(r.X, r.Y - InnerTop, r.W, r.H + InnerTop);
                if (_views == null) {
                    return all;
                }
                _views.Lay(this, App, all);
                return _views.Area;
            }
        }

        /// <summary>The cells the picture is drawn in: the view without the rulers.</summary>
        public Rect CanvasRect {
            get {
                Rect r = PaneRect;
                int l = ShowRulers ? Math.Min(RulerW, Math.Max(0, r.W - 1)) : 0;
                return new Rect(r.X + l, r.Y + InnerTop, Math.Max(1, r.W - l), Math.Max(1, r.H - InnerTop));
            }
        }

        /// <summary>The box that splits the canvas; a window that offers the split gives it out through ISplitView.</summary>
        protected SplitBox PaneBox {
            get {
                if (_views == null) {
                    _views = new PaneViews(this);
                }
                Rect r = Inner;
                return _views.Lay(this, App, new Rect(r.X, r.Y - InnerTop, r.W, r.H + InnerTop));
            }
        }

        /// <inheritdoc/>
        public int[] SaveView() {
            return new int[] { _viewX, _viewY };
        }

        /// <inheritdoc/>
        public void LoadView(int[] view) {
            _viewX = view[0];
            _viewY = view[1];
        }

        /// <summary>Sets the zoom (the nearest step) keeping the pixel (px, py) where it is on the screen.</summary>
        public void SetZoom(int percent, int px, int py) {
            int best = ZoomSteps[0];
            for (int i = 0; i < ZoomSteps.Length; i++) {
                if (Math.Abs(ZoomSteps[i] - percent) < Math.Abs(best - percent)) {
                    best = ZoomSteps[i];
                }
            }
            SetPercent(best, px, py);
        }

        /// <summary>Sets any zoom percent keeping the pixel (px, py) where it is on the screen.</summary>
        void SetPercent(int percent, int px, int py) {
            int sx = (px - _viewX) * _percent / 100;
            int sy = (py - _viewY) * _percent / 100;
            _percent = percent;
            _viewX = px - sx * 100 / _percent;
            _viewY = py - sy * 100 / _percent;
            Clamp();
            Changed();
        }

        /// <summary>One zoom step in (+1) or out (-1) around the pixel (px, py); the centre of the view when px is negative.</summary>
        public void ZoomBy(int direction, int px, int py) {
            // from a percent between two steps (a fitted picture) the next step in that direction
            int to = direction > 0 ? ZoomSteps[ZoomSteps.Length - 1] : ZoomSteps[0];
            for (int i = 0; i < ZoomSteps.Length; i++) {
                int step = ZoomSteps[direction > 0 ? ZoomSteps.Length - 1 - i : i];
                if (direction > 0 ? step > _percent : step < _percent) {
                    to = step;
                }
            }
            if (direction < 0 && _percent <= ZoomSteps[0]) {
                to = _percent;
            }
            if (px < 0) {
                px = _viewX + ViewW / 2;
                py = _viewY + ViewH / 2;
            }
            SetPercent(to, px, py);
        }

        /// <summary>The largest zoom step at which w x h picture pixels are visible; smaller than every step when none is.</summary>
        int PercentFor(int w, int h) {
            Rect c = CanvasRect;
            for (int i = ZoomSteps.Length - 1; i >= 0; i--) {
                if ((long)w * ZoomSteps[i] / 100 <= c.W && (long)h * ZoomSteps[i] / 100 <= c.H * 2) {
                    return ZoomSteps[i];
                }
            }
            return Math.Max(1, (int)Math.Min(c.W * 100L / Math.Max(1, w), c.H * 200L / Math.Max(1, h)));
        }

        /// <summary>The whole picture.</summary>
        public void Fit() {
            _percent = Document != null ? PercentFor(Document.Width, Document.Height) : 100;
            _viewX = 0;
            _viewY = 0;
            Clamp();
            Changed();
        }

        /// <summary>The whole width of the picture; the view keeps its height position.</summary>
        public void FitWidth() {
            if (Document == null) {
                return;
            }
            _percent = PercentFor(Document.Width, 1);
            _viewX = 0;
            Clamp();
            Changed();
        }

        /// <summary>A part of the picture as large as it fits, in the middle of the view.</summary>
        public void ShowPart(Rect part) {
            _percent = PercentFor(part.W, part.H);
            _viewX = part.X - (ViewW - part.W) / 2;
            _viewY = part.Y - (ViewH - part.H) / 2;
            Clamp();
            Changed();
        }

        /// <summary>Zoom 100 %.</summary>
        public void Actual() {
            _percent = 100;
            Clamp();
            Changed();
        }

        /// <summary>Scrolls so that the pixel (x, y) is in the middle of the window.</summary>
        public void CenterOn(int x, int y) {
            _viewX = x - ViewW / 2;
            _viewY = y - ViewH / 2;
            Clamp();
            Changed();
        }

        /// <summary>Sets the first visible pixel (the view is kept on the picture).</summary>
        public void SetView(int x, int y) {
            _viewX = x;
            _viewY = y;
            Clamp();
            Changed();
        }

        /// <summary>Scrolls by pixels.</summary>
        public void ScrollBy(int dx, int dy) {
            SetView(_viewX + dx, _viewY + dy);
        }

        /// <summary>The view stays on the picture; a picture smaller than the window is centred.</summary>
        void Clamp() {
            int w = Document != null ? Document.Width : 0;
            int h = Document != null ? Document.Height : 0;
            int vw = ViewW, vh = ViewH;
            _viewX = w <= vw ? -(vw - w) / 2 : Math.Max(0, Math.Min(w - vw, _viewX));
            _viewY = h <= vh ? -(vh - h) / 2 : Math.Max(0, Math.Min(h - vh, _viewY));
        }

        /// <summary>Tells a navigator that the view moved.</summary>
        void Changed() {
            if (ViewChanged != null) {
                ViewChanged();
            }
        }

        /// <summary>Floor division (negative numbers round down).</summary>
        static int FloorDiv(int a, int b) {
            int q = a / b;
            return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q;
        }

        /// <summary>The picture pixel under a screen cell (the upper pixel row of the cell).</summary>
        public void PixelAt(int col, int row, out int px, out int py) {
            Rect c = CanvasRect;
            px = _viewX + FloorDiv((col - c.X) * 100, _percent);
            py = _viewY + FloorDiv((row - c.Y) * 200, _percent);
        }

        /// <summary>The colour of a picture pixel (0xRRGGBB; -1 outside the picture).</summary>
        public int ColorAt(int x, int y) {
            if (Document == null || x < 0 || y < 0 || x >= Document.Width || y >= Document.Height) {
                return -1;
            }
            int[] rgb = new int[1];
            byte[] cover = new byte[1];
            Document.Row(y, x, 1, rgb, cover);
            return rgb[0];
        }

        /// <summary>Vertical scroll bar: the picture rows.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            total = Document != null ? Math.Max(1, Document.Height) : 1;
            top = Math.Max(0, _viewY);
            visible = Math.Min(total, ViewH);
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetVTop(int top) {
            SetView(_viewX, top);
        }

        /// <summary>Horizontal scroll bar: the picture columns.</summary>
        public override void HScroll(out int total, out int left, out int visible) {
            total = Document != null ? Math.Max(1, Document.Width) : 1;
            left = Math.Max(0, _viewX);
            visible = Math.Min(total, ViewW);
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetHLeft(int left) {
            SetView(left, _viewY);
        }

        /// <summary>The pixel under the pointer and its colour for the status line.</summary>
        public override string StatusInfo() {
            if (!HoverValid) {
                return "Zoom " + _percent + "%";
            }
            int c = ColorAt(HoverX, HoverY);
            return HoverX + "," + HoverY + (c >= 0 ? "  #" + c.ToString("X6") : "") + "  " + _percent + "%";
        }

        /// <summary>The right button goes to Pressed, Dragged and Released (an eraser, say) instead of opening the window's menu over the picture.</summary>
        public bool TakesRightButton;

        /// <inheritdoc/>
        public override bool OwnsRightClick(int x, int y) {
            return TakesRightButton && CanvasRect.Contains(x, y);
        }

        /// <inheritdoc/>
        public override bool WantsMove {
            get { return true; }
        }

        /// <inheritdoc/>
        public override void OnPointerMove(KeyEvent e) {
            Rect c = CanvasRect;
            if (!c.Contains(e.X, e.Y)) {
                if (HoverValid && Left != null) {
                    Left();
                }
                HoverValid = false;
                return;
            }
            PixelPointer p = Pointer(e);
            HoverX = p.X;
            HoverY = p.Y;
            HoverValid = p.Inside;
            if (Hovered != null) {
                Hovered(p);
            }
        }

        /// <inheritdoc/>
        public override void OnPointerLeave() {
            HoverValid = false;
            if (Left != null) {
                Left();
            }
        }

        /// <summary>The pointer event of a mouse event.</summary>
        PixelPointer Pointer(KeyEvent e) {
            PixelPointer p = new PixelPointer();
            PixelAt(e.X, e.Y, out p.X, out p.Y);
            p.Button = e.Button;
            p.Shift = e.Shift;
            p.Ctrl = e.Ctrl;
            p.Alt = e.Alt;
            p.Clicks = e.Clicks;
            p.Inside = Document != null && p.X >= 0 && p.Y >= 0 && p.X < Document.Width && p.Y < Document.Height;
            return p;
        }

        /// <summary>Called for every key the canvas gets, before it handles it (a tool can follow Space or Ctrl+Shift).</summary>
        public Action<KeyEvent> KeyDown;
        /// <summary>Called when a key is let go (UiApp.EnhancedKeys).</summary>
        public Action<KeyEvent> KeyUp;

        /// <inheritdoc/>
        public override void OnKeyUp(KeyEvent e) {
            if (KeyUp != null) {
                KeyUp(e);
            }
        }

        /// <summary>Arrows scroll, + and - zoom, 0 shows 100 %, 9 fits the picture, Home goes to the top left.</summary>
        public override bool OnKey(KeyEvent e) {
            if (KeyDown != null) {
                KeyDown(e);
            }
            int step = Math.Max(1, 800 / _percent);
            switch (e.Code) {
                case KeyCode.Left: ScrollBy(-step, 0); return true;
                case KeyCode.Right: ScrollBy(step, 0); return true;
                case KeyCode.Up: ScrollBy(0, -step); return true;
                case KeyCode.Down: ScrollBy(0, step); return true;
                case KeyCode.PgUp: ScrollBy(0, -Math.Max(1, ViewH - 1)); return true;
                case KeyCode.PgDn: ScrollBy(0, Math.Max(1, ViewH - 1)); return true;
                case KeyCode.Home: SetView(0, 0); return true;
            }
            if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) {
                if (e.Ch == '+' || e.Ch == '=') {
                    ZoomBy(1, -1, -1);
                    return true;
                }
                if (e.Ch == '-') {
                    ZoomBy(-1, -1, -1);
                    return true;
                }
                if (e.Ch == '0') {
                    Actual();
                    return true;
                }
                if (e.Ch == '9') {
                    Fit();
                    return true;
                }
            }
            return false;
        }

        /// <summary>The wheel scrolls (Ctrl or Shift: zooms at the pointer), the horizontal wheel scrolls sideways, a press, drag and release on the picture become pointer events, the middle button pans, the rulers pull out guides.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (_views != null && !Dragging) {
                if (PaneBox.OnMouse(e)) {
                    return true;                    // the divider between two views
                }
                bool wheel = e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown || e.Mouse == MouseKind.WheelLeft
                    || e.Mouse == MouseKind.WheelRight;
                if (wheel && !e.Ctrl && !e.Shift && _views.Borrow(e.X, e.Y)) {
                    bool used = MouseOnPane(e);
                    _views.Return();
                    return used;
                }
            }
            return MouseOnPane(e);
        }

        /// <summary>The mouse on the view that is worked on.</summary>
        bool MouseOnPane(KeyEvent e) {
            Rect c = CanvasRect;
            int step = Math.Max(1, 1600 / _percent);
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                if (!Inner.Contains(e.X, e.Y)) {
                    return base.OnMouse(e);
                }
                int dir = e.Mouse == MouseKind.WheelUp ? 1 : -1;
                if (e.Ctrl || e.Shift) {
                    int px, py;
                    PixelAt(e.X, e.Y, out px, out py);
                    ZoomBy(dir, px, py);
                } else {
                    ScrollBy(0, -dir * step);
                }
                return true;
            }
            if (e.Mouse == MouseKind.WheelLeft || e.Mouse == MouseKind.WheelRight) {
                ScrollBy(e.Mouse == MouseKind.WheelLeft ? -step : step, 0);
                return true;
            }
            if (e.Mouse == MouseKind.Press && !Dragging) {
                if (ShowRulers && Inner.Contains(e.X, e.Y) && !c.Contains(e.X, e.Y) && e.Button == 0 && Document != null) {
                    return BeginGuide(e, e.X < c.X ? 1 : 2);
                }
                if (ShowRulers && e.Y == c.Y - 1 && e.X >= c.X && e.X < c.X + c.W && e.Button == 0 && Document != null) {
                    return BeginGuide(e, 2);
                }
                if (e.Alt && e.Button == 0 && Document != null && c.Contains(e.X, e.Y) && PickGuide(e)) {
                    return true;                // Alt+click on a guide takes it up again
                }
                if (c.Contains(e.X, e.Y)) {
                    if (e.Button == 1 && MiddlePans) {
                        _drag = CanvasDrag.Pan;
                        _panX = e.X;
                        _panY = e.Y;
                        _panViewX = _viewX;
                        _panViewY = _viewY;
                        App.Capture = this;
                        return true;
                    }
                    int grip = e.Button == 0 ? GripAt(e.X, e.Y) : -1;
                    if (grip >= 0) {
                        _grip = grip;
                        _drag = CanvasDrag.Grip;
                        App.Capture = this;
                        return true;
                    }
                    _drag = CanvasDrag.Pointer;
                    App.Capture = this;
                    if (Pressed != null) {
                        Pressed(Pointer(e));
                    }
                    return true;
                }
            }
            if (e.Mouse == MouseKind.Drag) {
                switch (_drag) {
                    case CanvasDrag.Pan:
                        _viewX = _panViewX - (e.X - _panX) * 100 / _percent;
                        _viewY = _panViewY - (e.Y - _panY) * 200 / _percent;
                        Clamp();
                        Changed();
                        return true;
                    case CanvasDrag.GuideVertical:
                    case CanvasDrag.GuideHorizontal:
                        MoveGuide(e);
                        return true;
                    case CanvasDrag.Grip:
                        if (HandleDragged != null && _grip < Handles.Count) {
                            HandleDragged(_grip, Pointer(e));
                        }
                        return true;
                    case CanvasDrag.Pointer:
                        if (Dragged != null) {
                            Dragged(Pointer(e));
                        }
                        return true;
                    case CanvasDrag.None:
                        break;
                }
            }
            if (e.Mouse == MouseKind.Release) {
                switch (_drag) {
                    case CanvasDrag.Grip:
                        _drag = CanvasDrag.None;
                        App.Capture = null;
                        if (HandleReleased != null && _grip < Handles.Count) {
                            HandleReleased(_grip, Pointer(e));
                        }
                        return true;
                    case CanvasDrag.Pan:
                        _drag = CanvasDrag.None;
                        App.Capture = null;
                        return true;
                    case CanvasDrag.GuideVertical:
                    case CanvasDrag.GuideHorizontal:
                        EndGuide(e);
                        return true;
                    case CanvasDrag.Pointer:
                        _drag = CanvasDrag.None;
                        App.Capture = null;
                        if (Released != null) {
                            Released(Pointer(e));
                        }
                        return true;
                    case CanvasDrag.None:
                        break;
                }
            }
            return base.OnMouse(e);
        }

        /// <summary>Starts pulling a guide out of a ruler (kind 1: vertical, from the left ruler; 2: horizontal, from the top).</summary>
        bool BeginGuide(KeyEvent e, int kind) {
            int px, py;
            PixelAt(e.X, e.Y, out px, out py);
            _drag = kind == 1 ? CanvasDrag.GuideVertical : CanvasDrag.GuideHorizontal;
            List<int> list = kind == 1 ? GuidesX : GuidesY;
            list.Add(kind == 1 ? px : py);
            _guideIndex = list.Count - 1;
            App.Capture = this;
            return true;
        }

        /// <summary>Takes up the guide that lies in the clicked cell (it is dragged like a new one, dropped on a ruler it goes away); false when there is none.</summary>
        bool PickGuide(KeyEvent e) {
            Rect c = CanvasRect;
            for (int i = 0; i < GuidesX.Count; i++) {
                if (c.X + Sample(GuidesX[i], _viewX) == e.X) {
                    _drag = CanvasDrag.GuideVertical;
                    _guideIndex = i;
                    App.Capture = this;
                    return true;
                }
            }
            for (int i = 0; i < GuidesY.Count; i++) {
                if (c.Y + Sample(GuidesY[i], _viewY) / 2 == e.Y) {
                    _drag = CanvasDrag.GuideHorizontal;
                    _guideIndex = i;
                    App.Capture = this;
                    return true;
                }
            }
            return false;
        }

        /// <summary>The guide follows the pointer.</summary>
        void MoveGuide(KeyEvent e) {
            int px, py;
            PixelAt(e.X, e.Y, out px, out py);
            List<int> list = _drag == CanvasDrag.GuideVertical ? GuidesX : GuidesY;
            if (_guideIndex < list.Count) {
                list[_guideIndex] = _drag == CanvasDrag.GuideVertical ? px : py;
            }
        }

        /// <summary>The guide stays where it was dropped; dropped on a ruler or outside the picture it is removed again.</summary>
        void EndGuide(KeyEvent e) {
            MoveGuide(e);
            List<int> list = _drag == CanvasDrag.GuideVertical ? GuidesX : GuidesY;
            Rect c = CanvasRect;
            int at = list[_guideIndex];
            int limit = _drag == CanvasDrag.GuideVertical ? Document.Width : Document.Height;
            bool onRuler = _drag == CanvasDrag.GuideVertical ? e.X < c.X : e.Y < c.Y;
            if (onRuler || at < 0 || at >= limit) {
                list.RemoveAt(_guideIndex);
            }
            _drag = CanvasDrag.None;
            App.Capture = null;
        }

        /// <summary>The half block cells: the picture, grid, guides and frames; the rulers.</summary>
        public override void DrawContent(Screen s) {
            if (_views == null) {
                PaintPane(s);
                return;
            }
            Rect clip = s.Clip;
            Rect r = Inner;
            s.Clip = new Rect(r.X, r.Y - InnerTop, r.W, r.H + InnerTop);      // the ruler row lies above the content's clip
            PaneBox.DrawState(s);
            s.Clip = clip;
        }

        /// <summary>Draws one view: the picture with everything over it and its rulers.</summary>
        public virtual void PaintPane(Screen s) {
            Rect c = CanvasRect;
            Clamp();
            // Sixel would paint over characters on the picture and over floating windows: blocks then
            PixelRaster raster = s.Resolve(SixelUse.Pictures, Raster);
            bool sixel = raster == PixelRaster.Sixel && s.GraphicsAllowed && Texts.Count == 0 && !Covered(App, this, c);
            PixelRaster cells = s.Ascii ? PixelRaster.Half : raster == PixelRaster.Sixel ? PixelRaster.Quadrant : raster;
            DrawBlocks(s, c, cells);
            if (sixel) {
                DrawSixel(s, c);
            } else {
                Grips(s, c);
            }
            if (ShowRulers) {
                Rect clip = s.Clip;
                s.Clip = PaneRect;                  // the ruler row lies above the content's clip
                Rulers(s, c);
                s.Clip = clip;
            }
        }

        /// <summary>True when a floating window lies over these cells.</summary>
        public static bool Covered(UiApp app, Window self, Rect c) {
            for (int i = 0; i < app.Windows.Count; i++) {
                Window w = app.Windows[i];
                Rect b = w.Bounds;
                if (w != self && w.Dock == DockSite.Float && b.X < c.X + c.W && c.X < b.X + b.W && b.Y < c.Y + c.H && c.Y < b.Y + b.H) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The picture with grid and marks as kx x ky samples per cell (1 x 2: one per half cell).</summary>
        int[] Render(Rect c, int kx, int ky) {
            _kx = kx;
            _ky = ky;
            int cols = c.W * kx, rows = c.H * ky;
            int[] buf = new int[cols * rows];
            Fill(buf, cols, rows);
            if (ShowGrid && _percent >= GridMinZoom && GridStep > 0) {
                Grid(buf, cols, rows);
            }
            // frames, paths and guides are one column by half a row thick whatever the samples are
            int[] mask = new int[c.W * c.H * 2];
            Marks(mask, c.W, c.H * 2);
            for (int y = 0; y < rows; y++) {
                for (int x = 0; x < cols; x++) {
                    int m = mask[(int)((long)y * 2 / ky) * c.W + x / kx];
                    if ((m & OwnColour) != 0) {
                        buf[y * cols + x] = m & 0xFFFFFF;
                    } else if (m != 0) {
                        buf[y * cols + x] ^= 0xFFFFFF;
                    }
                }
            }
            return buf;
        }

        /// <summary>The picture in block characters.</summary>
        void DrawBlocks(Screen s, Rect c, PixelRaster cells) {
            int nx = BlockCells.Across(cells), ny = BlockCells.Down(cells);
            int[] buf = Render(c, nx, ny);
            int[] q = new int[6];
            for (int y = 0; y < c.H; y++) {
                for (int x = 0; x < c.W; x++) {
                    for (int k = 0; k < nx * ny; k++) {
                        q[k] = buf[(y * ny + k / nx) * c.W * nx + x * nx + k % nx];
                    }
                    BlockCells.Draw(s, c.X + x, c.Y + y, q, cells, BodyAttr);
                    s.MixedCell(c.X + x, c.Y + y, q, nx, ny);      // more than two colours: Sixel when the user switched it on
                }
            }
        }

        /// <summary>The picture as Sixel over the block cells, the grips as squares of one cell.</summary>
        void DrawSixel(Screen s, Rect c) {
            int cw = Math.Max(1, App.CellPixelW), ch = Math.Max(1, App.CellPixelH);
            int[] px = Render(c, cw, ch);
            int w = c.W * cw, h = c.H * ch;
            for (int i = 0; i < Handles.Count; i++) {
                int x = Sample(Handles[i].X, _viewX), y = Sample(Handles[i].Y, _viewY);
                if (x < 0 || x >= c.W || y < 0 || y / 2 >= c.H) {
                    continue;
                }
                for (int gy = y / 2 * ch; gy < (y / 2 + 1) * ch; gy++) {
                    for (int gx = x * cw; gx < (x + 1) * cw; gx++) {
                        bool edge = gy < y / 2 * ch + ch / 4 || gy >= (y / 2 + 1) * ch - ch / 4 || gx < x * cw + cw / 4 || gx >= (x + 1) * cw - cw / 4;
                        px[gy * w + gx] = edge ? 0x000000 : Handles[i].Rgb;
                    }
                }
            }
            int hash = w * 31 + h;
            for (int i = 0; i < px.Length; i++) {
                hash = unchecked(hash * 16777619 ^ px[i]);
            }
            int view = _views != null ? _views.Index : 0;
            if (_sixel[view] == null || hash != _sixelHash[view]) {
                _sixel[view] = SixelCodec.Encode(px, w, h);
                _sixelHash[view] = hash;
            }
            s.AddGraphic(c.X, c.Y, c.W, c.H, _sixel[view], (long)hash << 1);
        }

        /// <summary>The samples of the picture: pixel (sx, sy) of the sample grid lies at (sx * 100 / zoom, sy * 100 / zoom) from the view.</summary>
        void Fill(int[] buf, int cols, int rows2) {
            if (Smooth && _percent < 100) {
                FillAverage(buf, cols, rows2);
                return;
            }
            int w = Document != null ? Document.Width : 0;
            int h = Document != null ? Document.Height : 0;
            int lastY = int.MinValue;
            int firstX = Math.Max(0, _viewX);
            int count = Math.Max(0, Math.Min(w - firstX, (cols * 100 + _percent * _kx - 1) / (_percent * _kx) + 1));
            if (_rowRgb.Length < count) {
                _rowRgb = new int[count];
                _rowCover = new byte[count];
            }
            for (int sy = 0; sy < rows2; sy++) {
                int py = PictureRow(sy);
                bool have = py >= 0 && py < h && count > 0;
                if (py != lastY && have) {
                    Document.Row(py, firstX, count, _rowRgb, _rowCover);
                }
                lastY = py;
                for (int sx = 0; sx < cols; sx++) {
                    int px = PictureColumn(sx);
                    int k = px - firstX;
                    if (!have || px < 0 || px >= w || k < 0 || k >= count) {
                        buf[sy * cols + sx] = Surround;
                    } else if (_rowCover[k] < 128) {
                        buf[sy * cols + sx] = ((px >> 2) + (py >> 2)) % 2 == 0 ? 0x999999 : 0x666666;
                    } else {
                        buf[sy * cols + sx] = _rowRgb[k];
                    }
                }
            }
        }

        /// <summary>The samples below 100 %: each the average of the pixels it covers, transparent ones as their checker.</summary>
        void FillAverage(int[] buf, int cols, int rows2) {
            int w = Document != null ? Document.Width : 0;
            int h = Document != null ? Document.Height : 0;
            int firstX = Math.Max(0, _viewX);
            int count = Math.Max(0, Math.Min(w - firstX, FloorDiv(cols * 100, _percent * _kx) + 1));
            if (_rowRgb.Length < count) {
                _rowRgb = new int[count];
                _rowCover = new byte[count];
            }
            int[] red = new int[cols], green = new int[cols], blue = new int[cols], n = new int[cols];
            for (int sy = 0; sy < rows2; sy++) {
                int py0 = Math.Max(0, PictureRow(sy));
                int py1 = Math.Min(h, Math.Max(PictureRow(sy) + 1, PictureRow(sy + 1)));
                Array.Clear(red);
                Array.Clear(green);
                Array.Clear(blue);
                Array.Clear(n);
                for (int py = py0; py < py1 && count > 0; py++) {
                    Document.Row(py, firstX, count, _rowRgb, _rowCover);
                    for (int sx = 0; sx < cols; sx++) {
                        int k0 = Math.Max(0, PictureColumn(sx) - firstX);
                        int k1 = Math.Min(count, Math.Max(PictureColumn(sx) + 1, PictureColumn(sx + 1)) - firstX);
                        for (int k = k0; k < k1; k++) {
                            int c = _rowCover[k] >= 128 ? _rowRgb[k] : (((firstX + k) >> 2) + (py >> 2)) % 2 == 0 ? 0x999999 : 0x666666;
                            red[sx] += (c >> 16) & 255;
                            green[sx] += (c >> 8) & 255;
                            blue[sx] += c & 255;
                            n[sx]++;
                        }
                    }
                }
                for (int sx = 0; sx < cols; sx++) {
                    buf[sy * cols + sx] = n[sx] == 0 ? Surround : (red[sx] / n[sx] << 16) | (green[sx] / n[sx] << 8) | (blue[sx] / n[sx]);
                }
            }
        }

        /// <summary>The picture column of a sample column.</summary>
        int PictureColumn(int sx) {
            return _viewX + FloorDiv(sx * 100, _percent * _kx);
        }

        /// <summary>The picture row of a sample row (a cell row is two picture rows at 100 %).</summary>
        int PictureRow(int sy) {
            return _viewY + FloorDiv(sy * 200, _percent * _ky);
        }

        /// <summary>Samples where a new pixel starts, from the view's edge.</summary>
        int Sample(int pixel, int origin) {
            return (int)((long)(pixel - origin) * _percent / 100);
        }

        /// <summary>Grid lines: the first sample column and row of every GridStep-th pixel is shaded.</summary>
        void Grid(int[] buf, int cols, int rows2) {
            for (int sx = 0; sx < cols; sx++) {
                int px = PictureColumn(sx);
                int prev = PictureColumn(sx - 1);
                if (px != prev && ((px - GridOriginX) % GridStep + GridStep) % GridStep == 0) {
                    for (int sy = 0; sy < rows2; sy++) {
                        buf[sy * cols + sx] = Shade(buf[sy * cols + sx]);
                    }
                }
            }
            for (int sy = 0; sy < rows2; sy++) {
                int py = PictureRow(sy);
                int prev = PictureRow(sy - 1);
                if (py != prev && ((py - GridOriginY) % GridStep + GridStep) % GridStep == 0) {
                    for (int sx = 0; sx < cols; sx++) {
                        buf[sy * cols + sx] = Shade(buf[sy * cols + sx]);
                    }
                }
            }
        }

        /// <summary>A colour pulled a quarter of the way towards white (dark colours) or black (light ones).</summary>
        static int Shade(int rgb) {
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            int target = (r * 299 + g * 587 + b * 114) / 1000 < 128 ? 255 : 0;
            r += (target - r) / 4;
            g += (target - g) / 4;
            b += (target - b) / 4;
            return (r << 16) | (g << 8) | b;
        }

        /// <summary>The characters and grips over the picture.</summary>
        void Grips(Screen s, Rect c) {
            for (int i = 0; i < Texts.Count; i++) {
                PixelText k = Texts[i];
                int x = Sample(k.X, _viewX), y = Sample(k.Y, _viewY);
                if (x >= 0 && x < c.W && y >= 0 && y / 2 < c.H) {
                    int back = k.Back >= 0 ? k.Back : SampleAt(x, y);
                    s.Put(c.X + x, c.Y + y / 2, k.Ch, BodyAttr);
                    s.SetStyle(c.X + x, c.Y + y / 2, k.Style);
                    s.SetFgRgb(c.X + x, c.Y + y / 2, k.Rgb);
                    s.SetBgRgb(c.X + x, c.Y + y / 2, back);
                }
            }
            for (int i = 0; i < Handles.Count; i++) {
                int x = Sample(Handles[i].X, _viewX), y = Sample(Handles[i].Y, _viewY);
                if (x >= 0 && x < c.W && y >= 0 && y / 2 < c.H) {
                    s.Put(c.X + x, c.Y + y / 2, s.Ascii ? '#' : '■', BodyAttr);
                    s.SetFgRgb(c.X + x, c.Y + y / 2, Handles[i].Rgb);
                    s.SetBgRgb(c.X + x, c.Y + y / 2, 0x000000);
                }
            }
        }

        /// <summary>The picture's colour at a sample, for the background of a character.</summary>
        int SampleAt(int sx, int sy) {
            int px = _viewX + FloorDiv(sx * 100, _percent), py = _viewY + FloorDiv(sy * 100, _percent);
            if (Document == null || px < 0 || py < 0 || px >= Document.Width || py >= Document.Height) {
                return Surround;
            }
            int[] rgb = new int[1];
            byte[] cover = new byte[1];
            Document.Row(py, px, 1, rgb, cover);
            return cover[0] < 128 ? 0x808080 : rgb[0];
        }

        /// <summary>The grip in the cell at a screen position, the topmost first; -1: none.</summary>
        int GripAt(int sx, int sy) {
            Rect c = CanvasRect;
            for (int i = Handles.Count - 1; i >= 0; i--) {
                int x = Sample(Handles[i].X, _viewX), y = Sample(Handles[i].Y, _viewY);
                if (x >= 0 && y >= 0 && c.X + x == sx && c.Y + y / 2 == sy) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>One segment of a path, inverted (dashed while Ants runs); step counts the samples along the path.</summary>
        void Line(int[] buf, int cols, int rows2, int x0, int y0, int x1, int y1, ref int step) {
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            // a line far outside the view is not walked sample by sample
            if (Math.Max(x0, x1) < 0 || Math.Max(y0, y1) < 0 || Math.Min(x0, x1) >= cols || Math.Min(y0, y1) >= rows2 || dx - dy > 100000) {
                return;
            }
            while (x0 != x1 || y0 != y1) {
                if (!Ants || ((step - _antPhase) & 3) < 2) {
                    Invert(buf, cols, rows2, x0, y0);
                }
                step++;
                int e2 = 2 * err;
                if (e2 >= dy) {
                    err += dy;
                    x0 += sx;
                }
                if (e2 <= dx) {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        /// <summary>The frames of Overlay and the guides, with inverted colours.</summary>
        void Marks(int[] buf, int cols, int rows2) {
            for (int i = 0; i < Overlay.Count; i++) {
                Rect r = Overlay[i];
                int x0 = Sample(r.X, _viewX), x1 = Sample(r.X + r.W, _viewX) - 1;
                int y0 = Sample(r.Y, _viewY), y1 = Sample(r.Y + r.H, _viewY) - 1;
                if (x1 < x0) {
                    x1 = x0;
                }
                if (y1 < y0) {
                    y1 = y0;
                }
                for (int x = x0; x <= x1; x++) {
                    if (!Ants || ((x + _antPhase) & 3) < 2) {
                        Invert(buf, cols, rows2, x, y0);
                    }
                    if (!Ants || ((x - _antPhase) & 3) < 2) {
                        Invert(buf, cols, rows2, x, y1);
                    }
                }
                for (int y = y0 + 1; y < y1; y++) {
                    if (!Ants || ((y - _antPhase) & 3) < 2) {
                        Invert(buf, cols, rows2, x0, y);
                    }
                    if (!Ants || ((y + _antPhase) & 3) < 2) {
                        Invert(buf, cols, rows2, x1, y);
                    }
                }
            }
            for (int i = 0; i < Paths.Count; i++) {
                List<KeyValuePair<int, int>> pts = Paths[i].Points;
                int step = 0;
                int last = Paths[i].Closed ? pts.Count : pts.Count - 1;
                for (int k = 0; k < last; k++) {
                    KeyValuePair<int, int> a = pts[k], b = pts[(k + 1) % pts.Count];
                    Line(buf, cols, rows2, Sample(a.Key, _viewX), Sample(a.Value, _viewY), Sample(b.Key, _viewX), Sample(b.Value, _viewY), ref step);
                }
                if (pts.Count > 0 && !Paths[i].Closed) {
                    Invert(buf, cols, rows2, Sample(pts[pts.Count - 1].Key, _viewX), Sample(pts[pts.Count - 1].Value, _viewY));
                }
            }
            if (Ants && (Overlay.Count > 0 || Paths.Count > 0) && !_antsRunning && App != null) {
                _antsRunning = true;
                int n = 0;
                App.Animate(delegate() {
                    if (++n % 4 == 0) {
                        _antPhase++;
                    }
                    _antsRunning = Ants && (Overlay.Count > 0 || Paths.Count > 0);
                    return _antsRunning;
                });
            }
            // guides are drawn on the picture only, dashed in their own colour
            int left = Sample(0, _viewX), top = Sample(0, _viewY);
            int right = Document == null ? cols : Math.Min(cols, Sample(Document.Width, _viewX));
            int bottom = Document == null ? rows2 : Math.Min(rows2, Sample(Document.Height, _viewY));
            for (int i = 0; i < GuidesX.Count; i++) {
                int x = Sample(GuidesX[i], _viewX);
                for (int y = Math.Max(0, top); y < bottom; y += 3) {
                    Put(buf, cols, rows2, x, y, GuideRgb);
                }
            }
            for (int i = 0; i < GuidesY.Count; i++) {
                int y = Sample(GuidesY[i], _viewY);
                for (int x = Math.Max(0, left); x < right; x += 3) {
                    Put(buf, cols, rows2, x, y, GuideRgb);
                }
            }
            for (int i = 0; i < Boxes.Count; i++) {
                PixelBox b = Boxes[i];
                int x0 = Sample(b.Area.X, _viewX), x1 = Math.Max(x0, Sample(b.Area.X + b.Area.W, _viewX) - 1);
                int y0 = Sample(b.Area.Y, _viewY), y1 = Math.Max(y0, Sample(b.Area.Y + b.Area.H, _viewY) - 1);
                for (int x = x0; x <= x1; x++) {
                    Put(buf, cols, rows2, x, y0, b.Rgb);
                    Put(buf, cols, rows2, x, y1, b.Rgb);
                }
                for (int y = y0 + 1; y < y1; y++) {
                    Put(buf, cols, rows2, x0, y, b.Rgb);
                    Put(buf, cols, rows2, x1, y, b.Rgb);
                }
                if (b.Grips) {
                    Grip(buf, cols, rows2, x1, y1);
                    Grip(buf, cols, rows2, x1, (y0 + y1) / 2);
                    Grip(buf, cols, rows2, (x0 + x1) / 2, y1);
                }
            }
        }

        /// <summary>A yellow square of two by two samples around a point of a frame that can be dragged.</summary>
        static void Grip(int[] buf, int cols, int rows2, int x, int y) {
            for (int dy = -1; dy <= 0; dy++) {
                for (int dx = -1; dx <= 0; dx++) {
                    Put(buf, cols, rows2, x + dx, y + dy, 0xFFD000);
                }
            }
        }

        const int OwnColour = 0x1000000;       // a mark that brings its colour; other marks invert the picture

        /// <summary>Colours one sample when it lies inside the buffer.</summary>
        static void Put(int[] buf, int cols, int rows2, int x, int y, int rgb) {
            if (x >= 0 && y >= 0 && x < cols && y < rows2) {
                buf[y * cols + x] = rgb | OwnColour;
            }
        }

        /// <summary>Inverts one sample when it lies inside the buffer.</summary>
        static void Invert(int[] buf, int cols, int rows2, int x, int y) {
            if (x >= 0 && y >= 0 && x < cols && y < rows2) {
                buf[y * cols + x] ^= 0xFFFFFF;
            }
        }

        /// <summary>The ruler numbers: columns along the top, rows along the left edge.</summary>
        void Rulers(Screen s, Rect c) {
            Theme t = App.Theme;
            byte a = t.Tool;
            int step = _percent >= 400 ? 10 : _percent >= 100 ? 20 : 50;
            Rect p = PaneRect;
            s.Fill(new Rect(p.X, c.Y - 1, p.W, 1), ' ', a);
            s.Fill(new Rect(p.X, c.Y, c.X - p.X, c.H), ' ', a);
            int nextFree = c.X;
            for (int x = 0; x < c.W; x++) {
                int px = _viewX + FloorDiv(x * 100, _percent);
                int prev = _viewX + FloorDiv((x - 1) * 100, _percent);
                if (px != prev && px >= 0 && px % step == 0 && c.X + x >= nextFree) {
                    string n = px.ToString();
                    s.Text(c.X + x, c.Y - 1, n, a);
                    nextFree = c.X + x + n.Length + 1;
                }
            }
            for (int y = 0; y < c.H; y++) {
                int py = _viewY + FloorDiv(y * 200, _percent);
                int prev = _viewY + FloorDiv((y - 1) * 200, _percent);
                if (py != prev && py >= 0 && py % step == 0) {
                    string n = py.ToString();
                    if (n.Length > c.X - p.X) {
                        n = n.Substring(n.Length - (c.X - p.X));
                    }
                    s.Text(c.X - n.Length, c.Y + y, n, a);
                }
            }
        }
    }
}
