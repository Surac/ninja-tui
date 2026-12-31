// The big block fonts: text of 2 screen rows and more, a character of N rows N cells wide. It is shown with half blocks,
// quadrant blocks, sextants or Sixel pixels (PixelRaster). The letters come from the vector font (src/VectorFont/), what it
// lacks (sextants) from src/Base/Resources/big-fonts.txt; where a raster has no legible letters for a style, the nearest
// style shows and the text takes a seal.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Vektorfont;

namespace NjTui {

    /// <summary>What graphics are drawn with. Every raster takes the same cells.</summary>
    public enum PixelRaster {
        /// <summary>Half blocks: 1 x 2 pixels a cell, on every terminal.</summary>
        Half,
        /// <summary>Quadrant blocks: 2 x 2 pixels a cell.</summary>
        Quadrant,
        /// <summary>Sextant blocks (U+1FB00): 2 x 3 pixels a cell; only where the user chose them, as it depends on the
        /// terminal or its font.</summary>
        Sextant,
        /// <summary>Sixel graphics: real pixels; quadrant blocks where the terminal has no Sixel.</summary>
        Sixel
    }

    /// <summary>How bold and italic big text of one size shows (UiApp.SetStyleLook).</summary>
    public enum StyleLook {
        /// <summary>As the size reads best: letters where they stay legible, else a seal.</summary>
        Default,
        /// <summary>The bold and italic letters.</summary>
        Letters,
        /// <summary>The normal letters and a seal at the end of each run.</summary>
        Seal,
        /// <summary>The bold and italic letters and the seal.</summary>
        Both
    }

    /// <summary>A big font of 2 and more screen rows, normal or bold, upright or italic. A letter is as many cells wide as
    /// high; on 2 rows the screen shows the terminal's letters spaced, two columns each, unless formed letters are chosen
    /// (Spaced).</summary>
    public sealed class BigFont {
        /// <summary>Screen rows of a line of text.</summary>
        public readonly int Rows;
        /// <summary>The bold face.</summary>
        public readonly bool Bold;
        /// <summary>The italic face.</summary>
        public readonly bool Italic;
        readonly BigFont _upright;                      // italic faces: the face that is slanted
        readonly Dictionary<char, byte[][]> _glyphs;   // pixel rows from the top, a grey step 0 to 15 per column
        readonly Dictionary<char, int> _widths;
        readonly Face _quads;                           // quadrant face: 2 x 2 pixels a cell
        readonly Face _sexts;                           // sextant face: 2 x 3 pixels a cell
        readonly Face _halves;                          // 2 to 5 rows: half block letters, 2 x 2 pixels a cell
        readonly Face _quadData;                        // the characters of the data file, under _quads and _sexts
        readonly Face _sextData;
        readonly Dictionary<(string, int, int), byte[]> _coverage = new Dictionary<(string, int, int), byte[]>();
        // what each size keeps in every kind of pixels, filled as characters are drawn
        readonly Dictionary<char, string[]> _halfCells = new Dictionary<char, string[]>();
        readonly Dictionary<char, string[]> _quadrantCells = new Dictionary<char, string[]>();
        BigFont _taller;                                // 2 rows only: the 3 row face its cells come from
        readonly bool _lines;                           // 6 rows and more: drawn from the line face when first used
        static readonly Dictionary<int, BigFont> _large = new Dictionary<int, BigFont>();
        static BigFont[] _all;                          // 2 normal, 2 bold, 3 normal, ... 5 bold, then the italic ones

        /// <summary>A face of 2 to 5 rows: its letters come from the block font renderer, box drawing from the data file.</summary>
        BigFont(int rows, bool bold) {
            Rows = rows;
            Bold = bold;
            _quadData = new Face();
            _sextData = new Face();
            _quads = new Face(_quadData, this, FontRaster.Quadrant);
            _sexts = new Face(_sextData, this, FontRaster.Sextant);
            _halves = new Face(new Face(), this, FontRaster.Half);
            _glyphs = new Dictionary<char, byte[][]>();
            _widths = new Dictionary<char, int>();
        }

        /// <summary>The italic face of an upright one.</summary>
        BigFont(BigFont upright) {
            Rows = upright.Rows;
            Bold = upright.Bold;
            Italic = true;
            _upright = upright;
            _quads = new Face(upright._quadData, this, FontRaster.Quadrant);
            _sexts = new Face(upright._sextData, this, FontRaster.Sextant);
            _halves = new Face(new Face(), this, FontRaster.Half);
            _glyphs = new Dictionary<char, byte[][]>();
            _widths = new Dictionary<char, int>();
        }

        /// <summary>A face of 6 rows or more, drawn from the line face.</summary>
        BigFont(int rows, bool bold, bool italic) {
            Rows = rows;
            Bold = bold;
            Italic = italic;
            _lines = true;
            _quads = new Face(this, 2);
            _sexts = new Face(this, 3);
            _glyphs = new Dictionary<char, byte[][]>();
            _widths = new Dictionary<char, int>();
        }

