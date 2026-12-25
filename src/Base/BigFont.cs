// The big block fonts: text 3, 4 and 5 screen rows high, one font pixel per half block, so it looks the same in every
// terminal. The glyphs are in src/Base/Resources/big-fonts.txt, built into the library.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A big block font of 3, 4 or 5 screen rows, normal or bold, with proportional widths.</summary>
    public sealed class BigFont {
        /// <summary>Screen rows of a line of text.</summary>
        public readonly int Rows;
        /// <summary>The bold face.</summary>
        public readonly bool Bold;
        readonly Dictionary<char, uint[]> _glyphs;     // pixel rows from the top, bit 0 = left column
        readonly Dictionary<char, int> _widths;
        readonly BigFont _plain;                        // bold only: where a glyph the bold face lacks comes from
        static BigFont[] _all;                          // 3 normal, 3 bold, 4 normal, ... 5 bold

        /// <summary>An empty face.</summary>
        BigFont(int rows, bool bold, BigFont plain) {
            Rows = rows;
            Bold = bold;
            _plain = plain;
            _glyphs = new Dictionary<char, uint[]>();
            _widths = new Dictionary<char, int>();
        }

        /// <summary>The face of a height in screen rows (3 to 5); null for other heights, which use the terminal's font.</summary>
        public static BigFont Get(int rows, bool bold) {
            if (rows < 3 || rows > 5) {
                return null;
            }
            return Load()[(rows - 3) * 2 + (bold ? 1 : 0)];
        }

        /// <summary>The largest face not taller than rows in which every word of the text fits the width; null when none does.</summary>
        public static BigFont Fit(string text, int rows, bool bold, int width) {
            for (int r = Math.Min(rows, 5); r >= 3; r--) {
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
            BigFont[] all = new BigFont[6];
            for (int i = 0; i < 3; i++) {
                all[2 * i] = new BigFont(3 + i, false, null);
                all[2 * i + 1] = new BigFont(3 + i, true, all[2 * i]);
            }
            using (StreamReader reader = new StreamReader(UiData.Resource("big-fonts.txt"))) {
                BigFont font = null;
                string line;
                while ((line = reader.ReadLine()) != null) {
                    if (line.Length == 0 || (font == null && line[0] == '#')) {
                        continue;
                    }
                    if (line[0] == '@') {
                        int rows = line[1] - '0';
                        font = all[(rows - 3) * 2 + (line.EndsWith("bold", StringComparison.Ordinal) ? 1 : 0)];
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
            return _glyphs.ContainsKey(c) || (_plain != null && _plain.Has(c));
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
            uint[] plain = _plain.Glyph(c);             // bold: the normal glyph, doubled one pixel to the right
            pixels = new uint[plain.Length];
            for (int y = 0; y < plain.Length; y++) {
                pixels[y] = plain[y] | (plain[y] << 1);
            }
            _glyphs[c] = pixels;
            _widths[c] = _plain.WidthOf(c) + 1;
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

        /// <summary>One screen row of a text as half blocks; row runs from 0 to Rows - 1.</summary>
        public string Row(string text, int row) {
            StringBuilder line = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                int width = WidthOf(text[i]);
                for (int x = 0; x < width; x++) {
                    bool upper = Pixel(text[i], x, 2 * row);
                    bool lower = Pixel(text[i], x, 2 * row + 1);
                    line.Append(upper ? (lower ? '█' : '▀') : (lower ? '▄' : ' '));
                }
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
