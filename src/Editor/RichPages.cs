// The page view of a RichMemo with sheets: whole sheets side by side, reduced, to see the layout and to go to a page. A
// sheet is drawn as usual into a screen of its own and then made small: a Sixel picture where the screen shows pictures,
// else block characters, a quarter of a cell for each block of characters.
using System;
using System.Collections.Generic;

namespace NjTui {

    public sealed partial class RichMemo {
        const string Quarters = " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█";
        const int SheetGap = 3;                 // columns between two reduced sheets
        const int KeptSheets = 64;              // reduced Sixel sheets kept for the next draw
        bool _pageView;
        int _viewed;                            // the chosen sheet of the page view
        readonly Dictionary<(int, int, int, int), (string Data, long Key)> _sheets = new Dictionary<(int, int, int, int), (string Data, long Key)>();
        static long _sheetKeys = 1L << 40;

        /// <summary>The sheets are shown whole and reduced, side by side, in place of the text (needs PageSetup): the arrows
        /// and PgUp/PgDn choose one, Enter or a double click goes to it, Esc back to where the caret was.</summary>
        public bool PageView {
            get { return _pageView; }
            set {
                if (value == _pageView || value && PageSetup == null) {
                    return;
                }
                if (value) {
                    SelectedFrame = -1;
                    _offers = null;
                    Rewrap();
                    _viewed = Math.Max(0, CaretPage - 1);
                }
                _pageView = value;
                _followRow = -1;
                PageViewChanged?.Invoke();
            }
        }

        /// <summary>PageView was switched on or off.</summary>
        public event Action PageViewChanged;

        /// <summary>The sheet the page view has chosen, from 0.</summary>
        public int ViewedPage {
            get { return Math.Clamp(_viewed, 0, Math.Max(0, PageCount - 1)); }
            set { _viewed = Math.Clamp(value, 0, Math.Max(0, PageCount - 1)); }
        }

        /// <summary>How the reduced sheets lie in the control: the characters of a sheet a cell stands for (across and down),
        /// the cells of a reduced sheet and how many fit beside and below each other.</summary>
        void SheetGrid(out int by, out int wide, out int high, out int across, out int down) {
            int room = Math.Max(1, Height - 3);             // a line above each sheet's frame and its number below
            by = Math.Max(2, Math.Max((PageSetup.Rows + room - 1) / room, (PageSetup.Columns + Math.Max(1, Width - SheetGap) - 1) / Math.Max(1, Width - SheetGap)));
            wide = (PageSetup.Columns + by - 1) / by;
            high = (PageSetup.Rows + by - 1) / by;
            across = Math.Max(1, Width / (wide + SheetGap));
            down = Math.Max(1, Height / (high + 3));
        }

        /// <summary>Goes from the page view to the start of a sheet.</summary>
        void OpenPage(int page) {
            PageView = false;
            Rewrap();
            for (int k = 0; k < _lines.Count; k++) {
                if (_lines[k].Page == page) {
                    Go(_lines[k].Par, _lines[k].At, false, false);
                    ScrollRows(_layout.SheetTop(page));
                    _followRow = _row;
                    _followCol = _col;
                    return;
                }
            }
        }

        /// <summary>One sheet as it looks, at full size, on a screen of its own.</summary>
        Screen SheetScreen(Screen like, Theme t, int page) {
            Screen s = new Screen(PageSetup.Columns, PageSetup.Rows);
            s.Rgb = like.Rgb;
            s.Color256 = like.Color256;
            s.Ascii = like.Ascii;
            Rect area = new Rect(0, 0, s.Width, s.Height);
            s.Fill(area, ' ', t.Input);
            int top = _layout.SheetTop(page), y = -top;
            _layout.CaretPar = -1;
            for (int k = 0; k < _lines.Count && y < s.Height; k++) {
                if (y + _lines[k].Rows > 0 && _lines[k].Page == page) {
                    _layout.DrawSheet(s, t, _lines[k], area, 0, y);
                    _layout.DrawLine(s, t, _lines[k], PageSetup.Left - 1, PageSetup.TextColumns + 2, y + _lines[k].Top, 0, new Seal(), false, 0, 0, 0, 0);
                }
                y += _lines[k].Rows;
            }
            _layout.DrawFrames(s, t, 0, -top, -1);
            return s;
        }

