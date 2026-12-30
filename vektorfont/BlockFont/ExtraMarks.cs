using System;

namespace BlockFont {
    // Central European, Baltic and Turkish letters whose mark is not above the letter: tail, comma, bar, tick and the i without a dot
    internal static class ExtraMarks {
        // Letters, their base letters and the marks: q tail to the right, comma, c cedilla, / slanted bar, = bar, t tick, 0 no dot
        private const string Letters = "\u0104\u0105\u0118\u0119\u012e\u012f\u0172\u0173\u0218\u0219\u021a\u021b\u0136\u0137\u013b\u013c\u0145\u0146\u0122\u015e\u015f\u0141\u0142\u0111\u010f\u0165\u013e\u013d\u0131";
        private const string Bases = "AaEeIiUuSsTtKkLlNnGSsLlddtlLi";
        private const string Marks = "qqqqqqqq,,,,,,,,,,,cc//=tttt0";

        // Letters with a mark above, which MarkLayer and LargeMarks draw
        private const string Above = "\u0100\u0101\u0102\u0103\u0106\u0107\u010c\u010d\u010e\u0112\u0113\u0116\u0117\u011a\u011b\u011e\u011f\u0123\u012a\u012b\u0130\u0139\u013a\u0143\u0144\u0147\u0148\u0150\u0151\u0154\u0155\u0158\u0159\u015a\u015b\u0164\u016a\u016b\u016e\u016f\u0170\u0171\u0179\u017a\u017b\u017c";

        // True for the letters that are not part of the first font package
        internal static bool Contains(char character) {
            return Letters.IndexOf(character) >= 0 || Above.IndexOf(character) >= 0 || character == '\u0110';
        }

        // Returns the base letter and the mark, or the character itself and a space
        internal static char FindBase(char character, out char mark) {
            int index = Letters.IndexOf(character);
            mark = index < 0 ? ' ' : Marks[index];
            return index < 0 ? character : Bases[index];
        }

        // Renders a letter of a small field, or returns null if it has none of these marks
        internal static GlyphBitmap Render(char character, FieldSpec field, FontStyle style) {
            char mark;
            char letter = FindBase(character, out mark);
            if (mark == ' ') {
                return null;
            }
            FieldSpec part = field;
            if (mark == 't' && letter == 'd') {
                // The tick needs a free column and one for itself
                part = new FieldSpec(field);
                part.Columns = Math.Max(3, field.Columns - 2);
                part.SmallColumns = Math.Min(part.SmallColumns, part.Columns);
                part.BoldColumns = Math.Min(part.BoldColumns, Math.Max(part.Columns, field.BoldColumns - 2));
                part.BoldSmallColumns = Math.Min(part.BoldSmallColumns, part.BoldColumns);
            }
            GlyphBitmap source = StyleLayer.Render(letter, part, style);
            GlyphBitmap bitmap = new GlyphBitmap(source, source.Columns + 2);
            bitmap.KeepsPosition = source.KeepsPosition;
            int first = bitmap.CapRow;
            int last = first + field.CapRows - 1;
            int below = field.DescenderRows;
            int left;
            int right;
            FindInk(bitmap, last, out left, out right);
            int middle = (left + right) / 2;
            int bold = (style & FontStyle.Bold) != 0 ? 1 : 0;
            int row;
            switch (mark) {
                case 'q':
                    if (below >= 2) {
                        Set(bitmap, last + 1, right - 1);
                        Set(bitmap, last + 2, right);
                    } else {
                        Set(bitmap, last + 1, right);
                    }
                    break;
                case ',':
                    if (below >= 3) {
                        Set(bitmap, last + 2, middle);
                        Set(bitmap, last + 3, middle - 1);
                    } else {
                        Set(bitmap, last + Math.Min(2, below), middle);
                    }
                    break;
                case 'c':
                    Set(bitmap, last + 1, middle);
                    Set(bitmap, last + (below >= 2 ? 2 : 1), middle - 1);
                    break;
                case '/':
                    // The bar rises to the right and crosses the stem in the middle of the letter
                    row = first + field.CapRows / 2;
                    FindInk(bitmap, row, out left, out right);
                    Set(bitmap, row - (left == 0 ? 0 : 1), right + 1);
                    Set(bitmap, left == 0 ? row - 1 : row + 1, left == 0 ? right + 2 : left - 1);
                    break;
                case '=':
                    // One free row keeps the bar apart from the bowl
                    row = first + Math.Max(0, field.XRow - 2);
                    FindInk(bitmap, row, out left, out right);
                    for (int c = Math.Max(0, left - 2); c <= right + 1; c++) {
                        Set(bitmap, row, c);
                    }
                    break;
                case 't':
                    FindInk(bitmap, first, out left, out right);
                    if (letter == 'L') {
                        right = Math.Max(right, left + field.Columns - 3 - bold);
                    }
                    for (int r = first; r <= first + (field.CapRows >= 9 ? 2 : 1); r++) {
                        Set(bitmap, r, right + 2);
                    }
                    break;
                default:
                    bitmap.Fill(0, first + field.XRow - 1, 0, bitmap.Columns - 1, false);
                    break;
            }
            return bitmap;
        }

        // Finds the ink of a row, or of the next row below it that has some
        private static void FindInk(GlyphBitmap bitmap, int row, out int left, out int right) {
            left = 0;
            right = -1;
            for (int r = row; r < bitmap.Rows && right < 0; r++) {
                for (int c = bitmap.Columns - 1; c >= 0; c--) {
                    if (bitmap.Pixels[r, c]) {
                        left = c;
                        right = Math.Max(right, c);
                    }
                }
            }
        }

        // Sets a pixel if it is inside the field
        private static void Set(GlyphBitmap bitmap, int row, int column) {
            if (row >= 0 && row < bitmap.Rows && column >= 0 && column < bitmap.Columns) {
                bitmap.Pixels[row, column] = true;
            }
        }
    }
}
