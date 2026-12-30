namespace FontMischer {
    // Measures of a character box in pixels
    internal sealed class CellSpec {
        internal int Width;
        internal int Height;

        // First row and number of rows of the capitals
        internal int CapTop;
        internal int CapRows;

        // Width of a letter without its margin
        internal int Columns;

        // Width of a pixel divided by its height
        internal double PixelShape = 1.0;

        // Thickness of vertical and horizontal strokes
        internal int Stem;
        internal int Bar;
    }
}
