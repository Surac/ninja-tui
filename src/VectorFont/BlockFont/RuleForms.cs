using System;
using System.Collections.Generic;

namespace BlockFont {
    // Letters without a hand-made form for the half block fonts and quadrant 2, drawn with the rules of the hand-made ones:
    // a stem is half a cell wide, a bar is half a cell high, and a cell is empty, upper, lower, left, right or full
    internal static class RuleForms {
        // Letters with three stems or crossing slopes: bold stems of a full cell would fill them
        private const string ThreeStems = "\u0416\u0428\u0429\u0424\u042e\u042b\u040a\u0409\u0402\u0436\u0448\u0449\u0444\u044e\u044b\u045a\u0459\u03c8\u03a8\u03c9\u03ce\u03c6\u03a6\u0445\u03c7\u043c\u0414";

        // Renders a letter for a half block font; two pixel columns and two pixel rows for each cell
        internal static bool[,] RenderHalf(char character, int size, FontStyle style) {
            // Signs have many slopes, so they are drawn with whole cells and look the same in every style
            bool sign = BlockRenderer.IsSign(character);
            bool bold = (style & FontStyle.Bold) != 0 && !sign;
            bool italic = (style & FontStyle.Italic) != 0 && !sign;
            // Bold stems are a full cell wide, except in size 3, where the thin letter gets a thick left side
            bool wideStems = sign || (bold && size > 3 && ThreeStems.IndexOf(character) < 0);
            int capRows = size == 5 ? 8 : 6;
            FieldSpec field = new FieldSpec(wideStems ? Math.Max(3, size - 1) : italic && size == 5 ? 6 : size * 2 - 2, capRows);
            if (size > 3 && !italic && field.Columns > 3 && (character == '\u03b8' || (char.IsLower(character) && LargeMarks.HasMark(character)))) {
                // A capital gives up rows for its mark, so the small letter must be narrower to look different
                field.Columns -= wideStems ? 1 : 2;
            }
            field.XRow = 2;
            field.DescenderRows = size == 3 ? 0 : 2;
            field.RowsAbove = 0;
            field.SmallColumns = field.Columns;
            field.PixelWidth = wideStems ? 1.0 : 0.5;
            field.EvenMarks = true;
            int room = Math.Max(3, size - 1);
            GlyphBitmap glyph = StyleLayer.Render(character, field, FontStyle.Regular);
            bool[,] pixels = new bool[size * 2, size * 2];
            int top;
            int bottom;
            int left;
            int right;
            if (!glyph.FindBox(out top, out bottom, out left, out right)) {
                return pixels;
            }
            List<int> rows = new List<int>();
            for (int r = top; r <= bottom; r++) {
                rows.Add(r);
            }
            int first = Fit(glyph, rows, top - glyph.CapRow, size * 2);
            int width = right - left + 1;
            // Stems stand on odd columns, so a letter with an odd width starts one column further to the left
            int start = width <= 3 ? (size * 2 - width) / 2 : 1 + Math.Max(0, (size * 2 - 2 - width) / 2) / 2 * 2;
            start = Math.Min(start, Math.Max(0, size * 2 - width));
            for (int i = 0; i < rows.Count; i++) {
                int row = first + i;
                int lean = !italic ? 0 : size == 4 ? (row < 2 ? 1 : 0) : Math.Max(0, 2 - row / 2);
                for (int c = left; c <= right; c++) {
                    if (!glyph.Pixels[rows[i], c]) {
                        continue;
                    }
                    int column = wideStems ? (c - left + Math.Max(0, (room - width) / 2)) * 2 : c - left + start;
                    for (int k = 0; k < (wideStems ? 2 : 1); k++) {
                        if (column >= 0 && column + k + lean < size * 2) {
                            pixels[row, column + k + lean] = true;
                        }
                    }
                }
            }
            bool[,] cells = SnapCells(pixels, bold && !wideStems);
            if (!italic && !(bold && !wideStems)) {
                FoldCells(cells, pixels, character);
            }
            return cells;
        }

