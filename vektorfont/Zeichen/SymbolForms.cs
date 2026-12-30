using System;

namespace FontMischer {
    // Arrows, shapes and signs that the line font does not have, drawn from the measures of the cell
    internal static class SymbolForms {
        // Renders a symbol into the cell, or returns null for all other characters
        internal static bool[,] Render(char character, CellSpec cell) {
            bool[,] p = new bool[cell.Height, cell.Width];
            int stem = cell.Stem;
            int bar = cell.Bar;
            // A square drawing area: odd for one pixel strokes, even for two pixel strokes, in the middle of the capitals
            int side = Math.Min(cell.Columns, cell.CapRows);
            side -= (side - stem) & 1;
            int x = (cell.Width - 1 - side) / 2;
            int tall = side - ((side - bar) & 1);
            int y = cell.CapTop + (cell.CapRows - tall + 1) / 2;
            int half = (side - 1) / 2;
            int head = Math.Max(1, side / 3);
            if (cell.CapRows > 12 && Large(p, character, cell)) {
                return p;
            }
            switch (character) {
                case '\u2190':
                case '\u2192':
                case '\u2194':
                    int row = y + (tall - bar) / 2;
                    if (character == '\u2194') {
                        // Two heads need the full width and stay smaller
                        side = cell.Columns;
                        x = (cell.Width - 1 - side) / 2;
                        head = Math.Max(1, (side - 2 * stem) / 3);
                    }
                    Fill(p, row, row + bar - 1, x, x + side - 1);
                    for (int i = 0; i <= head; i++) {
                        if (character != '\u2192') {
                            Fill(p, row - i, row - i, x + i, x + i + stem - 1);
                            Fill(p, row + bar - 1 + i, row + bar - 1 + i, x + i, x + i + stem - 1);
                        }
                        if (character != '\u2190') {
                            Fill(p, row - i, row - i, x + side - i - stem, x + side - 1 - i);
                            Fill(p, row + bar - 1 + i, row + bar - 1 + i, x + side - i - stem, x + side - 1 - i);
                        }
                    }
                    return p;
                case '\u2191':
                case '\u2193':
                case '\u2195':
                    int column = x + (side - stem) / 2;
                    int low = cell.CapTop + cell.CapRows - 1;
                    Fill(p, cell.CapTop, low, column, column + stem - 1);
                    for (int i = 0; i <= head; i++) {
                        if (character != '\u2193') {
                            Fill(p, cell.CapTop + i, cell.CapTop + i, column - i, column + stem - 1 + i, stem);
                        }
                        if (character != '\u2191') {
                            Fill(p, low - i, low - i, column - i, column + stem - 1 + i, stem);
                        }
                    }
                    return p;
                case '\u25b2':
                case '\u25bc':
                    int thick = Math.Max(1, Math.Min((int)Math.Round(0.8 * side / (half + 1), MidpointRounding.AwayFromZero), cell.CapRows / (half + 1)));
                    int first = cell.CapTop + (cell.CapRows - thick * (half + 1) + 1) / 2;
                    for (int i = 0; i <= half; i++) {
                        int r = first + thick * (character == '\u25b2' ? i : half - i);
                        Fill(p, r, r + thick - 1, x + half - i, x + side - 1 - half + i);
                    }
                    return p;
                case '\u25c4':
                case '\u25ba':
                    int reach = Math.Min(half, (cell.CapRows - 1) / 2);
                    int wide = stem > 1 && 2 * (reach + 1) <= cell.Columns ? 2 : 1;
                    int start = (cell.Width - 1 - wide * (reach + 1)) / 2;
                    int middle = cell.CapTop + (cell.CapRows - 1) / 2;
                    for (int i = 0; i <= reach; i++) {
                        int c = start + wide * (character == '\u25c4' ? i : reach - i);
                        Fill(p, middle - i, middle + i + (cell.CapRows + 1) % 2, c, c + wide - 1);
                    }
                    return p;
                case '\u25c6':
                    for (int r = 0; r < side; r++) {
                        int cut = Math.Max(half - r, r - (side - 1 - half));
                        Fill(p, y + r, y + r, x + Math.Max(0, cut), x + side - 1 - Math.Max(0, cut));
                    }
                    return p;
                case '\u25cf':
                case '\u25cb':
                    Disc(p, x, y, side, stem, bar, character == '\u25cb');
                    return p;
                case '\u2610':
                case '\u2612':
                    Fill(p, y, y + side - 1, x, x + side - 1);
                    Clear(p, y + bar, y + side - 1 - bar, x + stem, x + side - 1 - stem);
                    if (character == '\u2612') {
                        for (int i = bar + (side > 7 ? 1 : 0); i < side - bar - (side > 7 ? 1 : 0); i++) {
                            int from = Math.Min(i, side - 1 - i);
                            p[y + i, x + from] = true;
                            p[y + i, x + side - 1 - from] = true;
                        }
                    }
                    return p;
                case '\u2717':
                    for (int i = 0; i < side; i++) {
                        int from = Math.Min(i, side - 1 - i);
                        Fill(p, y + i, y + i, x + from, x + Math.Min(side - 1, from + stem - 1));
                        Fill(p, y + i, y + i, x + Math.Max(0, side - from - stem), x + side - 1 - from);
                    }
                    return p;
                case '\u2713':
                    int foot = side / 3;
                    int bottom = y + side - 1 - (side > 5 ? 1 : 0);
                    for (int i = 0; i <= foot; i++) {
                        Fill(p, bottom - i, bottom - i + bar - 1, x + foot - i, x + foot - i + stem - 1);
                    }
                    for (int i = 0; x + foot + i + stem - 1 < x + side; i++) {
                        Fill(p, bottom - i, bottom - i + bar - 1, x + foot + i, x + foot + i + stem - 1);
                    }
                    return p;
                case '\u2264':
                case '\u2265':
                    Compare(p, cell, character == '\u2264');
                    return p;
                case '\ufffd':
                    Unknown(p, cell);
                    return p;
                case '\u2665':
                    Heart(p, x, y, side);
                    return p;
                default:
                    return null;
            }
        }

