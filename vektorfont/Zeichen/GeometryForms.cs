using System;

namespace FontMischer {
    // Frames, blocks, sextants and scan lines; they fill the box and join their neighbours without a gap
    internal static class GeometryForms {
        private const int Left = 1;
        private const int Right = 2;
        private const int Up = 4;
        private const int Down = 8;
        private const string Light = "\u2500\u2502\u250c\u2510\u2514\u2518\u251c\u2524\u252c\u2534\u253c";
        private const string Heavy = "\u2501\u2503\u250f\u2513\u2517\u251b\u2523\u252b\u2533\u253b\u254b";
        private const string Double = "\u2550\u2551\u2554\u2557\u255a\u255d\u2560\u2563\u2566\u2569\u256c";
        // Single vertical and double horizontal lines, then double vertical and single horizontal lines
        private const string MixedAcross = "\u2552\u2555\u2558\u255b\u255e\u2561\u2564\u2567\u256a";
        private const string MixedAlong = "\u2553\u2556\u2559\u255c\u255f\u2562\u2565\u2568\u256b";
        private const string Arcs = "\u256d\u256e\u2570\u256f";
        private const string Quadrants = "\u2596\u2597\u2598\u2599\u259a\u259b\u259c\u259d\u259e\u259f";

        // Arms of the characters in the order of the strings above; the mixed ones start at index 2
        private static readonly int[] Arms = {
            Left | Right, Up | Down, Right | Down, Left | Down, Right | Up, Left | Up,
            Up | Down | Right, Up | Down | Left, Left | Right | Down, Left | Right | Up, 15
        };

        // Quadrants: 1 upper left, 2 upper right, 4 lower left, 8 lower right
        private static readonly int[] Parts = { 4, 8, 1, 13, 9, 7, 11, 2, 6, 14 };

        // True for lines whose edges look better with a finer grid
        internal static bool IsLine(int code) {
            return (code >= 0x2500 && code <= 0x257f) || (code >= 0x23ba && code <= 0x23bd);
        }