        /// <summary>The pixels of a character of a face of 6 rows or more: per pixel rows a cell (2: half blocks or
        /// quadrants, by wide; 3: sextants). What the vector font lacks is the 5 row letter made larger.</summary>
        byte[][] Lines(char c, int per, int wide) {
            int w = Rows * wide, h = Rows * per;
            if (Renders(c)) {
                byte[][] own = per == 3 ? Rendered(c, FontRaster.Sextant) : Rendered(c, FontRaster.Quadrant);
                if (own != null) {
                    return wide == 1 ? Halved(Rendered(c, FontRaster.Half) ?? own) : own;
                }
            }
            byte[][] pixels = new byte[h][];
            for (int y = 0; y < h; y++) {
                pixels[y] = new byte[w];
            }
            BigFont five = Get(5, Bold, Italic);
            char known = five.Has(c) ? c : Glyph0;
            byte[][] small = wide == 1 ? five.Glyph(known) : per == 3 ? five._sexts[known] : five._quads[known];
            for (int y = 0; y < h; y++) {
                byte[] line = small[y * small.Length / h];
                for (int x = 0; x < w; x++) {
                    pixels[y][x] = line[x * line.Length / w];
                }
            }
            return pixels;
        }

        /// <summary>The characters the vector font has a form for (those of one UTF-16 unit).</summary>
        static readonly HashSet<char> Vectors = VectorCharacters();

        /// <summary>Reads them once.</summary>
        static HashSet<char> VectorCharacters() {
            HashSet<char> all = new HashSet<char>();
            int[] codes = VectorFont.CodePoints;
            for (int i = 0; i < codes.Length; i++) {
                if (codes[i] <= 0xFFFF) {
                    all.Add((char)codes[i]);
                }
            }
            return all;
        }

        /// <summary>True when the vector font draws a character.</summary>
        static bool Renders(char c) {
            return Vectors.Contains(c);
        }

        /// <summary>The vector fonts by raster, size and style, null where the size has no room for the style.</summary>
        static readonly Dictionary<(FontRaster, int, int, bool, bool), VectorFont> _rasters = new Dictionary<(FontRaster, int, int, bool, bool), VectorFont>();

        /// <summary>The vector font for a raster, a size (cells, with Sixel pixels) and a style; null where only a seal can say it.</summary>
        static VectorFont Raster(FontRaster kind, int width, int height, bool bold, bool italic) {
            lock (_rasters) {
                VectorFont raster;
                if (!_rasters.TryGetValue((kind, width, height, bold, italic), out raster)) {
                    try {
                        raster = new VectorFont(kind, width, height, bold, italic);
                    } catch (ArgumentException) {
                        raster = null;
                    }
                    _rasters[(kind, width, height, bold, italic)] = raster;
                }
                return raster;
            }
        }

        /// <summary>A block raster of a size in cells in this face's style.</summary>
        VectorFont Raster(FontRaster kind, int size) {
            return Raster(kind, size, size, Bold, Italic);
        }

        /// <summary>True when a raster has this face's own letters; else it shows the upright or normal ones and the text
        /// needs a seal.</summary>
        internal bool Legible(PixelRaster raster) {
            if (Rows > 5 || raster == PixelRaster.Sixel) {
                return true;
            }
            return Raster(Kind(raster), Rows) != null;
        }

        /// <summary>The vector font's name of a block raster.</summary>
        static FontRaster Kind(PixelRaster raster) {
            return raster == PixelRaster.Half ? FontRaster.Half : raster == PixelRaster.Sextant ? FontRaster.Sextant : FontRaster.Quadrant;
        }

        /// <summary>The pixels of a rendered character in a kind of cells, in the nearest style that is legible there (this
        /// one, without italic, normal); null when the size has none.</summary>
        byte[][] Rendered(char c, FontRaster kind) {
            VectorFont raster = Raster(kind, Rows) ?? Raster(kind, Rows, Rows, Bold, false) ?? Raster(kind, Rows, Rows, false, false);
            if (raster == null) {
                return null;
            }
            byte[,] box = raster.Render(c);
            if (kind == FontRaster.Half && Rows >= 3 && Rows <= 5 && "aàáâãäå".IndexOf(c) >= 0) {
                SingleStoryA(box);
            }
            byte[][] pixels = new byte[box.GetLength(0)][];
            for (int y = 0; y < pixels.Length; y++) {
                pixels[y] = new byte[box.GetLength(1)];
                for (int x = 0; x < pixels[y].Length; x++) {
                    pixels[y][x] = box[y, x] != 0 ? (byte)FullLevel : (byte)0;
                }
            }
            return pixels;
        }

        /// <summary>The body of the letter a in half blocks of 3 to 5 rows, one column a cell, from the top of the x-height;
        /// the vector forms can hardly be told from the letter o there.</summary>
        static readonly string[] HalfA3 = { "##.", ".##", "#.#", ".##" };
        static readonly string[] HalfA4 = { "###.", ".###", "#..#", ".###" };
        static readonly string[] HalfA5 = { ".###.", "....#", ".####", "#...#", "#...#", ".####" };
        static readonly string[] HalfA5Italic = { "..###", "....#", ".###.", ".#.#.", "#..#.", ".###." };

        /// <summary>Replaces the rows below the accent of a half block a by the form that differs from o.</summary>
        void SingleStoryA(byte[,] box) {
            string[] form = Rows == 3 ? HalfA3 : Rows == 4 ? HalfA4 : Italic ? HalfA5Italic : HalfA5;
            for (int y = 2; y < box.GetLength(0); y++) {
                for (int x = 0; x < box.GetLength(1); x++) {
                    int cell = x * Rows / box.GetLength(1);
                    box[y, x] = y - 2 < form.Length && form[y - 2][cell] == '#' ? (byte)1 : (byte)0;
                }
            }
        }

        /// <summary>A rendered character as half block pixels of one column a cell (Pixels, Level). Size 2 has no half
        /// block letters: its quadrant ones.</summary>
        byte[][] Narrow(char c) {
            return Halved(Rendered(c, Raster(FontRaster.Half, Rows, Rows, false, false) != null ? FontRaster.Half : FontRaster.Quadrant));
        }

