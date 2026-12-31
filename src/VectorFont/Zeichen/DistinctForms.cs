using System.Collections.Generic;
using System.Globalization;

namespace FontMischer {
    // Corrected forms for characters that would look like another character in a small size
    internal static partial class DistinctForms {
        private static Dictionary<string, string> table;

        // Finds the corrected form, or returns null; the rows of a form are written as hexadecimal numbers
        internal static byte[,] Find(ViewKind kind, int width, int height, int style, int codePoint, int rows, int columns) {
            if (table == null) {
                Dictionary<string, string> all = new Dictionary<string, string>();
                for (int i = 0; i < Forms.Length; i++) {
                    int space = Forms[i].IndexOf(' ');
                    all[Forms[i].Substring(0, space)] = Forms[i].Substring(space + 1);
                }
                table = all;
            }
            string text;
            if (!table.TryGetValue(BuildKey(kind, width, height, style, codePoint), out text)) {
                return null;
            }
            string[] lines = text.Split(' ');
            byte[,] box = new byte[rows, columns];
            for (int r = 0; r < rows; r++) {
                int bits = int.Parse(lines[r], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                for (int c = 0; c < columns; c++) {
                    box[r, c] = (byte)(bits >> (columns - 1 - c) & 1);
                }
            }
            return box;
        }

        // Builds the key: kind, width and height in cells, style, code point
        internal static string BuildKey(ViewKind kind, int width, int height, int style, int codePoint) {
            return (int)kind + "," + width + "," + height + "," + style + "," + codePoint.ToString("x4", CultureInfo.InvariantCulture);
        }
    }
}
