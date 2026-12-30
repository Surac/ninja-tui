using System;

namespace BlockFont {
    // Italic: the finished upright letter is slanted in steps; it keeps its width, because all letters lean alike and the gaps stay the same
    internal static class ItalicLayer {
        // Pixels to the right for each unit of height
        private const double Slant = 0.15;

        // Lines, calculation signs and marks in a circle stay upright
        private const string UprightSigns = "-\u00ad\u2013\u2014_=\u00af\u2026+\u00b1\u00d7\u00f7\u00b7\u2022<>\u00ab\u00bb\u2039\u203a\u00a9\u00ae\u2122\u00b0^~\u00a8\u00ac\u02c6\u02dc*\u00b9\u00b2\u00b3\u00aa\u00ba\u2016\u221a\u2202\u221e\u25e6\u2032\u2033\u203c\u2116\u20a7\u20b9\u20ba\u20bd\u2196\u21a8\u21b3\u21b5\u23ce\u21b6\u21ba\u21c4\u21c5\u21d0\u21d1\u21e7\u2200\u2203\u2205\u2208\u2209\u221f\u2220\u2227\u2229\u222b\u2320\u2321\u2261\u2263\u2282\u22a5\u22ef\u2302\u2310\u2318\u2325\u2328\u232b\u24d8\u2611\u25a1\u25a4\u25a6\u25b3\u25b7\u25c7\u2b21\u2640\u2642\u263c\u263a\u2699\u26a0\u270e\u2913\u293c\u2630\ufffc\u20a4\u20a9\u20bf\u2248\u2260\u2197\u21b7\u21bb\u21d2\u2283\u25c1\u2199\u2198\u21d3\u2228\u222a\u25bd\u2070\u2074\u2075\u2076\u2077\u2078\u2079\u207f\u2080\u2081\u2082\u2083\u2084\u2085\u2086\u2087\u2088\u2089\u2153\u2154\u215b\u215c\u215d\u215e\u2400\u2401\u2402\u2403\u2404\u2405\u2406\u2407\u2408\u2409\u240a\u240b\u240c\u240d\u240e\u240f\u2410\u2411\u2412\u2413\u2414\u2415\u2416\u2417\u2418\u2419\u241a\u241b\u241c\u241d\u241e\u241f\u2420\u2421\u2424\u2606";

        // Characters with a stroke or a bar inside: closing its gap would fill the character
        private const string OpenSigns = "e\u00e8\u00e9\u00ea\u00eb0\u00d8\u00f8";

