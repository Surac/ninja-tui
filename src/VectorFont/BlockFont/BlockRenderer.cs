using System;

namespace BlockFont {
    // Public entry point: renders characters for any field from 3 x 5 pixels
    internal static class BlockRenderer {
        // Characters that the font contains, without the space
        public static string Characters {
            get { return FontData.Characters; }
        }

        // True if the renderer can draw the character
        public static bool HasCharacter(char character) {
            return FontData.FileOrder.IndexOf(character) >= 0 || ExtraMarks.Contains(character) || ExtraVectors.Characters.IndexOf(character) >= 0 || LargeMarks.HasMark(character);
        }

        // True for the signs that were added later; they look the same in every style
        public static bool IsSign(char character) {
            int index = ExtraVectors.Characters.IndexOf(character);
            return index >= 0 && ExtraVectors.Strokes[index].Split(' ')[3] == "0";
        }

        // True if the drawing of a character that was added later has a horizontal axis or can be turned by half
        public static bool HasHorizontalAxis(char character) {
            int index = ExtraVectors.Characters.IndexOf(character);
            return index >= 0 && ((ExtraVectors.Strokes[index].Split(' ')[4][0] - '0') & (SymmetryLayer.TopBottom | SymmetryLayer.HalfTurn)) != 0;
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
            if (!HasCharacter(character)) {
                throw new ArgumentException("The font has no character U+" + ((int)character).ToString("X4") + ".");
            }
            return field.CapRows >= LargeLayer.SmallestRows ? LargeLayer.Render(character, field, style) : StyleLayer.Render(character, field, style);
        }
    }
}