        // Draws the second replacement character: a frame as high as a capital, with a cross in it
        internal static bool[,] RenderSubstitute(CellSpec cell) {
            bool[,] p = new bool[cell.Height, cell.Width];
            int stem = cell.Stem;
            int left = Math.Max(0, (cell.Width - cell.Columns) / 2);
            int right = left + cell.Columns - 1;
            int low = cell.CapTop + cell.CapRows - 1;
            Fill(p, cell.CapTop, low, left, right);
            Clear(p, cell.CapTop + cell.Bar, low - cell.Bar, left + stem, right - stem);
            // A frame with only one free column stays empty
            for (int r = cell.CapTop; r <= low && cell.Columns > 2 * stem + 1; r++) {
                int from = left + (r - cell.CapTop) * (cell.Columns - stem) / Math.Max(1, cell.CapRows - 1);
                Fill(p, r, r, from, from + stem - 1);
                Fill(p, r, r, left + right - from - stem + 1, left + right - from);
            }
            return p;
        }

        // Signs with room for real forms: smooth triangles, round dots and strokes with full thickness; returns false for all others
        private static bool Large(bool[,] p, char character, CellSpec cell) {
            int stem = cell.Stem;
            int wide = cell.Columns;
            int left = (cell.Width - 1 - wide) / 2;
            int low = cell.CapTop + cell.CapRows - 1;
            int size;
            int top;
            switch (character) {
                case '\u25b2':
                case '\u25bc':
                    size = Math.Min(cell.CapRows - 2, wide);
                    top = cell.CapTop + (cell.CapRows - size + 1) / 2;
                    for (int r = 0; r < size; r++) {
                        int cut = (int)((size - 1 - r) * (wide - 1) / (2.0 * size));
                        int row = character == '\u25b2' ? top + r : top + size - 1 - r;
                        Fill(p, row, row, left + cut, left + wide - 1 - cut);
                    }
                    return true;
                case '\u25c4':
                case '\u25ba':
                    size = Math.Min(cell.CapRows - 2, wide + 1);
                    top = cell.CapTop + (cell.CapRows - size + 1) / 2;
                    for (int c = 0; c < wide; c++) {
                        int cut = (int)((wide - 1 - c) * (size - 1) / (2.0 * wide));
                        int column = character == '\u25c4' ? left + c : left + wide - 1 - c;
                        Fill(p, top + cut, top + size - 1 - cut, column, column);
                    }
                    return true;
                case '\u2717':
                case '\u2612':
                    size = Math.Min(wide, cell.CapRows);
                    top = cell.CapTop + (cell.CapRows - size + 1) / 2;
                    int inset = 0;
                    int thick = stem;
                    if (character == '\u2612') {
                        Fill(p, top, top + size - 1, left, left + wide - 1);
                        Clear(p, top + cell.Bar, top + size - 1 - cell.Bar, left + stem, left + wide - 1 - stem);
                        inset = stem + (wide - 2 * stem > 5 ? 1 : 0);
                        thick = wide - 2 * inset > 6 ? 2 : 1;
                    }
                    int side = size - 2 * inset;
                    for (int i = 0; i < side; i++) {
                        int from = i * (side - thick) / (side - 1);
                        Fill(p, top + inset + i, top + inset + i, left + inset + from, left + inset + from + thick - 1);
                        Fill(p, top + inset + i, top + inset + i, left + inset + side - thick - from, left + inset + side - 1 - from);
                    }
                    return true;
                case '\u00b0':
                    size = Math.Max(2 * stem + 2, (int)Math.Round(cell.CapRows * 0.36));
                    size -= (size - wide) & 1;
                    Disc(p, left + (wide - size) / 2, cell.CapTop, size, stem > 2 ? stem - 1 : stem, stem > 2 ? stem - 1 : stem, true);
                    return true;
                case '\u2022':
                    size = (int)Math.Round(cell.CapRows * 0.45);
                    size -= (size - wide) & 1;
                    Disc(p, left + (wide - size) / 2, cell.CapTop + (cell.CapRows - size + 1) / 2, size, stem, stem, false);
                    return true;
                case '\u2026':
                    for (int i = 0; i < 3; i++) {
                        int c = left + i * (wide - stem) / 2;
                        Fill(p, low - stem + 1, low, c, c + stem - 1);
                    }
                    return true;
                default:
                    return false;
            }
        }