        // Characters drawn directly in the slant: diagonals and joints must not be cut into steps, the rings of the percent sign run into the slash
        // Character, weight, columns of the field, cap rows, pattern; the last row stands on the base line
        private static readonly string[,] SlantedForms = {
            { "X", "light", "3", "5", ".#.#|.#.#|..#|#.#|#.#" },
            { "%", "light", "7", "10", "..#....#|..#....#|.......#|......#|.....#|....#|...#|..#|.#....##|.#....##" },
            { "X", "light", "4", "7", ".#..#|.#.#|.#.#|..#|.#.#|.#.#|#..#" },
            { "X", "light", "5", "5", ".#...#|..#.#|...#|.##.#|#...#" },
            { "X", "light", "5", "7", ".#...#|..#.#|..#.#|...#|..#.#|.#..#|#...#" },
            { "X", "light", "6", "6", "..#...#|..#.##|...#|...#|.##.#|#...#" },
            { "X", "light", "6", "8", "..#...#|..#..#|..#.#|...#|...#|..#.#|.#..#|#...#" },
            { "X", "light", "7", "7", "..#.....#|...#..##|...#.#|....#|...#.#|.##..#|#.....#" },
            { "X", "light", "7", "10", "..#.....#|..#....#|...#..#|...#.#|....#|....#|...#.#|..#..#|.#....#|#.....#" },
            { "X", "bold", "5", "5", ".##..#|..###|..##|.###|#..##" },
            { "X", "bold", "5", "7", ".##..#|.##.#|..###|..##|.###|.#.##|#..##" },
            { "X", "bold", "6", "6", "..##..##|..####|...##|...##|..####|##..##" },
            { "X", "bold", "6", "8", "..##..##|..##.##|..####|...##|...##|..####|.##.##|##..##" },
            { "X", "bold", "7", "7", "..##....##|...##.##|...####|....##|...####|..##.##|##....##" },
            { "X", "bold", "7", "10", "..##....##|..##...##|...##.##|...####|....##|....##|...####|..##.##|.##...##|##....##" },
            { "x", "light", "4", "7", ".#..#|.#.#|..#|.#.#|#..#" },
            { "x", "light", "6", "8", ".#...#|..#.#|...#|..#|.#.#|#...#" },
            { "x", "light", "7", "7", "..#...#|...#.#|....#|..##.#|.#...#" },
            { "x", "light", "7", "10", "..#....#|...#..#|...#.#|....#|...#.#|..#..#|.#....#" },
            { "x", "bold", "5", "7", ".##..#|..###|..##|.###|#..##" },
            { "x", "bold", "6", "8", ".##..##|..####|...##|..##|.####|##..##" },
            { "x", "bold", "7", "7", "..##..##|...####|....##|..####|.##..##" },
            { "x", "bold", "7", "10", "..##...##|...##.##|...####|....##|...####|..##.##|.##...##" },
            { "V", "light", "4", "7", ".#..#|.#..#|.#..#|.#.#|.#.#|.#.#|..#" },
            { "V", "light", "5", "5", ".#...#|.#...#|.#..#|.#.#|..#" },
            { "V", "light", "5", "7", ".#...#|.#...#|.#..#|.#..#|.#.#|.#.#|..#" },
            { "V", "light", "6", "6", ".#....#|.#...#|.#...#|.#..#|.#.#|..#" },
            { "V", "light", "6", "8", ".#...#|.#...#|.#..#|.#..#|.#.#|.#.#|..#|..#" },
            { "V", "light", "7", "7", "..#.....#|..#....#|..#....#|..#...#|..#..#|..#.#|...#" },
            { "V", "light", "7", "10", "..#.....#|..#....#|..#....#|..#...#|..#...#|..#..#|..#..#|..#.#|...#|...#" },
            { "V", "bold", "5", "5", ".##..#|.##..#|.##.#|.##.#|..##" },
            { "V", "bold", "5", "7", ".##..#|.##..#|.##..#|.##.#|.##.#|.##.#|..##" },
            { "V", "bold", "6", "6", ".##..##|.##..##|.##.##|.##.##|.####|..##" },
            { "V", "bold", "6", "8", ".##..##|.##..##|.##.##|.##.##|.##.##|.####|..##|..##" },
            { "V", "bold", "7", "7", "..##....##|..##...##|..##...##|..##..##|..##.##|..####|...##" },
            { "V", "bold", "7", "10", "..##....##|..##...##|..##...##|..##..##|..##..##|..##.##|..##.##|..####|...##|...##" },
            { "v", "light", "4", "7", ".#..#|.#..#|.#.#|.#.#|..#" },
            { "v", "light", "5", "5", ".#...#|.#..#|.#.#|..#" },
            { "v", "light", "5", "7", ".#...#|.#..#|.#..#|.#.#|..#" },
            { "v", "light", "6", "6", ".#...#|.#..#|.#.#|..#" },
            { "v", "light", "6", "8", ".#...#|.#..#|.#..#|.#.#|..#|..#" },
            { "v", "light", "7", "7", ".#.....#|.#....#|..#..#|..#.#|...#" },
            { "v", "light", "7", "10", ".#.....#|.#....#|..#...#|..#..#|..#.#|...#|...#" },
            { "v", "bold", "5", "5", ".##..#|.##.#|.##.#|..##" },
            { "v", "bold", "5", "7", ".##..#|.##..#|.##.#|.##.#|..##" },
            { "v", "bold", "6", "6", ".##..##|.##.##|.####|..##" },
            { "v", "bold", "6", "8", ".##..##|.##..##|.##.##|.##.##|.####|..##" },
            { "v", "bold", "7", "7", ".##....##|.##...##|..##.##|..####|...##" },
            { "v", "bold", "7", "10", ".##....##|.##...##|..##..##|..##.##|..####|...##|...##" },
            { "y", "light", "6", "8", ".#...#|.#..#|.#..#|.#.#|..#|..#" },
            { "y", "light", "7", "10", ".#.....#|.#....#|..#...#|..#..#|..#.#|...#|..#" },
            { "y", "bold", "7", "10", ".##....##|.##...##|..##..##|..##.##|..####|...##|...##" },
            { "r", "light", "4", "7", ".#.#|.##.#|#|#|#" },
            { "r", "light", "5", "5", ".#..#|.###.#|#|#" },
            { "r", "light", "5", "7", ".#..#|.#.#.#|.##|#|#" },
            { "r", "light", "6", "6", ".#..##|.###..#|#|#" },
            { "r", "light", "6", "8", ".#..##|.#.#..#|.##|#|#|#" },
            { "r", "light", "7", "7", ".#..###|.#.#...#|.##|#|#" },
            { "r", "light", "7", "10", ".#..###|.#.#...#|.##....#|.#|#|#|#" },
            { "r", "bold", "5", "5", ".##.#|.###.#|##|##" },
            { "r", "bold", "5", "7", ".##.#|.###.#|.##|##|##" },
            { "r", "bold", "6", "6", ".##.###|.###..##|##|##" },
            { "r", "bold", "6", "8", ".##.###|.###..##|.##|##|##|##" },
            { "r", "bold", "7", "7", ".##.####|.###...##|.##|##|##" },
            { "r", "bold", "7", "10", ".##.####|.####..##|.###...##|.##|##|##|##" },
            { "t", "light", "4", "7", "..#|.####|..#|.#|.#|..##" },
            { "t", "light", "5", "5", "..#|.####|..#|.#|..##" },
            { "t", "light", "5", "7", "..#|.####|..#|.#|.#|..##" },
            { "t", "light", "6", "6", "...#|.#####|...#|..#|...##" },
            { "t", "light", "6", "8", "...#|.#####|...#|..#|..#|..#|...##" },
            { "t", "light", "7", "7", "....#|..#####|...#|...#|..#|...###" },
            { "t", "light", "7", "10", "....#|....#|..#####|...#|...#|...#|..#|..#|...###" },
            { "t", "bold", "5", "5", "..##|.####|..##|.##|..###" },
            { "t", "bold", "5", "7", "..##|.####|..##|.##|.##|..###" },
            { "t", "bold", "6", "6", "...##|.######|...##|..##|...###" },
            { "t", "bold", "6", "8", "...##|.######|...##|..##|..##|..##|...###" },
            { "t", "bold", "7", "7", ".....##|..######|....##|....##|...##|....###" },
            { "t", "bold", "7", "10", ".....##|.....##|..######|....##|....##|....##|...##|...##|....###" }
        };

