using System.Collections.Generic;
using System.Globalization;

namespace BlockFont {
    // Symmetric forms for small fields; each one is the best of 10,000 rounds of an optimizer that compares it with the vectors
    internal static partial class SymmetricForms {
        private static Dictionary<string, string> table;

        // Reads the table; an empty text means that the form of the rules is the best one
        private static Dictionary<string, string> Load() {
            if (table == null) {
                Dictionary<string, string> all = new Dictionary<string, string>();
                for (int i = 0; i < Forms.Length; i++) {
                    int space = Forms[i].IndexOf(' ');
                    all[Forms[i].Substring(0, space)] = Forms[i].Substring(space + 1);
                }
                table = all;
            }
            return table;
        }

        // True if the optimizer has already worked on this field
        internal static bool Contains(string key) {
            return Load().ContainsKey(key);
        }

        // Returns the stored form, or null if the form of the rules is the best one
        internal static GlyphBitmap Find(string key, FieldSpec field, int width) {
            string text = Load()[key];
            if (text.Length == 0) {
                return null;
            }
            string[] rows = text.Split('|');
            GlyphBitmap bitmap = new GlyphBitmap(field.CapRows + 5, width, RasterLayer.Top);
            for (int r = 0; r < rows.Length; r++) {
                for (int c = 0; c < rows[r].Length; c++) {
                    bitmap.Pixels[r, c] = rows[r][c] == '#';
                }
            }
            return bitmap;
        }

        // Builds the key: code, width, height, first row of the small letters, rows below the baseline, shape of the pixels
        internal static string BuildKey(char character, FieldSpec field, int width) {
            string shape = field.PixelHeight / field.PixelWidth > 1.2 ? "t" : "s";
            return ((int)character).ToString("x4", CultureInfo.InvariantCulture) + "," + width + "," + field.CapRows + "," + field.XRow + "," + field.DescenderRows + "," + shape;
        }
    }
}
