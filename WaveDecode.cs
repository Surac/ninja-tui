// Protocol decoders of the logic analyser: they read bit channels of a WaveData and add a channel of bytes (8 bits)
// whose value is the decoded byte for the time of its frame and "not driven" (z) in between, so the traces show the
// bytes as bus values. UART (start bit, data bits LSB first, optional parity, stop bit), SPI (clock, data, optional
// chip select, modes 0-3, MSB first) and I2C (start, stop, 8 bits and the acknowledge bit on SCL rising).
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NjTui {

    /// <summary>Protocol decoders (UART, SPI, I2C): they add a channel of decoded bytes to a WaveData.</summary>
    public static class WaveDecode {

        /// <summary>
        /// Adds a decoder channel from a spec: "uart:RX:9600[:8N1]", "spi:CLK,DATA[,CS][:MODE]", "i2c:SCL,SDA".
        /// Returns the new channel or null with an error text.
        /// </summary>
        public static WaveChannel Add(WaveData d, string spec, out string error) {
            error = null;
            string[] p = spec.Split(':');
            string kind = p[0].Trim().ToLowerInvariant();
            if (p.Length < 2) {
                error = "decoder needs channels: uart:RX:BAUD, spi:CLK,DATA[,CS][:MODE], i2c:SCL,SDA";
                return null;
            }
            string[] names = p[1].Split(',');
            List<WaveChannel> ch = new List<WaveChannel>();
            for (int i = 0; i < names.Length; i++) {
                WaveChannel c = d.Find(names[i].Trim());
                if (c == null || c.Bits != 1) {
                    error = "no single-bit channel " + names[i].Trim();
                    return null;
                }
                ch.Add(c);
            }
            WaveChannel r = null;
            if (kind == "uart") {
                double baud;
                if (p.Length < 3 || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out baud) || baud <= 0) {
                    error = "uart needs a baud rate: uart:RX:9600";
                    return null;
                }
                string frame = p.Length > 3 ? p[3].ToUpperInvariant() : "8N1";
                int bits = frame.Length > 0 && frame[0] >= '5' && frame[0] <= '9' ? frame[0] - '0' : 8;
                char parity = frame.Length > 1 ? frame[1] : 'N';
                r = Uart(d, ch[0], baud, bits, parity);
            } else if (kind == "spi") {
                if (ch.Count < 2) {
                    error = "spi needs clock and data: spi:CLK,DATA[,CS][:MODE]";
                    return null;
                }
                int mode = 0;
                if (p.Length > 2 && (!int.TryParse(p[2], out mode) || mode < 0 || mode > 3)) {
                    error = "spi mode is 0..3";
                    return null;
                }
                r = Spi(d, ch[0], ch[1], ch.Count > 2 ? ch[2] : null, mode);
            } else if (kind == "i2c") {
                if (ch.Count < 2) {
                    error = "i2c needs SCL and SDA: i2c:SCL,SDA";
                    return null;
                }
                r = I2c(d, ch[0], ch[1]);
            } else {
                error = "unknown decoder " + kind + " (uart, spi, i2c)";
                return null;
            }
            d.Channels.Add(r);
            return r;
        }

        /// <summary>The level of a bit channel at a time (false before its first change and while x or z).</summary>
        static bool At(WaveChannel c, long t) {
            int i = c.IndexAt(t);
            return i >= 0 && c.States[i] == WaveState.Known && c.Values[i] != 0;
        }

        /// <summary>
        /// UART: idle high; a falling edge starts a frame, each bit is sampled in its middle; a low stop bit or a
        /// wrong parity makes the frame unknown (x).
        /// </summary>
        public static WaveChannel Uart(WaveData d, WaveChannel rx, double baud, int bits, char parity) {
            WaveChannel r = new WaveChannel(rx.Name + " uart", 8);
            r.Group = rx.Group;
            r.Decoder = "uart";
            double bit = 1e15 / (baud * d.TimescaleFs);        // dump units per bit
            r.Add(d.Start, 0, WaveState.HighZ);
            long after = long.MinValue;
            for (int i = 0; i < rx.Times.Count; i++) {
                long t = rx.Times[i];
                if (t < after || i == 0 || rx.Values[i] != 0 || rx.States[i] != WaveState.Known || !At(rx, t - 1)) {
                    continue;                   // not a falling edge from an idle line
                }
                ulong v = 0;
                for (int k = 0; k < bits; k++) {
                    if (At(rx, t + (long)Math.Round((1.5 + k) * bit))) {
                        v |= 1UL << k;
                    }
                }
                int n = 1 + bits;
                bool ok = true;
                if (parity == 'E' || parity == 'O') {
                    bool pb = At(rx, t + (long)Math.Round((n + 0.5) * bit));
                    int ones = pb ? 1 : 0;
                    for (int k = 0; k < bits; k++) {
                        ones += (int)((v >> k) & 1);
                    }
                    ok = parity == 'E' ? ones % 2 == 0 : ones % 2 == 1;
                    n++;
                }
                ok = ok && At(rx, t + (long)Math.Round((n + 0.5) * bit));
                long end = t + (long)Math.Round((n + 1) * bit);
                r.Add(t, v, ok ? WaveState.Known : WaveState.Unknown);
                r.Add(end, 0, WaveState.HighZ);
                after = t + (long)Math.Round((n + 0.5) * bit);     // the next start bit comes after the stop bit's middle
            }
            return r;
        }

        /// <summary>
        /// SPI: bits on the sampling edge of the clock (mode 0 and 3: rising, 1 and 2: falling), MSB first; a byte
        /// lasts from its first to its eighth sampling edge; chip select high (when given) starts a new byte.
        /// </summary>
        public static WaveChannel Spi(WaveData d, WaveChannel clk, WaveChannel data, WaveChannel cs, int mode) {
            WaveChannel r = new WaveChannel(data.Name + " spi", 8);
            r.Group = data.Group;
            r.Decoder = "spi";
            r.Add(d.Start, 0, WaveState.HighZ);
            bool rising = mode == 0 || mode == 3;
            int count = 0;
            ulong v = 0;
            long first = 0;
            long lastCs = long.MinValue;
            for (int i = 1; i < clk.Times.Count; i++) {
                long t = clk.Times[i];
                bool level = clk.States[i] == WaveState.Known && clk.Values[i] != 0;
                if (level != rising) {
                    continue;
                }
                if (cs != null) {
                    if (At(cs, t)) {
                        count = 0;              // not selected
                        continue;
                    }
                    int ci = cs.IndexAt(t);
                    long csFell = ci >= 0 ? cs.Times[ci] : long.MinValue;
                    if (csFell != lastCs) {
                        lastCs = csFell;
                        count = 0;              // a new selection starts a new byte
                    }
                }
                if (count == 0) {
                    first = t;
                    v = 0;
                }
                v = (v << 1) | (At(data, t) ? 1UL : 0UL);
                count++;
                if (count == 8) {
                    r.Add(first, v, WaveState.Known);
                    long end = i + 1 < clk.Times.Count ? clk.Times[i + 1] : t + 1;
                    r.Add(Math.Max(end, t + 1), 0, WaveState.HighZ);
                    count = 0;
                }
            }
            return r;
        }

        /// <summary>
        /// I2C: start (SDA falls while SCL is high), 8 data bits and the acknowledge bit on SCL rising, stop (SDA
        /// rises while SCL is high). The byte lasts from its first to its ninth clock; a not acknowledged byte is
        /// unknown (x) so it stands out.
        /// </summary>
        public static WaveChannel I2c(WaveData d, WaveChannel scl, WaveChannel sda) {
            WaveChannel r = new WaveChannel(sda.Name + " i2c", 8);
            r.Group = sda.Group;
            r.Decoder = "i2c";
            r.Add(d.Start, 0, WaveState.HighZ);
            List<long> times = new List<long>();            // every change of either line, in time order
            times.AddRange(scl.Times);
            times.AddRange(sda.Times);
            times.Sort();
            bool active = false;
            int count = 0;
            ulong v = 0;
            long first = 0;
            long prev = long.MinValue;
            for (int i = 0; i < times.Count; i++) {
                long t = times[i];
                if (t == prev) {
                    continue;
                }
                prev = t;
                bool sclNow = At(scl, t), sclBefore = At(scl, t - 1);
                bool sdaNow = At(sda, t), sdaBefore = At(sda, t - 1);
                if (sclNow && sclBefore && sdaBefore && !sdaNow) {
                    active = true;              // start (or repeated start)
                    count = 0;
                    continue;
                }
                if (sclNow && sclBefore && !sdaBefore && sdaNow) {
                    active = false;             // stop
                    count = 0;
                    continue;
                }
                if (!active || !(sclNow && !sclBefore)) {
                    continue;
                }
                if (count == 0) {
                    first = t;
                    v = 0;
                }
                if (count < 8) {
                    v = (v << 1) | (sdaNow ? 1UL : 0UL);
                    count++;
                } else {
                    r.Add(first, v, sdaNow ? WaveState.Unknown : WaveState.Known);     // ninth bit: low = acknowledged
                    int k = scl.NextAfter(t);
                    long end = k >= 0 ? scl.Times[k] : t + 1;
                    r.Add(Math.Max(end, t + 1), 0, WaveState.HighZ);
                    count = 0;
                }
            }
            return r;
        }
    }
}