        // Bold sharp s with closed bows: columns of the field, cap rows, pattern
        private static readonly string[,] SharpS = {
            { "5", "5", ".##..|##.#.|####.|##..#|####." },
            { "5", "7", ".##..|##.#.|####.|##..#|##..#|####.|##..." },
            { "6", "6", ".###..|##.##.|#####.|##..##|##..##|#####." },
            { "6", "8", ".###..|##.##.|##.##.|#####.|##..##|##..##|#####.|##...." }
        };

        // The five letters e
        private const string LettersE = "e\u00e8\u00e9\u00ea\u00eb";

        // Small letters whose body has three rows only when the cap height has five; they have no room for a step and stay straight, as do i and j
        private const string LowLetters = "ij\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u00ec\u00ed\u00ee\u00ef\u00f2\u00f3\u00f4\u00f5\u00f6\u00f9\u00fa\u00fb\u00fc\u0101\u0103\u012b\u0151\u016b\u016f\u0171";

        // True if a character does not lean
        internal static bool IsUpright(char character) {
            return UprightSigns.IndexOf(character) >= 0;
        }

        // Number of steps between the baseline and the cap line
        internal static int CountSteps(FieldSpec field) {
            return Math.Max(1, (int)Math.Floor(field.CapRows * field.PixelHeight / field.PixelWidth * Slant + 0.01));
        }

        // Moves the rows to the right, the more the higher they are; three more columns than steps give the table forms room in every field
        internal static GlyphBitmap Shear(char character, GlyphBitmap source, FieldSpec field, int steps) {
            GlyphBitmap upright = JoinParts(character, source, field);
            int delay = steps == 1 ? FindDelay(character, field) : 0;
            GlyphBitmap bitmap = new GlyphBitmap(upright.Rows, upright.Columns + steps + 3, upright.CapRow);
            bitmap.KeepsPosition = upright.KeepsPosition;
            for (int r = 0; r < upright.Rows; r++) {
                int shift = FindShift(r - upright.CapRow - delay, field, steps);
                for (int c = 0; c < upright.Columns; c++) {
                    if (upright.Pixels[r, c]) {
                        bitmap.Pixels[r, c + shift] = true;
                    }
                }
            }
            if (DrawSlantedForm(character, upright, bitmap, field)) {
                return bitmap;
            }
            for (int r = 0; r + 1 < upright.Rows && OpenSigns.IndexOf(character) < 0; r++) {
                if (FindShift(r - upright.CapRow - delay, field, steps) != FindShift(r + 1 - upright.CapRow - delay, field, steps)) {
                    CloseGaps(upright, bitmap, r);
                }
            }
            return bitmap;
        }

