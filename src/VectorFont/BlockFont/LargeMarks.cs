using System;
using System.Collections.Generic;

namespace BlockFont {
    // Accents of large letters: the letter keeps its full height and the accent stands free above it
    internal static class LargeMarks {
        // Letters with an accent, their base letters and the accents
        private const string Letters = "\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5\u00c8\u00c9\u00ca\u00cb\u00cc\u00cd\u00ce\u00cf\u00d1\u00d2\u00d3\u00d4\u00d5\u00d6\u00d9\u00da\u00db\u00dc\u00dd\u0178\u0160\u017d\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u00e8\u00e9\u00ea\u00eb\u00ec\u00ed\u00ee\u00ef\u00f1\u00f2\u00f3\u00f4\u00f5\u00f6\u00f9\u00fa\u00fb\u00fc\u00fd\u00ff\u0161\u017e\u0100\u0101\u0102\u0103\u0106\u0107\u010c\u010d\u010e\u0112\u0113\u0116\u0117\u011a\u011b\u011e\u011f\u0123\u012a\u012b\u0130\u0139\u013a\u0143\u0144\u0147\u0148\u0150\u0151\u0154\u0155\u0158\u0159\u015a\u015b\u0164\u016a\u016b\u016e\u016f\u0170\u0171\u0179\u017a\u017b\u017c\u0453\u0403\u040c\u045c\u040e\u045e\u0419\u0439\u0389\u038f\u03ac\u03ad\u03ae\u03af\u03ca\u0390\u03cd\u03cb\u03b0\u03ce";
        private const string Bases = "AAAAAAEEEEIIIINOOOOOUUUUYYSZaaaaaaeeeeiiiinooooouuuuyyszAaAaCcCcDEeEeEeGggIiILlNnNnOoRrRrSsTUuUuUuZzZz\u0433\u0413K\u043a\u0423y\u0418\u0438H\u03a9\u03b1\u03b5\u03b7\u03b9\u03b9\u03b9\u03c5\u03c5\u03c5\u03c9";
        private const string Marks = "`'^~:o`'^:`'^:~`'^~:`'^:':vv`'^~:o`'^:`'^:~`'^~:`'^:':vv--bb''vvv--..vvbb'--.''''vv\"\"''vv''v--oo\"\"''..''''bbbb'''''':d':d'";

        // True if the letter has an accent above it
        internal static bool HasMark(char character) {
            return Letters.IndexOf(character) >= 0;
        }

        // Returns the base letter, or the character itself if it has no accent
        internal static char FindBase(char character, out char mark) {
            int index = Letters.IndexOf(character);
            if (index < 0) {
                return ExtraMarks.FindBase(character == '\u0110' ? '\u00d0' : character, out mark);
            }
            mark = Marks[index];
            return Bases[index];
        }

        // Draws the accent above a finished base letter
        internal static void Draw(GlyphBitmap bitmap, char letter, char mark, int width, int height, int smallTop, int stroke, int dotSize, double slope) {
            if ("q,c/t0=".IndexOf(mark) >= 0) {
                DrawExtra(bitmap, letter, mark, width, height, smallTop, stroke, slope);
                return;
            }
            int top = char.IsLower(letter) && letter != 'l' ? smallTop : 0;
            int gap = Math.Max(1, (int)Math.Round(height * 0.07, MidpointRounding.AwayFromZero));
            double centre = letter == 'i' || letter == 'l' ? FindFoot(bitmap, height) : (width - 1) / 2.0;
            if (mark == 'd') {
                // Dots with an acute between them
                Draw(bitmap, letter, ':', width, height, smallTop, stroke, dotSize, slope);
                mark = '\'';
            }
            if (mark == ':') {
                int margin = Math.Max(0, (int)Math.Round(width * 0.08, MidpointRounding.AwayFromZero));
                double reach = letter == 'i' ? dotSize / 2.0 + Math.Max(1.0, gap / 2.0) : (width - dotSize) / 2.0 - margin;
                DrawSquare(bitmap, centre - reach, top - gap - dotSize, dotSize, height, slope);
                DrawSquare(bitmap, centre + reach, top - gap - dotSize, dotSize, height, slope);
                return;
            }
            if (mark == '.') {
                DrawSquare(bitmap, centre, top - gap - dotSize, dotSize, height, slope);
                return;
            }
            double low = top - gap - (stroke + 1) / 2.0;
            double rise = height * 0.10;
            double[] x;
            double[] y;
            if (mark == 'o') {
                stroke = Math.Min(stroke, Math.Max(1, (int)Math.Round(height * 0.08, MidpointRounding.AwayFromZero)));
                low = top - gap - (stroke + 1) / 2.0;
            }
            if (mark == '`') {
                x = new double[] { 0.07, -0.16 };
                y = new double[] { 0.0, 1.0 };
            } else if (mark == '\'') {
                x = new double[] { -0.07, 0.16 };
                y = new double[] { 0.0, 1.0 };
            } else if (mark == '^') {
                x = new double[] { -0.24, 0.0, 0.24 };
                y = new double[] { 0.0, 1.0, 0.0 };
            } else if (mark == 'v') {
                x = new double[] { -0.24, 0.0, 0.24 };
                y = new double[] { 1.0, 0.0, 1.0 };
            } else if (mark == '-') {
                x = new double[] { -0.28, 0.28 };
                y = new double[] { 0.3, 0.3 };
            } else if (mark == 'b') {
                x = new double[] { -0.26, -0.16, 0.0, 0.16, 0.26 };
                y = new double[] { 1.1, 0.25, 0.0, 0.25, 1.1 };
            } else if (mark == '"') {
                // Two strokes; the piece between them is left out below
                x = new double[] { -0.24, -0.06, 0.10, 0.28 };
                y = new double[] { 0.0, 1.0, 0.0, 1.0 };
            } else if (mark == '~') {
                x = new double[] { -0.32, -0.16, 0.16, 0.32 };
                y = new double[] { 0.1, 0.9, 0.1, 0.9 };
            } else {
                // A ring as a polygon of twelve pieces; it stands closer to the letter
                x = new double[13];
                y = new double[13];
                double radius = Math.Max(stroke, height * 0.08);
                for (int i = 0; i <= 12; i++) {
                    x[i] = radius * Math.Cos(i * Math.PI / 6.0) / width;
                    y[i] = (radius + radius * Math.Sin(i * Math.PI / 6.0) - gap / 2) / rise;
                }
            }
            List<double> none = new List<double>();
            for (int i = 0; i + 1 < x.Length; i++) {
                if (mark == '"' && i == 1) {
                    continue;
                }
                LargeLayer.DrawPiece(bitmap, centre + x[i] * width, low - y[i] * rise, centre + x[i + 1] * width, low - y[i + 1] * rise, stroke, none, none, height, slope);
            }
        }

