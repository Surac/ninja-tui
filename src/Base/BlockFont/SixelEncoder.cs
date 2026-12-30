using System;
using System.Globalization;
using System.Text;

namespace BlockFont {
    // Converts a rendered line of text to a Sixel sequence
    internal static class SixelEncoder {
        // Largest number of colours between background and foreground
        private const int LargestShades = 8;

        // Encodes the picture; colours are 0xRRGGBB, a background below 0 stays transparent and gives hard edges
        public static string Encode(byte[,] picture, int levels, int foreground, int background, int firstRegister) {
            int rows = picture.GetLength(0);
            int columns = picture.GetLength(1);
            int shades = background < 0 ? 1 : Math.Min(LargestShades, levels);
            StringBuilder text = new StringBuilder();
            // The second parameter 1 keeps pixels that are not drawn
            text.Append("\u001bP0;1;0q\"1;1;").Append(columns.ToString(CultureInfo.InvariantCulture)).Append(';').Append(rows.ToString(CultureInfo.InvariantCulture));
            int first = background < 0 ? 1 : 0;
            for (int shade = first; shade <= shades; shade++) {
                text.Append('#').Append((firstRegister + shade - first).ToString(CultureInfo.InvariantCulture)).Append(";2");
                for (int shift = 16; shift >= 0; shift -= 8) {
                    double high = (foreground >> shift) & 255;
                    double low = background < 0 ? high : (background >> shift) & 255;
                    double value = (low + (high - low) * shade / shades) * 100.0 / 255.0;
                    text.Append(';').Append(((int)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture));
                }
            }
            for (int top = 0; top < rows; top += 6) {
                bool started = false;
                for (int shade = first; shade <= shades; shade++) {
                    int[] masks = new int[columns];
                    int last = -1;
                    for (int c = 0; c < columns; c++) {
                        for (int r = top; r < top + 6 && r < rows; r++) {
                            if ((picture[r, c] * shades * 2 + levels) / (levels * 2) == shade) {
                                masks[c] |= 1 << (r - top);
                                last = c;
                            }
                        }
                    }
                    if (last < 0) {
                        continue;
                    }
                    if (started) {
                        text.Append('$');
                    }
                    started = true;
                    text.Append('#').Append((firstRegister + shade - first).ToString(CultureInfo.InvariantCulture));
                    for (int c = 0; c <= last;) {
                        int end = c + 1;
                        while (end <= last && masks[end] == masks[c]) {
                            end++;
                        }
                        if (end - c > 3) {
                            text.Append('!').Append((end - c).ToString(CultureInfo.InvariantCulture)).Append((char)(63 + masks[c]));
                        } else {
                            text.Append((char)(63 + masks[c]), end - c);
                        }
                        c = end;
                    }
                }
                if (top + 6 < rows) {
                    text.Append('-');
                }
            }
            return text.Append("\u001b\\").ToString();
        }
    }
}