        /// <summary>Pixels of two columns a cell as one: set where either half of a cell is.</summary>
        static byte[][] Halved(byte[][] wide) {
            byte[][] pixels = new byte[wide.Length][];
            for (int y = 0; y < wide.Length; y++) {
                pixels[y] = new byte[wide[y].Length / 2];
                for (int x = 0; x < pixels[y].Length; x++) {
                    pixels[y][x] = Math.Max(wide[y][2 * x], wide[y][2 * x + 1]);
                }
            }
            return pixels;
        }

        /// <summary>The Sixel pixels of a vector letter in its box of Rows x Rows cells; null where the box is too small.</summary>
        byte[] SixelBox(char c, int cellW, int cellH) {
            VectorFont raster = Raster(FontRaster.Sixel, Rows * cellW, Rows * cellH, Bold, Italic);
            if (raster == null) {
                return null;
            }
            byte[,] box = raster.Render(c);
            int w = box.GetLength(1), h = box.GetLength(0);
            byte[] all = new byte[Rows * cellW * Rows * cellH];
            for (int y = 0; y < h && y < Rows * cellH; y++) {
                for (int x = 0; x < w && x < Rows * cellW; x++) {
                    all[y * Rows * cellW + x] = (byte)((box[y, x] * FullCoverage + raster.Levels / 2) / raster.Levels);
                }
            }
            return all;
        }

        /// <summary>True for box drawing, block and sextant characters: they must meet their neighbours. A sextant
        /// (U+1FB00 to U+1FB3B) is held under its low surrogate, the second half of its pair in a text.</summary>
        static bool Drawn(char c) {
            return c >= '\u2500' && c < '\u25A0' || Sextant(c);
        }

        /// <summary>True for the low surrogate of a sextant.</summary>
        static bool Sextant(char c) {
            return c >= '\uDF00' && c <= '\uDF3B';
        }

        /// <summary>The high surrogate of the sextants: it takes no columns, its low surrogate carries the character.</summary>
        const char SextantLead = '\uD83E';

        /// <summary>Glyph 0 of every font, the box that stands for a character the font lacks (U+FFFF is never a character).
        /// </summary>
        public const char Glyph0 = '\uFFFF';

        /// <summary>A text as the glyph tables see it: of a surrogate pair the low half stands for the whole code point, so
        /// that of a pair other than a sextant it becomes glyph 0; the length stays.</summary>
        internal static string Units(string text) {
            char[] units = null;
            for (int i = 1; i < text.Length; i++) {
                if (char.IsSurrogatePair(text[i - 1], text[i]) && !(text[i - 1] == SextantLead && Sextant(text[i]))) {
                    if (units == null) {
                        units = text.ToCharArray();
                    }
                    units[i] = Glyph0;
                }
            }
            return units == null ? text : new string(units);
        }

        /// <summary>The pixels of glyph 0: the outline of a box of w x h pixels, its last column and row left blank where
        /// there is room.</summary>
        static byte[][] Box(int h, int w) {
            int right = w > 2 ? w - 2 : w - 1, bottom = h > 5 ? h - 2 : h - 1;
            byte[][] pixels = new byte[h][];
            for (int y = 0; y < h; y++) {
                pixels[y] = new byte[w];
                for (int x = 0; x <= right && y <= bottom; x++) {
                    pixels[y][x] = x == 0 || x == right || y == 0 || y == bottom ? (byte)FullLevel : (byte)0;
                }
            }
            return pixels;
        }

        /// <summary>The face of a height in screen rows: 2 to 5 from drawn letters, 6 and more (as many cells wide as high)
        /// from the line face; null below 2 rows, which use the terminal's font.</summary>
        public static BigFont Get(int rows, bool bold, bool italic = false) {
            if (rows < 2) {
                return null;
            }
            if (rows > 5) {
                lock (_large) {
                    int key = rows * 4 + (bold ? 1 : 0) + (italic ? 2 : 0);
                    BigFont large;
                    if (!_large.TryGetValue(key, out large)) {
                        large = new BigFont(rows, bold, italic);
                        _large[key] = large;
                    }
                    return large;
                }
            }
            return Load()[(italic ? 8 : 0) + (rows - 2) * 2 + (bold ? 1 : 0)];
        }

        /// <summary>The largest face not taller than rows in which every word of the text fits the width; null when none does.</summary>
        public static BigFont Fit(string text, int rows, bool bold, int width, bool italic = false) {
            for (int r = rows; r >= 2; r--) {
                BigFont font = Get(r, bold, italic);
                string[] words = text.Split(' ', '\n');
                int i = 0;
                while (i < words.Length && font.Measure(words[i]) <= width) {
                    i++;
                }
                if (i == words.Length) {
                    return font;
                }
            }
            return null;
        }