        // Draws an angle with a bar below it
        private static void Compare(bool[,] p, CellSpec cell, bool less) {
            int arm = cell.CapRows > 9 ? 3 : 2;
            int x = (cell.Width - 1 - cell.Columns) / 2;
            int run = Math.Max(cell.Stem, (cell.Columns + arm) / (arm + 1));
            int rows = 2 * arm + 1 + cell.Bar - 1 + 1 + cell.Bar;
            int top = cell.CapTop + Math.Max(0, (cell.CapRows - rows + 1) / 2);
            for (int i = 0; i <= arm; i++) {
                int from = i * (cell.Columns - run) / arm;
                int c = less ? x + from : x + cell.Columns - run - from;
                Fill(p, top + arm - i, top + arm - i + cell.Bar - 1, c, c + run - 1);
                Fill(p, top + arm + i, top + arm + i + cell.Bar - 1, c, c + run - 1);
            }
            Fill(p, top + rows - cell.Bar, top + rows - 1, x, x + cell.Columns - 1);
        }

        // Draws the replacement character: a filled box with an empty question mark
        private static void Unknown(bool[,] p, CellSpec cell) {
            string[] mark = new string[] { "##.", "..#", ".#.", "...", ".#." };
            int x = (cell.Width - 1 - cell.Columns) / 2;
            int zoomX = cell.Columns >= 10 ? Math.Max(2, cell.Stem) : 1;
            int zoomY = cell.Bar == 1 ? 1 : Math.Max(2, Math.Min(cell.Bar, (cell.CapRows - 4) / 5));
            // In a flat box the mark gets smaller, so it stays inside
            zoomY = Math.Max(1, Math.Min(zoomY, cell.CapRows / 5));
            zoomX = cell.Bar == 1 ? zoomX : Math.Min(zoomX, zoomY);
            int left = x + (cell.Columns - 3 * zoomX) / 2;
            int top = cell.CapTop + (cell.CapRows - 5 * zoomY) / 2;
            Fill(p, cell.CapTop, cell.CapTop + cell.CapRows - 1, x, x + cell.Columns - 1);
            // The smallest box has no room for the question mark and stays solid
            for (int r = 0; r < 5 && cell.CapRows >= 5; r++) {
                for (int c = 0; c < 3; c++) {
                    if (mark[r][c] == '#') {
                        Clear(p, top + r * zoomY, top + (r + 1) * zoomY - 1, left + c * zoomX, left + (c + 1) * zoomX - 1);
                    }
                }
            }
        }

