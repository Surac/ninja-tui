using System;
using System.Collections.Generic;
using BlockFont;

namespace FontMischer {
    // Letters for any box size, computed from the line vectors with the rules of the hand-made fonts
    internal sealed class ComputedRaster {
        // Fields up to this number of cap rows use the construction plans, larger ones real strokes
        private const int SmallQuadRows = 7;

        // Letters with fewer columns have no room for strokes with two columns
        private const int NarrowColumns = 6;

        internal readonly int Rows;
        internal readonly int Columns;

        // Thickness of vertical and horizontal strokes in pixels
        internal int Stem;
        internal int Bar;
        private readonly FieldSpec field;

        // Field for letters that would touch the next one; null for large boxes
        private readonly FieldSpec narrow;
        private readonly BlockFont.FontStyle style;
        private readonly int above;

        // True if bold letters are regular letters with wider strokes
        private bool smear;

        // Rows that are drawn for each row of the result: a quadrant pixel is two times as high as wide
        private readonly int fine;

        // Prepares the zones of a box; throws an ArgumentException if the letters would not be legible
        internal ComputedRaster(int columns, int rows, double pixelShape, BlockFont.FontStyle style) {
            if (columns < 4 || rows < 6) {
                throw new ArgumentException("The smallest box has 4 x 6 pixels.");
            }
            Columns = columns;
            Rows = rows;
            this.style = style;
            int capRows = Math.Max(5, (int)Math.Round(rows * 0.69));
            // The smallest box uses its only free row for tails, as the hand-made fonts do
            above = rows < 8 ? 0 : Math.Min(rows - capRows - 1, Math.Max(1, (int)Math.Round(rows * 0.1)));
            int wide = Math.Max(3, columns - Math.Max(1, (int)Math.Round(columns * 0.2)));
            bool large = capRows >= LargeLayer.SmallestRows;
            fine = 1;
            if (style != BlockFont.FontStyle.Regular && wide < 4) {
                throw new ArgumentException("Bold and italic letters need at least five columns.");
            }
            if (pixelShape > 0.9 && (style & BlockFont.FontStyle.Bold) != 0 && capRows <= 5 && wide < 5) {
                // The three stems of m and w would grow together to a solid block
                throw new ArgumentException("The box is too small for bold letters.");
            }
            if (pixelShape < 0.6 && capRows > SmallQuadRows && wide >= NarrowColumns) {
                fine = 2;
                large = true;
            }
            if (large && (wide < 4 || capRows > 6 * wide * pixelShape)) {
                throw new ArgumentException("The box is too narrow for its height.");
            }
            field = BuildField(wide, capRows, pixelShape, large);
            narrow = wide > 4 && !large ? BuildField(wide - 1, capRows, pixelShape, large) : null;
        }

        // Sets the zones and strokes for one letter width
        private FieldSpec BuildField(int wide, int capRows, double pixelShape, bool large) {
            FieldSpec field = new FieldSpec(wide, capRows * fine);
            field.RowUnit = fine;
            Stem = 1;
            Bar = 1;
            if (large) {
                // With fine rows the stroke has an even number of rows, so every bar keeps the same thickness
                // In a narrow box the width limits the stroke, so that the openings of the letters stay visible
                Bar = Math.Max(1, Math.Min((int)Math.Round(capRows / 9.0), wide / 4 / fine));
                Stem = Bar * fine;
                field.StrokeWidth = Stem;
                field.BoldStrokeWidth = Math.Min(Math.Max(Stem + fine, (int)Math.Round(capRows / 6.5) * fine), wide / 3 / fine * fine);
                if ((style & BlockFont.FontStyle.Bold) != 0 && field.BoldStrokeWidth <= Stem) {
                    if (wide < 8) {
                        throw new ArgumentException("The box is too narrow for bold letters.");
                    }
                    // No room for a thicker pen: a letter one column narrower gets one more pixel on the right of every stroke
                    smear = true;
                    field.Columns = wide - 1;
                    field.SmallColumns = wide - 2;
                }
                field.XRow = (int)Math.Round(0.36 * capRows) * fine;
            } else {
                // Small letters get four of five rows, otherwise an e has no room for its three bars
                field.XRow = capRows == 5 ? 1 : (int)Math.Round(capRows * 0.3);
                field.SmallColumns = wide < 7 ? wide : wide - 1;
                field.RowsAbove = above;
                field.DescenderRows = Math.Max(1, Rows - capRows - above);
                field.PixelWidth = pixelShape;
                field.PixelHeight = 1.0;
                field.BoldColumns = Math.Min(Columns - 1, field.BoldColumns);
                field.BoldSmallColumns = Math.Min(Columns - 1, field.BoldSmallColumns);
            }
            return field;
        }

