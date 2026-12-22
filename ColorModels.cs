// Integer conversions between RGB, HSV, HSL, CMYK and grey with 8 bit channels, and the nearest entry of the xterm
// 256 colour table. No floating point is used, so a document computes the same colours everywhere.
using System;

namespace NjTui {

    /// <summary>Colour model conversions on integers (RGB is 0xRRGGBB, every other channel 0..255, hue 0..359 degrees).</summary>
    public static class ColorModels {
        /// <summary>The 16 basic colours (the VGA palette).</summary>
        public static readonly int[] Basic = {
            0x000000, 0x0000AA, 0x00AA00, 0x00AAAA, 0xAA0000, 0xAA00AA, 0xAA5500, 0xAAAAAA,
            0x555555, 0x5555FF, 0x55FF55, 0x55FFFF, 0xFF5555, 0xFF55FF, 0xFFFF55, 0xFFFFFF
        };


        /// <summary>Packs three channels into 0xRRGGBB (each limited to 0..255).</summary>
        public static int Rgb(int r, int g, int b) {
            return (Clamp(r) << 16) | (Clamp(g) << 8) | Clamp(b);
        }

        /// <summary>Limits a channel to 0..255.</summary>
        static int Clamp(int v) {
            return v < 0 ? 0 : v > 255 ? 255 : v;
        }

        /// <summary>The hue in degrees of a colour whose channels have the maximum max and the span d (0 when d is 0).</summary>
        static int Hue(int r, int g, int b, int max, int d) {
            if (d == 0) {
                return 0;
            }
            int h;
            if (max == r) {
                h = 60 * (g - b) / d;
            } else if (max == g) {
                h = 120 + 60 * (b - r) / d;
            } else {
                h = 240 + 60 * (r - g) / d;
            }
            return (h + 360) % 360;
        }

        /// <summary>RGB to hue, saturation and value.</summary>
        public static void ToHsv(int rgb, out int h, out int s, out int v) {
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            int d = max - min;
            v = max;
            s = max == 0 ? 0 : d * 255 / max;
            h = Hue(r, g, b, max, d);
        }

        /// <summary>Hue, saturation and value to RGB.</summary>
        public static int FromHsv(int h, int s, int v) {
            h = ((h % 360) + 360) % 360;
            s = Clamp(s);
            v = Clamp(v);
            int region = h / 60, f = h % 60;
            int p = v * (255 - s) / 255;
            int q = v * (255 * 60 - s * f) / (255 * 60);
            int t = v * (255 * 60 - s * (60 - f)) / (255 * 60);
            switch (region) {
                case 0: return Rgb(v, t, p);
                case 1: return Rgb(q, v, p);
                case 2: return Rgb(p, v, t);
                case 3: return Rgb(p, q, v);
                case 4: return Rgb(t, p, v);
                default: return Rgb(v, p, q);
            }
        }

        /// <summary>RGB to hue, saturation and lightness.</summary>
        public static void ToHsl(int rgb, out int h, out int s, out int l) {
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            int d = max - min;
            l = (max + min) / 2;
            if (d == 0) {
                s = 0;
            } else if (l <= 127) {
                s = d * 255 / (max + min);
            } else {
                s = d * 255 / (510 - max - min);
            }
            h = Hue(r, g, b, max, d);
        }

        /// <summary>Hue, saturation and lightness to RGB.</summary>
        public static int FromHsl(int h, int s, int l) {
            h = ((h % 360) + 360) % 360;
            s = Clamp(s);
            l = Clamp(l);
            int c = (255 - Math.Abs(2 * l - 255)) * s / 255;
            int x = c * (60 - Math.Abs(h % 120 - 60)) / 60;
            int m = l - c / 2;
            int region = h / 60;
            switch (region) {
                case 0: return Rgb(c + m, x + m, m);
                case 1: return Rgb(x + m, c + m, m);
                case 2: return Rgb(m, c + m, x + m);
                case 3: return Rgb(m, x + m, c + m);
                case 4: return Rgb(x + m, m, c + m);
                default: return Rgb(c + m, m, x + m);
            }
        }

        /// <summary>RGB to cyan, magenta, yellow and key (black).</summary>
        public static void ToCmyk(int rgb, out int c, out int m, out int y, out int k) {
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            k = 255 - Math.Max(r, Math.Max(g, b));
            if (k == 255) {
                c = 0;
                m = 0;
                y = 0;
                return;
            }
            c = (255 - r - k) * 255 / (255 - k);
            m = (255 - g - k) * 255 / (255 - k);
            y = (255 - b - k) * 255 / (255 - k);
        }

        /// <summary>Cyan, magenta, yellow and key to RGB.</summary>
        public static int FromCmyk(int c, int m, int y, int k) {
            int kk = 255 - Clamp(k);
            return Rgb((255 - Clamp(c)) * kk / 255, (255 - Clamp(m)) * kk / 255, (255 - Clamp(y)) * kk / 255);
        }

        /// <summary>The grey level (0..255) of a colour: 0.299 R + 0.587 G + 0.114 B.</summary>
        public static int Grey(int rgb) {
            return (((rgb >> 16) & 255) * 299 + ((rgb >> 8) & 255) * 587 + (rgb & 255) * 114) / 1000;
        }

        /// <summary>The colour of an entry 0..255 of the xterm 256 colour table (0..15 are the basic colours in the ANSI order: 1 red, 2 green, 4 blue; the colours are those of Basic).</summary>
        public static int Xterm(int i) {
            return i < 16 ? Basic[AnsiToDos[Math.Max(0, i)]] : Screen.Rgb256(Math.Min(255, i));
        }

        /// <summary>The place of ANSI colour i (0 black, 1 red, 2 green, 3 yellow, 4 blue, ...) in Basic (DOS order).</summary>
        static readonly int[] AnsiToDos = { 0, 4, 2, 6, 1, 5, 3, 7, 8, 12, 10, 14, 9, 13, 11, 15 };

        /// <summary>The entry (0..255) of the xterm 256 colour table nearest to a colour (squared distance in RGB; the lower index wins a tie).</summary>
        public static int Nearest(int rgb) {
            int best = 0, bestD = int.MaxValue;
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            for (int i = 0; i < 256; i++) {
                int c = Xterm(i);
                int dr = ((c >> 16) & 255) - r, dg = ((c >> 8) & 255) - g, db = (c & 255) - b;
                int d = dr * dr + dg * dg + db * db;
                if (d < bestD) {
                    bestD = d;
                    best = i;
                }
            }
            return best;
        }
    }
}
