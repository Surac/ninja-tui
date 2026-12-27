// The big block fonts: text 3, 4 and 5 screen rows high. A font pixel is one half cell wide and high; it is shown with
// half blocks, quadrant blocks or Sixel pixels (BigPixels). The glyphs are in src/Base/Resources/big-fonts.txt, built
// into the library. Text 2 rows high has no block font of its own: Sixel draws it from the large letters in the
// cells of the 3 row font made narrower; without Sixel each character is the terminal's, spread over those cells.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>What big text is drawn with. Every kind takes the same cells.</summary>
    public enum BigPixels {
        /// <summary>The screen's choice (Screen.DefaultBigPixels).</summary>
        Default,
        /// <summary>Half blocks: the font's pixels as they are, on every terminal.</summary>
        Half,
        /// <summary>Quadrant blocks: the steps of slanted and round strokes are cut in half.</summary>
        Quadrant,
        /// <summary>Sixel graphics: real pixels with round strokes; quadrant blocks where the terminal has no Sixel or a
        /// menu or dialog lies over the screen.</summary>
        Sixel
    }

    /// <summary>A big font of 2 to 5 screen rows, normal or bold, with proportional widths.</summary>
    public sealed class BigFont {
        /// <summary>Screen rows of a line of text.</summary>
        public readonly int Rows;
        /// <summary>The bold face.</summary>
        public readonly bool Bold;
        readonly Dictionary<char, uint[]> _glyphs;     // pixel rows from the top, bit 0 = left column
        readonly Dictionary<char, int> _widths;
        // what each size keeps in every kind of pixels, filled as characters are drawn
        readonly Dictionary<char, string[]> _halfCells = new Dictionary<char, string[]>();
        readonly Dictionary<char, string[]> _quadrantCells = new Dictionary<char, string[]>();
        readonly Dictionary<(string, int, int), byte[]> _coverage = new Dictionary<(string, int, int), byte[]>();
        readonly BigFont _plain;                        // bold only: where a glyph the bold face lacks comes from
        BigFont _taller;                                // 2 rows only: the 3 row face its cells come from
        static BigFont[] _all;                          // 2 normal, 2 bold, 3 normal, ... 5 bold

        /// <summary>An empty face.</summary>
        BigFont(int rows, bool bold, BigFont plain) {
            Rows = rows;
            Bold = bold;
            _plain = plain;
            _glyphs = new Dictionary<char, uint[]>();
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
            all[0] = new BigFont(2, false, null);
            all[1] = new BigFont(2, true, null);
            for (int i = 1; i < 4; i++) {
                all[2 * i] = new BigFont(2 + i, false, null);
                all[2 * i + 1] = new BigFont(2 + i, true, all[2 * i]);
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
                        int rows = line[1] - '0';
                        font = all[(rows - 2) * 2 + (line.EndsWith("bold", StringComparison.Ordinal) ? 1 : 0)];
                        continue;
                    }
                    string[] parts = line.Split(' ');
                    char c = (char)int.Parse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    uint[] pixels = new uint[parts.Length - 1];
                    for (int y = 0; y < pixels.Length; y++) {
                        for (int x = 0; x < parts[y + 1].Length; x++) {
                            if (parts[y + 1][x] == '#') {
                                pixels[y] |= 1u << x;
                            }
                        }
                    }
                    font._glyphs[c] = pixels;
                    font._widths[c] = parts[1].Length;
                }
            }
            _all = all;
            return all;
        }

        /// <summary>True when the font has the character.</summary>
        public bool Has(char c) {
            return _glyphs.ContainsKey(c) || (_plain != null && _plain.Has(c)) || (_taller != null && _taller.Has(c));
        }

        /// <summary>The pixel rows of a character; '?' for one the font lacks.</summary>
        uint[] Glyph(char c) {
            uint[] pixels;
            if (_glyphs.TryGetValue(c, out pixels)) {
                return pixels;
            }
            if (!Has(c)) {
                return Glyph('?');
            }
            if (_taller != null) {
                return Shrunk(c);
            }
            uint[] plain = _plain.Glyph(c);             // bold: the normal glyph, doubled one pixel to the right
            pixels = new uint[plain.Length];
            for (int y = 0; y < plain.Length; y++) {
                pixels[y] = plain[y] | (plain[y] << 1);
            }
            _glyphs[c] = pixels;
            _widths[c] = _plain.WidthOf(c) + 1;
            return pixels;
        }

        /// <summary>A 2 row glyph: two thirds of the 3 row one, a pixel set where one of those it covers is.</summary>
        uint[] Shrunk(char c) {
            uint[] tall = _taller.Glyph(c);
            int from = _taller.WidthOf(c), width = Math.Max(2, (from * 2 + 2) / 3);
            uint[] pixels = new uint[2 * Rows];
            for (int y = 0; y < tall.Length; y++) {
                for (int x = 0; x < from && x < 32; x++) {
                    if ((tall[y] & (1u << x)) != 0) {
                        pixels[y * pixels.Length / tall.Length] |= 1u << (x * (width - 1) / Math.Max(1, from - 1));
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

        /// <summary>True when the pixel of the character is set; y runs from 0 to 2 * Rows - 1.</summary>
        public bool Pixel(char c, int x, int y) {
            uint[] pixels = Glyph(c);
            return x >= 0 && x < 32 && y >= 0 && y < pixels.Length && (pixels[y] & (1u << x)) != 0;
        }

        /// <summary>
        /// 2 for a set pixel, 1 for a pixel in the step of a slanted or round stroke (two set neighbours, the one between
        /// them unset), else 0. The blank column after the character stays empty.
        /// </summary>
        public int Level(char c, int x, int y) {
            if (Pixel(c, x, y)) {
                return 2;
            }
            if (x < 0 || x >= WidthOf(c) - 1) {
                return 0;
            }
            for (int dx = -1; dx <= 1; dx += 2) {
                for (int dy = -1; dy <= 1; dy += 2) {
                    if (Pixel(c, x + dx, y) && Pixel(c, x, y + dy) && !Pixel(c, x + dx, y + dy)) {
                        return 1;
                    }
                }
            }
            return 0;
        }

        /// <summary>One screen row of a text as quadrant blocks: where a slanted or round stroke steps, the half of the empty
        /// pixel beside the stroke is filled; row runs from 0 to Rows - 1.</summary>
        public string QuadrantRow(string text, int row) {
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                line.Append(Cells(text[i], true)[row]);
            }
            return line.ToString();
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
                    if (_taller != null) {                  // the terminal's letter, on the lower row
                        line[x] = row == Rows - 1 && x == (width - 2) / 2 ? c : ' ';
                    } else if (quadrants) {
                        line[x] = BlockCells.Quadrant(Halves(c, x, 2 * row) | (Halves(c, x, 2 * row + 1) << 2));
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
        /// set from large Heros letters with the same gap between them. A character without such a letter is its block
        /// character with round strokes. Each word is computed once and kept.
        /// </summary>
        public byte[] Coverage(string text, int row, int cellW, int cellH) {
            int width = Measure(text) * cellW;
            byte[] pixels = new byte[width * cellH];
            SharpFont letters = SharpFont.Get(Bold);
            int left = 0;
            for (int i = 0; i < text.Length;) {
                int end = i + 1;
                if (Sharp(letters, text[i])) {
                    while (end < text.Length && Sharp(letters, text[end])) {
                        end++;
                    }
                }
                string word = text.Substring(i, end - i);
                int wide = Measure(word) * cellW;
                byte[] all = Word(letters, word, cellW, cellH);
                for (int y = 0; y < cellH; y++) {
                    Array.Copy(all, (row * cellH + y) * wide, pixels, y * width + left, wide);
                }
                left += wide;
                i = end;
            }
            return pixels;
        }

        /// <summary>True when a character is set from a large letter as part of a word (box drawing stays blocks: it must
        /// meet).</summary>
        static bool Sharp(SharpFont letters, char c) {
            return c != ' ' && (c < '\u2500' || c >= '\u25A0') && letters.Has(c);
        }

        /// <summary>The pixels of a whole word (or of one other character), all its rows.</summary>
        byte[] Word(SharpFont letters, string word, int cellW, int cellH) {
            (string, int, int) key = (word, cellW, cellH);
            byte[] all;
            if (_coverage.TryGetValue(key, out all)) {
                return all;
            }
            int w = Measure(word) * cellW, h = Rows * cellH;
            if (Sharp(letters, word[0])) {
                // the baseline and the capitals of the block font
                double baseline = (2 * Rows - (Rows == 5 ? 2 : 1)) * cellH / 2.0;
                int top = 0;
                while (top < 2 * Rows - 1 && !LitRow('H', top)) {
                    top++;
                }
                double cap = baseline - top * cellH / 2.0;
                all = letters.Draw(word, w, h, baseline, 0.92 * cap, 0.5 * cellW);
            } else {
                char c = Has(word[0]) ? word[0] : '?';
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

        /// <summary>True when a pixel row of a character has a set pixel.</summary>
        bool LitRow(char c, int y) {
            for (int x = 0; x < WidthOf(c); x++) {
                if (Pixel(c, x, y)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>How much of the glyph lies at a point between pixel centres (bilinear, 0 to 1).</summary>
        double Cover(char c, double x, double y) {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            double top = (Pixel(c, x0, y0) ? 1 - fx : 0) + (Pixel(c, x0 + 1, y0) ? fx : 0);
            double bottom = (Pixel(c, x0, y0 + 1) ? 1 - fx : 0) + (Pixel(c, x0 + 1, y0 + 1) ? fx : 0);
            return top * (1 - fy) + bottom * fy;
        }

        /// <summary>The two halves of a font pixel as bits (1 left, 2 right): both of a set pixel; of one in the step of a
        /// slanted or round stroke the half beside the stroke.</summary>
        int Halves(char c, int x, int y) {
            int level = Level(c, x, y);
            if (level == 2) {
                return 3;
            }
            if (level == 0) {
                return 0;
            }
            int halves = 0;
            for (int dy = -1; dy <= 1; dy += 2) {
                if (Pixel(c, x - 1, y) && Pixel(c, x, y + dy) && !Pixel(c, x - 1, y + dy)) {
                    halves |= 1;
                }
                if (Pixel(c, x + 1, y) && Pixel(c, x, y + dy) && !Pixel(c, x + 1, y + dy)) {
                    halves |= 2;
                }
            }
            return halves;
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