        // True if the first stroke in a row is two pixels wide
        private static bool IsBold(GlyphBitmap bitmap, int r) {
            int first = FindFirst(bitmap, r);
            return first + 1 < bitmap.Columns && bitmap.Pixels[r, first + 1];
        }

        // Replaces the slanted character by its own form; the pattern starts at the left margin of the box (sizes 4 and 5 have one)
        private static bool DrawSlantedForm(char character, GlyphBitmap upright, GlyphBitmap bitmap, FieldSpec field) {
            int bottom = bitmap.CapRow + field.CapRows - 1;
            char form = character == '\u00fd' || character == '\u00ff' ? 'y' : character;
            for (int i = 0; i < SlantedForms.GetLength(0); i++) {
                if (SlantedForms[i, 0][0] != form || int.Parse(SlantedForms[i, 2]) != field.Columns || int.Parse(SlantedForms[i, 3]) != field.CapRows) {
                    continue;
                }
                string[] lines = SlantedForms[i, 4].Split('|');
                int top = bottom - lines.Length + 1;
                bool bold = IsBold(upright, top);
                if (bold != (SlantedForms[i, 1] == "bold")) {
                    continue;
                }
                int left = field.Columns >= 6 ? 1 : 0;
                bitmap.Fill(top, bottom, 0, bitmap.Columns - 1, false);
                for (int r = 0; r < lines.Length; r++) {
                    for (int c = 0; c < lines[r].Length; c++) {
                        if (lines[r][c] == '#') {
                            bitmap.Pixels[top + r, left + c] = true;
                        }
                    }
                }
                return true;
            }
            return false;
        }

        // Small notches look like open strokes when the letter leans: the flag of the 1 gets one row, the middle bow of the sharp s touches the stem
        private static GlyphBitmap JoinParts(char character, GlyphBitmap source, FieldSpec field) {
            GlyphBitmap bitmap = new GlyphBitmap(source, source.Columns);
            bitmap.KeepsPosition = source.KeepsPosition;
            if (character == '\u00df' && DrawSharpS(bitmap, field)) {
                return bitmap;
            }
            int bottom = source.CapRow + field.CapRows - 1;
            if (field.Columns >= 5 && field.CapRows - field.XRow == 4 && LettersE.IndexOf(character) >= 0) {
                // The e keeps a round foot
                bitmap.Pixels[bottom, FindFirst(bitmap, bottom)] = false;
                return bitmap;
            }
            if (character == 'm' && field.Columns == 4 && field.CapRows == 7 && !IsBold(source, bottom)) {
                // The m has one bar only, two bars would run together with the step
                int left = FindFirst(bitmap, bottom);
                for (int r = source.CapRow + field.XRow; r <= bottom; r++) {
                    bitmap.Fill(r, r, left, left + 3, true);
                    if (r != source.CapRow + field.XRow + 1) {
                        bitmap.Fill(r, r, left + 1, left + 2, false);
                    }
                }
                return bitmap;
            }
            for (int r = source.CapRow; r < source.CapRow + field.CapRows; r++) {
                int row = r - source.CapRow;
                int first = 0;
                while (first < source.Columns && !source.Pixels[r, first]) {
                    first++;
                }
                int gap = first;
                while (gap < source.Columns && source.Pixels[r, gap]) {
                    gap++;
                }
                if (gap + 2 > source.Columns || source.Pixels[r, gap] || !source.Pixels[r, gap + 1]) {
                    continue;
                }
                if (character == '1' && row < field.CapRows - 1) {
                    bitmap.Fill(r, r, first, gap - 1, false);
                }
                bool wide = (field.Columns == 4 && !IsBold(source, r)) || (gap + 2 < source.Columns && source.Pixels[r, gap + 2]);
                if (character == '\u00df' && wide && row >= field.CapRows / 3 && row < field.CapRows - 2) {
                    bitmap.Pixels[r, gap] = true;
                }
            }
            return bitmap;
        }