        // Renders one character of the line font into the box
        internal bool[,] Render(char character) {
            bool[,] result = new bool[Rows, Columns];
            GlyphBitmap glyph = field.CapRows >= LargeLayer.SmallestRows || fine > 1 ? LargeLayer.Render(character, field, smear ? style & ~BlockFont.FontStyle.Bold : style) : StyleLayer.Render(character, field, style);
            int top;
            int bottom;
            int left;
            int right;
            if (!glyph.FindBox(out top, out bottom, out left, out right)) {
                return result;
            }
            // Bold letters need a free column to the next letter, a regular italic letter may touch the edge
            int widest = style == BlockFont.FontStyle.Italic ? Columns : Columns - 1;
            if (narrow != null && right - left + 1 > widest) {
                // Three stems have no room for bold: the thin letter gets a thick left side
                bool threeStems = "mwMW".IndexOf(character) >= 0 && (style & BlockFont.FontStyle.Bold) != 0;
                GlyphBitmap slim = threeStems ? ThickenLeft(StyleLayer.Render(character, narrow, style & ~BlockFont.FontStyle.Bold)) : StyleLayer.Render(character, narrow, style);
                int slimTop;
                int slimBottom;
                int slimLeft;
                int slimRight;
                if (slim.FindBox(out slimTop, out slimBottom, out slimLeft, out slimRight) && slimRight - slimLeft < right - left) {
                    glyph = slim;
                    top = slimTop;
                    bottom = slimBottom;
                    left = slimLeft;
                    right = slimRight;
                }
            }
            // Row numbers count from the cap line, one for each row of the result
            List<int> rows = new List<int>();
            int first = (int)Math.Floor((top - glyph.CapRow) / (double)fine);
            for (int r = first; glyph.CapRow + r * fine <= bottom; r++) {
                // Below the middle of a symmetric character the last fine row counts, so both halves look the same
                bool lower = fine > 1 && BlockRenderer.HasHorizontalAxis(character) && 2 * r * fine > top + bottom - 2 * glyph.CapRow - fine;
                rows.Add(glyph.CapRow + r * fine + (lower ? fine - 1 : 0));
            }
            first += above;
            // An accent above the box, or a tail below it: the letter gets shorter, one of two equal rows is removed
            while (first < 0 && RemoveTwin(glyph, rows)) {
                first++;
            }
            while (first + rows.Count > Rows && RemoveTwin(glyph, rows)) {
            }
            first = Math.Max(0, Math.Min(first, Rows - rows.Count));
            int extra = smear ? 1 : 0;
            int shift = (Columns - (right + extra - left + 1)) / 2 - left;
            if (glyph.KeepsPosition) {
                shift = 0;
            }
            for (int i = 0; i < rows.Count && first + i < Rows; i++) {
                for (int c = left; c <= right + extra; c++) {
                    if ((glyph.IsSet(rows[i], c) || (smear && glyph.IsSet(rows[i], c - 1))) && c + shift >= 0 && c + shift < Columns) {
                        result[first + i, c + shift] = true;
                    }
                }
            }
            return result;
        }

        // Adds one pixel to the left of the first pixel of every row
        private static GlyphBitmap ThickenLeft(GlyphBitmap thin) {
            GlyphBitmap result = new GlyphBitmap(thin.Rows, thin.Columns + 1, thin.CapRow);
            for (int r = 0; r < thin.Rows; r++) {
                bool started = false;
                for (int c = 0; c < thin.Columns; c++) {
                    if (thin.Pixels[r, c]) {
                        result.Pixels[r, c + 1] = true;
                        if (!started) {
                            result.Pixels[r, c] = true;
                        }
                        started = true;
                    }
                }
            }
            return result;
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
                    same &= glyph.IsSet(rows[i], c) == glyph.IsSet(rows[i - 1], c);
                    ink |= glyph.IsSet(rows[i], c);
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
    }
}