        // Renders a character, or returns null for all others
        internal static bool[,] Render(int code, int w, int h, int stem, int bar) {
            bool[,] result = new bool[h, w];
            if (code >= 0x1fb00 && code <= 0x1fb3b) {
                int bits = code - 0x1fb00 + 1;
                bits += bits >= 21 ? 1 : 0;
                bits += bits >= 42 ? 1 : 0;
                int third = (int)Math.Round(h / 3.0, MidpointRounding.AwayFromZero);
                for (int r = 0; r < h; r++) {
                    int row = r < third ? 0 : r >= h - third ? 2 : 1;
                    for (int c = 0; c < w; c++) {
                        result[r, c] = (bits >> (row * 2 + (c < w / 2 ? 0 : 1)) & 1) != 0;
                    }
                }
                return result;
            }
            if (code >= 0x23ba && code <= 0x23bd) {
                int step = code - 0x23ba;
                int top = (h - bar) * (step < 2 ? step : step + 1) / 4;
                Fill(result, top, top + bar - 1, 0, w - 1);
                return result;
            }
            if (code < 0x2500 || code > 0x259f) {
                return null;
            }
            // A very narrow or flat box needs thinner strokes, so that two of them and a gap fit in
            stem = Math.Max(1, Math.Min(stem, (w - 2) / 3));
            bar = Math.Max(1, Math.Min(bar, (h - 2) / 3));
            char character = (char)code;
            int x = (w - stem) / 2;
            int y = (h - bar) / 2;
            int gapX = w < 10 ? 1 + (w == 6 ? 1 : 0) : Gap(w, stem);
            int gapY = Gap(h, bar);
            int x0 = w == 4 ? 0 : (w - 2 * stem - gapX + 1) / 2;
            int y0 = (h - 2 * bar - gapY) / 2;
            int x1 = x0 + stem + gapX;
            int y1 = y0 + bar + gapY;
            int index = Light.IndexOf(character);
            if (index >= 0) {
                Band(result, Arms[index], x, x + stem - 1, y, y + bar - 1, true);
                return result;
            }
            index = Heavy.IndexOf(character);
            if (index >= 0) {
                // A heavy line is two times as thick, but at least one pixel column stays free on each side
                int wide = Math.Max(1, Math.Min(2 * stem, w - 2));
                int high = Math.Min(2 * bar, h - 2);
                Band(result, Arms[index], (w - wide) / 2, (w - wide) / 2 + wide - 1, (h - high) / 2, (h - high) / 2 + high - 1, true);
                return result;
            }
            index = Double.IndexOf(character);
            if (index >= 0) {
                Band(result, Arms[index], x0, x1 + stem - 1, y0, y1 + bar - 1, true);
                Band(result, Arms[index], x0 + stem, x1 - 1, y0 + bar, y1 - 1, false);
                return result;
            }
            index = MixedAcross.IndexOf(character);
            if (index >= 0) {
                int arms = Arms[index + 2];
                bool through = (arms & (Left | Right)) == (Left | Right);
                int from = (arms & Left) != 0 ? 0 : x;
                int to = (arms & Right) != 0 ? w - 1 : x + stem - 1;
                Fill(result, y0, y0 + bar - 1, from, to);
                Fill(result, y1, y1 + bar - 1, from, to);
                Fill(result, (arms & Up) != 0 ? 0 : through ? y1 : y0, (arms & Down) != 0 ? h - 1 : through ? y0 + bar - 1 : y1 + bar - 1, x, x + stem - 1);
                return result;
            }
            index = MixedAlong.IndexOf(character);
            if (index >= 0) {
                int arms = Arms[index + 2];
                bool through = (arms & (Up | Down)) == (Up | Down);
                int from = (arms & Up) != 0 ? 0 : y;
                int to = (arms & Down) != 0 ? h - 1 : y + bar - 1;
                Fill(result, from, to, x0, x0 + stem - 1);
                Fill(result, from, to, x1, x1 + stem - 1);
                Fill(result, y, y + bar - 1, (arms & Left) != 0 ? 0 : through ? x1 : x0, (arms & Right) != 0 ? w - 1 : through ? x0 + stem - 1 : x1 + stem - 1);
                return result;
            }
            index = Arcs.IndexOf(character);
            if (index >= 0) {
                Arc(result, w, h, stem, bar, x, y, index);
                return result;
            }
            index = Quadrants.IndexOf(character);
            if (index >= 0) {
                for (int r = 0; r < h; r++) {
                    for (int c = 0; c < w; c++) {
                        int part = (r < h / 2 ? 1 : 4) * (c < w / 2 ? 1 : 2);
                        result[r, c] = (Parts[index] & part) != 0;
                    }
                }
                return result;
            }
            switch (character) {
                case '\u2504':
                case '\u2508':
                    for (int c = 0; c < w; c++) {
                        int dashes = Math.Min(character == '\u2504' ? 3 : 4, Math.Max(1, w / 2));
                        if (2 * dashes * c / w % 2 == 0) {
                            Fill(result, y, y + bar - 1, c, c);
                        }
                    }
                    return result;
                case '\u2506':
                case '\u250a':
                    for (int r = 0; r < h; r++) {
                        int dashes = Math.Min(character == '\u2506' ? 3 : 4, Math.Max(1, h / 2));
                        if (2 * dashes * r / h % 2 == 0) {
                            Fill(result, r, r, x, x + stem - 1);
                        }
                    }
                    return result;
                case '\u2571':
                case '\u2572':
                case '\u2573':
                    Diagonals(result, stem, character != '\u2572', character != '\u2571');
                    return result;
                case '\u2580':
                    Fill(result, 0, h / 2 - 1, 0, w - 1);
                    return result;
                case '\u2590':
                    Fill(result, 0, h - 1, w / 2, w - 1);
                    return result;
                case '\u2594':
                    Fill(result, 0, Eighths(1, h) - 1, 0, w - 1);
                    return result;
                case '\u2595':
                    Fill(result, 0, h - 1, w - Eighths(1, w), w - 1);
                    return result;
            }
            if (character >= '\u2581' && character <= '\u2588') {
                // The lower half starts where the upper half ends, also with an odd height
                Fill(result, character == '\u2584' ? h / 2 : h - Eighths(character - '\u2580', h), h - 1, 0, w - 1);
            } else if (character >= '\u2589' && character <= '\u258f') {
                Fill(result, 0, h - 1, 0, Eighths('\u2590' - character, w) - 1);
            } else if (character >= '\u2591' && character <= '\u2593') {
                Shade(result, character - '\u2590');
            } else {
                return null;
            }
            return result;
        }

        // Gap between double lines: about as wide as a line, so that both lines stand in the middle
        private static int Gap(int length, int line) {
            int gap = Math.Max(2, line);
            return ((length - gap) & 1) == 0 ? gap : gap + 1;
        }

        // Converts eighths of a length to pixels: at least one, and only eight eighths fill the box
        private static int Eighths(int count, int length) {
            // The left half ends where the right half starts, also with an odd width
            int pixels = count == 4 ? length / 2 : Math.Max(1, (count * length + 4) / 8);
            return count < 8 ? Math.Min(length - 1, pixels) : pixels;
        }

