using System;
using System.Text;

namespace BlockFont {
    // Pixels per terminal cell: half 1 x 2, quad 2 x 2, sext 2 x 3
    internal enum CellKind {
        Half,
        Quad,
        Sext
    }

    // Box of a font size in the terminal and the conversion of pixels to block characters
    internal sealed class TerminalRaster {
        // Pixel fields of quadrants and sextants per kind and size: columns, cap rows, first small row, descender rows, small columns, rows above, left margin, box rows, box columns
        private static readonly int[,] Boxes = {
            { 1, 3, 5, 5, 1, 1, 5, 0, 0, 6, 6 },
            { 1, 4, 6, 6, 2, 1, 6, 1, 1, 8, 8 },
            { 1, 5, 7, 7, 2, 2, 7, 1, 1, 10, 10 },
            { 2, 2, 3, 5, 1, 1, 3, 0, 0, 6, 4 },
            { 2, 3, 5, 7, 2, 1, 5, 0, 0, 9, 6 },
            { 2, 4, 6, 8, 2, 2, 5, 2, 1, 12, 8 },
            { 2, 5, 7, 10, 3, 2, 6, 2, 1, 15, 10 }
        };

        // Block characters for the four pixels of a cell: 1 upper left, 2 upper right, 4 lower left, 8 lower right
        private const string QuadCharacters = " \u2598\u259d\u2580\u2596\u258c\u259e\u259b\u2597\u259a\u2590\u259c\u2584\u2599\u259f\u2588";

        public readonly CellKind Kind;
        public readonly int Size;
        public readonly FontStyle Style;
        public readonly FieldSpec Field;
        public readonly int BoxRows;
        public readonly int BoxColumns;
        private readonly string formKey;
        private readonly int leftMargin;
        private readonly int halfColumn;

        // Selects a legible raster; smaller ones need a seal instead of block letters
        public TerminalRaster(CellKind kind, int size) : this(kind, size, FontStyle.Regular) {
        }

        // Selects a legible raster for a style; bold needs at least four columns, slanted letters are not legible in size 2
        public TerminalRaster(CellKind kind, int size, FontStyle style) {
            if (kind == CellKind.Half) {
                halfColumn = HalfForms.FindColumn(size, style);
                if (halfColumn < 0) {
                    throw new ArgumentException("No legible block font for " + kind + " " + size + " " + style + ". Use a seal.");
                }
                Style = style;
                Kind = kind;
                Size = size;
                BoxRows = size * 2;
                BoxColumns = size * 2;
                return;
            }
            if (kind == CellKind.Quad && size == 2 && style == FontStyle.Regular) {
                Style = style;
                Kind = kind;
                Size = size;
                BoxRows = 4;
                BoxColumns = 4;
                return;
            }
            int index = -1;
            for (int i = 0; i < Boxes.GetLength(0); i++) {
                if (Boxes[i, 0] == (int)kind && Boxes[i, 1] == size) {
                    index = i;
                }
            }
            int needed = (style & FontStyle.Bold) != 0 ? 4 : 3;
            if (index < 0 || Boxes[index, 2] < needed || (size == 2 && style != FontStyle.Regular)) {
                throw new ArgumentException("No legible block font for " + kind + " " + size + " " + style + ". Use a seal.");
            }
            Style = style;
            Kind = kind;
            Size = size;
            formKey = (kind == CellKind.Quad ? "q" : "s") + size + "rbiz".Substring((int)style, 1);
            Field = new FieldSpec(Boxes[index, 2], Boxes[index, 3]);
            Field.XRow = Boxes[index, 4];
            Field.DescenderRows = Boxes[index, 5];
            Field.SmallColumns = Boxes[index, 6];
            Field.RowsAbove = Boxes[index, 7];
            Field.PixelWidth = kind == CellKind.Sext ? 3.0 : 1.0;
            Field.PixelHeight = kind == CellKind.Sext ? 4.0 : kind == CellKind.Quad ? 2.0 : 1.0;
            Field.Round = kind == CellKind.Sext && size >= 4;
            Field.BoldColumns = Field.Columns == 7 ? 8 : Field.Columns;
            Field.BoldSmallColumns = Field.Columns == 7 ? 7 : Field.Columns;
            leftMargin = Boxes[index, 8];
            BoxRows = Boxes[index, 9];
            BoxColumns = Boxes[index, 10];
        }

        // Renders a character into its fixed box
        public bool[,] RenderBox(char character) {
            if (!BlockRenderer.HasCharacter(character)) {
                throw new ArgumentException("The font has no character U+" + ((int)character).ToString("X4") + ".");
            }
            bool drawn = FontData.FileOrder.IndexOf(character) >= 0;
            if (Kind == CellKind.Half && !drawn) {
                return RuleForms.RenderHalf(character, Size, Style);
            }
            if (Kind == CellKind.Quad && Size == 2 && !drawn) {
                return RuleForms.RenderSmall(character);
            }
            if (Kind == CellKind.Half) {
                return HalfForms.Render(character, Size, halfColumn);
            }
            if (Kind == CellKind.Quad && Size == 2) {
                return SmallForms.Render(character);
            }
            bool[,] corrected = CorrectedForms.Find(formKey, character);
            if (corrected != null) {
                return corrected;
            }
            bool[,] box = RenderUpright(character);
            return (Style & FontStyle.Italic) == 0 || ItalicLayer.IsUpright(character) ? box : SlantBox(character, box);
        }

