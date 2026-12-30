using System;

namespace BlockFont {
    // Public entry point: renders characters for any field from 3 x 5 pixels
    internal static class BlockRenderer {
        // Characters that the font contains, without the space
        public static string Characters {
            get { return FontData.Characters; }
        }

        // Renders one regular character
        public static GlyphBitmap Render(char character, FieldSpec field) {
            return Render(character, field, FontStyle.Regular);
        }

        // Renders one character; below 14 rows with the rules for small fields, from there on with real stroke widths
        public static GlyphBitmap Render(char character, FieldSpec field, FontStyle style) {
            if (character == ' ' || character == '\u00a0') {
                return new GlyphBitmap(field.CapRows + 5, field.Columns, RasterLayer.Top);
            }
            if (StrokeSet.IndexOf(character) < 0) {
                throw new ArgumentException("The font has no character U+" + ((int)character).ToString("X4") + ".");
            }
            return field.CapRows >= LargeLayer.SmallestRows ? LargeLayer.Render(character, field, style) : StyleLayer.Render(character, field, style);
        }
    }
}