        /// <summary>Reads the data once.</summary>
        static BigFont[] Load() {
            if (_all != null) {
                return _all;
            }
            BigFont[] all = new BigFont[16];
            for (int i = 0; i < 4; i++) {
                all[2 * i] = new BigFont(2 + i, false);
                all[2 * i + 1] = new BigFont(2 + i, true);
            }
            all[0]._taller = all[2];
            all[1]._taller = all[3];
            using (StreamReader reader = new StreamReader(UiData.Resource("big-fonts.txt"))) {
                BigFont font = null;
                Face face = null;                       // the block face of a section "... quadrant" or "... sextant"
                string line;
                while ((line = reader.ReadLine()) != null) {
                    if (line.Length == 0 || (font == null && line[0] == '#')) {
                        continue;
                    }
                    if (line[0] == '@') {
                        font = all[Index(line)];
                        face = line.EndsWith(" quadrant", StringComparison.Ordinal) ? font._quadData
                            : line.EndsWith(" sextant", StringComparison.Ordinal) ? font._sextData : null;
                        continue;
                    }
                    string[] parts = line.Split(' ');
                    int code = int.Parse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    char c = code > 0xFFFF ? char.ConvertFromUtf32(code)[1] : (char)code;
                    if (face != null) {
                        face.Lines[c] = line;
                        continue;
                    }
                    font._glyphs[c] = Steps(parts);
                    font._widths[c] = parts[1].Length;
                }
            }
            for (int i = 0; i < 8; i++) {
                all[8 + i] = new BigFont(all[i]);
            }
            _all = all;
            return all;
        }

        /// <summary>The face a section header "@ROWS normal|bold ..." names.</summary>
        static int Index(string header) {
            return (header[1] - '0' - 2) * 2 + (header.Contains(" bold") ? 1 : 0);
        }

        /// <summary>The pixel rows of a glyph line split at its blanks: grey steps 0 to FullLevel.</summary>
        static byte[][] Steps(string[] parts) {
            byte[][] pixels = new byte[parts.Length - 1][];
            for (int y = 0; y < pixels.Length; y++) {
                pixels[y] = new byte[parts[y + 1].Length];
                for (int x = 0; x < pixels[y].Length; x++) {
                    char p = parts[y + 1][x];
                    pixels[y][x] = (byte)(p == '.' ? 0 : p == '#' ? FullLevel : p <= '9' ? p - '0' : p - 'A' + 10);
                }
            }
            return pixels;
        }

        /// <summary>One face of block or Sixel pixels: its glyph lines as read, each decoded when first drawn.</summary>
        sealed class Face {
            /// <summary>The lines of the data file by character.</summary>
            public readonly Dictionary<char, string> Lines = new Dictionary<char, string>();
            readonly Dictionary<char, byte[][]> _pixels = new Dictionary<char, byte[][]>();
            readonly Face _others;                      // rendered faces: what the renderer lacks
            readonly BigFont _owner;
            readonly FontRaster _kind;
            readonly BigFont _liner;                    // 6 rows and more: the face that draws from lines
            readonly int _perCell;

            /// <summary>A face filled from the data file.</summary>
            public Face() {
            }

            /// <summary>A face drawn from the line face, per pixel rows a cell.</summary>
            public Face(BigFont liner, int perCell) {
                _liner = liner;
                _perCell = perCell;
            }

            /// <summary>The letters the renderer draws for a font in a kind of cells, over the others.</summary>
            public Face(Face others, BigFont owner, FontRaster kind) {
                _others = others;
                _owner = owner;
                _kind = kind;
            }

            /// <summary>The characters of the face.</summary>
            public ICollection<char> Keys {
                get {
                    if (_liner != null) {
                        return Vectors;
                    }
                    if (_owner == null) {
                        return Lines.Keys;
                    }
                    HashSet<char> all = new HashSet<char>(_others.Keys);
                    all.UnionWith(Vectors);
                    return all;
                }
            }

            /// <summary>True when the face has the character.</summary>
            public bool Has(char c) {
                return _liner != null ? _liner.Has(c) : _owner != null ? c == Glyph0 || Renders(c) || _others.Has(c) : Lines.ContainsKey(c);
            }

            /// <summary>The pixel rows of a character the face has.</summary>
            public byte[][] this[char c] {
                get {
                    byte[][] pixels;
                    if (!_pixels.TryGetValue(c, out pixels)) {
                        pixels = _liner != null ? _liner.Lines(c, _perCell, 2)
                            : _owner == null ? Steps(Lines[c].Split(' '))
                            : c == Glyph0 ? Box((_kind == FontRaster.Sextant ? 3 : 2) * _owner.Rows, 2 * _owner.Rows)
                            : Renders(c) ? _owner.Rendered(c, _kind) : _others[c];
                        _pixels[c] = pixels;
                    }
                    return pixels;
                }
            }
        }

        /// <summary>The characters the face of a raster holds, in code order (Sixel: those of the half block face); a sextant
        /// stands as its low surrogate.</summary>
        public char[] Characters(PixelRaster raster) {
            List<char> all;
            if (raster == PixelRaster.Quadrant) {
                all = new List<char>(_quads.Keys);
            } else if (raster == PixelRaster.Sextant) {
                all = new List<char>(_sexts.Keys);
            } else {
                // half blocks and Sixel: the letters the renderer draws besides those of the font's own glyphs
                HashSet<char> found = new HashSet<char>(Vectors);
                found.UnionWith((_upright ?? this)._glyphs.Keys);
                if (_taller != null) {
                    found.UnionWith(_taller._glyphs.Keys);
                }
                found.Remove(Glyph0);
                all = new List<char>(found);
                all.RemoveAll(delegate(char c) { return !Has(c); });
            }
            all.Sort();
            return all.ToArray();
        }

