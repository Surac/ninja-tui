// The mark of a changed value that fades: a heat from 100 (just changed) down to 0 (as usual), painted over cells
// that are already drawn.
using System;

namespace NjTui {

    /// <summary>Paints the fading mark of changed values.</summary>
    public static class Heat {
        /// <summary>Colours a run of drawn cells by heat (0..100): a blend with true colour, else three steps.</summary>
        public static void Paint(Screen s, int x, int y, int width, int heat) {
            if (heat <= 0) {
                return;
            }
            for (int i = x; i < x + width; i++) {
                if (i < 0 || y < 0 || i >= s.Width || y >= s.Height) {
                    continue;
                }
                byte a = s.AttrAt(i, y);
                int bg = (a >> 4) & 15;
                int hot = HotSlot(s, bg);
                if (s.Color256) {
                    int from = Palette(s, a & 15);
                    int to = Palette(s, hot);
                    s.SetFgRgb(i, y, Blend(from, to, heat));
                } else if (heat >= 50) {
                    s.SetAttr(i, y, (byte)((bg << 4) | hot));
                }
                if (heat >= 75) {
                    s.SetStyle(i, y, Screen.StyleBold);
                }
            }
        }

        /// <summary>The colour slot for a hot value on a background slot: the one of yellow, red and white with the most contrast.</summary>
        static int HotSlot(Screen s, int bg) {
            int[] slots = { Color.Yellow, Color.Red, Color.LightRed, Color.White, Color.Blue };
            int back = Palette(s, bg);
            int best = slots[0];
            double bestRatio = 0;
            for (int i = 0; i < slots.Length; i++) {
                double r = Contrast.Ratio(Palette(s, slots[i]), back);
                if (i < 3) {
                    r *= 1.5;                   // yellow and red read as "changed": preferred to white and blue
                }
                if (r > bestRatio) {
                    bestRatio = r;
                    best = slots[i];
                }
            }
            return best;
        }

        /// <summary>The RGB of a colour slot (the screen's palette, else the standard one).</summary>
        static int Palette(Screen s, int slot) {
            return s.Rgb != null && s.Rgb.Length > slot ? s.Rgb[slot] : Screen.Rgb256(slot);
        }

        /// <summary>The colour between from (heat 0) and to (heat 100).</summary>
        static int Blend(int from, int to, int heat) {
            int r = 0;
            for (int shift = 0; shift <= 16; shift += 8) {
                int a = (from >> shift) & 255;
                int b = (to >> shift) & 255;
                r |= (a + (b - a) * Math.Min(100, heat) / 100) << shift;
            }
            return r;
        }
    }
}
