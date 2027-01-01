// The zoomed sheet of a RichMemo with sheets: one sheet at 25 to 800 percent or whole, in block characters, to arrange
// its frames: they are selected, moved and sized with the mouse and the keys as at 100 percent.
using System;

namespace NjTui {

    public sealed partial class RichMemo {
        /// <summary>ZoomPercent for the whole sheet in the control.</summary>
        public const int ZoomWholePage = 0;
        int _zoom = 100;
        int _zoomX, _zoomY;                     // the zoomed cells left of and above the control
        Screen _zoomSheet;                      // the sheet as last drawn at full size

        /// <summary>The size the sheets are shown in: 100 is the text as it is written; 25 to 99 reduced, 101 to 800
        /// enlarged, ZoomWholePage the whole sheet (needs PageSetup). Other than at 100 one sheet is shown (ViewedPage,
        /// PgUp/PgDn), its frames can be moved and sized, the text is not typed; Esc goes back to 100.</summary>
        public int ZoomPercent {
            get { return _zoom; }
            set {
                int zoom = value == ZoomWholePage ? ZoomWholePage : Math.Clamp(value, 25, 800);
                if (zoom == _zoom || zoom != 100 && PageSetup == null) {
                    return;
                }
                if (_zoom == 100) {
                    EndFrameEdit();
                    _offers = null;
                    _pageView = false;
                    Rewrap();
                    _viewed = Math.Max(0, CaretPage - 1);
                }
                _zoom = zoom;
                _zoomX = 0;
                _zoomY = 0;
                _frameDrag = RichFrameDrag.None;
                ZoomChanged?.Invoke();
            }
        }

        /// <summary>ZoomPercent was changed.</summary>
        public event Action ZoomChanged;

        /// <summary>True while a zoomed sheet is shown in place of the text.</summary>
        bool Zoomed {
            get { return _zoom != 100 && PageSetup != null; }
        }

        /// <summary>The percent in effect: the whole sheet as large as the control holds it.</summary>
        int ZoomScale {
            get {
                return _zoom != ZoomWholePage ? _zoom
                    : Math.Max(1, Math.Min(Math.Max(1, Width - 2) * 100 / PageSetup.Columns, Math.Max(1, Height - 2) * 100 / PageSetup.Rows));
            }
        }

        /// <summary>Where the zoomed sheet's top left corner stands on the screen.</summary>
        void ZoomOrigin(out int x, out int y) {
            int wide = (PageSetup.Columns * ZoomScale + 99) / 100, high = (PageSetup.Rows * ZoomScale + 99) / 100;
            _zoomX = Math.Clamp(_zoomX, 0, Math.Max(0, wide - Width));
            _zoomY = Math.Clamp(_zoomY, 0, Math.Max(0, high - Height));
            x = Bounds.X + Math.Max(0, (Width - wide) / 2) - _zoomX;
            y = Bounds.Y + Math.Max(0, (Height - high) / 2) - _zoomY;
        }