        // Makes the cells symmetric; an axis works only if it is the border or the middle of a cell for all cells of the box
        private static void FoldCells(bool[,] cells, bool[,] pixels, char character) {
            int index = ExtraVectors.Characters.IndexOf(character);
            if (index < 0) {
                return;
            }
            StrokeSet set = new StrokeSet(character, 8, 16);
            set.FindRuns();
            if (set.HasCentre(true, 4.0)) {
                return;
            }
            int axes = set.Axes;
            int size = cells.GetLength(0);
            for (int axis = 1; axis <= 4; axis *= 2) {
                int top = size;
                int bottom = -1;
                int left = size;
                int right = -1;
                for (int r = 0; r < size; r++) {
                    for (int c = 0; c < size; c++) {
                        if (pixels[r, c]) {
                            top = Math.Min(top, r);
                            bottom = r;
                            left = Math.Min(left, c);
                            right = Math.Max(right, c);
                        }
                    }
                }
                bool evenColumns = (left + right) % 2 == 1;
                bool evenRows = (top + bottom) % 2 == 1;
                if ((axes & axis) == 0 || bottom < 0 || (axis != 2 && !evenColumns) || (axis != 1 && !evenRows)) {
                    continue;
                }
                // The half that fits the pixels better is the model for the other one
                int[] errors = new int[2];
                for (int r = 0; r < size; r++) {
                    for (int c = 0; c < size; c++) {
                        errors[IsFirst(axis, r, c, top + bottom, left + right) ? 0 : 1] += cells[r, c] != pixels[r, c] ? 1 : 0;
                    }
                }
                bool model = errors[0] <= errors[1];
                bool[,] source = (bool[,])cells.Clone();
                int parts = CountShape(cells, false);
                int holes = CountShape(cells, true);
                for (int r = 0; r < size; r++) {
                    for (int c = 0; c < size; c++) {
                        if (IsFirst(axis, r, c, top + bottom, left + right) != model) {
                            int row = axis == 1 ? r : top + bottom - r;
                            int column = axis == 2 ? c : left + right - c;
                            cells[r, c] = row >= 0 && row < size && column >= 0 && column < size && source[row, column];
                        }
                    }
                }
                // A form stays as it was if it loses a part or an enclosed area, or the gap to the next letter
                bool touches = false;
                for (int r = 0; r < size; r++) {
                    touches |= cells[r, size - 1] && !source[r, size - 1];
                }
                if (touches || CountShape(cells, false) != parts || CountShape(cells, true) != holes) {
                    Array.Copy(source, cells, source.Length);
                }
            }
        }

        // Counts the parts or the enclosed areas
        private static int CountShape(bool[,] cells, bool holes) {
            GlyphBitmap bitmap = new GlyphBitmap(cells.GetLength(0), cells.GetLength(1), 0);
            Array.Copy(cells, bitmap.Pixels, cells.Length);
            return holes ? bitmap.CountHoles() : bitmap.CountParts();
        }

        // True if a pixel lies before the axis
        private static bool IsFirst(int axis, int row, int column, int rowSum, int columnSum) {
            return axis == 1 ? column * 2 < columnSum : row * 2 < rowSum;
        }

        // Renders a letter for quadrant 2: three columns and four rows
        internal static bool[,] RenderSmall(char character) {
            FieldSpec field = new FieldSpec(3, 5);
            field.XRow = 1;
            field.DescenderRows = 1;
            field.RowsAbove = 0;
            field.PixelWidth = 0.5;
            GlyphBitmap glyph = StyleLayer.Render(character, field, FontStyle.Regular);
            bool[,] pixels = new bool[4, 4];
            int top;
            int bottom;
            int left;
            int right;
            if (!glyph.FindBox(out top, out bottom, out left, out right)) {
                return pixels;
            }
            List<int> rows = new List<int>();
            for (int r = top; r <= bottom; r++) {
                rows.Add(r);
            }
            Fit(glyph, rows, top - glyph.CapRow, 4);
            while (rows.Count > 4) {
                // Without two equal rows the second row from the bottom goes
                rows.RemoveAt(rows.Count - 2);
            }
            for (int i = 0; i < rows.Count; i++) {
                for (int c = left; c <= right && c - left < 4; c++) {
                    pixels[4 - rows.Count + i, c - left + (right - left < 2 ? 1 : 0)] = glyph.Pixels[rows[i], c];
                }
            }
            return pixels;
        }

