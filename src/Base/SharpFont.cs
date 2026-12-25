// The letters the big fonts are drawn from where more than block resolution is at hand (Sixel): TeX
// Gyre Heros (the look of Helvetica), normal and bold, as large bitmaps in src/Base/Resources/big-sharp.bin. A glyph
// is scaled down into the box of its block character; each pixel takes the share of it that the letter covers.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace NjTui {

    /// <summary>The bitmap letters of one weight and their smooth scaling.</summary>
    sealed class SharpFont {
        /// <summary>The coverage of a pixel inside the glyph.</summary>
        public const int Full = 8;

        /// <summary>One letter: its left edge, rows above the base line and pixels (bits, rows padded to bytes).</summary>
        sealed class Letter {
            public int Left, Above, Width, Height;
            public byte[] Bits;
        }

        readonly Dictionary<char, Letter> _letters = new Dictionary<char, Letter>();
        int _cap;                                   // rows of a capital
        static SharpFont[] _all;                    // normal, bold

        /// <summary>The normal or bold letters, read once.</summary>
        public static SharpFont Get(bool bold) {
            if (_all == null) {
                SharpFont[] all = new SharpFont[] { new SharpFont(), new SharpFont() };
                using (BinaryReader reader = new BinaryReader(new DeflateStream(UiData.Resource("big-sharp.bin"), CompressionMode.Decompress))) {
                    for (int face = 0; face < 2; face++) {
                        all[face]._cap = reader.ReadUInt16();
                        int count = reader.ReadUInt16();
                        for (int i = 0; i < count; i++) {
                            char c = (char)reader.ReadUInt16();
                            Letter letter = new Letter();
                            reader.ReadInt16();                 // the advance: the block character gives the box
                            letter.Left = reader.ReadInt16();
                            letter.Above = reader.ReadInt16();
                            letter.Width = reader.ReadInt16();
                            letter.Height = reader.ReadInt16();
                            letter.Bits = reader.ReadBytes((letter.Width + 7) / 8 * letter.Height);
                            all[face]._letters[c] = letter;
                        }
                    }
                }
                _all = all;
            }
            return _all[bold ? 1 : 0];
        }

        /// <summary>True when the character has a letter (box drawing and block characters stay blocks: they must meet).</summary>
        public bool Has(char c) {
            return _letters.ContainsKey(c);
        }

        /// <summary>
        /// The character in a box of w x h pixels: coverage 0 to Full per pixel, row by row. baseline and cap (the height of
        /// a capital) are in pixels; the glyph is centred on middle and no wider than room. Accents and descenders that do
        /// not fit are pressed into the box.
        /// </summary>
        public byte[] Draw(char c, int w, int h, double baseline, double cap, double middle, double room) {
            Letter letter = _letters[c];
            byte[] pixels = new byte[w * h];
            if (letter.Width == 0 || letter.Height == 0) {
                return pixels;
            }
            double sy = cap / _cap;
            double sx = Math.Min(1.2 * sy, room / letter.Width);       // a little wider where the box allows
            // rows above and below the base line, pressed where they would leave the box
            double above = letter.Above * sy > baseline ? baseline / (letter.Above * sy) : 1;
            int under = letter.Height - letter.Above;
            double below = under * sy > h - baseline ? (h - baseline) / (under * sy) : 1;
            double left = middle - letter.Width * sx / 2;
            // samples per pixel and direction: one for about every letter pixel a screen pixel covers
            int n = Math.Max(2, Math.Min(12, (int)Math.Ceiling(1 / Math.Min(sx, sy))));
            for (int py = 0; py < h; py++) {
                for (int px = 0; px < w; px++) {
                    int lit = 0;
                    for (int j = 0; j < n; j++) {
                        double fromBase = py + (j + 0.5) / n - baseline;
                        int y = (int)Math.Floor(letter.Above + fromBase / (sy * (fromBase < 0 ? above : below)));
                        if (y < 0 || y >= letter.Height) {
                            continue;
                        }
                        for (int i = 0; i < n; i++) {
                            int x = (int)Math.Floor((px + (i + 0.5) / n - left) / sx);
                            if (x >= 0 && x < letter.Width && (letter.Bits[y * ((letter.Width + 7) / 8) + x / 8] & (0x80 >> (x % 8))) != 0) {
                                lit++;
                            }
                        }
                    }
                    pixels[py * w + px] = (byte)Math.Round(lit * (double)Full / (n * n));
                }
            }
            return pixels;
        }
    }
}
