// The line face of the large big fonts: every letter a few polylines without serifs, drawn at run time into pixels of
// any size, normal, bold, italic and bold italic. A point is two digits xy (x 0 to 4; y 0 cap top, 2 small top, 6
// baseline, 8 descender), strokes are separated by ';', a single point is a dot.
using System;
using System.Collections.Generic;

namespace NjTui {
    /// <summary>Draws the letters of the line face into pixel boxes.</summary>
    static class LineFont {
        static readonly Dictionary<char, string> Shapes = new Dictionary<char, string> {
            { '!', "20 24;26" },
            { '"', "10 11;30 31" },
            { '#', "10 16;30 36;02 42;04 44" },
            { '$', "41 11 02 13 33 44 35 05;20 26" },
            { '%', "00 01;45 46;40 41 05 06" },
            { '&', "46 12 11 20 31 32 04 05 16 26 44" },
            { '\'', "20 21" },
            { '(', "30 22 24 36" },
            { ')', "10 22 24 16" },
            { '*', "21 25;02 44;42 04" },
            { '+', "21 25;03 43" },
            { ',', "25 27 18" },
            { '-', "13 33" },
            { '.', "26" },
            { '/', "40 41 05 06" },
            { '0', "10 30 41 45 36 16 05 01 10;14 32" },
            { '1', "11 20 26;16 36" },
            { '2', "01 10 30 41 42 06 46" },
            { '3', "00 40 22 32 43 45 36 16 05" },
            { '4', "36 30 04 44" },
            { '5', "40 00 02 32 43 45 36 16 05" },
            { '6', "30 10 01 05 16 36 45 44 33 03" },
            { '7', "00 40 41 14 16" },
            { '8', "10 30 41 42 33 13 02 01 10;13 04 05 16 36 45 44 33" },
            { '9', "43 13 02 01 10 30 41 45 36 16" },
            { ':', "23;25" },
            { ';', "23;25 27 18" },
            { '<', "41 13 45" },
            { '=', "02 42;04 44" },
            { '>', "01 33 05" },
            { '?', "01 10 30 41 42 24;26" },
            { '@', "45 42 22 24 44;42 41 30 10 01 06 17 47" },
            { 'A', "06 02 20 42 46;04 44" },
            { 'B', "00 30 41 42 33 03;33 44 45 36 06 00" },
            { 'C', "41 30 10 01 05 16 36 45" },
            { 'D', "00 20 42 44 26 06 00" },
            { 'E', "40 00 06 46;03 33" },
            { 'F', "40 00 06;03 33" },
            { 'G', "41 30 10 01 05 16 36 45 43 23" },
            { 'H', "00 06;40 46;03 43" },
            { 'I', "10 30;20 26;16 36" },
            { 'J', "40 45 36 16 05" },
            { 'K', "00 06;40 04;13 46" },
            { 'L', "00 06 46" },
            { 'M', "06 01 10 23 30 41 46" },
            { 'N', "06 00 46 40" },
            { 'O', "10 30 41 45 36 16 05 01 10" },
            { 'P', "06 00 30 41 42 33 03" },
            { 'Q', "10 30 41 45 36 16 05 01 10;35 47" },
            { 'R', "06 00 30 41 42 33 03;23 46" },
            { 'S', "41 30 10 01 02 13 33 44 45 36 16 05" },
            { 'T', "00 40;20 26" },
            { 'U', "00 05 16 36 45 40" },
            { 'V', "00 02 26 42 40" },
            { 'W', "00 05 16 23 36 45 40" },
            { 'X', "00 01 45 46;40 41 05 06" },
            { 'Y', "00 01 23 41 40;23 26" },
            { 'Z', "00 40 41 05 06 46" },
            { '[', "30 10 16 36" },
            { '\\', "00 01 45 46" },
            { ']', "10 30 36 16" },
            { '^', "02 20 42" },
            { '_', "08 48" },
            { '`', "10 21" },
            { 'a', "12 32 43 46;44 14 05 16 36 45" },
            { 'b', "00 06;03 12 32 43 45 36 16 05" },
            { 'c', "43 32 12 03 05 16 36 45" },
            { 'd', "40 46;43 32 12 03 05 16 36 45" },
            { 'e', "04 44 43 32 12 03 05 16 36" },
            { 'f', "41 30 20 11 16;02 32" },
            { 'g', "45 36 16 05 03 12 32 43;42 47 38 18" },
            { 'h', "00 06;03 12 32 43 46" },
            { 'i', "20;12 22 26;16 36" },
            { 'j', "30;22 32 37 28 18" },
            { 'k', "00 06;42 04;14 46" },
            { 'l', "10 20 26;16 36" },
            { 'm', "06 02;02 12 23 26;23 32 43 46" },
            { 'n', "06 02;03 12 32 43 46" },
            { 'o', "12 32 43 45 36 16 05 03 12" },
            { 'p', "02 08;03 12 32 43 45 36 16 05" },
            { 'q', "42 48;43 32 12 03 05 16 36 45" },
            { 'r', "02 06;04 22 32 43" },
            { 's', "42 12 03 14 34 45 36 06" },
            { 't', "10 15 26 36 45;02 32" },
            { 'u', "02 05 16 36 45;42 46" },
            { 'v', "02 03 26 43 42" },
            { 'w', "02 05 16 24;24 36 45 42;23 24" },
            { 'x', "02 46;42 06" },
            { 'y', "02 05 16 36 45;42 47 38 18" },
            { 'z', "02 42 06 46" },
            { '{', "30 20 21 22 13 24 25 26 36" },
            { '|', "20 28" },
            { '}', "10 20 21 22 33 24 25 26 16" },
            { '~', "04 13 34 43" },
            { 'ß', "07 01 10 30 41 42 23 33 44 45 36 26" },
        };