        // Removes equal rows until the letter fits into the box; returns its first row
        private static int Fit(GlyphBitmap glyph, List<int> rows, int first, int room) {
            while ((first < 0 || first + rows.Count > room) && RemoveTwin(glyph, rows)) {
                first = first < 0 ? first + 1 : first;
            }
            while (rows.Count > room) {
                rows.RemoveAt(rows.Count / 2);
            }
            return Math.Max(0, Math.Min(first, room - rows.Count));
        }

        // Removes one row that is equal to the row above it; the longest run of equal rows loses first
        private static bool RemoveTwin(GlyphBitmap glyph, List<int> rows) {
            int best = -1;
            int longest = 1;
            int run = 1;
            for (int i = 1; i < rows.Count; i++) {
                bool same = true;
                bool ink = false;
                for (int c = 0; c < glyph.Columns; c++) {
                    same &= glyph.Pixels[rows[i], c] == glyph.Pixels[rows[i - 1], c];
                    ink |= glyph.Pixels[rows[i], c];
                }
                run = same && ink ? run + 1 : 1;
                if (run >= longest && run > 1) {
                    longest = run;
                    best = i;
                }
            }
            if (best < 0) {
                return false;
            }
            rows.RemoveAt(best);
            return true;
        }

        // Turns every cell into one of the six half block forms
        private static bool[,] SnapCells(bool[,] pixels, bool thickLeft) {
            int size = pixels.GetLength(0);
            bool[,] result = new bool[size, size];
            for (int r = 0; r < size; r += 2) {
                for (int c = 0; c < size; c += 2) {
                    bool a = pixels[r, c];
                    bool b = pixels[r, c + 1];
                    bool d = pixels[r + 1, c];
                    bool e = pixels[r + 1, c + 1];
                    int count = (a ? 1 : 0) + (b ? 1 : 0) + (d ? 1 : 0) + (e ? 1 : 0);
                    if (count == 1) {
                        // A single pixel goes on in the direction in which the stroke leaves the cell
                        int column = a || d ? c : c + 1;
                        int row = a || b ? r : r + 1;
                        int side = column == c ? c - 1 : c + 2;
                        int next = row == r ? r - 1 : r + 2;
                        bool across = side >= 0 && side < size && pixels[row, side];
                        bool along = next >= 0 && next < size && pixels[next, column];
                        if (across && !along) {
                            // The left end of a bar fills its cell, the right end stops before it, so a gap stays to the next letter
                            bool keep = side > column || c + 2 < size;
                            a = b = keep && row == r;
                            d = e = keep && row != r;
                        } else {
                            a = d = column == c;
                            b = e = column != c;
                        }
                    } else if (count == 2 && a == e) {
                        // A slope through the cell: the stem side wins
                        bool leftStem = (r > 0 && pixels[r - 1, c]) || (r + 2 < size && pixels[r + 2, c]);
                        a = d = leftStem;
                        b = e = !leftStem;
                    } else if (count == 3) {
                        bool leftFull = a && d;
                        bool upperFull = a && b;
                        int side = leftFull ? c - 1 : c + 2;
                        bool ends = side < 0 || side >= size || !(pixels[r, side] || pixels[r + 1, side]);
                        if (ends) {
                            // An outer corner stays a stem
                            a = d = leftFull;
                            b = e = !leftFull;
                        } else {
                            a = b = upperFull;
                            d = e = !upperFull;
                        }
                    }
                    if (thickLeft && c == 0 && b && e) {
                        a = d = true;
                    }
                    result[r, c] = a;
                    result[r, c + 1] = b;
                    result[r + 1, c] = d;
                    result[r + 1, c + 1] = e;
                }
            }
            return result;
        }
    }
}
