using System;

namespace BlockFont {
    // Draws characters for Sixel terminals: a character is Size cells wide and Size cells high, like the block fonts
    internal sealed class SixelRaster {
        // Pixel size of a cell in Windows Terminal and on the VT340
        public const int DefaultCellWidth = 10;
        public const int DefaultCellHeight = 20;

        // Fine rows and columns per pixel for smooth edges
        private const int SmoothSamples = 4;

        public readonly int Size;
        public readonly FontStyle Style;
        public readonly int BoxRows;
        public readonly int BoxColumns;

        // Number of grey steps between background and foreground, 1 for hard edges
        public readonly int Levels;
        private readonly FieldSpec field;
        private readonly int capTop;

        // Prepares the field for a size in cells and the pixel size of one cell
        public SixelRaster(int size, FontStyle style, int cellWidth, int cellHeight, bool smooth) {
            if (size < 2) {
                throw new ArgumentOutOfRangeException("size", "Sixel letters need at least two cells.");
            }
            if (cellWidth < 6 || cellHeight < 12) {
                throw new ArgumentOutOfRangeException("cellWidth", "The smallest cell has 6 x 12 pixels.");
            }
            Size = size;
            Style = style;
            BoxRows = size * cellHeight;
            BoxColumns = size * cellWidth;
            int capRows = (int)Math.Round(BoxRows * 0.60, MidpointRounding.AwayFromZero);
            int stroke = Math.Max(1, (int)Math.Round(capRows / 9.0, MidpointRounding.AwayFromZero));
            field = new FieldSpec((int)Math.Round(BoxColumns * 0.72, MidpointRounding.AwayFromZero), capRows);
            // In a narrow box the width limits the stroke, otherwise a bar would be shorter than thick
            stroke = Math.Max(1, Math.Min(stroke, field.Columns / 4));
            field.StrokeWidth = stroke;
            field.BoldStrokeWidth = Math.Max(stroke + 1, Math.Min((int)Math.Round(capRows / 6.5, MidpointRounding.AwayFromZero), field.Columns / 3));
            field.Samples = smooth ? SmoothSamples : 1;
            Levels = field.Samples * field.Samples;
            capTop = (int)Math.Round(BoxRows * 0.20, MidpointRounding.AwayFromZero);
        }

        // Renders one character into its box; the values go from 0 for background to Levels for foreground
        public byte[,] RenderBox(char character) {
            byte[,] box = new byte[BoxRows, BoxColumns];
            GlyphBitmap glyph = BlockRenderer.Render(character, field, Style);
            int top;
            int bottom;
            int left;
            int right;
            if (!glyph.FindBox(out top, out bottom, out left, out right)) {
                return box;
            }
            int samples = field.Samples;
            int columnShift = FindShift(character) - glyph.OriginColumn / samples;
            // A slanted descender or accent must not leave the box
            columnShift = Math.Max(-(left / samples), Math.Min(columnShift, BoxColumns - 1 - right / samples));
            int rowShift = capTop - glyph.CapRow / samples;
            for (int r = top; r <= bottom; r++) {
                int row = r / samples + rowShift;
                if (row < 0 || row >= BoxRows) {
                    continue;
                }
                for (int c = left; c <= right; c++) {
                    int column = c / samples + columnShift;
                    if (glyph.Pixels[r, c] && column >= 0 && column < BoxColumns) {
                        box[row, column]++;
                    }
                }
            }
            return box;
        }

        // Column of the letter origin: the upright letter without its accent stands in the middle, on whole pixels, so stems stay sharp
        private int FindShift(char character) {
            char mark;
            GlyphBitmap upright = BlockRenderer.Render(LargeMarks.FindBase(character, out mark), field, Style & ~FontStyle.Italic);
            int top;
            int bottom;
            int left;
            int right;
            upright.FindBox(out top, out bottom, out left, out right);
            int first = left / field.Samples;
            int shift = (BoxColumns - (right / field.Samples - first + 1)) / 2 - first;
            // A slanted letter turns around the middle of its height
            return (Style & FontStyle.Italic) == 0 ? shift : shift - (int)Math.Round(LargeLayer.Slope * field.CapRows / 2.0, MidpointRounding.AwayFromZero);
        }

        // Renders a line of text
        public byte[,] RenderText(string text) {
            byte[,] line = new byte[BoxRows, BoxColumns * text.Length];
            for (int i = 0; i < text.Length; i++) {
                byte[,] box = RenderBox(text[i]);
                for (int r = 0; r < BoxRows; r++) {
                    for (int c = 0; c < BoxColumns; c++) {
                        line[r, i * BoxColumns + c] = box[r, c];
                    }
                }
            }
            return line;
        }
    }
}