        /// <summary>A reduced sheet in block characters: each quarter of a cell is set when its part of the sheet has ink.</summary>
        void SheetBlocks(Screen s, Theme t, Screen sheet, Rect at, int by) {
            for (int y = 0; y < at.H; y++) {
                for (int x = 0; x < at.W; x++) {
                    int bits = 0, ink = -1;
                    for (int quarter = 0; quarter < 4; quarter++) {
                        int left = x * by + (quarter & 1) * by / 2, top = y * by + (quarter >> 1) * by / 2;
                        for (int v = top; v < top + Math.Max(1, by / 2) && v < sheet.Height; v++) {
                            for (int u = left; u < left + Math.Max(1, by / 2) && u < sheet.Width; u++) {
                                if (sheet.CodeAt(u, v) != ' ') {
                                    bits |= 1 << quarter;
                                    int color = sheet.InkRgb(u, v);
                                    // a color of its own (a heading) goes before the text's
                                    if (ink < 0 || color != sheet.Rgb[t.Input & 15]) {
                                        ink = color;
                                    }
                                }
                            }
                        }
                    }
                    s.Put(at.X + x, at.Y + y, s.Ascii ? (bits == 0 ? ' ' : '#') : Quarters[bits], t.Input);
                    if (ink >= 0) {
                        s.PutRgb(at.X + x, at.Y + y, s.CharAt(at.X + x, at.Y + y), ink, s.Rgb[(t.Input >> 4) & 15], t.Input);
                    }
                }
            }
        }

