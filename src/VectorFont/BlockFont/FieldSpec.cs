using System;

namespace BlockFont {
    // Describes the pixel field of one font size
    internal sealed class FieldSpec {
        // Width of a capital in pixels
        public int Columns;

        // Height of a capital in pixels
        public int CapRows;

        // First row of the small letters, counted from the cap line
        public int XRow;

        // Rows below the baseline
        public int DescenderRows;

        // Width of the round small letters
        public int SmallColumns;

        // Free rows above the cap line, used by accents
        public int RowsAbove;

        // Shape of one pixel
        public double PixelWidth;
        public double PixelHeight;

        // True if a mark and its gap always take two rows, as in the half block fonts
        public bool EvenMarks;

        // True if every character has the same box, so W and M must not grow
        public bool FixedWidth;

        // Large round style: round bows, even slopes and letters of different widths
        public bool Round;

        // Bold letters: outer stems with two pixels; the letters may be wider than the regular ones
        public bool Bold;
        public int BoldColumns;
        public int BoldSmallColumns;

        // Stroke width in the large layer, 0 for automatic
        public int StrokeWidth;

        // Stroke width of bold letters in the large layer, 0 for automatic
        public int BoldStrokeWidth;

        // Fine rows and columns per pixel in the large layer, 1 for hard edges
        public int Samples = 1;

        // Rows of the field that become one pixel row; a horizontal stroke starts on a multiple of it
        internal int RowUnit = 1;

        // Creates a field with the usual zones for the given size
        public FieldSpec(int columns, int capRows) {
            if (columns < 3 || capRows < 5) {
                throw new ArgumentOutOfRangeException("columns", "The smallest legible field has 3 columns and 5 rows.");
            }
            Columns = columns;
            CapRows = capRows;
            XRow = (int)Math.Floor(6.0 / 16.0 * (capRows - 1) + 0.5);
            DescenderRows = Math.Max(1, (int)Math.Round(0.3 * (capRows - 1), MidpointRounding.ToEven));
            SmallColumns = Math.Max(3, columns < 6 ? columns : columns - 1);
            RowsAbove = 1;
            BoldColumns = columns >= 7 ? columns + 1 : columns;
            BoldSmallColumns = columns >= 7 ? columns : SmallColumns;
            PixelWidth = 1.0;
            PixelHeight = 1.0;
            FixedWidth = true;
        }

        // Copies all settings of another field
        public FieldSpec(FieldSpec other) {
            Columns = other.Columns;
            CapRows = other.CapRows;
            XRow = other.XRow;
            DescenderRows = other.DescenderRows;
            SmallColumns = other.SmallColumns;
            RowsAbove = other.RowsAbove;
            PixelWidth = other.PixelWidth;
            PixelHeight = other.PixelHeight;
            FixedWidth = other.FixedWidth;
            EvenMarks = other.EvenMarks;
            Round = other.Round;
            Bold = other.Bold;
            BoldColumns = other.BoldColumns;
            BoldSmallColumns = other.BoldSmallColumns;
            StrokeWidth = other.StrokeWidth;
            BoldStrokeWidth = other.BoldStrokeWidth;
            Samples = other.Samples;
        }
    }
}
