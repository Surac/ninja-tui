// Fixed bitmap fonts for pixel pictures: seven sizes of the Windows-1250 characters, built into the library
// (src/NjTui/Base/Resources/pixel-fonts.bin: 4x6 drawn for nj-tui, the others from the Terminus
// console fonts, SIL OFL 1.1).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace NjTui {

    /// <summary>A fixed bitmap font (4x6, 6x12, 8x14, 8x16, 10x20, 12x24, 16x32) with the Windows-1250 characters.</summary>
    public sealed class PixelFont {
        /// <summary>Pixel columns of every character.</summary>
        public readonly int Width;
        /// <summary>Pixel rows of every character.</summary>
        public readonly int Height;
        readonly byte[] _rows;              // 224 glyphs (Windows-1250 0x20..0xFF), Height rows of one or two bytes
        readonly Dictionary<char, int> _index;
        static PixelFont[] _all;

        /// <summary>A size of the data file.</summary>
        PixelFont(int width, int height, byte[] rows, Dictionary<char, int> index) {
            Width = width;
            Height = height;
            _rows = rows;
            _index = index;
        }

        /// <summary>The seven fonts, smallest first.</summary>
        public static IReadOnlyList<PixelFont> All {
            get { return Load(); }
        }

        /// <summary>The largest font not taller than height pixels (the smallest if none).</summary>
        public static PixelFont Get(int height) {
            PixelFont[] all = Load();
            PixelFont best = all[0];
            for (int i = 1; i < all.Length; i++) {
                if (all[i].Height <= height) {
                    best = all[i];
                }
            }
            return best;
        }

        /// <summary>Reads the data once.</summary>
        static PixelFont[] Load() {
            if (_all != null) {
                return _all;
            }
            using (BinaryReader r = new BinaryReader(UiData.Resource("pixel-fonts.bin"))) {
                Dictionary<char, int> index = new Dictionary<char, int>();
                for (int i = 0; i < 224; i++) {
                    char c = (char)r.ReadUInt16();
                    if (c != '\0') {
                        index[c] = i;
                    }
                }
                PixelFont[] all = new PixelFont[r.ReadByte()];
                for (int i = 0; i < all.Length; i++) {
                    int w = r.ReadByte(), h = r.ReadByte();
                    all[i] = new PixelFont(w, h, r.ReadBytes(224 * h * ((w + 7) / 8)), index);
                }
                _all = all;
                return all;
            }
        }

        /// <summary>True when the font has the character (those of Windows-1250).</summary>
        public bool Has(char c) {
            return _index.ContainsKey(c);
        }

        /// <summary>True when the pixel of the character is set; a character the font lacks shows as glyph 0, an outlined box.</summary>
        public bool Pixel(char c, int x, int y) {
            if (x < 0 || y < 0 || x >= Width || y >= Height) {
                return false;
            }
            int g;
            if (!_index.TryGetValue(c, out g)) {
                int right = Width - 2, bottom = Height - 3;
                return x >= 0 && x <= right && y >= 1 && y <= bottom && (x == 0 || x == right || y == 1 || y == bottom);
            }
            int stride = (Width + 7) / 8;
            return (_rows[(g * Height + y) * stride + x / 8] & (0x80 >> (x % 8))) != 0;
        }

        /// <summary>
        /// Writes one line of text into a picture of w x h pixels (row by row) from (x, y); back below 0 leaves the
        /// pixels around the strokes as they are. Every font pixel is scale x scale pixels; what lies outside is cut.
        /// </summary>
        public void Draw(int[] px, int w, int h, int x, int y, string text, int color, int back = -1, int scale = 1) {
            scale = Math.Max(1, scale);
            int column = 0;                             // one a code point
            for (int i = 0; i < text.Length; i++) {
                if (char.IsHighSurrogate(text[i])) {
                    continue;                           // the low half stands for the code point
                }
                long left = x + (long)column++ * Width * scale;
                if (left >= w) {
                    break;
                }
                for (int gy = 0; gy < Height * scale; gy++) {
                    for (int gx = 0; gx < Width * scale; gx++) {
                        long tx = left + gx, ty = (long)y + gy;
                        if (tx < 0 || ty < 0 || tx >= w || ty >= h || ty * w + tx >= px.Length) {
                            continue;
                        }
                        if (Pixel(text[i], gx / scale, gy / scale)) {
                            px[ty * w + tx] = color;
                        } else if (back >= 0) {
                            px[ty * w + tx] = back;
                        }
                    }
                }
            }
        }

        /// <summary>A picture of one line of text (for PictureBox or PixelArt); back below 0: transparent (-1).</summary>
        public int[] Render(string text, int color, int back, out int w, out int h) {
            w = 0;
            for (int i = 0; i < text.Length; i++) {
                w += char.IsHighSurrogate(text[i]) ? 0 : Width;
            }
            h = Height;
            int[] px = new int[w * h];
            Array.Fill(px, back < 0 ? -1 : back);
            Draw(px, w, h, 0, 0, text, color);
            return px;
        }
    }
}
