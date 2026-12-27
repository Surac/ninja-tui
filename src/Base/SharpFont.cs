// The letters the big fonts are drawn from where more than block resolution is at hand (Sixel): TeX
// Gyre Heros (the look of Helvetica), normal and bold, as large bitmaps in src/Base/Resources/big-sharp.bin. A glyph
// is scaled down, a word at a time into the cells the block characters take; each pixel takes the share of it that the letter covers.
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

        /// <summary>How far the descenders reach below the base line, as a share of the height of a capital.</summary>
        public double Depth {
            get {
                const string deep = "gjpqy()\u00e7";
                int under = 0;
                for (int i = 0; i < deep.Length; i++) {
                    Letter letter;
                    if (_letters.TryGetValue(deep[i], out letter)) {
                        under = Math.Max(under, letter.Height - letter.Above);
                    }
                }
                return (double)under / _cap;
            }
        }

        /// <summary>True when the character has a letter (box drawing and block characters stay blocks: they must meet).</summary>
        public bool Has(char c) {
            return _letters.ContainsKey(c);
        }

        /// <summary>
        /// A word in a box of w x h pixels: coverage 0 to Full per pixel, row by row. baseline and cap (the height of a
        /// capital) are in pixels. The letters fill the box with the same gap between all of them and half of it at both
        /// ends; they are made narrower when the gap would get below gap. Accents and descenders that do not fit are
        /// pressed into the box.
        /// </summary>
        public byte[] Draw(string word, int w, int h, double baseline, double cap, double gap) {
            byte[] pixels = new byte[w * h];
            double sy = cap / _cap;
            int ink = 0;
            for (int k = 0; k < word.Length; k++) {
                ink += _letters[word[k]].Width;
            }
            if (ink == 0) {
                return pixels;
            }
            // as wide as the box allows, at most a quarter wider than the letters are
            double sx = Math.Min(1.25 * sy, Math.Max(0, w - gap * word.Length) / ink);
            double space = (w - ink * sx) / word.Length;
            double left = space / 2;
            for (int k = 0; k < word.Length; k++) {
                Letter letter = _letters[word[k]];
                Paint(pixels, w, h, letter, left, sx, sy, baseline);
                left += letter.Width * sx + space;
            }
            return pixels;
        }

        /// <summary>Adds one letter with its left edge at a pixel position.</summary>
        static void Paint(byte[] pixels, int w, int h, Letter letter, double left, double sx, double sy, double baseline) {
            if (letter.Width == 0 || letter.Height == 0) {
                return;
            }
            // rows above and below the base line, pressed where they would leave the box
            double above = letter.Above * sy > baseline ? baseline / (letter.Above * sy) : 1;
            int under = letter.Height - letter.Above;
            double below = under * sy > h - baseline ? (h - baseline) / (under * sy) : 1;
            // samples per pixel and direction: one for about every letter pixel a screen pixel covers
            int n = Math.Max(2, Math.Min(12, (int)Math.Ceiling(1 / Math.Min(sx, sy))));
            int from = Math.Max(0, (int)left), to = Math.Min(w, (int)Math.Ceiling(left + letter.Width * sx));
            for (int py = 0; py < h; py++) {
                for (int px = from; px < to; px++) {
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
                    pixels[py * w + px] = (byte)Math.Min(Full, pixels[py * w + px] + (int)Math.Round(lit * (double)Full / (n * n)));
                }
            }
        }
    }
}