        // Draws a tail, comma, cedilla, bar or tick at a finished letter
        private static void DrawExtra(GlyphBitmap bitmap, char letter, char mark, int width, int height, int smallTop, int stroke, double slope) {
            double half = (stroke - 1) / 2.0;
            double base0 = height - 1 - half;
            double foot = letter == 'k' || letter == 'K' || letter == 'n' || letter == 'N' ? (width - 1) / 2.0 : FindFoot(bitmap, height);
            double stem;
            double[] x;
            double[] y;
            if (mark == '0') {
                return;
            }
            if (mark == 'q') {
                // The tail hangs on the right foot and opens to the right
                stem = letter == 'I' || letter == 'i' ? foot : letter == 'E' || letter == 'e' || letter == 'U' ? width * 0.62 : FindEdge(bitmap, height - 1, height, slope) - half;
                x = new double[] { 0.0, -0.10, -0.08, 0.04 };
                y = new double[] { 0.0, 0.09, 0.16, 0.18 };
            } else if (mark == ',') {
                stem = foot;
                x = new double[] { 0.05, 0.03, -0.07 };
                y = new double[] { 0.13, 0.18, 0.25 };
            } else if (mark == 'c') {
                stem = foot;
                x = new double[] { 0.0, 0.0, 0.10, 0.08, -0.12 };
                y = new double[] { 0.0, 0.07, 0.11, 0.17, 0.18 };
            } else if (mark == '/') {
                base0 = height * (letter == 'L' ? 0.55 : 0.5);
                stem = FindEdge(bitmap, (int)base0, height, slope) - half;
                x = letter == 'L' ? new double[] { -0.06, 0.34 } : new double[] { -0.26, 0.26 };
                y = letter == 'L' ? new double[] { 0.04, -0.12 } : new double[] { 0.08, -0.08 };
            } else if (mark == '=') {
                base0 = Math.Max(half + 1, Math.Round(smallTop * 0.5));
                stem = FindEdge(bitmap, (int)base0, height, slope) - half;
                x = new double[] { -0.45, 0.14 };
                y = new double[] { 0.0, 0.0 };
            } else {
                base0 = half;
                stem = letter == 'L' ? width * 0.55 : FindEdge(bitmap, (int)base0, height, slope) + Math.Max(2.0, width * 0.17) + half;
                x = new double[] { 0.0, -0.03 };
                y = new double[] { 0.0, 0.16 };
            }
            List<double> none = new List<double>();
            for (int i = 0; i + 1 < x.Length; i++) {
                LargeLayer.DrawPiece(bitmap, stem + x[i] * width, base0 + y[i] * height, stem + x[i + 1] * width, base0 + y[i + 1] * height, stroke, none, none, height, slope);
            }
        }

        // Finds the last ink column of a row, as in the upright letter
        private static double FindEdge(GlyphBitmap bitmap, int row, int height, double slope) {
            int samples = bitmap.Samples;
            int last = -1;
            // A small t starts below the cap line, so the search goes on to the next row with ink
            for (; last < 0 && row < height; row++) {
                last = bitmap.Columns - 1;
                while (last >= 0 && !bitmap.Pixels[bitmap.CapRow + row * samples + samples / 2, last]) {
                    last--;
                }
            }
            row--;
            return (double)(last - bitmap.OriginColumn) / samples - (height - 1 - row) * slope;
        }

        // Finds the middle of the ink on the baseline
        private static double FindFoot(GlyphBitmap bitmap, int height) {
            int row = bitmap.CapRow + height * bitmap.Samples - 1;
            int first = 0;
            while (!bitmap.Pixels[row, first]) {
                first++;
            }
            int last = first;
            while (bitmap.Pixels[row, last + 1]) {
                last++;
            }
            return ((first + last + 1) / 2.0 - bitmap.OriginColumn) / bitmap.Samples - 0.5;
        }

        // Draws a square dot on whole pixels
        private static void DrawSquare(GlyphBitmap bitmap, double centre, int row, int size, int height, double slope) {
            int samples = bitmap.Samples;
            int column = bitmap.OriginColumn + samples * (int)Math.Floor(centre - (size - 1) / 2.0 + (height - 1 - row - (size - 1) / 2.0) * slope + 0.5);
            bitmap.Fill(row * samples + bitmap.CapRow, (row + size) * samples + bitmap.CapRow - 1, column, column + size * samples - 1, true);
        }
    }
}
