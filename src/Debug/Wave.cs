// Signal data for the logic analyser view (WaveWindow): channels of one or more bits, each a time-ordered list of value
// changes, and a reader for value change dumps (VCD, IEEE 1364 §18), the text format simulators and logic analysers
// write. Times are kept in the dump's own time unit (Timescale femtoseconds per unit).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>The state of a value besides its number: known, unknown (x) or not driven (z).</summary>
    public enum WaveState : byte {
        /// <summary>The value is known.</summary>
        Known,
        /// <summary>Unknown (x).</summary>
        Unknown,
        /// <summary>Not driven (z).</summary>
        HighZ
    }

    /// <summary>One channel: a name, a bit width and its value changes in time order.</summary>
    public sealed class WaveChannel {
        /// <summary>The channel's name.</summary>
        public string Name { get; set; }
        /// <summary>Bit width of the values.</summary>
        public int Bits { get; set; } = 1;
        /// <summary>The scope the channel came from ("top.cpu"), "" for none</summary>
        public string Group { get; set; } = "";
        /// <summary>A decoder's channel: its kind (uart, spi, i2c), "" for a signal</summary>
        public string Decoder { get; set; } = "";
        /// <summary>The times of the value changes, in time units.</summary>
        public readonly List<long> Times = new List<long>();
        /// <summary>The value from each change on.</summary>
        public readonly List<ulong> Values = new List<ulong>();
        /// <summary>The state from each change on.</summary>
        public readonly List<WaveState> States = new List<WaveState>();

        /// <summary>A channel with a name and a width.</summary>
        public WaveChannel(string name, int bits) {
            Name = name;
            Bits = Math.Max(1, bits);
        }

        /// <summary>Adds a change; a change at the time of the last one replaces it, a change to the same value is dropped.</summary>
        public void Add(long time, ulong value, WaveState state) {
            int n = Times.Count;
            if (n > 0 && Times[n - 1] == time) {
                Values[n - 1] = value;
                States[n - 1] = state;
                if (n > 1 && Values[n - 2] == value && States[n - 2] == state) {
                    Times.RemoveAt(n - 1);
                    Values.RemoveAt(n - 1);
                    States.RemoveAt(n - 1);
                }
                return;
            }
            if (n > 0 && Values[n - 1] == value && States[n - 1] == state) {
                return;
            }
            Times.Add(time);
            Values.Add(value);
            States.Add(state);
        }

        /// <summary>The index of the change in force at a time (-1: before the first change).</summary>
        public int IndexAt(long time) {
            int lo = 0;
            int hi = Times.Count - 1;
            int found = -1;
            while (lo <= hi) {
                int mid = (lo + hi) >> 1;
                if (Times[mid] <= time) {
                    found = mid;
                    lo = mid + 1;
                } else {
                    hi = mid - 1;
                }
            }
            return found;
        }

        /// <summary>The first change after a time, or -1.</summary>
        public int NextAfter(long time) {
            int i = IndexAt(time) + 1;
            return i < Times.Count ? i : -1;
        }

        /// <summary>The value at a time as text: hex for buses (x/z for unknown and high impedance), 0/1 for single bits.</summary>
        public string TextAt(long time, int radix) {
            int i = IndexAt(time);
            if (i < 0) {
                return "";
            }
            return Format(Values[i], States[i], radix);
        }

        /// <summary>A value as text in a radix (16, 10, 2; 'a' (97): ASCII).</summary>
        public string Format(ulong v, WaveState st, int radix) {
            if (st == WaveState.Unknown) {
                return "x";
            }
            if (st == WaveState.HighZ) {
                return "z";
            }
            if (Bits == 1) {
                return v != 0 ? "1" : "0";
            }
            switch (radix) {
                case 10: return v.ToString(CultureInfo.InvariantCulture);
                case 2: return Convert.ToString((long)v, 2).PadLeft(Bits, '0');
                case 97: return v >= 32 && v < 127 ? "'" + (char)v + "'" : v.ToString("X2");
            }
            return v.ToString("X" + Math.Max(1, (Bits + 3) / 4));
        }
    }

    /// <summary>A set of channels and the time base.</summary>
    public sealed class WaveData {
        /// <summary>The channels.</summary>
        public readonly List<WaveChannel> Channels = new List<WaveChannel>();
        /// <summary>Femtoseconds per time unit (VCD $timescale; default 1 ns)</summary>
        public long TimescaleFs { get; set; } = 1000000;
        /// <summary>The last time of the dump</summary>
        public long End { get; set; }
        /// <summary>The file name or the capture's name</summary>
        public string Source { get; set; } = "";

        /// <summary>The first time with a change (0 when there is none).</summary>
        public long Start {
            get {
                long t = long.MaxValue;
                for (int i = 0; i < Channels.Count; i++) {
                    if (Channels[i].Times.Count > 0) {
                        t = Math.Min(t, Channels[i].Times[0]);
                    }
                }
                return t == long.MaxValue ? 0 : t;
            }
        }

        /// <summary>A channel by name (the full name with group, or the short one), or null.</summary>
        public WaveChannel Find(string name) {
            for (int i = 0; i < Channels.Count; i++) {
                WaveChannel c = Channels[i];
                if (c.Name == name || (c.Group.Length > 0 && c.Group + "." + c.Name == name)) {
                    return c;
                }
            }
            for (int i = 0; i < Channels.Count; i++) {      // the name without its bit range ("data" for "data[7:0]")
                WaveChannel c = Channels[i];
                int k = c.Name.IndexOf('[');
                if (k > 0 && (c.Name.Substring(0, k) == name || (c.Group.Length > 0 && c.Group + "." + c.Name.Substring(0, k) == name))) {
                    return c;
                }
            }
            return null;
        }

        /// <summary>A time in units as text with an SI unit and up to four significant digits ("1.25 µs", "40 ns").</summary>
        public string TimeText(long units, bool ascii) {
            double fs = (double)units * TimescaleFs;
            return FormatSeconds(fs * 1e-15, ascii);
        }

        /// <summary>Seconds as text with an SI unit.</summary>
        public static string FormatSeconds(double sec, bool ascii) {
            double a = Math.Abs(sec);
            string[] names = { "s", "ms", ascii ? "us" : "µs", "ns", "ps", "fs" };
            double[] scale = { 1, 1e-3, 1e-6, 1e-9, 1e-12, 1e-15 };
            int k = 5;
            for (int i = 0; i < scale.Length; i++) {
                if (a >= scale[i] * 0.9995) {
                    k = i;
                    break;
                }
            }
            if (a == 0) {
                k = 0;
            }
            double v = sec / scale[k];
            string num = v.ToString(Math.Abs(v) >= 100 ? "0.#" : Math.Abs(v) >= 10 ? "0.##" : "0.###", CultureInfo.InvariantCulture);
            return num + " " + names[k];
        }

        /// <summary>A frequency in hertz as text ("1.5 MHz").</summary>
        public static string FormatHertz(double hz) {
            string[] names = { "Hz", "kHz", "MHz", "GHz", "THz" };
            int k = 0;
            while (k < names.Length - 1 && Math.Abs(hz) >= 999.95) {
                hz /= 1000;
                k++;
            }
            return hz.ToString(Math.Abs(hz) >= 100 ? "0.#" : "0.###", CultureInfo.InvariantCulture) + " " + names[k];
        }
    }

    /// <summary>
    /// Reads value change dumps (VCD): header ($timescale, $scope, $var, $upscope, $enddefinitions), then time marks
    /// (#N) and value changes (0!, 1!, x!, z!, b1010 !, rN !). Real-valued variables are kept as their integer part.
    /// </summary>
    public static class VcdReader {

        /// <summary>Parses a whole VCD text; throws FormatException with the line for broken input.</summary>
        public static WaveData Parse(string text) {
            WaveData d = new WaveData();
            Dictionary<string, List<WaveChannel>> byId = new Dictionary<string, List<WaveChannel>>();
            List<string> scope = new List<string>();
            int pos = 0;
            long time = 0;
            bool header = true;
            string tok;
            while ((tok = Next(text, ref pos)) != null) {
                if (tok.Length > 0 && tok[0] == '$') {
                    string kw = tok;
                    if (kw == "$end") {
                        continue;
                    }
                    List<string> body = new List<string>();
                    if (kw != "$dumpvars" && kw != "$dumpall" && kw != "$dumpon" && kw != "$dumpoff") {
                        string b;
                        while ((b = Next(text, ref pos)) != null && b != "$end") {
                            body.Add(b);
                        }
                    }
                    switch (kw) {
                        case "$timescale":
                            d.TimescaleFs = ParseTimescale(string.Join("", body));
                            break;
                        case "$scope":
                            scope.Add(body.Count >= 2 ? body[1] : body.Count == 1 ? body[0] : "?");
                            break;
                        case "$upscope":
                            if (scope.Count > 0) {
                                scope.RemoveAt(scope.Count - 1);
                            }
                            break;
                        case "$var":
                            AddVar(d, byId, scope, body);
                            break;
                        case "$enddefinitions":
                            header = false;
                            break;
                    }
                    continue;
                }
                if (header) {
                    continue;
                }
                char c = tok[0];
                if (c == '#') {
                    long t;
                    if (long.TryParse(tok.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) {
                        time = t;
                        d.End = Math.Max(d.End, t);
                    }
                    continue;
                }
                if (c == 'b' || c == 'B') {
                    string id = Next(text, ref pos);
                    SetBits(byId, id, tok.Substring(1), time);
                    continue;
                }
                if (c == 'r' || c == 'R') {
                    string id = Next(text, ref pos);
                    double v;
                    if (double.TryParse(tok.Substring(1), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) {
                        Set(byId, id, (ulong)(long)v, WaveState.Known, time);
                    }
                    continue;
                }
                if (c == '0' || c == '1' || c == 'x' || c == 'X' || c == 'z' || c == 'Z') {
                    string id = tok.Substring(1);
                    WaveState st = c == 'x' || c == 'X' ? WaveState.Unknown : c == 'z' || c == 'Z' ? WaveState.HighZ : WaveState.Known;
                    Set(byId, id, c == '1' ? 1UL : 0UL, st, time);
                }
            }
            return d;
        }

        /// <summary>The next blank-separated token, or null at the end.</summary>
        static string Next(string s, ref int pos) {
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) {
                pos++;
            }
            if (pos >= s.Length) {
                return null;
            }
            int start = pos;
            while (pos < s.Length && !char.IsWhiteSpace(s[pos])) {
                pos++;
            }
            return s.Substring(start, pos - start);
        }

        /// <summary>"1ns", "10 ps", "100us" as femtoseconds per unit.</summary>
        static long ParseTimescale(string s) {
            int k = 0;
            while (k < s.Length && char.IsDigit(s[k])) {
                k++;
            }
            long n = 1;
            if (k > 0 && (!long.TryParse(s.Substring(0, k), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 1 || n > 1000)) {
                throw new FormatException("VCD: bad $timescale \"" + s + "\"");     // the standard allows 1, 10 and 100
            }
            string unit = s.Substring(k).Trim().ToLowerInvariant();
            long f;
            switch (unit) {
                case "s": f = 1000000000000000L; break;
                case "ms": f = 1000000000000L; break;
                case "us": f = 1000000000L; break;
                case "ns": f = 1000000L; break;
                case "ps": f = 1000L; break;
                case "fs": f = 1L; break;
                default: f = 1000000L; break;
            }
            return n * f;
        }

        /// <summary>$var kind size id name [range] $end</summary>
        static void AddVar(WaveData d, Dictionary<string, List<WaveChannel>> byId, List<string> scope, List<string> body) {
            if (body.Count < 4) {
                return;
            }
            int bits;
            if (!int.TryParse(body[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out bits)) {
                bits = 1;
            }
            string name = body[3];
            if (body.Count >= 5 && body[4].StartsWith("[", StringComparison.Ordinal)) {
                name += body[4];
            }
            WaveChannel ch = new WaveChannel(name, Math.Max(1, Math.Min(64, bits)));
            ch.Group = string.Join(".", scope);
            d.Channels.Add(ch);
            List<WaveChannel> list;
            if (!byId.TryGetValue(body[2], out list)) {
                list = new List<WaveChannel>();
                byId[body[2]] = list;
            }
            list.Add(ch);
        }

        /// <summary>A scalar or vector value for every channel with the id.</summary>
        static void Set(Dictionary<string, List<WaveChannel>> byId, string id, ulong v, WaveState st, long time) {
            List<WaveChannel> list;
            if (id == null || !byId.TryGetValue(id, out list)) {
                return;
            }
            for (int i = 0; i < list.Count; i++) {
                list[i].Add(time, v, st);
            }
        }

        /// <summary>A binary vector value ("1010", with x or z digits making the value unknown / high impedance).</summary>
        static void SetBits(Dictionary<string, List<WaveChannel>> byId, string id, string bits, long time) {
            ulong v = 0;
            WaveState st = WaveState.Known;
            bool allZ = bits.Length > 0;
            for (int i = 0; i < bits.Length; i++) {
                char c = bits[i];
                v <<= 1;
                if (c == '1') {
                    v |= 1;
                    allZ = false;
                } else if (c == 'x' || c == 'X') {
                    st = WaveState.Unknown;
                    allZ = false;
                } else if (c == 'z' || c == 'Z') {
                    // stays z only when every digit is z
                } else {
                    allZ = false;
                }
            }
            if (allZ) {
                st = WaveState.HighZ;
            }
            Set(byId, id, v, st, time);
        }

        /// <summary>Writes channels as a VCD text (for captures from the simulator and for tests).</summary>
        public static string Write(WaveData d) {
            StringBuilder sb = new StringBuilder();
            sb.Append("$timescale ").Append(TimescaleText(d.TimescaleFs)).Append(" $end\n");
            sb.Append("$scope module top $end\n");
            for (int i = 0; i < d.Channels.Count; i++) {
                WaveChannel c = d.Channels[i];
                sb.Append("$var wire ").Append(c.Bits).Append(' ').Append(Id(i)).Append(' ').Append(c.Name.Replace(' ', '_')).Append(" $end\n");
            }
            sb.Append("$upscope $end\n$enddefinitions $end\n");
            // merge the channels' changes in time order (index per channel, the earliest next change first)
            int[] next = new int[d.Channels.Count];
            long last = long.MinValue;
            while (true) {
                long t = long.MaxValue;
                for (int i = 0; i < d.Channels.Count; i++) {
                    if (next[i] < d.Channels[i].Times.Count) {
                        t = Math.Min(t, d.Channels[i].Times[next[i]]);
                    }
                }
                if (t == long.MaxValue) {
                    break;
                }
                if (t != last) {
                    sb.Append('#').Append(t).Append('\n');
                    last = t;
                }
                for (int ci = 0; ci < d.Channels.Count; ci++) {
                    WaveChannel c = d.Channels[ci];
                    int k = next[ci];
                    if (k >= c.Times.Count || c.Times[k] != t) {
                        continue;
                    }
                    next[ci] = k + 1;
                    char sc = c.States[k] == WaveState.Unknown ? 'x' : c.States[k] == WaveState.HighZ ? 'z' : ' ';
                    if (c.Bits == 1) {
                        sb.Append(sc != ' ' ? sc : (c.Values[k] != 0 ? '1' : '0')).Append(Id(ci)).Append('\n');
                    } else {
                        string bits = sc != ' ' ? new string(sc, c.Bits) : Convert.ToString((long)c.Values[k], 2);
                        sb.Append('b').Append(bits).Append(' ').Append(Id(ci)).Append('\n');
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>Identifier code of the n-th variable (printable ASCII 33..126).</summary>
        static string Id(int n) {
            StringBuilder sb = new StringBuilder();
            do {
                sb.Append((char)(33 + n % 94));
                n /= 94;
            } while (n > 0);
            return sb.ToString();
        }

        /// <summary>Femtoseconds per unit as a $timescale text.</summary>
        static string TimescaleText(long fs) {
            string[] names = { "s", "ms", "us", "ns", "ps", "fs" };
            long[] f = { 1000000000000000L, 1000000000000L, 1000000000L, 1000000L, 1000L, 1L };
            for (int i = 0; i < f.Length; i++) {
                if (fs % f[i] == 0) {
                    return (fs / f[i]) + names[i];
                }
            }
            return "1ns";
        }
    }
}