        // Fills or clears the arms of a line character from the crossing to the edges of the box
        private static void Band(bool[,] cell, int arms, int x0, int x1, int y0, int y1, bool value) {
            for (int r = 0; r < cell.GetLength(0); r++) {
                for (int c = 0; c < cell.GetLength(1); c++) {
                    bool across = r >= y0 && r <= y1 && (c >= x0 || (arms & Left) != 0) && (c <= x1 || (arms & Right) != 0) && (arms & (Left | Right)) != 0;
                    bool along = c >= x0 && c <= x1 && (r >= y0 || (arms & Up) != 0) && (r <= y1 || (arms & Down) != 0) && (arms & (Up | Down)) != 0;
                    if (across || along) {
                        cell[r, c] = value;
                    }
                }
            }
        }

        // Draws a round corner; the arc is drawn for down and right and then mirrored
        private static void Arc(bool[,] cell, int w, int h, int stem, int bar, int x, int y, int index) {
            bool toRight = index == 0 || index == 2;
            bool toDown = index < 2;
            int radius = w < 8 ? 1 : w < 10 ? 2 : w < 20 ? Math.Max(3, stem) : w / 2;
            // In a flat or a narrow box the arc ends before the edge, so the stroke still reaches the neighbour
            radius = Math.Max(1, Math.Min(radius, Math.Min(Math.Min(h - 1 - y, y + bar - 1), Math.Min(w - 1 - x, x + stem - 1))));
            for (int r = 0; r < h; r++) {
                for (int c = 0; c < w; c++) {
                    // Distance from the outer edge of the corner
                    int dx = toRight ? c - x : x + stem - 1 - c;
                    int dy = toDown ? r - y : y + bar - 1 - r;
                    if (dx < 0 || dy < 0) {
                        continue;
                    }
                    bool ink = false;
                    if (dx >= radius || dy >= radius) {
                        // With one pixel strokes the inner pixel closes the corner, so the strokes do not meet only diagonally
                        ink = (dx < stem && dy >= radius) || (dy < bar && dx >= radius) || (radius == 1 && dx == 1 && dy == 1);
                    } else if (radius > 1) {
                        double px = radius - dx - 0.5;
                        double py = radius - dy - 0.5;
                        double innerX = radius - stem;
                        double innerY = radius - bar;
                        ink = px * px + py * py <= radius * radius && (innerX <= 0 || innerY <= 0 || px * px / (innerX * innerX) + py * py / (innerY * innerY) > 1.0);
                    }
                    cell[r, c] = ink;
                }
            }
        }

        // Draws lines from corner to corner; they meet the corners of the neighbours
        private static void Diagonals(bool[,] cell, int stem, bool rising, bool falling) {
            int h = cell.GetLength(0);
            int w = cell.GetLength(1);
            // Width of the stroke along the row, for a line that is as thick as a stem
            double reach = Math.Max(0.5, stem / 2.0 * Math.Sqrt(w * w + (double)h * h) / h);
            for (int r = 0; r < h; r++) {
                double centre = (r + 0.5) * w / h;
                for (int c = 0; c < w; c++) {
                    double left = c + 0.5 - centre;
                    double right = c + 0.5 - (w - centre);
                    // The half open interval gives exactly one pixel for a thin line
                    if ((falling && left > -reach && left <= reach) || (rising && right >= -reach && right < reach)) {
                        cell[r, c] = true;
                    }
                }
            }
        }

        // Fills a rectangle
        private static void Fill(bool[,] cell, int top, int bottom, int left, int right) {
            for (int r = top; r <= bottom; r++) {
                for (int c = left; c <= right; c++) {
                    cell[r, c] = true;
                }
            }
        }

        // Shades with 25, 50 and 75 percent (33 and 67 with odd widths); light and dark repeat in the box, so neighbours join
        private static void Shade(bool[,] cell, int level) {
            int w = cell.GetLength(1);
            for (int r = 0; r < cell.GetLength(0); r++) {
                for (int c = 0; c < w; c++) {
                    bool odd = (w & 1) != 0;
                    bool light = odd ? c % 3 == (r & 1) : w % 4 == 0 ? (c + 2 * (r & 1)) % 4 == 0 : (c & 1) == 0 && (r & 1) == 0;
                    bool dark = odd ? c % 3 == 1 + (r & 1) : w % 4 == 0 ? (c + 2 * (r & 1)) % 4 == 2 : (c & 1) == 1 && (r & 1) == 1;
                    cell[r, c] = level == 1 ? light : level == 2 ? ((r + c) & 1) == 0 : !dark;
                }
            }
        }
    }
}