        /// <summary>True when the face has the character (ASCII and the German letters).</summary>
        public static bool Has(char c) {
            return c == ' ' || Shapes.ContainsKey(c) || "ÄÖÜäöü".IndexOf(c) >= 0;
        }

        /// <summary>The characters of the face.</summary>
        public static List<char> Characters() {
            List<char> all = new List<char>(Shapes.Keys);
            all.Add(' ');
            all.AddRange("ÄÖÜäöü");
            return all;
        }

        /// <summary>A letter in a box of w x h pixels (true: set). ratio is a stroke's height to its width (the shape of a
        /// pixel), stroke its width in pixels (0: by the box), smooth marks boxes of square pixels, tight the small box of
        /// two rows, where stems and dots move apart.</summary>
        public static bool[,] Draw(char c, int w, int h, bool bold, bool italic, double ratio, int stroke, bool smooth, bool tight) {
            bool[,] a = new bool[h, w];
            if (c == ' ' || !Has(c)) {
                return a;
            }
            // the pen: blocks have at least two pixels of width (half blocks one), bold one more
            int normal = Math.Max(w < 12 && ratio == 1 ? 1 : 2, (int)(w * 0.125 + 0.5));
            int tx = stroke > 0 ? stroke : bold ? Math.Max(normal + 1, (int)(w * 0.21 + 0.5)) : normal;
            int ty = Math.Max(1, (int)(tx * ratio + 0.5));
            int lean = italic ? (int)(w * 0.2 + 0.5) : 0;
            int wide = Math.Min((int)(w * 0.7 + 0.5) + (bold ? 1 : 0), w - lean - 1);
            if ("mwMW#&@".IndexOf(c) >= 0) {        // three stems: all the room, and a gap between them
                wide = w - lean - (tight ? Math.Max(1, w / 20) : 1);
                while (tx > 1 && (tight ? (int)((wide - tx) / 2.0 + 0.5) - tx < Math.Max(1, w / 10)
                        : (int)((wide - tx) / 2.0 + 0.5) <= tx + (italic && !smooth ? 1 : 0))) {
                    tx--;
                }
                ty = Math.Max(1, (int)(tx * ratio + 0.5));
            }
            int last = tight ? w - Math.Max(1, w / 20) : w - 1;         // the columns from here on stay free
            wide = Math.Min(wide, last - lean);                         // a letter ends before them
            int left = Math.Max(0, Math.Min((w - lean - wide) / 2, last - lean - wide));
            int top = Math.Max(1, (int)(h * 0.1 + 0.5));
            int baseline = top + (int)((h - top - ty) * 6 / 8.0 + 0.5);
            int under = "ÄÖÜäöü".IndexOf(c);
            char letter = under >= 0 ? "AOUaou"[under] : c;
            int dot = Math.Max(tx, (int)(w * 0.13 + 0.5));            // a dot is a little heavier than a line
            int dotHigh = Math.Max(ty, (int)(dot * ratio + 0.5));
            int cap = under >= 0 && under < 3 ? top + (int)((baseline - top) * 0.22 + 0.5) : top;    // a capital starts lower, under its dots

            Func<double, int> px = x => left + (int)(x / 4 * (wide - tx) + 0.5);
            Func<int, int> py = y => y <= 6 ? cap + (int)(y / 6.0 * (baseline - cap) + 0.5) : baseline + (int)((y - 6) / 2.0 * (h - ty - baseline) + 0.5);
            Action<int, int, int, int> pen = (x, y, dx, dy) => {
                if (italic) {
                    x += Math.Max(0, (int)(lean * (baseline - y) / (double)Math.Max(1, baseline - top) + 0.5));
                }
                for (int j = 0; j < dy; j++) {
                    for (int i = 0; i < dx; i++) {
                        if (y + j >= 0 && y + j < h && x + i >= 0 && x + i < last) {
                            a[y + j, x + i] = true;
                        }
                    }
                }
            };

            if (under >= 0) {                       // dots close above the letter, one empty row between
                int high = under < 3 ? py(0) : py(2);
                int gap = tight ? Math.Max(1, h / 40) : 1;
                int y = Math.Max(0, high - gap - dotHigh);
                double inner = tight || wide - tx < 6 ? 0.4 : 0.8;
                if (tight) {
                    dot = Math.Min(dot, (int)((px(3.6) - px(0.4)) * 0.6));
                }
                pen(px(inner) - (int)Math.Floor((dot - tx) / 2.0), y, dot, Math.Min(dotHigh, Math.Max(1, high - gap - y)));
                pen(px(4 - inner) - (int)Math.Floor((dot - tx) / 2.0), y, dot, Math.Min(dotHigh, Math.Max(1, high - gap - y)));
            }
            string shape = italic && letter == 'a' ? "43 32 12 03 05 16 36 45;42 46" : italic && letter == 'f' ? "41 30 20 11 17 08;03 33" : Shapes[letter];
            if (c == '=' && py(4) - py(2) <= ty) {
                shape = "01 41;04 44";              // the two bars must not touch
            }
            string[] parts = shape.Split(';');
            for (int p = 0; p < parts.Length; p++) {
                string[] points = parts[p].Split(' ');
                if (points.Length == 1) {
                    pen(px(points[0][0] - '0'), Math.Min(py(points[0][1] - '0'), h - dotHigh), dot, dotHigh);
                    continue;
                }
                for (int k = 0; k + 1 < points.Length; k++) {
                    int x0 = px(points[k][0] - '0'), y0 = py(points[k][1] - '0');
                    int x1 = px(points[k + 1][0] - '0'), y1 = py(points[k + 1][1] - '0');
                    int n = Math.Max(Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)), 1);
                    for (int i = 0; i <= n; i++) {
                        pen((int)(x0 + (x1 - x0) * i / (double)n + 0.5), (int)(y0 + (y1 - y0) * i / (double)n + 0.5), tx, ty);
                    }
                }
            }
            return a;
        }
    }
}
