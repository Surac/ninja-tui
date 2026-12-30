using System;
using System.Collections.Generic;

namespace BlockFont {
    // Accents of large letters: the letter keeps its full height and the accent stands free above it
    internal static class LargeMarks {
        // Letters with an accent, their base letters and the accents
        private const string Letters = "\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5\u00c8\u00c9\u00ca\u00cb\u00cc\u00cd\u00ce\u00cf\u00d1\u00d2\u00d3\u00d4\u00d5\u00d6\u00d9\u00da\u00db\u00dc\u00dd\u0178\u0160\u017d\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u00e8\u00e9\u00ea\u00eb\u00ec\u00ed\u00ee\u00ef\u00f1\u00f2\u00f3\u00f4\u00f5\u00f6\u00f9\u00fa\u00fb\u00fc\u00fd\u00ff\u0161\u017e";
        private const string Bases = "AAAAAAEEEEIIIINOOOOOUUUUYYSZaaaaaaeeeeiiiinooooouuuuyysz";
        private const string Marks = "`'^~:o`'^:`'^:~`'^~:`'^:':vv`'^~:o`'^:`'^:~`'^~:`'^:':vv";

        // Returns the base letter, or the character itself if it has no accent
        internal static char FindBase(char character, out char mark) {
            int index = Letters.IndexOf(character);
            mark = index < 0 ? ' ' : Marks[index];
            return index < 0 ? character : Bases[index];
        }

        // Draws the accent above a finished base letter
        internal static void Draw(GlyphBitmap bitmap, char letter, char mark, int width, int height, int smallTop, int stroke, int dotSize, double slope) {
            int top = char.IsLower(letter) ? smallTop : 0;
            int gap = Math.Max(1, (int)Math.Round(height * 0.07, MidpointRounding.AwayFromZero));
            double centre = letter == 'i' ? FindFoot(bitmap, height) : (width - 1) / 2.0;
            if (mark == ':') {
                int margin = Math.Max(0, (int)Math.Round(width * 0.08, MidpointRounding.AwayFromZero));
                double reach = letter == 'i' ? dotSize / 2.0 + Math.Max(1.0, gap / 2.0) : (width - dotSize) / 2.0 - margin;
                DrawSquare(bitmap, centre - reach, top - gap - dotSize, dotSize, height, slope);
                DrawSquare(bitmap, centre + reach, top - gap - dotSize, dotSize, height, slope);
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
                LargeLayer.DrawPiece(bitmap, centre + x[i] * width, low - y[i] * rise, centre + x[i + 1] * width, low - y[i + 1] * rise, stroke, none, none, height, slope);
            }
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