        /// <summary>A reduced sheet as a Sixel picture: the characters in the terminal's bitmap font, averaged down.</summary>
        void SheetPicture(Screen s, Theme t, Screen sheet, Rect at, int by) {
            int cw = Math.Max(1, s.CellPixelW), ch = Math.Max(1, s.CellPixelH);
            HashCode content = new HashCode();
            for (int v = 0; v < sheet.Height; v++) {
                for (int u = 0; u < sheet.Width; u++) {
                    content.Add(sheet.CodeAt(u, v));
                    content.Add(sheet.InkRgb(u, v));
                }
            }
            var look = (content.ToHashCode(), by, s.Rgb[t.Input & 15] * 31 + s.Rgb[(t.Input >> 4) & 15], cw * 4096 + ch);
            (string Data, long Key) picture;
            if (!_sheets.TryGetValue(look, out picture)) {
                PixelFont font = PixelFont.Get(16);
                int pw = at.W * cw, ph = at.H * ch, paper = s.Rgb[(t.Input >> 4) & 15];
                int fw = at.W * by * font.Width, fh = at.H * by * font.Height;      // the sheet at the font's size
                int[] px = new int[pw * ph];
                for (int y = 0; y < ph; y++) {
                    for (int x = 0; x < pw; x++) {
                        int x0 = (int)((long)x * fw / pw), x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * fw / pw));
                        int y0 = (int)((long)y * fh / ph), y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * fh / ph));
                        int red = 0, green = 0, blue = 0, count = 0;
                        for (int v = y0; v < y1; v++) {
                            for (int u = x0; u < x1; u++) {
                                int column = u / font.Width, row = v / font.Height, color = paper;
                                if (column < sheet.Width && row < sheet.Height) {
                                    int c = sheet.CodeAt(column, row);
                                    int gx = u % font.Width, gy = v % font.Height;
                                    bool set;
                                    if (c >= 0x2500 && c <= 0x257F) {       // frame lines: strokes through the cell
                                        bool down = c == '│' || c == '┃' || c == '║', along = c == '─' || c == '━' || c == '═';
                                        set = !along && gx == font.Width / 2 || !down && gy == font.Height / 2;
                                    } else if (c >= 0x2580 && c <= 0x259F) {
                                        set = true;
                                    } else {
                                        set = c != ' ' && (c <= 0xFFFF && font.Has((char)c) ? font.Pixel((char)c, gx, gy) : gy == font.Height / 2);
                                    }
                                    if (set) {
                                        color = sheet.InkRgb(column, row);
                                    }
                                }
                                red += (color >> 16) & 255;
                                green += (color >> 8) & 255;
                                blue += color & 255;
                                count++;
                            }
                        }
                        px[y * pw + x] = (red / count << 16) | (green / count << 8) | (blue / count);
                    }
                }
                picture = (SixelCodec.Encode(px, pw, ph), ++_sheetKeys);
                if (_sheets.Count >= KeptSheets) {
                    _sheets.Clear();
                }
                _sheets[look] = picture;
            }
            s.Fill(at, ' ', t.Input);
            s.Spend(SixelUse.Pictures, picture.Data.Length);
            s.AddGraphic(at.X, at.Y, at.W, at.H, picture.Data, picture.Key);
        }

        /// <summary>The page view: the sheets around the chosen one, each with its number, the chosen one framed.</summary>
        void DrawPageView(Screen s) {
            Theme t = App.Theme;
            Rewrap();
            s.Fill(new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), Math.Max(0, Height)), ' ', t.Desktop);
            int by, wide, high, across, down;
            SheetGrid(out by, out wide, out high, out across, out down);
            int chosen = ViewedPage, first = chosen - chosen % (across * down);
            int margin = Math.Max(1, (Width - across * (wide + SheetGap) + SheetGap) / 2);
            Rect clip = s.Clip;
            int cx = Math.Max(clip.X, Bounds.X), cy = Math.Max(clip.Y, Bounds.Y);
            s.Clip = new Rect(cx, cy, Math.Max(0, Math.Min(clip.X + clip.W, Bounds.X + Width) - cx), Math.Max(0, Math.Min(clip.Y + clip.H, Bounds.Y + Height) - cy));
            for (int page = first; page < first + across * down && page < PageCount; page++) {
                int k = page - first;
                Rect at = new Rect(Bounds.X + margin + k % across * (wide + SheetGap), Bounds.Y + 1 + k / across * (high + 3), wide, high);
                Screen sheet = SheetScreen(s, t, page);
                // a picture on the screen's last row would scroll it
                if (s.HasSixel && s.GraphicsAllowed && s.Rgb != null && s.Rgb.Length >= 16 && at.Y + at.H < s.Height && at.X >= s.Clip.X && at.Y >= s.Clip.Y
                    && at.X + at.W <= s.Clip.X + s.Clip.W && at.Y + at.H <= s.Clip.Y + s.Clip.H && (s.Uses(SixelUse.Pictures) || s.Resolve(SixelUse.Pictures) == PixelRaster.Sixel)) {
                    SheetPicture(s, t, sheet, at, by);
                } else {
                    SheetBlocks(s, t, sheet, at, by);
                }
                if (page == chosen) {
                    s.Frame(new Rect(at.X - 1, at.Y - 1, at.W + 2, at.H + 2), t.ListSel, false);
                }
                string number = "Page " + (page + 1);
                s.Text(at.X + Math.Max(0, (wide - number.Length) / 2), at.Y + high + 1, number, page == chosen ? t.ListSel : t.Desktop);
            }
            s.Clip = clip;
        }

        /// <summary>The keys of the page view; typing does not reach the text.</summary>
        bool PageViewKey(KeyEvent e) {
            if (e.Alt) {
                return false;
            }
            int by, wide, high, across, down;
            SheetGrid(out by, out wide, out high, out across, out down);
            switch (e.Code) {
                case KeyCode.Left:
                    ViewedPage = ViewedPage - 1;
                    return true;
                case KeyCode.Right:
                    ViewedPage = ViewedPage + 1;
                    return true;
                case KeyCode.Up:
                    ViewedPage = ViewedPage - across;
                    return true;
                case KeyCode.Down:
                    ViewedPage = ViewedPage + across;
                    return true;
                case KeyCode.PgUp:
                    ViewedPage = ViewedPage - across * down;
                    return true;
                case KeyCode.PgDn:
                    ViewedPage = ViewedPage + across * down;
                    return true;
                case KeyCode.Home:
                    ViewedPage = 0;
                    return true;
                case KeyCode.End:
                    ViewedPage = PageCount - 1;
                    return true;
                case KeyCode.Enter:
                    OpenPage(ViewedPage);
                    return true;
                case KeyCode.Esc:
                    PageView = false;
                    return true;
                case KeyCode.Char:
                    return !e.Ctrl;
                case KeyCode.Del:
                case KeyCode.Backspace:
                case KeyCode.Paste:
                case KeyCode.Tab:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>A click chooses a sheet of the page view, a double click goes to it; the wheel goes on a row.</summary>
        bool PageViewMouse(KeyEvent e) {
            int by, wide, high, across, down;
            SheetGrid(out by, out wide, out high, out across, out down);
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                ViewedPage = ViewedPage + (e.Mouse == MouseKind.WheelUp ? -across : across);
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0) {
                return false;
            }
            int chosen = ViewedPage, first = chosen - chosen % (across * down);
            int margin = Math.Max(1, (Width - across * (wide + SheetGap) + SheetGap) / 2);
            int column = e.X - Bounds.X - margin, row = e.Y - Bounds.Y - 1;
            if (column < 0 || row < 0 || column % (wide + SheetGap) >= wide || column / (wide + SheetGap) >= across || row % (high + 3) > high + 1) {
                return true;
            }
            int page = first + row / (high + 3) * across + column / (wide + SheetGap);
            if (page < PageCount && page < first + across * down) {
                if (e.Clicks >= 2) {
                    OpenPage(page);
                } else {
                    ViewedPage = page;
                }
            }
            return true;
        }
    }
}