        /// <summary>A copy of a character's pixels as a raster shows it, row by row from the top: grey steps 0 to FullLevel.
        /// Half blocks have WidthOf x 2 Rows pixels, quadrants twice as many across, sextants also three rows a cell, Sixel
        /// cells of 10 x 20 pixels (FullCoverage is full). Null when the face lacks the character.</summary>
        public byte[][] Pixels(char c, PixelRaster raster) {
            if (raster == PixelRaster.Sixel) {
                if (!Has(c)) {
                    return null;
                }
                byte[][] sharp = new byte[Rows * 20][];
                for (int row = 0; row < Rows; row++) {
                    byte[] cover = Coverage(c.ToString(), row, 10, 20);
                    for (int y = 0; y < 20; y++) {
                        sharp[row * 20 + y] = new byte[cover.Length / 20];
                        Array.Copy(cover, y * sharp[row * 20 + y].Length, sharp[row * 20 + y], 0, sharp[row * 20 + y].Length);
                    }
                }
                return sharp;
            }
            byte[][] kept;
            if (raster == PixelRaster.Half) {
                kept = Has(c) ? Glyph(c) : null;
            } else {
                Face face = raster == PixelRaster.Sextant ? _sexts : _quads;
                kept = face.Has(c) ? face[c] : null;
            }
            if (kept == null) {
                return null;
            }
            byte[][] copy = new byte[kept.Length][];
            for (int y = 0; y < kept.Length; y++) {
                copy[y] = (byte[])kept[y].Clone();
            }
            return copy;
        }

        /// <summary>True for the 2 row faces: on the screen a letter is the terminal's own on the lower row, two columns
        /// wide, so that it fills its square of 2 x 2 cells; only box drawing and block characters are drawn. Their pixels
        /// (Pixels, Level) stay drawn letters, for pictures.</summary>
        public bool Spaced {
            get { return Rows == 2; }
        }

        /// <summary>True when the font has the character.</summary>
        public bool Has(char c) {
            if (c == Glyph0) {
                return true;
            }
            if (_lines) {
                return Renders(c) || Get(5, Bold, Italic).Has(c);
            }
            if (Renders(c)) {
                return true;
            }
            if (_upright != null) {
                return _upright.Has(c);
            }
            return _glyphs.ContainsKey(c) || (_taller != null && _taller.Has(c));
        }

        /// <summary>The pixel rows of a character; glyph 0 for one the font lacks.</summary>
        byte[][] Glyph(char c) {
            byte[][] pixels;
            if (_glyphs.TryGetValue(c, out pixels)) {
                return pixels;
            }
            if (c == Glyph0) {
                pixels = Box(2 * Rows, Rows);
                _glyphs[c] = pixels;
                _widths[c] = Rows;
                return pixels;
            }
            if (!Has(c)) {
                return Glyph(Glyph0);
            }
            if (_lines) {
                pixels = Lines(c, 2, 1);
                _glyphs[c] = pixels;
                _widths[c] = Rows;
                return pixels;
            }
            if (Renders(c)) {
                pixels = Narrow(c);
                _glyphs[c] = pixels;
                _widths[c] = Rows;
                return pixels;
            }
            if (_upright != null) {
                return _upright.Glyph(c);
            }
            return Shrunk(c);                           // only the 2 row face lacks glyphs it has
        }

        /// <summary>A 2 row glyph: two thirds of the 3 row one, each pixel the strongest of those it covers.</summary>
        byte[][] Shrunk(char c) {
            byte[][] tall = _taller.Glyph(c);
            int from = _taller.WidthOf(c), width = Math.Max(2, (from * 2 + 2) / 3);
            byte[][] pixels = new byte[2 * Rows][];
            for (int y = 0; y < pixels.Length; y++) {
                pixels[y] = new byte[width];
            }
            for (int y = 0; y < tall.Length; y++) {
                for (int x = 0; x < from; x++) {
                    int ty = y * pixels.Length / tall.Length, tx = x * (width - 1) / Math.Max(1, from - 1);
                    if (tall[y][x] >= SetLevel) {
                        pixels[ty][tx] = Math.Max(pixels[ty][tx], tall[y][x]);
                    }
                }
            }
            _glyphs[c] = pixels;
            _widths[c] = width;
            return pixels;
        }

        /// <summary>Columns a character takes, the blank column after it included.</summary>
        public int WidthOf(char c) {
            if (char.IsHighSurrogate(c)) {
                return 0;                       // the low half stands for the code point
            }
            if (!Has(c)) {
                c = Glyph0;
            }
            return Spaced && !Drawn(c) ? 2 : PixelWidth(c);
        }

        /// <summary>Columns the drawn glyph of a character takes in the font's pixels.</summary>
        int PixelWidth(char c) {
            if (char.IsHighSurrogate(c)) {
                return 0;
            }
            if (!Has(c)) {
                c = Glyph0;
            }
            if (Renders(c) && !_lines) {
                return Rows;
            }
            if (_upright != null) {
                return _upright.PixelWidth(c);
            }
            Glyph(c);
            return _widths[c];
        }

        /// <summary>The grey step of a full pixel.</summary>
        public const int FullLevel = 15;

        /// <summary>From this grey step on a pixel counts as set where no grey is shown.</summary>
        public const int SetLevel = 8;

        /// <summary>True when the pixel of the character is set; y runs from 0 to 2 * Rows - 1.</summary>
        public bool Pixel(char c, int x, int y) {
            return Level(c, x, y) >= SetLevel;
        }

        /// <summary>The grey step of a pixel as the font holds it, 0 (empty) to FullLevel.</summary>
        public int Level(char c, int x, int y) {
            byte[][] pixels = Glyph(c);
            return y >= 0 && y < pixels.Length && x >= 0 && x < pixels[y].Length ? pixels[y][x] : 0;
        }

        /// <summary>One screen row of a text as quadrant blocks, from the font's quadrant face; row runs from 0 to
        /// Rows - 1.</summary>
        public string QuadrantRow(string text, int row) {
            text = Units(text);
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                line.Append(Cells(text[i], true)[row]);
            }
            return line.ToString();
        }