        // Slants a box: the baseline moves into the left margin, the cap line to the right; fewer steps if the character is too wide
        private bool[,] SlantBox(char character, bool[,] upright) {
            GlyphBitmap source = new GlyphBitmap(BoxRows, BoxColumns, Field.RowsAbove);
            Array.Copy(upright, source.Pixels, upright.Length);
            for (int steps = ItalicLayer.CountSteps(Field); steps > 0; steps--) {
                GlyphBitmap slanted = ItalicLayer.Shear(character, source, Field, steps);
                int top;
                int bottom;
                int left;
                int right;
                if (!slanted.FindBox(out top, out bottom, out left, out right) || right - left >= BoxColumns) {
                    continue;
                }
                int shift = Math.Max(-left, Math.Min(-leftMargin, BoxColumns - 1 - right));
                bool[,] box = new bool[BoxRows, BoxColumns];
                for (int r = top; r <= bottom; r++) {
                    for (int c = left; c <= right; c++) {
                        box[r, c + shift] = slanted.Pixels[r, c];
                    }
                }
                return box;
            }
            return upright;
        }

        // Renders a character without a slant; narrow characters stand in the middle of the field
        private bool[,] RenderUpright(char character) {
            FontStyle weight = Style & ~FontStyle.Italic;
            GlyphBitmap glyph = BlockRenderer.Render(character, Field, weight);
            bool[,] box = new bool[BoxRows, BoxColumns];
            int top;
            int bottom;
            int left;
            int right;
            if (!glyph.FindBox(out top, out bottom, out left, out right)) {
                return box;
            }
            int room = weight == FontStyle.Bold ? Field.BoldColumns : Field.Columns;
            int start = left;
            int offset = leftMargin + Math.Max(0, (int)Math.Floor((room - (right - start + 1)) / 2.0));
            if (weight != FontStyle.Regular && offset + right + 1 > BoxColumns) {
                offset = Math.Max(0, BoxColumns - right - 1);
            }
            if ("\u00ec\u00ed\u00ee\u00ef\u012b\u012f\u0131".IndexOf(character) >= 0) {
                offset = AlignWithPlainI(glyph, start, room);
            }
            if (glyph.KeepsPosition) {
                start = 0;
                offset = 0;
            }
            for (int r = top; r <= bottom; r++) {
                for (int c = left; c <= right; c++) {
                    int row = r - glyph.CapRow + Field.RowsAbove;
                    int column = c - start + offset;
                    if (glyph.Pixels[r, c] && row >= 0 && row < BoxRows && column < BoxColumns) {
                        box[row, column] = true;
                    }
                }
            }
            return box;
        }

        // Offset of an i with a mark: its stem stands in the same column as the stem of the plain i
        private int AlignWithPlainI(GlyphBitmap glyph, int start, int room) {
            GlyphBitmap plain = BlockRenderer.Render('i', Field, Style & ~FontStyle.Italic);
            int top;
            int bottom;
            int left;
            int right;
            plain.FindBox(out top, out bottom, out left, out right);
            int column = leftMargin + Math.Max(0, (int)Math.Floor((room - (right - left + 1)) / 2.0)) - left;
            for (int c = 0; !plain.Pixels[bottom, c]; c++) {
                column++;
            }
            for (int c = 0; !glyph.Pixels[bottom, c]; c++) {
                column--;
            }
            return Math.Max(0, column + start);
        }

        // Renders a line of text and returns the terminal lines
        public string[] RenderText(string text) {
            bool[,] pixels = new bool[BoxRows, BoxColumns * text.Length];
            for (int i = 0; i < text.Length; i++) {
                bool[,] box = RenderBox(text[i]);
                for (int r = 0; r < BoxRows; r++) {
                    for (int c = 0; c < BoxColumns; c++) {
                        pixels[r, i * BoxColumns + c] = box[r, c];
                    }
                }
            }
            int cellRows = Kind == CellKind.Sext ? 3 : 2;
            string[] lines = new string[BoxRows / cellRows];
            for (int r = 0; r < lines.Length; r++) {
                StringBuilder line = new StringBuilder();
                for (int c = 0; c < BoxColumns * text.Length / 2; c++) {
                    int bits = 0;
                    for (int k = 0; k < cellRows * 2; k++) {
                        if (pixels[r * cellRows + k / 2, c * 2 + k % 2]) {
                            bits |= 1 << k;
                        }
                    }
                    line.Append(EncodeCell(bits));
                }
                lines[r] = line.ToString();
            }
            return lines;
        }

        // Converts the pixels of one cell to a block character
        private string EncodeCell(int bits) {
            if (Kind != CellKind.Sext) {
                return QuadCharacters.Substring(bits, 1);
            }
            // Unicode has no separate sextants for the empty, the full, the left and the right half cell
            if (bits == 0) {
                return " ";
            }
            if (bits == 63) {
                return "\u2588";
            }
            if (bits == 21) {
                return "\u258c";
            }
            if (bits == 42) {
                return "\u2590";
            }
            return char.ConvertFromUtf32(0x1FB00 + bits - 1 - (bits > 21 ? 1 : 0) - (bits > 42 ? 1 : 0));
        }
    }
}
