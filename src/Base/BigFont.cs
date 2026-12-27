// The big block fonts: text 3, 4 and 5 screen rows high. A font pixel is one half cell wide and high; it is shown with
// half blocks, quadrant blocks, sextants or Sixel pixels (PixelRaster), each a face of its own. The glyphs are in src/Base/Resources/big-fonts.txt and src/Base/Faces/big-faces.txt, built
// into the library. Text 2 rows high has no block font of its own: Sixel draws it from the large letters in the
// cells of the 3 row font made narrower; without Sixel each character is the terminal's, spread over those cells.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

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

    /// <summary>A big font of 2 to 5 screen rows, normal or bold, with proportional widths.</summary>
    public sealed class BigFont {
        /// <summary>Screen rows of a line of text.</summary>
        public readonly int Rows;
        /// <summary>The bold face.</summary>
        public readonly bool Bold;
        readonly Dictionary<char, byte[][]> _glyphs;   // pixel rows from the top, a grey step 0 to 15 per column
        readonly Dictionary<char, int> _widths;
        readonly Face _quads = new Face();             // quadrant face: 2 x 2 pixels a cell
        readonly Face _sexts = new Face();             // sextant face: 2 x 3 pixels a cell
        readonly Face _sixels = new Face();            // Sixel face: 4 x 8 pixels a cell
        // what each size keeps in every kind of pixels, filled as characters are drawn
        readonly Dictionary<char, string[]> _halfCells = new Dictionary<char, string[]>();
        readonly Dictionary<char, string[]> _quadrantCells = new Dictionary<char, string[]>();
        BigFont _taller;                                // 2 rows only: the 3 row face its cells come from
        static BigFont[] _all;                          // 2 normal, 2 bold, 3 normal, ... 5 bold

        /// <summary>An empty face.</summary>
        BigFont(int rows, bool bold) {
            Rows = rows;
            Bold = bold;
            _glyphs = new Dictionary<char, byte[][]>();
            _widths = new Dictionary<char, int>();
        }

        /// <summary>The face of a height in screen rows (2 to 5); null for other heights, which use the terminal's font.</summary>
        public static BigFont Get(int rows, bool bold) {
            if (rows < 2 || rows > 5) {
                return null;
            }
            return Load()[(rows - 2) * 2 + (bold ? 1 : 0)];
        }

        /// <summary>The largest face not taller than rows in which every word of the text fits the width; null when none does.</summary>
        public static BigFont Fit(string text, int rows, bool bold, int width) {
            for (int r = Math.Min(rows, 5); r >= 2; r--) {
                BigFont font = Get(r, bold);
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
            BigFont[] all = new BigFont[8];
            for (int i = 0; i < 4; i++) {
                all[2 * i] = new BigFont(2 + i, false);
                all[2 * i + 1] = new BigFont(2 + i, true);
            }
            all[0]._taller = all[2];
            all[1]._taller = all[3];
            using (StreamReader reader = new StreamReader(UiData.Resource("big-fonts.txt"))) {
                BigFont font = null;
                string line;
                while ((line = reader.ReadLine()) != null) {
                    if (line.Length == 0 || (font == null && line[0] == '#')) {
                        continue;
                    }
                    if (line[0] == '@') {
                        font = all[Index(line)];
                        continue;
                    }
                    string[] parts = line.Split(' ');
                    char c = (char)int.Parse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    font._glyphs[c] = Steps(parts);
                    font._widths[c] = parts[1].Length;
                }
            }
            using (StreamReader reader = new StreamReader(new GZipStream(UiData.Resource("big-faces.txt.gz"), CompressionMode.Decompress))) {
                Face face = null;
                string line;
                while ((line = reader.ReadLine()) != null) {
                    if (line.Length == 0 || (face == null && line[0] == '#')) {
                        continue;
                    }
                    if (line[0] == '@') {
                        BigFont font = all[Index(line)];
                        face = line.EndsWith(" quadrant", StringComparison.Ordinal) ? font._quads
                            : line.EndsWith(" sextant", StringComparison.Ordinal) ? font._sexts : font._sixels;
                        continue;
                    }
                    face.Lines[(char)int.Parse(line.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = line;
                }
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

            /// <summary>True when the face has the character.</summary>
            public bool Has(char c) {
                return Lines.ContainsKey(c);
            }

            /// <summary>The pixel rows of a character the face has.</summary>
            public byte[][] this[char c] {
                get {
                    byte[][] pixels;
                    if (!_pixels.TryGetValue(c, out pixels)) {
                        pixels = Steps(Lines[c].Split(' '));
                        _pixels[c] = pixels;
                    }
                    return pixels;
                }
            }
        }

        /// <summary>True when the font has the character.</summary>
        public bool Has(char c) {
            return _glyphs.ContainsKey(c) || (_taller != null && _taller.Has(c));
        }

        /// <summary>The pixel rows of a character; '?' for one the font lacks.</summary>
        byte[][] Glyph(char c) {
            byte[][] pixels;
            if (_glyphs.TryGetValue(c, out pixels)) {
                return pixels;
            }
            if (!Has(c)) {
                return Glyph('?');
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
            if (!Has(c)) {
                c = '?';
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
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                line.Append(Cells(text[i], true)[row]);
            }
            return line.ToString();
        }

        /// <summary>True when the sextant face has every character of a text.</summary>
        public bool HasSextants(string text) {
            for (int i = 0; i < text.Length; i++) {
                if (!_sexts.Has(text[i])) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>One screen row of a text as sextant code points, from the font's sextant face (HasSextants).</summary>
        public int[] SextantRow(string text, int row) {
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
        internal bool CellLevels(char c, int x, int row, PixelRaster raster, int[] levels) {
            if (_taller != null && !_glyphs.ContainsKey(c)) {
                return false;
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
                    if (_taller != null && !_glyphs.ContainsKey(c)) {      // the terminal's letter, on the lower row
                        line[x] = row == Rows - 1 && x == (width - 2) / 2 ? c : ' ';
                    } else if (quadrants) {
                        line[x] = BlockCells.Quadrant(Pattern(_quads[_quads.Has(c) ? c : '?'], x, row, 2));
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
        public const int FullCoverage = FullLevel;

        /// <summary>
        /// The Sixel pixels of one screen row of a text in cells of cellW x cellH pixels, row by row of pixels: each is 0
        /// (background) to FullCoverage (text colour). The text takes the cells its block characters take; the Sixel face of
        /// every character is scaled to them.
        /// </summary>
        public byte[] Coverage(string text, int row, int cellW, int cellH) {
            int width = Measure(text) * cellW;
            byte[] pixels = new byte[width * cellH];
            int left = 0;
            for (int i = 0; i < text.Length; i++) {
                int wide = WidthOf(text[i]) * cellW;
                byte[][] face = SixelGlyph(text[i]);
                double stepX = (double)face[0].Length / wide, stepY = (double)face.Length / (Rows * cellH);
                for (int y = 0; y < cellH; y++) {
                    double sy = (row * cellH + y + 0.5) * stepY - 0.5;
                    for (int x = 0; x < wide; x++) {
                        pixels[y * width + left + x] = Between(face, (x + 0.5) * stepX - 0.5, sy);
                    }
                }
                left += wide;
            }
            return pixels;
        }

        /// <summary>The Sixel face of a character; a 2 row face takes what it lacks from the 3 row one.</summary>
        byte[][] SixelGlyph(char c) {
            if (_sixels.Has(c)) {
                return _sixels[c];
            }
            if (_taller != null && _taller.Has(c)) {
                return _taller.SixelGlyph(c);
            }
            return SixelGlyph('?');
        }

        /// <summary>The grey step at a point between the centres of a face's pixels (bilinear).</summary>
        static byte Between(byte[][] face, double x, double y) {
            int x0 = Math.Clamp((int)Math.Floor(x), 0, face[0].Length - 1), y0 = Math.Clamp((int)Math.Floor(y), 0, face.Length - 1);
            int x1 = Math.Min(x0 + 1, face[0].Length - 1), y1 = Math.Min(y0 + 1, face.Length - 1);
            double fx = Math.Clamp(x - x0, 0, 1), fy = Math.Clamp(y - y0, 0, 1);
            double top = face[y0][x0] * (1 - fx) + face[y0][x1] * fx;
            double bottom = face[y1][x0] * (1 - fx) + face[y1][x1] * fx;
            return (byte)Math.Round(top * (1 - fy) + bottom * fy);
        }

        /// <summary>One screen row of a text as half blocks; row runs from 0 to Rows - 1.</summary>
        public string Row(string text, int row) {
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                line.Append(Cells(text[i], false)[row]);
            }
            return line.ToString();
        }

        /// <summary>Columns a text takes on one line.</summary>
        public int Measure(string text) {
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