        // Replaces a bold sharp s by its closed form; returns false if the letter is not bold or the field has no form
        private static bool DrawSharpS(GlyphBitmap bitmap, FieldSpec field) {
            int row = bitmap.CapRow + field.CapRows / 2;
            int left = FindFirst(bitmap, row);
            if (left + 1 >= bitmap.Columns || !bitmap.Pixels[row, left + 1]) {
                return false;
            }
            for (int i = 0; i < SharpS.GetLength(0); i++) {
                if (int.Parse(SharpS[i, 0]) != field.Columns || int.Parse(SharpS[i, 1]) != field.CapRows) {
                    continue;
                }
                string[] lines = SharpS[i, 2].Split('|');
                for (int r = 0; r < lines.Length; r++) {
                    for (int c = 0; c < lines[r].Length; c++) {
                        bitmap.Pixels[bitmap.CapRow + r, left + c] = lines[r][c] == '#';
                    }
                }
                return true;
            }
            return false;
        }

        // Rows by which the step lies lower, so that it does not cut a crossing or the eye of the e
        private static int FindDelay(char character, FieldSpec field) {
            if (field.CapRows - field.XRow == 4 && LettersE.IndexOf(character) >= 0) {
                return 1;
            }
            if (field.CapRows == 5 && LowLetters.IndexOf(character) >= 0) {
                return 2;
            }
            if (field.Columns == 3 && "2zZ\u017e".IndexOf(character) >= 0) {
                return 1;
            }
            if (field.Columns == 4 && field.CapRows == 7) {
                return character == 'm' ? 1 : 0;
            }
            return 0;
        }

        // Shift of a row: the cap height has equal zones, and rows that are left over go to the middle zones.
        // A single step lies at least two rows below the top of the small letters, otherwise their upper edge would stick out.
        private static int FindShift(int row, FieldSpec field, int steps) {
            if (row < 0) {
                return steps;
            }
            if (steps == 1) {
                return row < Math.Max((field.CapRows + 1) / 2, field.XRow + 2) ? 1 : 0;
            }
            int zones = steps + 1;
            int rest = field.CapRows % zones;
            int first = (zones - rest) / 2;
            int end = 0;
            for (int i = 0; i < zones; i++) {
                end += field.CapRows / zones + (i >= first && i < first + rest ? 1 : 0);
                if (row < end) {
                    return steps - i;
                }
            }
            return 0;
        }

        // A rising stroke breaks at the step below row r: a run of pixels that has lost every contact gets the missing pixel
        private static void CloseGaps(GlyphBitmap upright, GlyphBitmap bitmap, int r) {
            for (int c = 1; c < upright.Columns; c++) {
                // The upper run starts at c, the lower run ends at c - 1
                if (!upright.Pixels[r, c] || upright.Pixels[r, c - 1] || !upright.Pixels[r + 1, c - 1] || upright.Pixels[r + 1, c]) {
                    continue;
                }
                int upper = c;
                while (upper + 1 < upright.Columns && upright.Pixels[r, upper + 1]) {
                    upper++;
                }
                int lower = c - 1;
                while (lower > 0 && upright.Pixels[r + 1, lower - 1]) {
                    lower--;
                }
                // Other contacts that are left after the step
                bool upperHolds = HasPixel(upright, r + 1, c + 1, upper + 2);
                bool lowerHolds = HasPixel(upright, r, lower - 2, c - 2);
                if (upperHolds && lowerHolds) {
                    continue;
                }
                int shift = FindFirst(bitmap, r + 1) - FindFirst(upright, r + 1);
                if (upperHolds) {
                    bitmap.Pixels[r, c + shift] = true;
                } else {
                    bitmap.Pixels[r + 1, c + shift] = true;
                }
            }
        }

        // First set column of a row
        private static int FindFirst(GlyphBitmap bitmap, int r) {
            int c = 0;
            while (c < bitmap.Columns && !bitmap.Pixels[r, c]) {
                c++;
            }
            return c;
        }

        // True if a row has a pixel between two columns
        private static bool HasPixel(GlyphBitmap bitmap, int r, int from, int to) {
            for (int c = Math.Max(0, from); c <= to && c < bitmap.Columns; c++) {
                if (bitmap.Pixels[r, c]) {
                    return true;
                }
            }
            return false;
        }
    }
}
