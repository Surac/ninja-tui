// Screen buffer of character cells with CGA-style attributes (low nibble foreground, high nibble background);
// Diff sends only the cells that changed since the last frame, in as few bytes as it can.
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

    /// <summary>
    /// A seal: one narrow character with its own colors that flags something, an error, say, or an effect. Controls
    /// show it in a corner or margin; the default value is no seal.
    /// </summary>
    public struct Seal {
        /// <summary>The character ('\0': no seal).</summary>
        public char Mark;
        /// <summary>Color attribute (Color.Attr: foreground and background).</summary>
        public byte Attr;
        /// <summary>The seal blinks.</summary>
        public bool Blinks;

        /// <summary>A picture in place of the mark where small pictures are on (null: the library's picture of the mark,
        /// if it has one). A blinking seal stays a character.</summary>
        public IconPicture Picture;

        /// <summary>A seal of a character and colors.</summary>
        public Seal(char mark, byte attr, bool blinks) {
            Mark = mark;
            Attr = attr;
            Blinks = blinks;
            Picture = null;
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
        public int Width { get; set; }
        /// <summary>Rows.</summary>
        public int Height { get; set; }
        int[] _ch;                     // per cell: the Unicode code point shown
        byte[] _at;
        int[] _oldCh;
        byte[] _oldAt;
        byte[] _st;                     // per cell: text style bits (StyleBold ...), 0 = plain
        byte[] _oldSt;
        int[] _rgb;                     // per cell: own RGB foreground (PutRgb), -1 = the attribute decides
        int[] _rgbB;                    // per cell: own RGB background
        int[] _oldRgb;
        int[] _oldRgbB;
        bool _full = true;
        /// <summary>Drawing outside this rectangle is dropped.</summary>
        public Rect Clip { get; set; }
        /// <summary>Pictures may use the graphics layer (no menu or dialog lies over the screen)</summary>
        public bool GraphicsAllowed { get; set; } = true;
        readonly List<ScreenGraphic> _graphics = new List<ScreenGraphic>();     // this frame's pictures (Sixel)
        List<ScreenGraphic> _shown = new List<ScreenGraphic>();                 // those sent last
        long[] _hNew = new long[0], _hOld = new long[0];                        // the work arrays of ScrollRows
        int[] _votes, _gain, _sameRows;
        /// <summary>Check mode (UI fuzzer): where a drawn character fell outside the clip</summary>
        public HashSet<string> Overflows { get; set; }
        /// <summary>What is drawing now, for Overflows (null: not recorded)</summary>
        public string Context { get; set; }
        /// <summary>Check mode: rows cut above or below the clip are scrolled out of sight, not cut</summary>
        public bool RowsScroll { get; set; }
        /// <summary>-1: hidden</summary>
        public int CursorX { get; set; } = -1;
        /// <summary>Cursor row.</summary>
        public int CursorY { get; set; }
        /// <summary>Overwrite mode: block cursor</summary>
        public bool CursorBlock { get; set; }
        /// <summary>The terminal scrolls between left and right margins (DECLRMM): scrolling moves only the changed columns</summary>
        internal bool Margins;
        /// <summary>Frames with + - | instead of box characters</summary>
        public bool Ascii { get; set; }
        static readonly int[] AnsiOf = { 0, 4, 2, 6, 1, 5, 3, 7 };
        /// <summary>Send the RGB of each slot as the nearest 256-color index instead of the 16 terminal colors</summary>
        public bool Color256 { get; set; }

        /// <summary>Cells with their own RGB colors go out as they are (SGR 38;2 and 48;2), else as the nearest of the 256
        /// colors. The theme's colors and the grey steps of big text are palette colors either way.</summary>
        public bool TrueColor { get; set; }
        /// <summary>RGB of the 16 color slots (the theme's palette)</summary>
        public int[] Rgb { get; set; }
        /// <summary>Style bit: bold.</summary>
        public const int StyleBold = 1;
        /// <summary>Style bit: italic.</summary>
        public const int StyleItalic = 2;
        /// <summary>Style bit: underline.</summary>
        public const int StyleUnderline = 4;
        /// <summary>Style bit: strike-through.</summary>
        public const int StyleStrike = 8;
        /// <summary>Style bit: blinking (SGR 5; a terminal may show it steady).</summary>
        public const int StyleBlink = 16;

        /// <summary>Buffer of this size.</summary>
        public Screen(int w, int h) {
            Resize(w, h);
        }

        /// <summary>New size; everything is drawn again at the next flush.</summary>
        public void Resize(int w, int h) {
            Width = w;
            Height = h;
            _ch = new int[w * h];
            _at = new byte[w * h];
            _oldCh = new int[w * h];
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

        /// <summary>Sets one cell (clipped) to a character or a code point above U+FFFF (sextant blocks).</summary>
        public void Put(int x, int y, int c, byte a) {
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
        void Overflow(int c) {
            if (Overflows != null && Context != null && c != ' ') {
                lock (Overflows) {
                    Overflows.Add(Context);
                }
            }
        }

        /// <summary>The application's one setting for Markdown pages: draw all big headings with grey steps (see BigRow),
        /// else in black and white.</summary>
        public bool SmoothHeadings { get; set; } = true;

        /// <summary>The application's one setting for text of 2 rows: formed sextant letters (where the terminal shows
        /// sextants), else the terminal's letters spaced.</summary>
        public bool ShapedRows2 { get; set; }
        /// <summary>The colors (0xRRGGBB) that mark bold, italic and both on formed letters of 2 rows (-1: none).</summary>
        public int ShapedBold { get; set; } = -1;
        /// <summary>See ShapedBold.</summary>
        public int ShapedItalic { get; set; } = -1;
        /// <summary>See ShapedBold.</summary>
        public int ShapedBoldItalic { get; set; } = -1;

        /// <summary>The user's choice for half blocks of 3 rows: formed letters, else spaced (UiApp.ShapedHalf3).</summary>
        public bool ShapedHalf3 { get; set; }

        /// <summary>A character of a big text is drawn as a formed letter of 2 or 3 rows here.</summary>
        public bool IsShaped(BigFont font, char c, PixelRaster? raster = null) {
            PixelRaster pixels = Resolve(SixelUse.BigText, raster);
            return Formed(font, pixels) && font.Shaped(c, pixels);
        }

        /// <summary>Text of this face takes formed letters in a raster: 2 rows by ShapedRows2, 3 rows in half blocks by
        /// ShapedHalf3.</summary>
        bool Formed(BigFont font, PixelRaster pixels) {
            if (pixels == PixelRaster.Sixel) {
                return false;
            }
            if (font.Rows == 2) {
                return ShapedRows2;
            }
            return font.Rows == 3 && pixels == PixelRaster.Half && ShapedHalf3 && !Ascii && (SpacedRows & 1 << 3) == 0;
        }

        /// <summary>The sizes of 3 to 5 rows the user wants as spaced terminal letters (bit n: n rows; UiApp.SpacedRows).
        /// Text of 2 rows is spaced unless ShapedRows2.</summary>
        public int SpacedRows { get; set; }

        /// <summary>A big text of this face shows as spaced terminal letters here, by the user's choice or because the raster
        /// has no letters for it: 2 rows unless formed, 3 rows in half blocks.</summary>
        public bool IsSpaced(BigFont font, PixelRaster? raster = null) {
            if (font.Rows > 5) {
                return false;
            }
            PixelRaster pixels = Resolve(SixelUse.BigText, raster);
            if (font.Spaced) {
                return !ShapedRows2;
            }
            return (SpacedRows & 1 << font.Rows) != 0 || font.Rows == 3 && pixels == PixelRaster.Half && !Ascii && !ShapedHalf3;
        }

        /// <summary>One row of a big text of 3 to 5 rows in spaced terminal letters: each in the lowest row of its box, box
        /// and block characters in the face's blocks. From 4 rows on the terminal shows bold and italic.</summary>
        int SpacedRow(int x, int y, string text, BigFont font, int row, byte a, int color) {
            int column = 0;
            for (int i = 0; i < text.Length; i++) {
                int width = font.WidthOf(text[i]);
                int letter = text[i];
                string glyph = text[i].ToString();
                if (i > 0 && char.IsSurrogatePair(text[i - 1], text[i])) {
                    letter = char.ConvertToUtf32(text[i - 1], text[i]);
                    glyph = text.Substring(i - 1, 2);
                }
                bool drawn = letter >= 0x2500 && letter < 0x25A0 || letter >= 0x1FB00 && letter < 0x1FB3C;
                string blocks = drawn ? font.QuadrantRow(glyph, row) : null;
                for (int k = 0; k < width; k++) {
                    int code = drawn ? blocks[k] : row == font.Rows - 1 && k == 0 ? letter : ' ';
                    Put(x + column + k, y, code, a);
                    if (code != ' ' && !drawn && font.Rows > 3) {
                        SetStyle(x + column + k, y, (font.Bold ? StyleBold : 0) | (font.Italic ? StyleItalic : 0));
                    }
                    if (color >= 0 && code != ' ' && x + column + k >= Clip.X && y >= Clip.Y && x + column + k < Clip.X + Clip.W && y < Clip.Y + Clip.H) {
                        SetFgRgb(x + column + k, y, color);
                    }
                }
                column += width;
            }
            return column;
        }

        /// <summary>Italic big text that is not bold shows upright letters and the seal K (UiApp.ItalicSeal); else its
        /// italic letters.</summary>
        public bool ItalicSeal { get; set; }

        /// <summary>Bold and italic big text may take seals (UiApp.StyleSeals); off: the letters alone say it.</summary>
        public bool StyleSeals { get; set; } = true;

        internal StyleLook[] StyleLooks = new StyleLook[4];    // by rows 2 to 5 (UiApp.SetStyleLook)

        /// <summary>The user's choice for bold and italic of a size from 2 to 5 rows.</summary>
        public StyleLook LookOf(int rows) {
            return rows >= 2 && rows <= 5 ? StyleLooks[rows - 2] : StyleLook.Default;
        }

        /// <summary>A bold or italic big text of this face takes a seal here: the caller puts StyleSeal behind the run, and
        /// draws the normal face when SealOnly says so.</summary>
        public bool NeedsSeal(BigFont font, char c, PixelRaster? raster = null) {
            if (font == null || !font.Bold && !font.Italic) {
                return false;
            }
            if (ItalicSeal && !font.Bold) {
                return true;        // the user wants italic alone upright with its seal
            }
            if (!StyleSeals) {
                return false;
            }
            StyleLook look = LookOf(font.Rows);
            if (look == StyleLook.Letters) {
                return !font.Legible(Drawing(font, raster));        // letters that are not there take the seal
            }
            return look == StyleLook.Seal || look == StyleLook.Both || SealsByDefault(font, c, raster);
        }

        /// <summary>A text that takes a seal here shows the normal letters, not the bold or italic ones.</summary>
        public bool SealOnly(BigFont font) {
            return ItalicSeal && !font.Bold || LookOf(font.Rows) != StyleLook.Both;
        }

        /// <summary>Where the letters alone cannot say bold or italic: the raster has none for the size, or spaced letters of
        /// up to 3 rows.</summary>
        bool SealsByDefault(BigFont font, char c, PixelRaster? raster) {
            if (font.Rows > 5) {
                return false;
            }
            if (font.Rows <= 3 && IsSpaced(font, raster)) {
                return true;
            }
            if (font.Rows == 2 && Resolve(SixelUse.BigText, raster) != PixelRaster.Sixel && !IsShaped(font, c, raster)) {
                return true;            // the terminal's letter: no shape of its own
            }
            return !IsSpaced(font, raster) && !font.Legible(Drawing(font, raster));
        }

        /// <summary>The raster a big text is drawn with: the resolved one, quadrants for half blocks of 3 rows without formed
        /// letters.</summary>
        PixelRaster Drawing(BigFont font, PixelRaster? raster) {
            PixelRaster pixels = Resolve(SixelUse.BigText, raster);
            return pixels == PixelRaster.Half && font.Rows == 3 && !Formed(font, pixels) && !Ascii ? PixelRaster.Quadrant : pixels;
        }

        /// <summary>The seal of a bold (F), italic (K) or bold italic (B) run: one cell, the letter in the background color
        /// on the style's color.</summary>
        public void StyleSeal(int x, int y, bool bold, bool italic, byte a) {
            if (!bold && !italic || x < Clip.X || y < Clip.Y || x >= Math.Min(Clip.X + Clip.W, Width) || y >= Math.Min(Clip.Y + Clip.H, Height)) {
                return;
            }
            Put(x, y, bold && italic ? 'B' : bold ? 'F' : 'K', Color.Attr(a >> 4, bold && italic ? 10 : bold ? 14 : 11));
            int color = bold && italic ? ShapedBoldItalic : bold ? ShapedBold : ShapedItalic;
            if (color >= 0 && Rgb != null && Rgb.Length >= 16) {
                SetBgRgb(x, y, color);
                SetFgRgb(x, y, Rgb[a >> 4]);
            }
        }

        /// <summary>The kinds of Sixel pictures the program switched on (UiApp.SixelUses).</summary>
        public SixelUse SixelUses { get; set; }
        /// <summary>What the control or window being drawn says about Sixel (Control.Sixel, Window.Sixel).</summary>
        public SixelChoice Sixel { get; set; }
        /// <summary>Small pictures are possible: the terminal has Sixel and tells the size of its cells.</summary>
        public bool SmallPictures { get; set; }

        /// <summary>Kinds left out for now because the redraw budget would be exceeded (UiApp.SixelAutomatic).</summary>
        public SixelUse SixelDropped { get; set; }
        readonly int[] _sixelBytes = new int[SixelProbe.Order.Length];     // Sixel data on the screen of this frame, by kind

        /// <summary>Bytes of Sixel data the pictures of a kind on this frame take for a full redraw.</summary>
        public int SixelBytes(SixelUse use) {
            return _sixelBytes[System.Numerics.BitOperations.Log2((uint)use)];
        }

        /// <summary>Counts the Sixel data of a picture of a kind.</summary>
        internal void Spend(SixelUse use, int bytes) {
            _sixelBytes[System.Numerics.BitOperations.Log2((uint)use)] += bytes;
        }

        /// <summary>The frame is drawn: makes the pictures that wait for their cells' final colors.</summary>
        public void CompletePictures() {
            MakeBigPictures();
            MakeTabEnds();
            MakeIconPictures();
            MakeMixedPictures();
        }

        /// <summary>Forgets the pictures of a frame that was not sent, before it is drawn again.</summary>
        public void DropPictures() {
            _graphics.Clear();
            _big.Clear();
            _icons.Clear();
            _ends.Clear();
            _mixed.Clear();
            Array.Clear(_sixelBytes, 0, _sixelBytes.Length);
        }

        /// <summary>A kind of Sixel picture is wanted here: by the control being drawn, else by the program's switch.</summary>
        public bool Uses(SixelUse use) {
            return Sixel == SixelChoice.On || Sixel == SixelChoice.Setting && (SixelUses & ~SixelDropped & use) != 0;
        }

        /// <summary>The user's graphics raster; null is automatic (sextants where the terminal shows them, else
        /// quadrants).</summary>
        public PixelRaster? Raster { get; set; }

        /// <summary>The terminal shows sextant characters (U+1FB00); the automatic raster is quadrants without.</summary>
        public bool HasSextants { get; set; } = true;

        /// <summary>What graphics of a use are drawn with here: the control's own choice, else the user's Raster, else
        /// automatic. Sixel is used only when chosen; without a terminal that shows it the automatic raster stands in.
        /// An ASCII screen draws half blocks.</summary>
        public PixelRaster Resolve(SixelUse use, PixelRaster? choice = null) {
            PixelRaster? wanted = choice ?? (Sixel == SixelChoice.On ? PixelRaster.Sixel : Raster);
            PixelRaster automatic = HasSextants ? PixelRaster.Sextant : PixelRaster.Quadrant;
            PixelRaster raster = wanted ?? automatic;
            if (raster == PixelRaster.Sixel && (!HasSixel || Sixel == SixelChoice.Off)) {
                raster = automatic;
            }
            return Ascii ? PixelRaster.Half : raster;
        }

        /// <summary>The terminal shows Sixel pictures.</summary>
        public bool HasSixel { get; set; }
        /// <summary>Pixel width of a character cell, for Sixel pictures.</summary>
        public int CellPixelW { get; set; } = 10;
        /// <summary>Pixel height of a character cell, for Sixel pictures.</summary>
        public int CellPixelH { get; set; } = 20;

        /// <summary>
        /// Draws a text in a big font from (x, y) over the font's rows, clipped; returns its width in columns.
        /// </summary>
        public int Big(int x, int y, string text, BigFont font, byte a, bool smooth = true, PixelRaster? raster = null) {
            int width = 0;
            for (int row = 0; row < font.Rows; row++) {
                width = BigRow(x, y + row, text, font, row, a, smooth, -1, raster);
            }
            return width;
        }

        /// <summary>
        /// Draws one screen row of a text in a big font; returns its width in columns. smooth draws the font's grey
        /// steps (in block characters from the 256-color palette, two colors a cell; without 256 colors it changes nothing
        /// there), else black and white. color (0xRRGGBB, -1: the attribute's) is the text color on such a terminal. raster
        /// says what it is drawn with (null: Resolve). Fonts of 3 rows
        /// take quadrants instead of half blocks unless their half letters are formed.
        /// </summary>
        public int BigRow(int x, int y, string text, BigFont font, int row, byte a, bool smooth = true, int color = -1, PixelRaster? raster = null) {
            PixelRaster pixels = Resolve(SixelUse.BigText, raster);
            bool shaped = Formed(font, pixels);
            if (shaped && color < 0) {                  // bold and italic show by color only
                color = font.Bold && font.Italic ? ShapedBoldItalic : font.Bold ? ShapedBold : font.Italic ? ShapedItalic : -1;
            }
            // whole letters only: a text that passes the right edge ends before the first letter that does not fit
            int room = Math.Min(Clip.X + Clip.W, Width) - x;
            if (y >= Clip.Y && y < Clip.Y + Clip.H && font.Measure(text) - 1 > room) {      // the blank column after the last letter may miss
                text = Shortened(text, font, room);
                if (text.Length == 0) {
                    return 0;
                }
            }
            string typed = text;                        // the terminal's own letters show every code point
            text = BigFont.Units(text);
            if (!font.Spaced && IsSpaced(font, raster)) {
                return SpacedRow(x, y, typed, font, row, a, color);
            }
            if (pixels == PixelRaster.Sixel && font.Spaced && !ShapedRows2) {
                pixels = PixelRaster.Quadrant;      // spaced letters are the terminal's, never a picture
            }
            if (pixels == PixelRaster.Sixel && BigSixel(x, y, text, font, row, a, color, smooth)) {
                return font.Measure(text);
            }
            if (pixels == PixelRaster.Sextant && !shaped && !font.HasSextants(text)) {
                pixels = PixelRaster.Quadrant;
            }
            if (pixels == PixelRaster.Half && !shaped && font.Rows == 3 && !Ascii) {
                pixels = PixelRaster.Quadrant;      // no half block letters of 3 rows but the formed ones
            }
            int[] codes = shaped ? font.ShapedRow(text, row, pixels) : pixels == PixelRaster.Sextant ? font.SextantRow(text, row) : null;
            string line = codes != null ? null : pixels == PixelRaster.Half ? font.Row(text, row) : font.QuadrantRow(text, row);
            int length = codes != null ? codes.Length : line.Length;
            for (int i = 0; i < length; i++) {
                int code = codes != null ? codes[i] : line[i];
                Put(x + i, y, code, a);
                if (font.Spaced && !shaped && code != ' ') {     // the terminal's own bold and italic
                    SetStyle(x + i, y, (font.Bold ? StyleBold : 0) | (font.Italic ? StyleItalic : 0));
                }
                if (color >= 0 && code != ' ' && x + i >= Clip.X && y >= Clip.Y && x + i < Clip.X + Clip.W && y < Clip.Y + Clip.H) {
                    SetFgRgb(x + i, y, color);
                }
            }
            if (!smooth || !Color256 || Rgb == null || Rgb.Length < 16) {
                return length;
            }
            int[] levels = new int[pixels == PixelRaster.Half ? 2 : pixels == PixelRaster.Quadrant ? 4 : 6];
            int column = x;
            for (int i = 0; i < text.Length; i++) {
                int width = font.WidthOf(text[i]);
                for (int k = 0; k < width; k++, column++) {
                    if (column >= Clip.X && y >= Clip.Y && column < Clip.X + Clip.W && y < Clip.Y + Clip.H && font.CellLevels(text[i], k, row, pixels, levels, shaped)) {
                        GreyCell(column, y, pixels, levels, a, color);
                    }
                }
            }
            return length;
        }

        /// <summary>Draws one cell of grey steps again where two colors show them: the darkest and the brightest step of
        /// the cell are its colors, every pixel takes the nearer one. Cells of full and empty pixels only stay.</summary>
        void GreyCell(int x, int y, PixelRaster raster, int[] levels, byte a, int color) {
            int low = BigFont.FullLevel, high = 0;
            bool grey = false;
            for (int k = 0; k < levels.Length; k++) {
                low = Math.Min(low, levels[k]);
                high = Math.Max(high, levels[k]);
                grey = grey || levels[k] > 0 && levels[k] < BigFont.FullLevel;
            }
            if (!grey) {
                return;
            }
            int mask = 0;
            for (int k = 0; k < levels.Length; k++) {
                if (levels[k] - low >= high - levels[k]) {
                    mask |= 1 << k;
                }
            }
            int code;
            if (raster == PixelRaster.Half) {
                code = mask == 3 ? '█' : mask == 1 ? '▀' : '▄';
            } else {
                code = raster == PixelRaster.Sextant ? BlockCells.Sextant(mask) : BlockCells.Quadrant(mask);
            }
            Put(x, y, code, a);
            int fore = color >= 0 ? color : Rgb[a & 15];
            int back = Rgb[(a >> 4) & 15];
            if (high < BigFont.FullLevel) {
                SetFgRgb(x, y, ColorModels.Xterm(ColorModels.Nearest(Blend(fore, back, high))));      // grey steps: 256 colors
            } else if (color >= 0) {
                SetFgRgb(x, y, color);
            }
            if (low > 0 && low < high) {
                SetBgRgb(x, y, ColorModels.Xterm(ColorModels.Nearest(Blend(fore, back, low))));
            }
        }

        /// <summary>The 256 color nearest to a grey step between background and text color.</summary>
        static int Blend(int fg, int bg, int level) {
            int mixed = 0;
            for (int shift = 0; shift <= 16; shift += 8) {
                int f = (fg >> shift) & 255, b = (bg >> shift) & 255;
                mixed |= ((f * level + b * (BigFont.FullLevel - level)) / BigFont.FullLevel) << shift;
            }
            return Rgb256(Index256(mixed));
        }

        /// <summary>The letters of a big text that fit into a width, ending in "..." when the text is longer and they fit
        /// too.</summary>
        static string Shortened(string text, BigFont font, int width) {
            int used = 0, n = 0;
            while (n < text.Length && used + font.WidthOf(text[n]) - 1 <= width) {
                used += font.WidthOf(text[n]);
                n++;
            }
            if (n == 0 || text.Length == 1) {
                return text.Substring(0, n);
            }
            int dots = 3 * font.WidthOf('.');
            int kept = n;
            while (kept > 0 && used + dots - 1 > width) {
                used -= font.WidthOf(text[--kept]);
            }
            return kept > 0 ? text.Substring(0, kept) + "..." : text.Substring(0, n);
        }

        /// <summary>One row of big text as a Sixel picture over its cells; false where no picture can be shown (no Sixel, a
        /// menu or dialog above, the last screen row: a picture there would scroll the screen). The cells are marked; the
        /// picture is made when the frame is complete, in the colors the cells have then.</summary>
        bool BigSixel(int x, int y, string text, BigFont font, int row, byte a, int color, bool smooth) {
            if (!HasSixel || !GraphicsAllowed || Rgb == null || Rgb.Length < 16 || y >= Height - 1) {
                return false;
            }
            int columns = font.Measure(text);
            int from = Math.Max(Math.Max(Clip.X, 0), x);
            int to = Math.Min(Math.Min(Clip.X + Clip.W, Width), x + columns);
            if (y < Clip.Y || y >= Clip.Y + Clip.H || y < 0 || from >= to) {
                return true;                                    // outside: nothing to draw
            }
            for (int column = from; column < to; column++) {
                Put(column, y, BigMark, a);
            }
            _big.Add((x, y, from, to, text, font, row, color, smooth));
            return true;
        }

        const char BigMark = '\uE000';                          // a cell that shows a part of a big text picture
        readonly List<(int X, int Y, int From, int To, string Text, BigFont Font, int Row, int Color, bool Smooth)> _big = new List<(int X, int Y, int From, int To, string Text, BigFont Font, int Row, int Color, bool Smooth)>();

        /// <summary>The frame is drawn: the cells still marked get their pictures (what was drawn over them later shows),
        /// one picture for each stretch of cells in the same colors.</summary>
        void MakeBigPictures() {
            for (int k = 0; k < _big.Count; k++) {
                (int X, int Y, int From, int To, string Text, BigFont Font, int Row, int Color, bool Smooth) big = _big[k];
                while (k + 1 < _big.Count && _big[k + 1].Y == big.Y && _big[k + 1].X == big.To && _big[k + 1].From == big.To
                    && _big[k + 1].Font == big.Font && _big[k + 1].Row == big.Row && _big[k + 1].Color == big.Color && _big[k + 1].Smooth == big.Smooth) {
                    k++;
                    big.Text += _big[k].Text;
                    big.To = _big[k].To;
                }
                int start = big.From;
                while (start < big.To && big.Y < Height && big.To <= Width) {
                    int i = big.Y * Width + start;
                    if (_ch[i] != BigMark) {
                        start++;
                        continue;
                    }
                    int end = start + 1;
                    while (end < big.To && _ch[i + end - start] == BigMark && _at[i + end - start] == _at[i]
                        && _rgb[i + end - start] == _rgb[i] && _rgbB[i + end - start] == _rgbB[i]) {
                        end++;
                    }
                    int fore = big.Color >= 0 ? big.Color : _rgb[i] >= 0 ? _rgb[i] : Rgb[_at[i] & 15];
                    int back = _rgbB[i] >= 0 ? _rgbB[i] : Rgb[(_at[i] >> 4) & 15];
                    if (Color256) {                             // as the text cells around the picture are shown
                        fore = Rgb256(Index256(fore));
                        back = Rgb256(Index256(back));
                    }
                    for (int column = start; column < end; column++) {
                        _ch[big.Y * Width + column] = ' ';
                    }
                    (string, BigFont, int, int, int, int, int, int) name = (big.Text, big.Font, big.Row, fore, back, start - big.X, end - start, (CellPixelW * 4096 + CellPixelH) * 2 + (big.Smooth ? 1 : 0));
                    (string Data, long Key) picture;
                    if (!_bigNow.TryGetValue(name, out picture)) {
                        if (!_bigBefore.TryGetValue(name, out picture)) {
                            picture.Data = BigPicture(big.Text, big.Font, big.Row, fore, back, start - big.X, end - start, big.Smooth);
                            picture.Key = ++_bigKeys;
                        }
                        _bigNow[name] = picture;
                    }
                    Spend(SixelUse.BigText, picture.Data.Length);
                    AddGraphic(start, big.Y, end - start, 1, picture.Data, picture.Key);
                    start = end;
                }
            }
            _big.Clear();
        }

        /// <summary>The Sixel data of columns skip to skip + columns of one row of a text.</summary>
        string BigPicture(string text, BigFont font, int row, int fore, int back, int skip, int columns, bool smooth) {
            const int Full = BigFont.FullCoverage;
            int[] colors = new int[Full + 1];
            for (int step = 0; step <= Full; step++) {
                for (int shift = 0; shift <= 16; shift += 8) {
                    colors[step] |= ((((fore >> shift) & 255) * step + ((back >> shift) & 255) * (Full - step)) / Full) << shift;
                }
            }
            int w = columns * CellPixelW, h = CellPixelH;
            int[] px = new int[w * h];
            Array.Fill(px, back);
            int wide = font.Measure(text) * CellPixelW;
            byte[] steps = font.Coverage(text, row, CellPixelW, CellPixelH);
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < w && skip * CellPixelW + x < wide; x++) {
                    int step = steps[y * wide + skip * CellPixelW + x];
                    px[y * w + x] = colors[smooth ? step : step * 2 >= Full ? Full : 0];   // black and white: half or more counts
                }
            }
            return SixelCodec.Encode(px, w, h, true);
        }

        // the big text pictures of this frame and the one before: a picture that stays is encoded once
        Dictionary<(string, BigFont, int, int, int, int, int, int), (string Data, long Key)> _bigNow = new Dictionary<(string, BigFont, int, int, int, int, int, int), (string Data, long Key)>();
        Dictionary<(string, BigFont, int, int, int, int, int, int), (string Data, long Key)> _bigBefore = new Dictionary<(string, BigFont, int, int, int, int, int, int), (string Data, long Key)>();
        long _bigKeys;

        /// <summary>A frame is sent: its big text pictures are the ones to reuse.</summary>
        void KeepBigPictures() {
            Dictionary<(string, BigFont, int, int, int, int, int, int), (string Data, long Key)> old = _bigBefore;
            _bigBefore = _bigNow;
            _bigNow = old;
            _bigNow.Clear();
        }

        /// <summary>
        /// Shows a cell of a picture whose sub pixels have more than two colors as a Sixel picture. colors are the sub pixels
        /// row by row, across x down of them, 0xRRGGBB, -1 the cell's background. Draw the cell's block character first: it
        /// stays where no picture can be shown. False when no picture was asked for: two colors or fewer, SixelUse.MixedCells
        /// switched off (the default), no Sixel, no 256 colors, a cell outside the clip or in the last row.
        /// </summary>
        public bool MixedCell(int x, int y, int[] colors, int across, int down) {
            if (!Uses(SixelUse.MixedCells) || !HasSixel || !GraphicsAllowed || !Color256 || Rgb == null || Rgb.Length < 16
                || CellPixelW < 1 || CellPixelH < 1 || x < Math.Max(Clip.X, 0) || y < Math.Max(Clip.Y, 0)
                || x >= Math.Min(Clip.X + Clip.W, Width) || y >= Math.Min(Clip.Y + Clip.H, Height - 1)
                || across < 1 || down < 1 || colors.Length < across * down) {
                return false;
            }
            int first = colors[0], second = first;
            bool many = false;
            for (int i = 1; i < across * down && !many; i++) {
                if (colors[i] != first) {
                    many = second != first && colors[i] != second;
                    second = colors[i];
                }
            }
            if (!many) {
                return false;
            }
            int cell = y * Width + x;
            _mixed.Add((x, y, _ch[cell], _at[cell], _rgb[cell], _rgbB[cell], colors.AsSpan(0, across * down).ToArray(), across));
            return true;
        }

        readonly List<(int X, int Y, int Drawn, byte Attr, int Fore, int Back, int[] Colors, int Across)> _mixed = new List<(int X, int Y, int Drawn, byte Attr, int Fore, int Back, int[] Colors, int Across)>();
        Dictionary<string, (string Data, long Key)> _mixedNow = new Dictionary<string, (string Data, long Key)>();
        Dictionary<string, (string Data, long Key)> _mixedBefore = new Dictionary<string, (string Data, long Key)>();

        /// <summary>The frame is drawn: each asked cell that nothing was drawn over gets its picture.</summary>
        void MakeMixedPictures() {
            for (int k = 0; k < _mixed.Count; k++) {
                (int X, int Y, int Drawn, byte Attr, int Fore, int Back, int[] Colors, int Across) m = _mixed[k];
                if (m.X >= Width || m.Y >= Height) {
                    continue;
                }
                int cell = m.Y * Width + m.X;
                if (_ch[cell] != m.Drawn || _at[cell] != m.Attr || _rgb[cell] != m.Fore || _rgbB[cell] != m.Back) {
                    continue;                                   // drawn over
                }
                int back = Rgb256(Index256(_rgbB[cell] >= 0 ? _rgbB[cell] : Rgb[(_at[cell] >> 4) & 15]));
                string name = m.Across + "/" + back + "/" + CellPixelW + "x" + CellPixelH + ":" + string.Join(",", m.Colors);
                (string Data, long Key) picture;
                if (!_mixedNow.TryGetValue(name, out picture)) {
                    if (!_mixedBefore.TryGetValue(name, out picture)) {
                        int down = m.Colors.Length / m.Across;
                        int[] px = new int[CellPixelW * CellPixelH];
                        for (int y = 0; y < CellPixelH; y++) {
                            for (int x = 0; x < CellPixelW; x++) {
                                int color = m.Colors[y * down / CellPixelH * m.Across + x * m.Across / CellPixelW];
                                px[y * CellPixelW + x] = color < 0 ? back : Rgb256(Index256(color));
                            }
                        }
                        picture.Data = SixelCodec.Encode(px, CellPixelW, CellPixelH, true);
                        picture.Key = ++_bigKeys;
                    }
                    _mixedNow[name] = picture;
                }
                _ch[cell] = ' ';
                Spend(SixelUse.MixedCells, picture.Data.Length);
                AddGraphic(m.X, m.Y, 1, 1, picture.Data, picture.Key);
            }
            _mixed.Clear();
        }

        /// <summary>A frame is sent: its cell pictures are the ones to reuse.</summary>
        void KeepMixedPictures() {
            Dictionary<string, (string Data, long Key)> old = _mixedBefore;
            _mixedBefore = _mixedNow;
            _mixedNow = old;
            _mixedNow.Clear();
        }

        /// <summary>Puts a seal into a cell; nothing when it has no mark.</summary>
        public void PutSeal(int x, int y, Seal seal) {
            if (seal.Mark == '\0') {
                return;
            }
            Put(x, y, seal.Mark, seal.Attr);
            if (seal.Blinks) {
                SetStyle(x, y, StyleBlink);
            } else {
                // a badge: rounded in the seal's colors, the row beside it at its corners
                Picture(SixelUse.Seals, x, y, 1, seal.Picture ?? IconPicture.Of(seal.Mark) ?? IconPicture.Letter(seal.Mark), x > 0 ? x - 1 : x + 1);
            }
        }

        /// <summary>
        /// Puts a small picture over columns cells that were just drawn in their text form: the text stays where no
        /// picture can be shown (switched off, no Sixel, no 256 colors, cells outside the clip, the last row), and where
        /// something is drawn over these cells later.
        /// </summary>
        public void Picture(int x, int y, int columns, IconPicture picture) {
            Picture(SixelUse.Symbols, x, y, columns, picture, -1);
        }

        /// <summary>Puts a picture of a kind over columns cells of a row so that it fills them edge to edge; the cells must
        /// be drawn in their text form first, as for Picture.</summary>
        internal void FillPicture(SixelUse use, int x, int y, int columns, IconPicture picture) {
            picture.Fills = true;
            Picture(use, x, y, columns, picture, -1);
        }

        /// <summary>Picture of a kind; around: a cell of the row whose background rounds the corners off (-1: a full rectangle).</summary>
        void Picture(SixelUse use, int x, int y, int columns, IconPicture picture, int around) {
            if (picture == null || !Uses(use) || !SmallPictures || !Color256 || Rgb == null || Rgb.Length < 16 || columns < 1
                || x < Math.Max(Clip.X, 0) || y < Math.Max(Clip.Y, 0) || x + columns > Math.Min(Clip.X + Clip.W, Width)
                || y >= Math.Min(Clip.Y + Clip.H, Height - 1)) {
                return;
            }
            _icons.Add((x, y, columns, picture, _ch.AsSpan(y * Width + x, columns).ToArray(), around < Width ? around : -1, use));
        }

        readonly List<(int X, int Y, int Columns, IconPicture Picture, int[] Drawn, int Around, SixelUse Use)> _icons = new List<(int X, int Y, int Columns, IconPicture Picture, int[] Drawn, int Around, SixelUse Use)>();
        // the pictures made so far, by look: one that stays is encoded once
        readonly Dictionary<(IconPicture, int, int, int, int, int), (string Data, long Key)> _iconData = new Dictionary<(IconPicture, int, int, int, int, int), (string Data, long Key)>();

        /// <summary>The frame is drawn: cells that still show the text form of a small picture become blank and get the picture.</summary>
        void MakeIconPictures() {
            for (int k = 0; k < _icons.Count; k++) {
                (int X, int Y, int Columns, IconPicture Picture, int[] Drawn, int Around, SixelUse Use) icon = _icons[k];
                if (icon.Y >= Height || icon.X + icon.Columns > Width) {
                    continue;
                }
                int start = icon.Y * Width + icon.X;
                if (!_ch.AsSpan(start, icon.Columns).SequenceEqual(icon.Drawn)) {
                    continue;                                   // drawn over, or listed twice
                }
                int ink = start;
                while (ink < start + icon.Columns - 1 && _ch[ink] == ' ') {
                    ink++;
                }
                int fore = Rgb256(Index256(_rgb[ink] >= 0 ? _rgb[ink] : Rgb[_at[ink] & 15]));
                int back = Rgb256(Index256(_rgbB[ink] >= 0 ? _rgbB[ink] : Rgb[(_at[ink] >> 4) & 15]));
                for (int i = start; i < start + icon.Columns; i++) {
                    _ch[i] = ' ';
                    _at[i] = _at[ink];
                    _st[i] = 0;
                    _rgb[i] = _rgb[ink];
                    _rgbB[i] = _rgbB[ink];
                }
                int around = icon.Around < 0 ? -1 : BackRgb(icon.Y * Width + icon.Around);
                (IconPicture, int, int, int, int, int) look = (icon.Picture, fore, back, around, icon.Columns, CellPixelW * 4096 + CellPixelH);
                (string Data, long Key) made;
                if (!_iconData.TryGetValue(look, out made)) {
                    int w = icon.Columns * CellPixelW;
                    made.Data = SixelCodec.Encode(icon.Picture.Render(w, CellPixelH, fore, back, around), w, CellPixelH, true);
                    made.Key = ++_bigKeys;
                    _iconData[look] = made;
                }
                Spend(icon.Use, made.Data.Length);
                AddGraphic(icon.X, icon.Y, icon.Columns, 1, made.Data, made.Key);
            }
            _icons.Clear();
        }

        /// <summary>
        /// Makes cell (x, y), just drawn as the bracket or blank at one end of a tab, the rounded end of the tab where
        /// small pictures are on: tabX is a cell of the tab (its background fills the end), backX one of the row around
        /// it. A line through the cell (a frame line with its bracket) goes on up to the tab; a tab of the row's own
        /// color gets its edge as a line, brighter for the front tab.
        /// </summary>
        public void TabEnd(int x, int y, bool left, int tabX, int backX, bool front) {
            if (!Uses(SixelUse.TabEdges) || !SmallPictures || !Color256 || Rgb == null || Rgb.Length < 16 || x < Math.Max(Clip.X, 0)
                || y < Math.Max(Clip.Y, 0) || x >= Math.Min(Clip.X + Clip.W, Width) || y >= Math.Min(Clip.Y + Clip.H, Height - 1)
                || tabX < 0 || tabX >= Width || backX < 0 || backX >= Width) {
                return;
            }
            _ends.Add((x, y, left, tabX, backX, front, _ch[y * Width + x]));
        }

        readonly List<(int X, int Y, bool Left, int TabX, int BackX, bool Front, int Drawn)> _ends = new List<(int X, int Y, bool Left, int TabX, int BackX, bool Front, int Drawn)>();
        readonly Dictionary<(bool, int, int, int, int, int, int), (string Data, long Key)> _endData = new Dictionary<(bool, int, int, int, int, int, int), (string Data, long Key)>();

        /// <summary>The background of cell i as shown with 256 colors.</summary>
        int BackRgb(int i) {
            return Rgb256(Index256(_rgbB[i] >= 0 ? _rgbB[i] : Rgb[(_at[i] >> 4) & 15]));
        }

        /// <summary>The foreground of cell i as shown with 256 colors.</summary>
        int ForeRgb(int i) {
            return Rgb256(Index256(_rgb[i] >= 0 ? _rgb[i] : Rgb[_at[i] & 15]));
        }

        /// <summary>The frame is drawn: the ends of the tabs get their pictures, in the colors their cells have now.</summary>
        void MakeTabEnds() {
            // the colors first: an end may be the neighbor another one reads
            (bool, int, int, int, int, int, int)[] looks = new (bool, int, int, int, int, int, int)[_ends.Count];
            for (int k = 0; k < _ends.Count; k++) {
                (int X, int Y, bool Left, int TabX, int BackX, bool Front, int Drawn) end = _ends[k];
                if (end.Y >= Height || end.X >= Width || end.TabX >= Width || end.BackX >= Width || _ch[end.Y * Width + end.X] != end.Drawn) {
                    continue;                                   // drawn over
                }
                int i = end.Y * Width + end.X;
                int tab = BackRgb(end.Y * Width + end.TabX);
                int back = BackRgb(end.Y * Width + end.BackX);
                int line = end.Drawn == ' ' ? 0 : end.Drawn == '╡' || end.Drawn == '╞' ? 2 : 1;
                int edge = tab != back ? tab : end.Front ? ForeRgb(end.Y * Width + end.TabX) : ForeRgb(i);
                looks[k] = (end.Left, tab, back, edge, line == 0 ? back : ForeRgb(i), line, CellPixelW * 4096 + CellPixelH);
            }
            for (int k = 0; k < _ends.Count; k++) {
                if (looks[k] == default) {
                    continue;
                }
                (int X, int Y, bool Left, int TabX, int BackX, bool Front, int Drawn) end = _ends[k];
                int i = end.Y * Width + end.X;
                (string Data, long Key) made;
                if (!_endData.TryGetValue(looks[k], out made)) {
                    int[] px = TabEndPixels(CellPixelW, CellPixelH, looks[k]);
                    made.Data = SixelCodec.Encode(px, CellPixelW, CellPixelH, true);
                    made.Key = ++_bigKeys;
                    _endData[looks[k]] = made;
                }
                _ch[i] = ' ';
                _st[i] = 0;
                Spend(SixelUse.TabEdges, made.Data.Length);
                AddGraphic(end.X, end.Y, 1, 1, made.Data, made.Key);
            }
            _ends.Clear();
        }

        /// <summary>The pixels of one tab end of w x h: the tab with a rounded top corner, the row beside it with its line.</summary>
        static int[] TabEndPixels(int w, int h, (bool Left, int Tab, int Back, int Edge, int Line, int Lines, int Cell) look) {
            const int Samples = 4;
            int[] px = new int[w * h];
            double side = w * 0.3;                              // where the tab begins
            double radius = Math.Min(w - side, h * 0.35);
            double thick = Math.Max(1, h / 14);
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < w; x++) {
                    int r = 0, g = 0, b = 0, first = -1;
                    bool mixed = false;
                    for (int sy = 0; sy < Samples; sy++) {
                        for (int sx = 0; sx < Samples; sx++) {
                            double fx = x + (sx + 0.5) / Samples;
                            double fy = y + (sy + 0.5) / Samples;
                            if (!look.Left) {
                                fx = w - fx;
                            }
                            int c = look.Back;
                            double dx = side + radius - fx, dy = radius - fy;
                            double far = dx > 0 && dy > 0 ? Math.Sqrt(dx * dx + dy * dy) : 0;
                            if (fx >= side && far <= radius) {
                                bool rim = fx < side + thick || fy < thick || (far > 0 && far > radius - thick);
                                c = rim ? look.Edge : look.Tab;
                            } else if (look.Lines == 1 && Math.Abs(fy - h / 2.0) < thick / 2 + 0.01) {
                                c = look.Line;
                            } else if (look.Lines == 2 && Math.Abs(Math.Abs(fy - h / 2.0) - thick * 1.5) < thick / 2 + 0.01) {
                                c = look.Line;
                            }
                            if (first < 0) {
                                first = c;
                            }
                            mixed = mixed || c != first;
                            r += (c >> 16) & 255;
                            g += (c >> 8) & 255;
                            b += c & 255;
                        }
                    }
                    int n = Samples * Samples;
                    px[y * w + x] = mixed ? ((r / n) << 16) | ((g / n) << 8) | (b / n) : first;
                }
            }
            return px;
        }

        /// <summary>True when cell (x, y) lies under a picture of this frame.</summary>
        bool UnderPicture(int x, int y) {
            for (int i = 0; i < _graphics.Count; i++) {
                ScreenGraphic g = _graphics[i];
                if (x >= g.X && x < g.X + g.Cols && y >= g.Y && y < g.Y + g.Rows) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True when a picture, shown or to be shown, touches screen row y.</summary>
        bool PictureRow(int y) {
            for (int i = 0; i < _graphics.Count; i++) {
                if (y >= _graphics[i].Y && y < _graphics[i].Y + _graphics[i].Rows) {
                    return true;
                }
            }
            for (int i = 0; i < _shown.Count; i++) {
                if (y >= _shown[i].Y && y < _shown[i].Y + _shown[i].Rows) {
                    return true;
                }
            }
            return false;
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
            int[] back = _rgbB;
            byte[] at = _at;
            int color = rgb & 0xFFFFFF;
            for (int y = y0; y < y1; y++) {
                for (int i = y * Width + x0, end = y * Width + x1; i < end; i++) {
                    if (back[i] < 0 && (at[i] >> 4) == slot) {
                        back[i] = color;
                    }
                }
            }
        }

        /// <summary>Greys the foreground of a rectangle (a disabled control): the RGB grey, else dark grey.</summary>
        public void Dim(Rect r, int rgb) {
            int x1 = Math.Min(Math.Min(r.X + r.W, Clip.X + Clip.W), Width);
            int y1 = Math.Min(Math.Min(r.Y + r.H, Clip.Y + Clip.H), Height);
            for (int y = Math.Max(Math.Max(r.Y, Clip.Y), 0); y < y1; y++) {
                for (int i = y * Width + Math.Max(Math.Max(r.X, Clip.X), 0), end = y * Width + x1; i < end; i++) {
                    _at[i] = (byte)((_at[i] & 0xF0) | NjTui.Color.DarkGray);
                    _rgb[i] = Color256 && rgb >= 0 ? rgb : -1;
                }
            }
        }

        /// <summary>Sets one cell with its own RGB colors (0xRRGGBB); a terminal without 256 colors gets the attribute.</summary>
        public void PutRgb(int x, int y, int c, int fg, int bg, byte fallback) {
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

        /// <summary>Character of a cell; a blank outside the screen, U+FFFD for a code point above U+FFFF.</summary>
        public char CharAt(int x, int y) {
            int c = CodeAt(x, y);
            return c > 0xFFFF ? '\uFFFD' : (char)c;
        }

        /// <summary>The color a cell's character is drawn in (the screen needs Rgb; the cell must lie on it).</summary>
        internal int InkRgb(int x, int y) {
            int i = y * Width + x;
            return _rgb[i] >= 0 ? _rgb[i] : Rgb[_at[i] & 15];
        }

        /// <summary>Code point of a cell; a blank outside the screen.</summary>
        public int CodeAt(int x, int y) {
            if (x < 0 || y < 0 || x >= Width || y >= Height) {
                return ' ';
            }
            return _ch[y * Width + x];
        }

        /// <summary>Appends a code point as UTF-16 (a pair above U+FFFF); 0 is a blank.</summary>
        internal static void AppendCode(StringBuilder sb, int c) {
            if (c > 0xFFFF) {
                sb.Append(char.ConvertFromUtf32(c));
            } else {
                sb.Append(c == 0 ? ' ' : (char)c);
            }
        }

        /// <summary>The characters of the whole screen, one line per row, trailing blanks removed (for tests).</summary>
        public string GetText() {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int y = 0; y < Height; y++) {
                int end = Width;
                while (end > 0 && _ch[y * Width + end - 1] == ' ') {
                    end--;
                }
                for (int x = 0; x < end; x++) {
                    AppendCode(sb, _ch[y * Width + x]);
                }
                sb.Append('\n');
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
        public void Fill(Rect r, int c, byte a) {
            if (Overflows == null) {
                // the rectangle cut to the clip and the screen once, then whole row pieces
                int x0 = Math.Max(Math.Max(r.X, Clip.X), 0);
                int y0 = Math.Max(Math.Max(r.Y, Clip.Y), 0);
                int x1 = Math.Min(Math.Min(r.X + r.W, Clip.X + Clip.W), Width);
                int y1 = Math.Min(Math.Min(r.Y + r.H, Clip.Y + Clip.H), Height);
                if (c < ' ' || (c >= '\u007F' && c <= '\u009F')) {
                    c = '?';
                }
                for (int y = y0; y < y1 && x0 < x1; y++) {
                    int i = y * Width + x0;
                    int n = x1 - x0;
                    Array.Fill(_ch, c, i, n);
                    Array.Fill(_at, a, i, n);
                    Array.Fill(_st, (byte)0, i, n);
                    Array.Fill(_rgb, -1, i, n);
                    Array.Fill(_rgbB, -1, i, n);
                }
                return;
            }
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
        // terminal state while Diff writes (colour keys: 0-255 an index of the 256-colour palette, 256 + slot one of the 16
        // terminal colours; -1 unknown)
        int _curX, _curY, _curF, _curB, _curS;
        readonly int[] _pal = new int[16];      // colour key of each slot in this frame
        readonly StringBuilder _sb = new StringBuilder(16384);     // the frame's output, kept between frames
        const int Lines = StyleUnderline | StyleStrike;    // styles that draw on a blank cell

        /// <summary>
        /// Sends the changes to the terminal as VT sequences, as few bytes as it can: only changed SGR parameters,
        /// short cursor moves (or the unchanged cells between), blank runs as ECH or EL (erased with the current
        /// background, as xterm, VTE, the Linux console and the Windows console do).
        /// </summary>
        public string Diff() {
            StringBuilder sb = _sb;
            sb.Clear();
            CompletePictures();
            ForgetGoneGraphics();
            bool idx = Color256 && Rgb != null && Rgb.Length >= 16;
            for (int k = 0; k < 16; k++) {
                _pal[k] = idx ? Index256(Rgb[k]) : 256 + k;
            }
            bool full = _full;
            _full = false;
            if (full) {
                // the terminal state is unknown (first frame, new size, another program ran); otherwise it is the
                // one the last frame left (nothing else writes to the terminal between frames)
                _curX = -1;
                _curY = -1;
                _curF = -1;
                _curB = -1;
                _curS = 0;
                // clear to the most common blank attribute; those cells need nothing more
                // (attribute and tint background together: the cell whose background is seen most)
                Dictionary<long, int> count = new Dictionary<long, int>();
                int bestCell = -1;
                int bestCount = 0;
                for (int i = 0; i < _ch.Length; i++) {
                    if (!Blank(i)) {
                        continue;
                    }
                    long key = _at[i] | ((long)(_rgbB[i] + 1) << 8);
                    int n;
                    count.TryGetValue(key, out n);
                    count[key] = ++n;
                    if (n > bestCount) {
                        bestCount = n;
                        bestCell = i;
                    }
                }
                byte bestAt = bestCell >= 0 ? _at[bestCell] : (byte)0;
                int bestBg = bestCell >= 0 ? _rgbB[bestCell] : -1;
                Sgr(sb, bestCell >= 0 ? FgKey(bestCell) : _pal[0], bestCell >= 0 ? BgKey(bestCell) : _pal[0], 0);
                sb.Append("\u001b[2J");
                for (int i = 0; i < _ch.Length; i++) {
                    _oldCh[i] = ' ';
                    _oldAt[i] = bestAt;
                    _oldSt[i] = 0;
                    _oldRgb[i] = -1;
                    _oldRgbB[i] = bestBg;
                }
            } else {
                ScrollRows(sb);
            }
            for (int y = 0; y < Height; y++) {
                if (SameRow(y)) {
                    continue;
                }
                int x = 0;
                while (x < Width) {
                    int i = y * Width + x;
                    if (Same(i)) {
                        x++;
                        continue;
                    }
                    if (Blank(i)) {
                        // a run of blank cells of one background: erased at once when that is shorter
                        int b = BgKey(i);
                        int end = x;
                        int changed = 0;
                        while (end < Width && Blank(y * Width + end) && BgKey(y * Width + end) == b
                            && !(Same(y * Width + end) && UnderPicture(end, y))) {
                            if (!Same(y * Width + end)) {
                                changed++;
                            }
                            end++;
                        }
                        bool toEnd = end == Width;
                        if (changed >= 8 || (toEnd && changed >= 4)) {
                            MoveTo(sb, x, y);
                            Sgr(sb, _curF >= 0 ? _curF : FgKey(i), b, _curS & ~Lines);
                            if (toEnd) {
                                sb.Append("\u001b[K");
                            } else {
                                sb.Append("\u001b[").Append(end - x).Append('X');
                            }
                            for (int k = x; k < end; k++) {
                                Keep(y * Width + k);
                                TouchGraphics(k, y);
                            }
                            x = end;
                            continue;
                        }
                    }
                    MoveTo(sb, x, y);
                    if (Blank(i) && _curF >= 0 && (_curS & Lines) == 0) {
                        Sgr(sb, _curF, BgKey(i), _curS);    // a blank shows only its background
                    } else {
                        Sgr(sb, FgKey(i), BgKey(i), _st[i]);
                    }
                    AppendCode(sb, _ch[i]);
                    Keep(i);
                    TouchGraphics(x, y);
                    _curX = x + 1;
                    x++;
                }
            }
            bool pictures = AppendGraphics(sb, full);
            if (pictures) {
                _curX = -1;                     // a picture was sent: the cursor is somewhere below it, SGR 0 was set
                _curF = -1;
            }
            // the cursor only when something was drawn or it changed (keeps idle ssh sessions quiet)
            int shape = CursorX >= 0 && CursorX < Width && CursorY >= 0 && CursorY < Height ? (CursorBlock ? 2 : 1) : 0;
            if (sb.Length > 0 || shape != _lastShape || CursorX != _lastX || CursorY != _lastY) {
                if (shape != 0) {
                    MoveTo(sb, CursorX, CursorY);
                    if (shape != _lastShape) {
                        sb.Append(CursorBlock ? "\u001b[2 q" : "\u001b[6 q");
                        sb.Append("\u001b[?25h");
                    }
                } else if (_lastShape != 0) {
                    sb.Append("\u001b[?25l");
                }
                _lastShape = shape;
                _lastX = CursorX;
                _lastY = CursorY;
            }
            if (pictures) {
                // DEC mode 2026: a terminal that knows it shows cells and pictures at once, others ignore it
                sb.Insert(0, "\u001b[?2026h").Append("\u001b[?2026l");
            }
            return sb.ToString();
        }

        /// <summary>
        /// When rows of the last frame come again some rows higher or lower (a list or text scrolled), moves them with
        /// the terminal instead of sending them again: scroll margins (DECSTBM) and LF at the bottom margin or RI at
        /// the top, as on a VT100. Whole rows move, so cells beside the scrolled part are sent again by the cell loop;
        /// the shift is used only when it saves clearly more than that.
        /// </summary>
        void ScrollRows(StringBuilder sb) {
            if (Height < 4) {
                return;
            }
            int changed = 0;
            int minX = Width;
            int maxX = -1;
            for (int y = 0; y < Height; y++) {
                if (SameRow(y)) {
                    continue;
                }
                for (int x = 0; x < Width; x++) {
                    if (!Same(y * Width + x)) {
                        changed++;
                        minX = Math.Min(minX, x);
                        maxX = Math.Max(maxX, x);
                    }
                }
            }
            if (changed < Width * 4) {
                return;
            }
            int H = Height;
            int x1 = Margins ? minX : 0;        // the columns that move
            int x2 = Margins ? maxX : Width - 1;
            // the shifts worth a look: changed rows whose cells in the changed columns equal those of a row of the
            // last frame vote for that distance
            if (_hNew.Length != H) {
                _hNew = new long[H];
                _hOld = new long[H];
                _votes = new int[2 * H];
                _gain = new int[H + 1];
                _sameRows = new int[H + 1];
            }
            long[] hNew = _hNew;
            long[] hOld = _hOld;
            for (int y = 0; y < H; y++) {
                long hn = 17;
                long ho = 17;
                for (int x = minX; x <= maxX; x++) {
                    int i = y * Width + x;
                    hn = hn * 31 + _ch[i] + ((long)_at[i] << 16) + ((long)_st[i] << 24) + _rgb[i] * 7 + _rgbB[i] * 13;
                    ho = ho * 31 + _oldCh[i] + ((long)_oldAt[i] << 16) + ((long)_oldSt[i] << 24) + _oldRgb[i] * 7 + _oldRgbB[i] * 13;
                }
                hNew[y] = hn;
                hOld[y] = ho;
            }
            int[] votes = _votes;
            Array.Clear(votes);
            for (int y = 0; y < H; y++) {
                if (hNew[y] == hOld[y]) {
                    continue;
                }
                for (int j = 0; j < H; j++) {
                    if (j != y && hNew[y] == hOld[j]) {
                        votes[j - y + H]++;
                    }
                }
            }
            int[] gain = _gain;                 // per row: cells won (minus cells lost) by taking row y + k of the last frame
            int[] same = _sameRows;             // per row: cells already right (lost when the row is scrolled in blank)
            gain[0] = 0;
            same[0] = 0;
            for (int y = 0; y < H; y++) {
                same[y + 1] = 0;
                for (int x = x1; x <= x2; x++) {
                    if (Same(y * Width + x)) {
                        same[y + 1]++;
                    }
                }
                same[y + 1] += same[y];         // prefix sums
            }
            int bestGain = Math.Max(16, (x2 - x1 + 1) * 2);    // at least two rows of cells, or the moves cost more
            int bestK = 0, bestT = 0, bestE = 0;
            for (int k = -(H - 2); k <= H - 2; k++) {
                if (k == 0 || votes[k + H] < 2) {
                    continue;                   // fewer than two rows came back at this distance
                }
                gain[0] = 0;
                for (int y = 0; y < H; y++) {
                    int src = y + k;
                    int g = 0;
                    if (src >= 0 && src < H && !PictureRow(y) && !PictureRow(src)) {   // pictures would move with the rows
                        for (int x = x1; x <= x2; x++) {
                            int i = y * Width + x;
                            bool moved = SameAs(i, src * Width + x);
                            bool here = Same(i);
                            if (moved && !here) {
                                g++;
                            } else if (here && !moved) {
                                g--;
                            }
                        }
                    } else {
                        g = -Width * H;         // no row of the last frame to take
                    }
                    gain[y + 1] = gain[y] + g;
                }
                int m = Math.Abs(k);
                // rows t..e take their content from t+k..e+k; m rows beside them come in blank
                for (int t = 0; t < H; t++) {
                    for (int e = t; e < H; e++) {
                        int lo = k > 0 ? e + 1 : t - m;
                        if (lo < 0 || lo + m > H) {
                            continue;
                        }
                        bool picture = false;
                        for (int y = lo; y < lo + m; y++) {
                            picture = picture || PictureRow(y);
                        }
                        if (picture) {
                            continue;
                        }
                        int total = gain[e + 1] - gain[t] - (same[lo + m] - same[lo]);
                        if (total > bestGain) {
                            bestGain = total;
                            bestK = k;
                            bestT = t;
                            bestE = e;
                        }
                    }
                }
            }
            if (bestK == 0) {
                return;
            }
            int n = Math.Abs(bestK);
            int top = bestK > 0 ? bestT : bestT - n;
            int bottom = bestK > 0 ? bestE + n : bestE;
            bool part = x1 > 0 || x2 < Width - 1;
            if (part) {
                sb.Append("\u001b[?69h\u001b[").Append(x1 + 1).Append(';').Append(x2 + 1).Append('s');
            }
            sb.Append("\u001b[").Append(top + 1).Append(';').Append(bottom + 1).Append('r');
            int len = x2 - x1 + 1;
            if (bestK > 0) {
                sb.Append("\u001b[").Append(bottom + 1).Append(';').Append(x1 + 1).Append('H');
                for (int k = 0; k < n; k++) {
                    sb.Append('\n');
                }
                for (int y = bestT; y <= bestE; y++) {
                    MoveOld((y + n) * Width + x1, y * Width + x1, len);
                }
            } else {
                sb.Append("\u001b[").Append(top + 1).Append(';').Append(x1 + 1).Append('H');
                for (int k = 0; k < n; k++) {
                    sb.Append("\u001bM");
                }
                for (int y = bestE; y >= bestT; y--) {
                    MoveOld((y - n) * Width + x1, y * Width + x1, len);
                }
            }
            int blank = bestK > 0 ? bestE + 1 : top;
            for (int y = blank; y < blank + n; y++) {
                for (int x = x1; x <= x2; x++) {
                    _oldCh[y * Width + x] = '\uFFFF';   // came in blank in some colour: sent again
                }
            }
            if (part) {
                sb.Append("\u001b[?69l");     // margins off: the full width again
            }
            sb.Append("\u001b[r");             // whole screen again; the cursor is at home
            _curX = 0;
            _curY = 0;
        }

        /// <summary>Moves len cells of the last frame from index from to index to (the terminal scrolled them).</summary>
        void MoveOld(int from, int to, int len) {
            Array.Copy(_oldCh, from, _oldCh, to, len);
            Array.Copy(_oldAt, from, _oldAt, to, len);
            Array.Copy(_oldSt, from, _oldSt, to, len);
            Array.Copy(_oldRgb, from, _oldRgb, to, len);
            Array.Copy(_oldRgbB, from, _oldRgbB, to, len);
        }

        /// <summary>True when cell i of this frame equals cell j of the last one.</summary>
        bool SameAs(int i, int j) {
            return _ch[i] == _oldCh[j] && _at[i] == _oldAt[j] && _st[i] == _oldSt[j] && _rgb[i] == _oldRgb[j] && _rgbB[i] == _oldRgbB[j];
        }

        /// <summary>True when the terminal already shows the whole row (compared in vector steps).</summary>
        bool SameRow(int y) {
            int i = y * Width, n = Width;
            return _ch.AsSpan(i, n).SequenceEqual(_oldCh.AsSpan(i, n)) && _at.AsSpan(i, n).SequenceEqual(_oldAt.AsSpan(i, n))
                && _st.AsSpan(i, n).SequenceEqual(_oldSt.AsSpan(i, n)) && _rgb.AsSpan(i, n).SequenceEqual(_oldRgb.AsSpan(i, n))
                && _rgbB.AsSpan(i, n).SequenceEqual(_oldRgbB.AsSpan(i, n));
        }

        /// <summary>True when cell i shows what the terminal already has.</summary>
        bool Same(int i) {
            return _ch[i] == _oldCh[i] && _at[i] == _oldAt[i] && _st[i] == _oldSt[i] && _rgb[i] == _oldRgb[i] && _rgbB[i] == _oldRgbB[i];
        }

        /// <summary>True when cell i is a space without underline or strike-through (an erase draws it; its foreground is not seen).</summary>
        bool Blank(int i) {
            return (_ch[i] == ' ' || _ch[i] == '\0') && (_st[i] & Lines) == 0;
        }

        /// <summary>Notes cell i as sent.</summary>
        void Keep(int i) {
            _oldCh[i] = _ch[i];
            _oldAt[i] = _at[i];
            _oldSt[i] = _st[i];
            _oldRgb[i] = _rgb[i];
            _oldRgbB[i] = _rgbB[i];
        }

        const int Direct = 1 << 24;         // a colour key that holds 0xRRGGBB itself

        /// <summary>Colour key of the foreground of cell i (own RGB cells use the 256-colour palette for both colours).</summary>
        int FgKey(int i) {
            if (_rgb[i] >= 0 || _rgbB[i] >= 0) {
                return _rgb[i] < 0 ? Index256(Rgb[_at[i] & 15]) : TrueColor ? Direct | _rgb[i] : Index256(_rgb[i]);
            }
            return _pal[_at[i] & 15];
        }

        /// <summary>Colour key of the background of cell i.</summary>
        int BgKey(int i) {
            if (_rgb[i] >= 0 || _rgbB[i] >= 0) {
                return _rgbB[i] < 0 ? Index256(Rgb[(_at[i] >> 4) & 15]) : TrueColor ? Direct | _rgbB[i] : Index256(_rgbB[i]);
            }
            return _pal[(_at[i] >> 4) & 15];
        }

        /// <summary>Moves the terminal cursor to (x, y) the shortest way: the unchanged cells between, CR LF, CUF or CUP.</summary>
        void MoveTo(StringBuilder sb, int x, int y) {
            if (_curX == x && _curY == y) {
                return;
            }
            if (_curY == y && x > _curX && _curX >= 0) {
                int gap = x - _curX;
                if (gap <= 4) {
                    bool plain = true;
                    for (int k = _curX; k < x; k++) {
                        int i = y * Width + k;
                        int c = _ch[i];
                        bool blank = Blank(i) && (_curS & Lines) == 0;
                        if (c >= 0x80 || UnderPicture(k, y) || BgKey(i) != _curB || (!blank && (FgKey(i) != _curF || _st[i] != _curS))) {
                            plain = false;
                        }
                    }
                    if (plain) {
                        for (int k = _curX; k < x; k++) {
                            AppendCode(sb, _ch[y * Width + k]);
                            TouchGraphics(k, y);
                        }
                        _curX = x;
                        return;
                    }
                }
                sb.Append("\u001b[");
                if (gap > 1) {
                    sb.Append(gap);
                }
                sb.Append('C');
            } else if (x == 0 && y == _curY + 1 && _curY >= 0) {
                sb.Append("\r\n");
            } else {
                sb.Append("\u001b[");
                if (y > 0 || x > 0) {
                    sb.Append(y + 1);
                }
                if (x > 0) {
                    sb.Append(';').Append(x + 1);
                }
                sb.Append('H');
            }
            _curX = x;
            _curY = y;
        }

        /// <summary>Sets the colours and styles with only the SGR parameters that change (all after a reset when a style goes).</summary>
        void Sgr(StringBuilder sb, int f, int b, int st) {
            if (f == _curF && b == _curB && st == _curS) {
                return;
            }
            sb.Append("\u001b[");
            bool reset = _curF < 0 || _curB < 0 || (_curS & ~st) != 0;
            bool sep = false;
            int add = st & ~_curS;
            if (reset) {
                sb.Append('0');
                sep = true;
                add = st;
            }
            if (reset || f != _curF) {
                if (sep) {
                    sb.Append(';');
                }
                AppendColor(sb, f, false);
                sep = true;
            }
            if (reset || b != _curB) {
                if (sep) {
                    sb.Append(';');
                }
                AppendColor(sb, b, true);
                sep = true;
            }
            if (add != 0) {
                int at = sb.Length;
                AppendStyle(sb, add);
                if (!sep) {
                    sb.Remove(at, 1);   // the first parameter has no ';' before it
                }
            }
            sb.Append('m');
            _curF = f;
            _curB = b;
            _curS = st;
        }

        /// <summary>SGR parameters of a colour key: 38;5;n / 48;5;n, 38;2;r;g;b / 48;2;r;g;b, or 30-37, 90-97 / 40-47,
        /// 100-107.</summary>
        static void AppendColor(StringBuilder sb, int key, bool back) {
            if (key < 256) {
                sb.Append(back ? "48;5;" : "38;5;").Append(key);
                return;
            }
            if (key >= Direct) {
                sb.Append(back ? "48;2;" : "38;2;").Append((key >> 16) & 255).Append(';').Append((key >> 8) & 255).Append(';').Append(key & 255);
                return;
            }
            int s = key - 256;
            int n = s >= 8 ? 90 + AnsiOf[s - 8] : 30 + AnsiOf[s];
            sb.Append(back ? n + 10 : n);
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

        /// <summary>Sends the pictures that are new, changed, moved or drawn over (true when it sent one); then the list starts empty for the next frame.</summary>
        bool AppendGraphics(StringBuilder sb, bool full) {
            bool sent = false;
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
                sent = true;
            }
            _shown = new List<ScreenGraphic>(_graphics);
            _graphics.Clear();
            Array.Clear(_sixelBytes, 0, _sixelBytes.Length);
            KeepBigPictures();
            KeepMixedPictures();
            return sent;
        }

        static readonly int[] Level = { 0, 95, 135, 175, 215, 255 };     // the levels of the 256-colour cube

        /// <summary>Nearest entry of the xterm 256-color palette for 0xRRGGBB: the 6x6x6 cube (16-231) or the gray ramp (232-255).</summary>
        public static int Index256(int rgb) {
            int r = (rgb >> 16) & 255;
            int g = (rgb >> 8) & 255;
            int b = rgb & 255;
            int ri = CubeStep(r);
            int gi = CubeStep(g);
            int bi = CubeStep(b);
            int cr = Level[ri];
            int cg = Level[gi];
            int cb = Level[bi];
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
            int n = idx - 16;
            return (Level[n / 36] << 16) | (Level[(n / 6) % 6] << 8) | Level[n % 6];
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

        /// <summary>SGR parameters of the text style bits (bold 1, italic 3, underline 4, blink 5, strike 9), each with a leading ';'.</summary>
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
            if ((bits & StyleBlink) != 0) {
                sb.Append(";5");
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
