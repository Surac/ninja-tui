using System;
using BlockFont;
using FontMischer;

namespace Vektorfont {
    // The four ways to show large characters in a terminal
    public enum FontRaster {
        Half,
        Quadrant,
        Sextant,
        Sixel
    }

    // The vector font for other programs: one object for each size and style
    public sealed class VectorFont {
        private readonly GlyphPainter painter;

        // Width and height count terminal cells, with Sixel they count pixels; throws an ArgumentException if the size has no room for the style
        public VectorFont(FontRaster raster, int width, int height, bool bold, bool italic) {
            BlockFont.FontStyle style = (bold ? BlockFont.FontStyle.Bold : BlockFont.FontStyle.Regular) | (italic ? BlockFont.FontStyle.Italic : BlockFont.FontStyle.Regular);
            painter = new GlyphPainter((ViewKind)(int)raster, width, height, style, Typeface.HandForm);
        }

        // Pixels of a character box
        public int Rows {
            get { return painter.Rows; }
        }

        public int Columns {
            get { return painter.Columns; }
        }

        // Highest value of a pixel: 1 in block graphics, more with Sixel for smooth edges
        public int Levels {
            get { return painter.Levels; }
        }

        // All characters that have their own form
        public static int[] CodePoints {
            get { return (int[])Catalog.CodePoints.Clone(); }
        }

        // True if the character is a frame or a block, which is constructed for every size and closes flush with its neighbour
        public static bool IsConstructed(int codePoint) {
            return GlyphPainter.FindOrigin(codePoint) == FormOrigin.Geometry;
        }

        // Renders one character: rows, columns; the array belongs to the cache, so do not change it
        public byte[,] Render(int codePoint) {
            return painter.Render(codePoint);
        }
    }
}