        /// <summary>Draws the zoomed sheet: each quarter of a cell stands for its part of the sheet; enlarged, the
        /// characters are made of the pixels of the bitmap font.</summary>
        void DrawZoomed(Screen s) {
            Theme t = App.Theme;
            Rewrap();
            s.Fill(new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), Math.Max(0, Height)), ' ', t.Desktop);
            int page = ViewedPage, p = ZoomScale, ox, oy;
            ZoomOrigin(out ox, out oy);
            _zoomSheet = SheetScreen(s, t, page);
            PixelFont font = PixelFont.Get(16);
            int wide = (PageSetup.Columns * p + 99) / 100, high = (PageSetup.Rows * p + 99) / 100;
            Rect clip = s.Clip;
            for (int y = Math.Max(oy, Math.Max(Bounds.Y, clip.Y)); y < Math.Min(oy + high, Math.Min(Bounds.Y + Height, clip.Y + clip.H)); y++) {
                for (int x = Math.Max(ox, Math.Max(Bounds.X, clip.X)); x < Math.Min(ox + wide, Math.Min(Bounds.X + Width, clip.X + clip.W)); x++) {
                    int bits = 0, ink = -1;
                    for (int quarter = 0; quarter < 4; quarter++) {
                        // the quarter's part of the sheet in font pixels
                        int u0 = (int)((long)(2 * (x - ox) + (quarter & 1)) * 50 * font.Width / p);
                        int u1 = Math.Max(u0 + 1, (int)((long)(2 * (x - ox) + (quarter & 1) + 1) * 50 * font.Width / p));
                        int v0 = (int)((long)(2 * (y - oy) + (quarter >> 1)) * 50 * font.Height / p);
                        int v1 = Math.Max(v0 + 1, (int)((long)(2 * (y - oy) + (quarter >> 1) + 1) * 50 * font.Height / p));
                        int set = 0, all = 0;
                        for (int v = v0; v < v1; v += p > 100 ? 1 : font.Height / 2) {
                            for (int u = u0; u < u1; u += p > 100 ? 1 : font.Width / 2) {
                                int column = u / font.Width, row = v / font.Height;
                                if (column >= _zoomSheet.Width || row >= _zoomSheet.Height) {
                                    continue;
                                }
                                int c = _zoomSheet.CodeAt(column, row);
                                all++;
                                if (c != ' ' && (p < 200 || c >= 0x2500 && c <= 0x259F || font.Pixel(c <= 0xFFFF ? (char)c : BigFont.Glyph0, u % font.Width, v % font.Height))) {
                                    set++;
                                    ink = _zoomSheet.InkRgb(column, row);
                                }
                            }
                        }
                        if (set > 0 && (p < 200 || set * 3 >= all)) {
                            bits |= 1 << quarter;
                        }
                    }
                    s.Put(x, y, s.Ascii ? (bits == 0 ? ' ' : '#') : Quarters[bits], t.Input);
                    if (ink >= 0 && bits != 0) {
                        s.PutRgb(x, y, s.CharAt(x, y), ink, s.Rgb[(t.Input >> 4) & 15], t.Input);
                    }
                }
            }
            if (SelectedFrame >= 0 && _doc.StandsOn(_doc.PageFrames[_frame], page)) {
                RichPageFrame f = _doc.PageFrames[_frame];
                int left = ox + f.Column * p / 100, top = oy + f.Row * p / 100;
                int right = ox + Math.Max(f.Column * p / 100, ((f.Column + f.Width) * p + 99) / 100 - 1);
                int bottom = oy + Math.Max(f.Row * p / 100, ((f.Row + f.Height) * p + 99) / 100 - 1);
                for (int corner = 0; corner < 4; corner++) {
                    int cx = (corner & 1) == 0 ? left : right, cy = (corner & 2) == 0 ? top : bottom;
                    if (cx >= Bounds.X && cx < Bounds.X + Width && cy >= Bounds.Y && cy < Bounds.Y + Height) {
                        s.Put(cx, cy, s.Ascii ? (corner == 3 ? '+' : '#') : (corner == 3 ? '◢' : '■'), t.ListSel);
                    }
                }
            }
        }

        /// <summary>The keys of the zoomed sheet: those of a selected frame first, else arrows scroll and PgUp/PgDn change the
        /// sheet; typing does not reach the text.</summary>
        bool ZoomKey(KeyEvent e) {
            if (e.Alt) {
                return false;
            }
            if (SelectedFrame >= 0 && e.Code != KeyCode.PgUp && e.Code != KeyCode.PgDn && e.Code != KeyCode.Enter) {
                return FrameKey(e);
            }
            switch (e.Code) {
                case KeyCode.Left:
                    _zoomX -= 4;
                    return true;
                case KeyCode.Right:
                    _zoomX += 4;
                    return true;
                case KeyCode.Up:
                    _zoomY -= 2;
                    return true;
                case KeyCode.Down:
                    _zoomY += 2;
                    return true;
                case KeyCode.PgUp:
                    ViewedPage = ViewedPage - 1;
                    SelectedFrame = -1;
                    return true;
                case KeyCode.PgDn:
                    ViewedPage = ViewedPage + 1;
                    SelectedFrame = -1;
                    return true;
                case KeyCode.Esc:
                    ZoomPercent = 100;
                    return true;
                case KeyCode.Char:
                    return !e.Ctrl;
                case KeyCode.Enter:
                case KeyCode.Del:
                case KeyCode.Backspace:
                case KeyCode.Paste:
                case KeyCode.Tab:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The mouse on the zoomed sheet: selects the topmost frame, moves or (at its lower right cell) sizes it;
        /// the wheel scrolls.</summary>
        bool ZoomMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                _zoomY += e.Mouse == MouseKind.WheelUp ? -3 : 3;
                return true;
            }
            int p = ZoomScale, ox, oy;
            ZoomOrigin(out ox, out oy);
            // the sheet cell in the middle of the screen cell
            int column = (int)Math.Floor((e.X - ox + 0.5) * 100 / p), row = (int)Math.Floor((e.Y - oy + 0.5) * 100 / p);
            if (_frameDrag != RichFrameDrag.None && App.Capture == this && (e.Mouse == MouseKind.Drag || e.Mouse == MouseKind.Release)) {
                if (SelectedFrame >= 0 && (e.X != _pressX || e.Y != _pressY)) {
                    RichPageFrame f = _doc.PageFrames[_frame];
                    if (_frameDrag == RichFrameDrag.Move) {
                        PlaceFrame(column - _grabX, row - _grabY, f.Width, f.Height);
                    } else {
                        PlaceFrame(f.Column, f.Row, column - f.Column + 1, row - f.Row + 1);
                    }
                }
                if (e.Mouse == MouseKind.Release) {
                    _frameDrag = RichFrameDrag.None;
                    App.Capture = null;
                    _doc.Break();
                }
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0 && e.Button != 2) {
                return false;
            }
            int page = ViewedPage;
            int[] order = _doc.FrameOrder();
            for (int n = order.Length - 1; n >= 0; n--) {
                int i = order[n];
                RichPageFrame f = _doc.PageFrames[i];
                if (f.Master && MastersLocked || !_doc.StandsOn(f, page)
                        || column < f.Column || column >= f.Column + f.Width || row < f.Row || row >= f.Row + f.Height) {
                    continue;
                }
                SelectedFrame = i;
                _framePage = page;
                if (e.Button != 0) {
                    return false;                   // the program's context menu
                }
                int right = ox + ((f.Column + f.Width) * p + 99) / 100 - 1, bottom = oy + ((f.Row + f.Height) * p + 99) / 100 - 1;
                _frameDrag = e.X >= right && e.Y >= bottom ? RichFrameDrag.Resize : RichFrameDrag.Move;
                _grabX = column - f.Column;
                _grabY = row - f.Row;
                _pressX = e.X;
                _pressY = e.Y;
                _doc.Break();
                App.Capture = this;
                return true;
            }
            SelectedFrame = -1;
            return true;
        }
    }
}
