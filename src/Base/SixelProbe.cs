// Auto detection of what Sixel costs on this terminal and line: a screenful of each kind of picture is sent with a
// cursor position request behind it (CSI 6 n, DSR in ECMA-48); the terminal answers when it has worked through what
// came before, so the time to the answer is what the pictures cost.
using System;
using System.Diagnostics;
using System.Text;

namespace NjTui {

    /// <summary>What Sixel pictures of each kind cost, and which of them a time budget allows.</summary>
    public static class SixelProbe {
        /// <summary>The kinds in the order a budget is given to them: small and rarely redrawn first.</summary>
        public static readonly SixelUse[] Order = new SixelUse[] { SixelUse.Symbols, SixelUse.Seals, SixelUse.TabEdges, SixelUse.BigText, SixelUse.Pictures };
        const int Runs = 2;                 // each sample is sent this often, the average counts
        const int Patience = 5000;          // ms to wait for an answer

        /// <summary>
        /// Milliseconds a screenful of each kind (see Order) takes on this terminal; null when it does not answer the
        /// request. It draws over the screen: invalidate it afterwards. Keys typed meanwhile are dropped.
        /// </summary>
        public static int[] Measure(ITerminal term, int cellW, int cellH) {
            double ask = Time(term, "");
            if (ask < 0) {
                return null;
            }
            int[] ms = new int[Order.Length];
            for (int i = 0; i < Order.Length; i++) {
                double t = Time(term, Sample(Order[i], term.Width, term.Height, cellW, cellH));
                if (t < 0) {
                    return null;
                }
                ms[i] = (int)Math.Ceiling(Math.Max(0, t - ask));
            }
            term.Write("\x1b[0m\x1b[2J");
            return ms;
        }

        /// <summary>The kinds that together stay within budget milliseconds for a full redraw, taken in Order.</summary>
        public static SixelUse Propose(int[] ms, int budget) {
            SixelUse uses = SixelUse.None;
            int sum = 0;
            for (int i = 0; i < Order.Length && i < ms.Length; i++) {
                if (sum + ms[i] <= budget) {
                    uses |= Order[i];
                    sum += ms[i];
                }
            }
            return uses;
        }

        /// <summary>Sends a sample and the request; the average milliseconds to the answer, -1 without one.</summary>
        static double Time(ITerminal term, string sample) {
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < Runs; i++) {
                term.Write(sample + "\x1b[6n");
                if (!Answered(term)) {
                    return -1;
                }
            }
            return watch.Elapsed.TotalMilliseconds / Runs;
        }

        /// <summary>Reads up to the final R of the cursor position report ESC [ row ; column R.</summary>
        static bool Answered(ITerminal term) {
            int state = 0;              // 1: ESC seen, 2: inside the report
            long end = Environment.TickCount64 + Patience;
            while (Environment.TickCount64 < end) {
                int b;
                if (term.HasKeyRecords) {
                    int vk;
                    bool down;
                    char ch;
                    uint ctrl;
                    b = term.ReadKeyRecord(100, out vk, out down, out ch, out ctrl) && down ? ch : -1;
                } else {
                    b = term.ReadByte(100);
                    if (b == -2) {
                        return false;
                    }
                }
                if (b == 27) {
                    state = 1;
                } else if (state == 1) {
                    state = b == '[' ? 2 : 0;
                } else if (state == 2 && b == 'R') {
                    return true;
                } else if (state == 2 && b >= 0 && b != ';' && (b < '0' || b > '9')) {
                    state = 0;
                }
            }
            return false;
        }

        /// <summary>A full screen's worth of one kind of picture, placed on the screen.</summary>
        static string Sample(SixelUse use, int cols, int rows, int cellW, int cellH) {
            StringBuilder sb = new StringBuilder();
            if (use == SixelUse.BigText || use == SixelUse.Pictures) {
                // headings: 3 lines of 40 x 3 cells; a picture view: most of the screen
                int w = Math.Max(1, Math.Min(cols - 4, use == SixelUse.BigText ? 40 : 60)) * cellW;
                int h = Math.Max(1, Math.Min(rows - 4, use == SixelUse.BigText ? 9 : 18)) * cellH;
                int[] px = new int[w * h];
                for (int y = 0; y < h; y++) {
                    for (int x = 0; x < w; x++) {
                        if (use == SixelUse.BigText) {
                            px[y * w + x] = (x / 3 + y / 5) % 4 == 0 ? 0xE0E0E0 : 0x202020;
                        } else {
                            px[y * w + x] = (x * 255 / w) << 16 | (y * 255 / h) << 8 | ((x + y) * 3 & 255);
                        }
                    }
                }
                sb.Append("\x1b[2;2H").Append(SixelCodec.Encode(px, w, h));
                return sb.ToString();
            }
            // small pictures: about as many as a busy screen shows
            int count = use == SixelUse.Symbols ? 20 : use == SixelUse.Seals ? 8 : 12;
            IconPicture icon = IconPicture.Of(use == SixelUse.Symbols ? '▾' : use == SixelUse.Seals ? '✓' : '□');
            string data = SixelCodec.Encode(icon.Render(cellW, cellH, 0xFFFFFF, 0x305080, 0x202020), cellW, cellH, true);
            for (int i = 0; i < count; i++) {
                sb.Append("\x1b[").Append(2 + i / 10).Append(';').Append(2 + i % 10 * 3).Append('H').Append(data);
            }
            return sb.ToString();
        }
    }
}
