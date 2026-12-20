// Screen buffer of character cells with CGA-style attributes (low nibble foreground, high nibble background);
// Flush sends only the cells that changed since the last flush.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>Colors in CGA order (as in Turbo Vision).</summary>
    public static class Color {
        /// <summary>Color slot 0.</summary>
        public const int Black = 0;
        /// <summary>Color slot 1.</summary>
        public const int Blue = 1;
        /// <summary>Color slot 2.</summary>
        public const int Green = 2;
        /// <summary>Color slot 3.</summary>
        public const int Cyan = 3;
        /// <summary>Color slot 4.</summary>
        public const int Red = 4;
        /// <summary>Color slot 5.</summary>
        public const int Magenta = 5;
        /// <summary>Color slot 6.</summary>
        public const int Brown = 6;
        /// <summary>Color slot 7.</summary>
        public const int LightGray = 7;
        /// <summary>Color slot 8.</summary>
        public const int DarkGray = 8;
        /// <summary>Color slot 9.</summary>
        public const int LightBlue = 9;
        /// <summary>Color slot 10.</summary>
        public const int LightGreen = 10;
        /// <summary>Color slot 11.</summary>
        public const int LightCyan = 11;
        /// <summary>Color slot 12.</summary>
        public const int LightRed = 12;
        /// <summary>Color slot 13.</summary>
        public const int LightMagenta = 13;
        /// <summary>Color slot 14.</summary>
        public const int Yellow = 14;
        /// <summary>Color slot 15.</summary>
        public const int White = 15;

        /// <summary>Attribute from foreground and background.</summary>
        public static byte Attr(int fg, int bg) {
            return (byte)((fg & 15) | ((bg & 15) << 4));
        }
    }

    /// <summary>A rectangle on the screen.</summary>
    public struct Rect {
        /// <summary>Left column.</summary>
        public int X;
        /// <summary>Top row.</summary>
        public int Y;
        /// <summary>Width in columns.</summary>
        public int W;
        /// <summary>Height in rows.</summary>
        public int H;

        /// <summary>Rectangle from position and size.</summary>
        public Rect(int x, int y, int w, int h) {
            X = x;
            Y = y;
            W = w;
            H = h;
        }

        /// <summary>True when the point lies inside.</summary>
        public bool Contains(int x, int y) {
            return x >= X && x < X + W && y >= Y && y < Y + H;
        }
    }

    /// <summary>Character cells, a clip rectangle and the cursor.</summary>
    public sealed class Screen {
        /// <summary>Columns.</summary>
        public int Width;
        /// <summary>Rows.</summary>
        public int Height;
        char[] _ch;
        byte[] _at;
        char[] _oldCh;
        byte[] _oldAt;
        byte[] _st;                     // per cell: text style bits (StyleBold ...), 0 = plain
        byte[] _oldSt;
        int[] _rgb;                     // per cell: own RGB foreground (PutRgb), -1 = the attribute decides
        int[] _rgbB;                    // per cell: own RGB background
        int[] _oldRgb;
        int[] _oldRgbB;
        bool _full = true;
        /// <summary>Drawing outside this rectangle is dropped.</summary>
        public Rect Clip;
        /// <summary>pictures may use the graphics layer (no menu or dialog lies over the screen)</summary>
        public bool GraphicsAllowed = true;
        readonly List<ScreenGraphic> _graphics = new List<ScreenGraphic>();     // this frame's pictures (Sixel)
        List<ScreenGraphic> _shown = new List<ScreenGraphic>();                 // those sent last
        /// <summary>check mode (UI fuzzer): where a drawn character fell outside the clip</summary>
        public HashSet<string> Overflows;
        /// <summary>what is drawing now, for Overflows (null: not recorded)</summary>
        public string Context;
        /// <summary>check mode: rows cut above or below the clip are scrolled out of sight, not cut</summary>
        public bool RowsScroll;
        /// <summary>-1: hidden</summary>
        public int CursorX = -1;
        /// <summary>Cursor row.</summary>
        public int CursorY;
        /// <summary>overwrite mode: block cursor</summary>
        public bool CursorBlock;
        /// <summary>frames with + - | instead of box characters</summary>
        public bool Ascii;
        static readonly int[] AnsiOf = { 0, 4, 2, 6, 1, 5, 3, 7 };
        /// <summary>send the RGB of each slot as the nearest 256-color index instead of the 16 terminal colors</summary>
        public bool Color256;
        /// <summary>RGB of the 16 color slots (the theme's palette)</summary>
        public int[] Rgb;
        /// <summary>Style bit: bold.</summary>
        public const int StyleBold = 1;
        /// <summary>Style bit: italic.</summary>
        public const int StyleItalic = 2;
        /// <summary>Style bit: underline.</summary>
        public const int StyleUnderline = 4;
        /// <summary>Style bit: strike-through.</summary>
        public const int StyleStrike = 8;

        /// <summary>Buffer of this size.</summary>
        public Screen(int w, int h) {
            Resize(w, h);
        }

        /// <summary>New size; everything is drawn again at the next flush.</summary>
        public void Resize(int w, int h) {
            Width = w;
            Height = h;
            _ch = new char[w * h];
            _at = new byte[w * h];
            _oldCh = new char[w * h];
            _oldAt = new byte[w * h];
            _st = new byte[w * h];
            _oldSt = new byte[w * h];
            _rgb = new int[w * h];
            _rgbB = new int[w * h];
            _oldRgb = new int[w * h];
            _oldRgbB = new int[w * h];
            for (int i = 0; i < w * h; i++) {
                _rgb[i] = -1;
                _rgbB[i] = -1;
            }
            _full = true;
            Clip = new Rect(0, 0, w, h);
        }

        /// <summary>Forces a complete redraw at the next flush.</summary>
        public void Invalidate() {
            _full = true;
            _lastShape = -1;
        }

        /// <summary>Sets one cell (clipped).</summary>
        public void Put(int x, int y, char c, byte a) {
            if (x < Clip.X || y < Clip.Y || x >= Clip.X + Clip.W || y >= Clip.Y + Clip.H || x >= Width || y >= Height || x < 0 || y < 0) {
                if (!RowsScroll || x < Clip.X || x >= Clip.X + Clip.W) {
                    Overflow(c);
                }
                return;
            }
            if (c < ' ' || (c >= '\u007F' && c <= '\u009F')) {
                c = '?';                // C0 and C1 controls (U+009B is CSI to xterm) never reach the terminal
            }
            _ch[y * Width + x] = c;
            _at[y * Width + x] = a;
            _st[y * Width + x] = 0;
            _rgb[y * Width + x] = -1;
            _rgbB[y * Width + x] = -1;
        }

        /// <summary>Check mode: notes that a visible character of the current Context was cut by the clip.</summary>
        void Overflow(char c) {
            if (Overflows != null && Context != null && c != ' ') {
                lock (Overflows) {
                    Overflows.Add(Context);
                }
            }
        }

        /// <summary>Gives a cell drawn before a text style (StyleBold | StyleItalic ...; clipped).</summary>
        public void SetStyle(int x, int y, int bits) {
            if (x < Clip.X || y < Clip.Y || x >= Clip.X + Clip.W || y >= Clip.Y + Clip.H || x >= Width || y >= Height || x < 0 || y < 0) {
                return;
            }
            _st[y * Width + x] = (byte)bits;
        }

        /// <summary>
        /// Gives the cells of a rectangle whose background is a palette slot another RGB background (a surface
        /// color of the theme); cells with their own colors keep them. Without 256 colors nothing changes.
        /// </summary>
        public void TintBg(Rect r, int slot, int rgb) {
            if (!Color256) {
                return;
            }
            int x0 = Math.Max(0, r.X);
            int y0 = Math.Max(0, r.Y);
            int x1 = Math.Min(Width, r.X + r.W);
            int y1 = Math.Min(Height, r.Y + r.H);
            for (int y = y0; y < y1; y++) {
                for (int x = x0; x < x1; x++) {
                    int i = y * Width + x;
                    if (_rgbB[i] < 0 && ((_at[i] >> 4) & 15) == slot) {
                        _rgbB[i] = rgb & 0xFFFFFF;
                    }
                }
            }
        }

        /// <summary>Sets one cell with its own RGB colors (0xRRGGBB); a terminal without 256 colors gets the attribute.</summary>
        public void PutRgb(int x, int y, char c, int fg, int bg, byte fallback) {
            if (x < Clip.X || y < Clip.Y || x >= Clip.X + Clip.W || y >= Clip.Y + Clip.H || x >= Width || y >= Height || x < 0 || y < 0) {
                Overflow(c);
                return;
            }
            int i = y * Width + x;
            _ch[i] = c < ' ' || (c >= '\u007F' && c <= '\u009F') ? '?' : c;
            _at[i] = fallback;
            _rgb[i] = Color256 ? fg & 0xFFFFFF : -1;
            _rgbB[i] = Color256 ? bg & 0xFFFFFF : -1;
            _st[i] = 0;
        }

        /// <summary>
        /// Gives one cell its own RGB foreground (the background stays the slot's or the tint's); ignored without
        /// RGB colors.
        /// </summary>
        public void SetFgRgb(int x, int y, int rgb) {
            if (!Color256 || x < 0 || y < 0 || x >= Width || y >= Height) {
                return;
            }
            _rgb[y * Width + x] = rgb & 0xFFFFFF;
        }

        /// <summary>Gives one cell an RGB background color (256-color terminals only).</summary>
        public void SetBgRgb(int x, int y, int rgb) {
            if (!Color256 || x < 0 || y < 0 || x >= Width || y >= Height) {
                return;
            }
            _rgbB[y * Width + x] = rgb & 0xFFFFFF;
        }

        /// <summary>Character of a cell; a blank outside the screen.</summary>
        public char CharAt(int x, int y) {
            if (x < 0 || y < 0 || x >= Width || y >= Height) {
                return ' ';
            }
            return _ch[y * Width + x];
        }

        /// <summary>The characters of the whole screen, one line per row, trailing blanks removed (for tests).</summary>
        public string GetText() {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int y = 0; y < Height; y++) {
                int end = Width;
                while (end > 0 && _ch[y * Width + end - 1] == ' ') {
                    end--;
                }
                sb.Append(_ch, y * Width, end).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Attribute of a cell.</summary>
        public byte AttrAt(int x, int y) {
            if (x < 0 || y < 0 || x >= Width || y >= Height) {
                return 0;
            }
            return _at[y * Width + x];
        }

        /// <summary>Changes only the attribute of a cell (clipped).</summary>
        public void SetAttr(int x, int y, byte a) {
            if (x < Clip.X || y < Clip.Y || x >= Clip.X + Clip.W || y >= Clip.Y + Clip.H || x >= Width || y >= Height || x < 0 || y < 0) {
                return;
            }
            _at[y * Width + x] = a;
            _rgb[y * Width + x] = -1;
            _rgbB[y * Width + x] = -1;
        }

        /// <summary>Writes text; returns the column after it.</summary>
        public int Text(int x, int y, string s, byte a) {
            for (int i = 0; i < s.Length; i++) {
                Put(x + i, y, s[i], a);
            }
            return x + s.Length;
        }

        /// <summary>Writes text where "~" toggles between the normal and the highlight attribute (menu hot letters).</summary>
        public int HotText(int x, int y, string s, byte a, byte hot) {
            bool h = false;
            int cx = x;
            for (int i = 0; i < s.Length; i++) {
                if (s[i] == '~') {
                    h = !h;
                    continue;
                }
                Put(cx++, y, s[i], h ? hot : a);
            }
            return cx;
        }

        /// <summary>Fills a rectangle.</summary>
        public void Fill(Rect r, char c, byte a) {
            for (int y = r.Y; y < r.Y + r.H; y++) {
                for (int x = r.X; x < r.X + r.W; x++) {
                    Put(x, y, c, a);
                }
            }
        }

        /// <summary>Draws a thin frame with round corners (dialogs, menus and floating windows of the modern look).</summary>
        public void RoundFrame(Rect r, byte a) {
            Frame(r, a, false);
            if (!Ascii && r.W > 1 && r.H > 1) {
                Put(r.X, r.Y, '╭', a);
                Put(r.X + r.W - 1, r.Y, '╮', a);
                Put(r.X, r.Y + r.H - 1, '╰', a);
                Put(r.X + r.W - 1, r.Y + r.H - 1, '╯', a);
            }
        }

        /// <summary>Draws a frame (double lines when active, as Turbo Vision does).</summary>
        public void Frame(Rect r, byte a, bool dbl) {
            char tl, tr, bl, br, h, v;
            if (Ascii) {
                tl = tr = bl = br = '+';
                h = dbl ? '=' : '-';
                v = '|';
            } else if (dbl) {
                tl = '╔'; tr = '╗'; bl = '╚'; br = '╝'; h = '═'; v = '║';
            } else {
                tl = '┌'; tr = '┐'; bl = '└'; br = '┘'; h = '─'; v = '│';
            }
            int x2 = r.X + r.W - 1;
            int y2 = r.Y + r.H - 1;
            for (int x = r.X + 1; x < x2; x++) {
                Put(x, r.Y, h, a);
                Put(x, y2, h, a);
            }
            for (int y = r.Y + 1; y < y2; y++) {
                Put(r.X, y, v, a);
                Put(x2, y, v, a);
            }
            Put(r.X, r.Y, tl, a);
            Put(x2, r.Y, tr, a);
            Put(r.X, y2, bl, a);
            Put(x2, y2, br, a);
        }

        int _lastShape = -1;
        int _lastX = -1;
        int _lastY = -1;

        /// <summary>Sends the changes to the terminal as VT sequences.</summary>
        public string Diff() {
            StringBuilder sb = new StringBuilder();
            ForgetGoneGraphics();
            int curX = -1;
            int curY = -1;
            int curA = -1;
            if (_full) {
                sb.Append("\u001b[0m\u001b[2J");
            }
            for (int y = 0; y < Height; y++) {
                for (int x = 0; x < Width; x++) {
                    int i = y * Width + x;
                    if (!_full && _ch[i] == _oldCh[i] && _at[i] == _oldAt[i] && _st[i] == _oldSt[i] && _rgb[i] == _oldRgb[i] && _rgbB[i] == _oldRgbB[i]) {
                        continue;
                    }
                    if (curX != x || curY != y) {
                        sb.Append("\u001b[").Append(y + 1).Append(';').Append(x + 1).Append('H');
                    }
                    if (_rgb[i] >= 0 || _rgbB[i] >= 0) {
                        // own RGB colors (or a tinted background): always sent (the next attribute cell sends its
                        // colors again)
                        int f = _rgb[i] >= 0 ? _rgb[i] : Rgb[_at[i] & 15];
                        int b = _rgbB[i] >= 0 ? _rgbB[i] : Rgb[(_at[i] >> 4) & 15];
                        sb.Append("\u001b[0;38;5;").Append(Index256(f)).Append(";48;5;").Append(Index256(b));
                        AppendStyle(sb, _st[i]);
                        sb.Append('m');
                        curA = -1;
                    } else if (curA != (_at[i] | (_st[i] << 8))) {
                        AppendAttr(sb, _at[i]);
                        AppendStyle(sb, _st[i]);
                        sb.Append('m');
                        curA = _at[i] | (_st[i] << 8);
                    }
                    char c = _ch[i] == '\0' ? ' ' : _ch[i];
                    sb.Append(c);
                    TouchGraphics(x, y);
                    curX = x + 1;
                    curY = y;
                    _oldCh[i] = _ch[i];
                    _oldAt[i] = _at[i];
                    _oldSt[i] = _st[i];
                    _oldRgb[i] = _rgb[i];
                    _oldRgbB[i] = _rgbB[i];
                }
            }
            bool full = _full;
            _full = false;
            AppendGraphics(sb, full);
            // the cursor only when something was drawn or it changed (keeps idle ssh sessions quiet)
            int shape = CursorX >= 0 && CursorX < Width && CursorY >= 0 && CursorY < Height ? (CursorBlock ? 2 : 1) : 0;
            if (sb.Length > 0 || shape != _lastShape || CursorX != _lastX || CursorY != _lastY) {
                if (shape != 0) {
                    sb.Append("\u001b[").Append(CursorY + 1).Append(';').Append(CursorX + 1).Append('H');
                    sb.Append(CursorBlock ? "\u001b[2 q" : "\u001b[6 q");
                    sb.Append("\u001b[?25h");
                } else {
                    sb.Append("\u001b[?25l");
                }
                _lastShape = shape;
                _lastX = CursorX;
                _lastY = CursorY;
            }
            return sb.ToString();
        }

        /// <summary>
        /// Adds a picture in the graphics layer (Sixel data) over cols x rows cells from (x, y); the cells below should
        /// be blank. key names the picture's content: the data is sent again only when the key or the place changes
        /// or text was drawn into its cells.
        /// </summary>
        public void AddGraphic(int x, int y, int cols, int rows, string data, long key) {
            ScreenGraphic g = new ScreenGraphic();
            g.X = x;
            g.Y = y;
            g.Cols = cols;
            g.Rows = rows;
            g.Data = data;
            g.Key = key;
            _graphics.Add(g);
        }

        /// <summary>Pictures of the last frame that are gone or moved: their cells are drawn again (that removes the pixels).</summary>
        void ForgetGoneGraphics() {
            for (int i = 0; i < _shown.Count; i++) {
                ScreenGraphic old = _shown[i];
                bool kept = false;
                for (int k = 0; k < _graphics.Count; k++) {
                    ScreenGraphic g = _graphics[k];
                    if (g.X == old.X && g.Y == old.Y && g.Cols == old.Cols && g.Rows == old.Rows) {
                        kept = true;
                    }
                }
                if (kept) {
                    continue;
                }
                for (int y = old.Y; y < old.Y + old.Rows && y < Height; y++) {
                    for (int x = old.X; x < old.X + old.Cols && x < Width; x++) {
                        if (x >= 0 && y >= 0) {
                            _oldCh[y * Width + x] = '\uFFFF';
                        }
                    }
                }
            }
        }

        /// <summary>A cell was drawn: a picture over it must be sent again.</summary>
        void TouchGraphics(int x, int y) {
            for (int i = 0; i < _graphics.Count; i++) {
                ScreenGraphic g = _graphics[i];
                if (x >= g.X && x < g.X + g.Cols && y >= g.Y && y < g.Y + g.Rows) {
                    g.Touched = true;
                }
            }
        }

        /// <summary>Sends the pictures that are new, changed, moved or drawn over; then the list starts empty for the next frame.</summary>
        void AppendGraphics(StringBuilder sb, bool full) {
            for (int i = 0; i < _graphics.Count; i++) {
                ScreenGraphic g = _graphics[i];
                bool same = false;
                for (int k = 0; k < _shown.Count; k++) {
                    ScreenGraphic o = _shown[k];
                    if (o.X == g.X && o.Y == g.Y && o.Cols == g.Cols && o.Rows == g.Rows && o.Key == g.Key) {
                        same = true;
                    }
                }
                if (same && !full && !g.Touched) {
                    continue;
                }
                sb.Append("\u001b[0m\u001b[").Append(g.Y + 1).Append(';').Append(g.X + 1).Append('H');
                sb.Append(g.Data);
            }
            _shown = new List<ScreenGraphic>(_graphics);
            _graphics.Clear();
        }

        /// <summary>
        /// SGR parameters for a CGA attribute (without the final 'm'): 256-color indexes from the palette, else bright
        /// colors as 90-97 / 100-107.
        /// </summary>
        void AppendAttr(StringBuilder sb, byte a) {
            int fg = a & 15;
            int bg = (a >> 4) & 15;
            if (Color256 && Rgb != null && Rgb.Length >= 16) {
                int f = Rgb[fg];
                int b = Rgb[bg];
                sb.Append("\u001b[0;38;5;").Append(Index256(f)).Append(";48;5;").Append(Index256(b));
                return;
            }
            sb.Append("\u001b[0;");
            sb.Append(fg >= 8 ? 90 + AnsiOf[fg - 8] : 30 + AnsiOf[fg]);
            sb.Append(';');
            sb.Append(bg >= 8 ? 100 + AnsiOf[bg - 8] : 40 + AnsiOf[bg]);
        }

        /// <summary>Nearest entry of the xterm 256-color palette for 0xRRGGBB: the 6x6x6 cube (16-231) or the gray ramp (232-255).</summary>
        public static int Index256(int rgb) {
            int r = (rgb >> 16) & 255;
            int g = (rgb >> 8) & 255;
            int b = rgb & 255;
            int[] level = { 0, 95, 135, 175, 215, 255 };
            int ri = CubeStep(r);
            int gi = CubeStep(g);
            int bi = CubeStep(b);
            int cr = level[ri];
            int cg = level[gi];
            int cb = level[bi];
            int cubeDist = (r - cr) * (r - cr) + (g - cg) * (g - cg) + (b - cb) * (b - cb);
            int avg = (r + g + b) / 3;
            int gi2 = avg < 8 ? 0 : (avg > 238 ? 23 : (avg - 8 + 5) / 10);
            int gv = 8 + gi2 * 10;
            int grayDist = (r - gv) * (r - gv) + (g - gv) * (g - gv) + (b - gv) * (b - gv);
            if (grayDist < cubeDist) {
                return 232 + gi2;
            }
            return 16 + 36 * ri + 6 * gi + bi;
        }

        /// <summary>0xRRGGBB of an entry 16-255 of the xterm 256-color palette.</summary>
        public static int Rgb256(int idx) {
            if (idx >= 232) {
                int v = 8 + (idx - 232) * 10;
                return (v << 16) | (v << 8) | v;
            }
            int[] level = { 0, 95, 135, 175, 215, 255 };
            int n = idx - 16;
            return (level[n / 36] << 16) | (level[(n / 6) % 6] << 8) | level[n % 6];
        }

        /// <summary>Index (0-5) of the nearest level of one channel in the 256-color cube (levels 0, 95, 135, 175, 215, 255).</summary>
        static int CubeStep(int v) {
            if (v < 48) {
                return 0;
            }
            if (v < 115) {
                return 1;
            }
            return (v - 35) / 40;
        }

        /// <summary>SGR parameters of the text style bits (bold 1, italic 3, underline 4, strike 9), each with a leading ';'.</summary>
        public static void AppendStyle(StringBuilder sb, int bits) {
            if ((bits & StyleBold) != 0) {
                sb.Append(";1");
            }
            if ((bits & StyleItalic) != 0) {
                sb.Append(";3");
            }
            if ((bits & StyleUnderline) != 0) {
                sb.Append(";4");
            }
            if ((bits & StyleStrike) != 0) {
                sb.Append(";9");
            }
        }
    }

    /// <summary>A picture in the graphics layer of the screen.</summary>
    sealed class ScreenGraphic {
        public int X, Y, Cols, Rows;
        public string Data;
        public long Key;
        public bool Touched;
    }
}