        // Draws a filled circle or a ring
        private static void Disc(bool[,] p, int x, int y, int side, int stem, int bar, bool ring) {
            double radius = side / 2.0;
            double inX = radius - stem;
            double inY = radius - bar;
            for (int r = 0; r < side; r++) {
                for (int c = 0; c < side; c++) {
                    double dx = c + 0.5 - radius;
                    double dy = r + 0.5 - radius;
                    bool inside = dx * dx + dy * dy <= radius * radius + 0.3;
                    bool hole = inX > 0 && inY > 0 && dx * dx / (inX * inX) + dy * dy / (inY * inY) <= 1.05;
                    if (inside && !(ring && hole)) {
                        p[y + r, x + c] = true;
                    }
                }
            }
        }

        // Draws a heart: two bows and a point
        private static void Heart(bool[,] p, int x, int y, int side) {
            int lobe = side / 2;
            int round = Math.Max(1, side / 5);
            int full = Math.Max(1, side / 4);
            for (int i = 0; i < round; i++) {
                int cut = round - i;
                Fill(p, y + i, y + i, x + cut, x + lobe - cut + (side % 2 == 0 ? -1 : -1) + (side < 7 ? 1 : 0));
                Fill(p, y + i, y + i, x + side - lobe + cut - (side < 7 ? 1 : 0), x + side - 1 - cut);
            }
            for (int i = 0; i < full; i++) {
                Fill(p, y + round + i, y + round + i, x, x + side - 1);
            }
            for (int i = 1; x + i <= x + side - 1 - i; i++) {
                Fill(p, y + round + full + i - 1, y + round + full + i - 1, x + i, x + side - 1 - i);
            }
        }

        // Fills a rectangle
        private static void Fill(bool[,] p, int top, int bottom, int left, int right) {
            for (int r = Math.Max(0, top); r <= bottom && r < p.GetLength(0); r++) {
                for (int c = Math.Max(0, left); c <= right && c < p.GetLength(1); c++) {
                    p[r, c] = true;
                }
            }
        }

        // Fills only the two ends of a row
        private static void Fill(bool[,] p, int top, int bottom, int left, int right, int width) {
            Fill(p, top, bottom, left, left + width - 1);
            Fill(p, top, bottom, right - width + 1, right);
        }

        // Clears a rectangle
        private static void Clear(bool[,] p, int top, int bottom, int left, int right) {
            for (int r = Math.Max(0, top); r <= bottom && r < p.GetLength(0); r++) {
                for (int c = Math.Max(0, left); c <= right && c < p.GetLength(1); c++) {
                    p[r, c] = false;
                }
            }
        }
    }
}
