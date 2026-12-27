// The letters the big fonts are drawn from where real pixels are at hand (Sixel): Liberation Sans, normal, bold,
// italic and bold italic, rendered with FreeType for text 1 to 5 screen rows high in cells of 10 x 20 pixels, 16 grey steps, in
// src/Base/Resources/big-sixel.bin. A word takes the cells its block characters take; other cell sizes scale the letters. ASCII and the
// German letters of 3 to 5 rows are not drawn from these: BigFont shows their sextant pixels.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace NjTui {

    /// <summary>The grey letters of one height, weight and slant.</summary>
    sealed class SharpFont {
        /// <summary>The coverage of a pixel inside the glyph.</summary>
        public const int Full = 15;

        /// <summary>The width of the cell the letters are drawn for, in pixels.</summary>
        const double CellW = 10;

        /// <summary>The height of the cell the letters are drawn for, in pixels.</summary>
        const double CellH = 20;

        /// <summary>One letter: its advance, left edge, rows above the base line and grey steps, row by row.</summary>
        sealed class Letter {
            public int Advance, Left, Above, Width, Height;
            public byte[] Levels;
        }

        readonly Dictionary<char, Letter> _letters = new Dictionary<char, Letter>();
        int _rows;                                  // screen rows of a line
        int _base;                                  // the base line, pixels from the top
        static SharpFont[] _all;                    // 1 normal, bold, italic, bold italic, 2 normal, ... 5 bold italic

        /// <summary>The letters of a height (1 to 5 rows), weight and slant, read once.</summary>
        public static SharpFont Get(int rows, bool bold, bool italic) {
            if (_all == null) {
                SharpFont[] all = new SharpFont[20];
                MemoryStream data = new MemoryStream();
                using (DeflateStream packed = new DeflateStream(UiData.Resource("big-sixel.bin"), CompressionMode.Decompress)) {
                    packed.CopyTo(data);
                }
                data.Position = 0;
                using (BinaryReader reader = new BinaryReader(data)) {
                    while (data.Position < data.Length) {
                        SharpFont font = new SharpFont();
                        font._rows = reader.ReadByte();
                        int weight = reader.ReadByte();
                        reader.ReadUInt16();                    // the capital height: the glyphs have it
                        font._base = reader.ReadUInt16();
                        int count = (int)reader.ReadUInt32();
                        for (int i = 0; i < count; i++) {
                            uint code = reader.ReadUInt32();
                            Letter letter = new Letter();
                            letter.Advance = reader.ReadInt16();
                            letter.Left = reader.ReadInt16();
                            letter.Above = reader.ReadInt16();
                            letter.Width = reader.ReadInt16();
                            letter.Height = reader.ReadInt16();
                            letter.Levels = new byte[letter.Width * letter.Height];
                            byte[] row = new byte[(letter.Width + 1) / 2];
                            for (int y = 0; y < letter.Height; y++) {
                                reader.BaseStream.ReadExactly(row);
                                for (int x = 0; x < letter.Width; x++) {
                                    letter.Levels[y * letter.Width + x] = (byte)(x % 2 == 0 ? row[x / 2] >> 4 : row[x / 2] & 15);
                                }
                            }
                            if (code <= char.MaxValue) {
                                font._letters[(char)code] = letter;
                            }
                        }
                        all[(font._rows - 1) * 4 + weight] = font;
                    }
                }
                _all = all;
            }
            return _all[(rows - 1) * 4 + (italic ? 2 : 0) + (bold ? 1 : 0)];
        }

        /// <summary>True when the character has a letter.</summary>
        public bool Has(char c) {
            return _letters.ContainsKey(c);
        }

        /// <summary>
        /// A word in a box of w x h pixels (h is all rows of the line, cells of cellW x cellH): coverage 0 to Full per
        /// pixel, row by row. The letters keep their advance, the spare room is spread evenly (at most 2 pixels a row of
        /// height a letter); a word wider than the box is made narrower.
        /// </summary>
        public byte[] Draw(string word, int w, int h, int cellW, int cellH) {
            byte[] pixels = new byte[w * h];
            double sy = cellH / CellH;
            int total = 0;
            for (int k = 0; k < word.Length; k++) {
                total += _letters[word[k]].Advance;
            }
            if (total <= 0) {
                return pixels;
            }
            double sx = Math.Min(sy, (double)w / total);
            double space = Math.Min(_rows * 2 * cellW / CellW, (w - total * sx) / word.Length);
            double left = (w - total * sx - space * word.Length) / 2 + space / 2;
            for (int k = 0; k < word.Length; k++) {
                Letter letter = _letters[word[k]];
                Paint(pixels, w, h, letter, left + letter.Left * sx, (_base - letter.Above) * sy, sx, sy);
                left += letter.Advance * sx + space;
            }
            return pixels;
        }

        /// <summary>Adds one letter with its top left corner at a pixel position: each pixel takes the mean of the letter
        /// pixels it covers.</summary>
        static void Paint(byte[] pixels, int w, int h, Letter letter, double left, double top, double sx, double sy) {
            if (letter.Width == 0 || letter.Height == 0) {
                return;
            }
            left = Math.Round(left);                    // whole pixels: hinted stems stay sharp
            top = Math.Round(top);
            int n = sx == 1 && sy == 1 ? 1 : 4;         // samples per pixel and direction
            int fromX = Math.Max(0, (int)left), toX = Math.Min(w, (int)Math.Ceiling(left + letter.Width * sx));
            int fromY = Math.Max(0, (int)top), toY = Math.Min(h, (int)Math.Ceiling(top + letter.Height * sy));
            for (int py = fromY; py < toY; py++) {
                for (int px = fromX; px < toX; px++) {
                    int sum = 0;
                    for (int j = 0; j < n; j++) {
                        int y = (int)Math.Floor((py + (j + 0.5) / n - top) / sy);
                        if (y < 0 || y >= letter.Height) {
                            continue;
                        }
                        for (int i = 0; i < n; i++) {
                            int x = (int)Math.Floor((px + (i + 0.5) / n - left) / sx);
                            if (x >= 0 && x < letter.Width) {
                                sum += letter.Levels[y * letter.Width + x];
                            }
                        }
                    }
                    pixels[py * w + px] = (byte)Math.Min(Full, pixels[py * w + px] + (sum + n * n / 2) / (n * n));
                }
            }
        }
    }
}