        /// <summary>True when a face of 2 or 3 rows has a formed letter for a character in a raster: sextants of 2 rows,
        /// quadrants of 2 rows, half blocks of 2 and 3 rows.</summary>
        public bool Shaped(char c, PixelRaster raster = PixelRaster.Sextant) {
            Face face = FormedFace(raster);
            return face != null && !Drawn(c) && Renders(c);
        }

        /// <summary>The face the formed letters of this size come from in a raster (null: none).</summary>
        Face FormedFace(PixelRaster raster) {
            if (raster == PixelRaster.Half) {
                return Rows == 3 ? _halves : null;      // 2 rows have no half block letters
            }
            if (Rows != 2) {
                return null;
            }
            return raster == PixelRaster.Sextant ? _sexts : raster == PixelRaster.Quadrant ? _quads : null;
        }

        /// <summary>One screen row of a text of 2 or 3 rows in a raster as code points: formed letters where the face has
        /// them, else the spaced letters.</summary>
        public int[] ShapedRow(string text, int row, PixelRaster raster = PixelRaster.Sextant) {
            text = Units(text);
            int[] line = new int[Measure(text)];
            int at = 0;
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                int width = WidthOf(c);
                if (Shaped(c, raster)) {
                    byte[][] face = FormedFace(raster)[c];
                    for (int x = 0; x < width; x++) {
                        if (raster == PixelRaster.Sextant) {
                            line[at + x] = BlockCells.Sextant(Pattern(face, x, row, 3));
                        } else if (raster == PixelRaster.Quadrant) {
                            line[at + x] = BlockCells.Quadrant(Pattern(face, x, row, 2));
                        } else {
                            line[at + x] = BlockCells.Quadrant(Pattern(face, x, row, 2));    // half blocks too: ▌ and ▐
                        }
                    }
                } else if (Drawn(c) && raster == PixelRaster.Sextant && _sexts.Has(c)) {
                    for (int x = 0; x < width; x++) {
                        line[at + x] = BlockCells.Sextant(Pattern(_sexts[c], x, row, 3));
                    }
                } else {
                    string cells = Cells(c, raster != PixelRaster.Half)[row];
                    for (int x = 0; x < width; x++) {
                        line[at + x] = cells[x];
                    }
                }
                at += width;
            }
            return line;
        }

        /// <summary>True when the sextant face has every character of a text.</summary>
        public bool HasSextants(string text) {
            text = Units(text);
            for (int i = 0; i < text.Length; i++) {
                if (!char.IsHighSurrogate(text[i]) && (Spaced && !Drawn(text[i]) || !_sexts.Has(text[i]))) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>One screen row of a text as sextant code points, from the font's sextant face (HasSextants).</summary>
        public int[] SextantRow(string text, int row) {
            text = Units(text);
            int[] line = new int[Measure(text)];
            int at = 0;
            for (int i = 0; i < text.Length; i++) {
                int width = WidthOf(text[i]);
                for (int x = 0; x < width; x++, at++) {
                    line[at] = BlockCells.Sextant(Pattern(_sexts[text[i]], x, row, 3));
                }
            }
            return line;
        }

        /// <summary>The set pixels of one cell of a face with per pixel rows a cell: bit 2 * row + column.</summary>
        static int Pattern(byte[][] face, int x, int row, int per) {
            int pattern = 0;
            for (int y = 0; y < per; y++) {
                for (int k = 0; k < 2; k++) {
                    if (face[per * row + y][2 * x + k] >= SetLevel) {
                        pattern |= 1 << (2 * y + k);
                    }
                }
            }
            return pattern;
        }

        /// <summary>The grey steps of one cell of a character in a block raster, row by row of pixels (2 for half blocks,
        /// 4 for quadrants, 6 for sextants); false where the cell shows a terminal letter instead.</summary>
        internal bool CellLevels(char c, int x, int row, PixelRaster raster, int[] levels, bool shaped = false) {
            if (shaped && raster != PixelRaster.Sextant && Shaped(c, raster)) {
                return false;                       // the half and quadrant letters are black and white
            }
            if (Spaced && !Drawn(c)) {
                if (!shaped || !Shaped(c)) {
                    return false;
                }
                byte[][] formed = _sexts[c];
                for (int k = 0; k < 6; k++) {
                    levels[k] = formed[3 * row + k / 2][2 * x + k % 2];
                }
                return true;
            }
            if (raster == PixelRaster.Half) {
                levels[0] = Level(c, x, 2 * row);
                levels[1] = Level(c, x, 2 * row + 1);
                return true;
            }
            int per = raster == PixelRaster.Sextant ? 3 : 2;
            Face kept = per == 3 ? _sexts : _quads;
            if (!kept.Has(c)) {
                return false;
            }
            byte[][] face = kept[c];
            for (int k = 0; k < 2 * per; k++) {
                levels[k] = face[per * row + k / 2][2 * x + k % 2];
            }
            return true;
        }

        /// <summary>The block characters of a character, row by row; each is drawn once and kept.</summary>
        string[] Cells(char c, bool quadrants) {
            Dictionary<char, string[]> kept = quadrants ? _quadrantCells : _halfCells;
            string[] rows;
            if (kept.TryGetValue(c, out rows)) {
                return rows;
            }
            rows = new string[Rows];
            int width = WidthOf(c);
            char[] line = new char[width];
            for (int row = 0; row < Rows; row++) {
                for (int x = 0; x < width; x++) {
                    if (Spaced && !Drawn(c)) {            // the terminal's letter, on the lower row
                        line[x] = row == Rows - 1 && x == 0 ? (char.IsSurrogate(c) || c == Glyph0 ? '\uFFFD' : c) : ' ';
                    } else if (!quadrants && Renders(c) && !_lines && Raster(FontRaster.Half, Rows, Rows, false, false) != null) {
                        line[x] = BlockCells.Quadrant(Pattern(_halves[c], x, row, 2));
                    } else if (quadrants) {
                        line[x] = BlockCells.Quadrant(Pattern(_quads[_quads.Has(c) ? c : Glyph0], x, row, 2));
                    } else {
                        bool upper = Pixel(c, x, 2 * row);
                        bool lower = Pixel(c, x, 2 * row + 1);
                        line[x] = upper ? (lower ? '█' : '▀') : (lower ? '▄' : ' ');
                    }
                }
                rows[row] = new string(line);
            }
            kept[c] = rows;
            return rows;
        }

        /// <summary>The coverage of a Sixel pixel inside a glyph (Coverage).</summary>
        public const int FullCoverage = SharpFont.Full;

        /// <summary>
        /// The Sixel pixels of one screen row of a text in cells of cellW x cellH pixels, row by row of pixels: each is 0
        /// (background) to FullCoverage (text colour). The text takes the cells its block characters take; each word is
        /// set from Liberation Sans letters with the same gap between them. ASCII and the German letters of 3 to 5 rows are
        /// their sextant pixels, box drawing and blocks their quadrant ones (sextants their sextant ones), edge to edge; any other character without a letter is its block character with round strokes. Each word is computed once and kept.
        /// </summary>
        public byte[] Coverage(string text, int row, int cellW, int cellH) {
            text = Units(text);
            if (_lines || !(text.Length == 1 && !LineFont.Has(text[0]) && !Renders(text[0]))) {
                return LineCoverage(text, row, cellW, cellH);
            }
            int width = 0;
            for (int i = 0; i < text.Length; i++) {
                width += text[i] == SextantLead ? 0 : PixelWidth(text[i]) * cellW;
            }
            byte[] pixels = new byte[width * cellH];
            SharpFont letters = SharpFont.Get(Rows, Bold, Italic);
            int left = 0;
            for (int i = 0; i < text.Length;) {
                int end = i + 1;
                if (Sharp(letters, text[i])) {
                    while (end < text.Length && Sharp(letters, text[end])) {
                        end++;
                    }
                }
                string word = text.Substring(i, end - i);
                int wide = 0;
                for (int k = 0; k < word.Length; k++) {
                    wide += word[k] == SextantLead ? 0 : PixelWidth(word[k]) * cellW;
                }
                if (wide == 0) {
                    i = end;
                    continue;
                }
                byte[] all = Word(letters, word, cellW, cellH);
                for (int y = 0; y < cellH; y++) {
                    Array.Copy(all, (row * cellH + y) * wide, pixels, y * width + left, wide);
                }
                left += wide;
                i = end;
            }
            return pixels;
        }

        /// <summary>Coverage from the line face: each letter its own box, drawn hinted with a pen of 1.5 (bold 2.25) pixels
        /// per row of the size in cells of 10 pixels, grey at the edges. What the line face lacks comes from the pictures of
        /// the drawn faces.</summary>
        byte[] LineCoverage(string text, int row, int cellW, int cellH) {
            int width = 0;
            for (int i = 0; i < text.Length; i++) {
                width += WidthOf(text[i]) * cellW;
            }
            byte[] pixels = new byte[width * cellH];
            int left = 0;
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                int wide = WidthOf(c) * cellW;
                if (wide == 0) {
                    continue;
                }
                byte[] all;
                if (Renders(c)) {
                    (string, int, int) drawn = (c.ToString() + "\0", cellW, cellH);
                    if (!_coverage.TryGetValue(drawn, out all)) {
                        // cells too small for the style: the line face
                        all = SixelBox(c, cellW, cellH) ?? LineBox(LineFont.Has(c) ? c : Glyph0, wide, Rows * cellH);
                        _coverage[drawn] = all;
                    }
                    for (int y = 0; y < cellH; y++) {
                        Array.Copy(all, (row * cellH + y) * wide, pixels, y * width + left, wide);
                    }
                    left += wide;
                    continue;
                }
                if (!_lines && !LineFont.Has(c) && Has(c)) {
                    all = Coverage(c.ToString(), row, cellW, cellH);     // boxes and blocks stay as they are
                    for (int y = 0; y < cellH; y++) {
                        Array.Copy(all, y * wide, pixels, y * width + left, wide);
                    }
                    left += wide;
                    continue;
                }
                (string, int, int) key = (c.ToString() + "\0", cellW, cellH);
                if (!_coverage.TryGetValue(key, out all)) {
                    all = LineFont.Has(c) || !Has(c) ? LineBox(Has(c) ? c : Glyph0, wide, Rows * cellH) : Enlarged(c, wide, cellW, cellH);
                    _coverage[key] = all;
                }
                for (int y = 0; y < cellH; y++) {
                    Array.Copy(all, (row * cellH + y) * wide, pixels, y * width + left, wide);
                }
                left += wide;
            }
            return pixels;
        }

        /// <summary>A sign the line face lacks in Sixel pixels: the one of 5 rows made larger.</summary>
        byte[] Enlarged(char c, int wide, int cellW, int cellH) {
            BigFont five = Get(5, Bold, Italic);
            int fw = five.WidthOf(c) * cellW, fh = 5 * cellH, h = Rows * cellH;
            byte[] small = new byte[fw * fh];
            for (int r = 0; r < 5; r++) {
                Array.Copy(five.Coverage(c.ToString(), r, cellW, cellH), 0, small, r * cellH * fw, fw * cellH);
            }
            byte[] all = new byte[wide * h];
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < wide; x++) {
                    all[y * wide + x] = small[y * fh / h * fw + x * fw / wide];
                }
            }
            return all;
        }

        /// <summary>The Sixel pixels of one letter of the line face in a box of w x h pixels.</summary>
        byte[] LineBox(char c, int w, int h) {
            byte[] all = LineFont.Cover(c, Rows, w, h, Bold, Italic);
            for (int i = 0; i < all.Length; i++) {
                all[i] = (byte)((all[i] * FullCoverage + LineFont.Steps / 2) / LineFont.Steps);
            }
            return all;
        }

        /// <summary>True when the faces of 3 to 5 rows hold a character as a cell grid of its own (ASCII and the German
        /// letters, taken from the t32 bitmap fonts): Sixel draws its sextant pixels as sharp rectangles.</summary>
        bool Crisp(char c) {
            return Rows >= 3 && (c >= '!' && c <= '~' || "\u00C4\u00D6\u00DC\u00E4\u00F6\u00FC\u00DF".IndexOf(c) >= 0);
        }

        /// <summary>True when a character is set from a large letter as part of a word (box drawing stays blocks: it must
        /// meet).</summary>
        bool Sharp(SharpFont letters, char c) {
            return c != ' ' && (c < '\u2500' || c >= '\u25A0') && !Crisp(c) && letters.Has(c);
        }

        /// <summary>The pixels of a whole word (or of one other character), all its rows.</summary>
        byte[] Word(SharpFont letters, string word, int cellW, int cellH) {
            (string, int, int) key = (word, cellW, cellH);
            byte[] all;
            if (_coverage.TryGetValue(key, out all)) {
                return all;
            }
            int w = 0, h = Rows * cellH;
            for (int i = 0; i < word.Length; i++) {
                w += word[i] == SextantLead ? 0 : PixelWidth(word[i]) * cellW;
            }
            if (Sharp(letters, word[0])) {
                all = letters.Draw(word, w, h, cellW, cellH);
            } else if (Crisp(word[0]) || Drawn(word[0]) && Has(word[0])) {
                byte[][] face = Drawn(word[0]) && !Sextant(word[0]) && _quads.Has(word[0]) ? _quads[word[0]] : _sexts[word[0]];
                all = new byte[w * h];
                for (int py = 0; py < h; py++) {
                    byte[] line = face[py * face.Length / h];
                    for (int px = 0; px < w; px++) {
                        int level = line[px * line.Length / w];  // shades keep their grey
                        all[py * w + px] = (byte)(Crisp(word[0]) ? (level >= SetLevel ? FullCoverage : 0)
                            : level * FullCoverage / FullLevel);
                    }
                }
            } else {
                char c = Has(word[0]) ? word[0] : Glyph0;
                all = new byte[w * h];
                for (int py = 0; py < h; py++) {
                    double y = 2 * (py + 0.5) / cellH - 0.5;                    // two font pixels per cell row
                    for (int px = 0; px < w; px++) {
                        double cover = Cover(c, (px + 0.5) / cellW - 0.5, y);   // one font pixel per column
                        all[py * w + px] = (byte)Math.Round(Math.Max(0, Math.Min(1, (cover - 0.5) * 3 + 0.5)) * FullCoverage);
                    }
                }
            }
            _coverage[key] = all;
            return all;
        }

        /// <summary>How much of the glyph lies at a point between pixel centres (bilinear, 0 to 1).</summary>
        double Cover(char c, double x, double y) {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            double top = (Pixel(c, x0, y0) ? 1 - fx : 0) + (Pixel(c, x0 + 1, y0) ? fx : 0);
            double bottom = (Pixel(c, x0, y0 + 1) ? 1 - fx : 0) + (Pixel(c, x0 + 1, y0 + 1) ? fx : 0);
            return top * (1 - fy) + bottom * fy;
        }

        /// <summary>One screen row of a text as half blocks; row runs from 0 to Rows - 1.</summary>
        public string Row(string text, int row) {
            text = Units(text);
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                line.Append(Cells(text[i], false)[row]);
            }
            return line.ToString();
        }

        /// <summary>Columns a text takes on one line.</summary>
        public int Measure(string text) {
            text = Units(text);
            int width = 0;
            for (int i = 0; i < text.Length; i++) {
                width += WidthOf(text[i]);
            }
            return width;
        }

        /// <summary>Where the lines of a text start when it wraps at blanks and line breaks to a width in columns.</summary>
        public List<int> Wrap(string text, int width) {
            List<int> starts = new List<int>();
            starts.Add(0);
            text = Units(text);
            int used = 0;
            int blank = -1;                             // the last blank of the line being filled
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\n') {
                    starts.Add(i + 1);
                    used = 0;
                    blank = -1;
                    continue;
                }
                int w = WidthOf(text[i]);
                if (text[i] == ' ') {
                    blank = i;
                } else if (used + w > width && i > starts[starts.Count - 1]) {
                    int start = blank >= 0 ? blank + 1 : i;
                    if (char.IsLowSurrogate(text[start]) && start > 0) {
                        start--;                        // never between the halves of a pair
                    }
                    starts.Add(start);
                    used = 0;
                    blank = -1;
                    i = start - 1;                      // measure the new line from its start
                    continue;
                }
                used += w;
            }
            return starts;
        }
    }
}
