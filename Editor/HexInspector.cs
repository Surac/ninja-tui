// The data inspector of the hex view: what the bytes at the cursor of the active hex view mean, read in the view's
// byte order (Ctrl+E or a click on the order line switches it): the byte in binary and octal, signed and unsigned
// integers of 8 to 64 bits, half, single and double floats, LEB128 numbers, the character in ASCII, Latin-1,
// UTF-8 and UTF-16, Unix and Windows times, DOS date and time, an IPv4 address, a GUID; for a selection its length,
// sum and CRC-32. A side panel like the outline; it follows the hex view that was active last.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>The data inspector: the bytes at the cursor of a hex view read as numbers, times, text and more.</summary>
    public sealed class HexInspector : Window {
        HexView _view;                  // the hex view shown, or null
        int _top;                       // first line shown
        List<KeyValuePair<string, string>> _rows = new List<KeyValuePair<string, string>>();

        /// <summary>An inspector on an app; it shows the last active hex view.</summary>
        public HexInspector(UiApp app) {
            App = app;
            Title = "Inspector";
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "window:hexinspector";
            VBar = true;
        }

        /// <summary>The hex view the inspector reads: the active window if it is one, else the hex view active last.</summary>
        public HexView View {
            get {
                HexView h = App.ActiveWindow as HexView;
                if (h != null) {
                    _view = h;
                } else if (_view == null || !App.Windows.Contains(_view)) {
                    _view = null;
                    for (int i = App.Windows.Count - 1; i >= 0 && _view == null; i--) {
                        _view = App.Windows[i] as HexView;
                    }
                }
                return _view;
            }
        }

        /// <summary>
        /// What the bytes from pos mean (name and value per line), read little or big endian; a selection
        /// (selEnd &gt; pos + 1) adds its length, byte sum and CRC-32. Values the data is too short for are left out.
        /// </summary>
        public static List<KeyValuePair<string, string>> Interpret(IList<byte> data, int pos, int selEnd, bool bigEndian) {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            CultureInfo ci = CultureInfo.InvariantCulture;
            int left = data.Count - pos;
            if (pos < 0 || left <= 0) {
                l.Add(new KeyValuePair<string, string>("offset", "end of data (" + data.Count + " bytes)"));
                return l;
            }
            byte b = data[pos];
            l.Add(Row("offset", "0x" + pos.ToString("X") + " = " + pos));
            l.Add(Row("binary", System.Convert.ToString(b, 2).PadLeft(8, '0')));
            l.Add(Row("octal", System.Convert.ToString(b, 8)));
            l.Add(Row("int8", ((sbyte)b).ToString(ci)));
            l.Add(Row("uint8", b.ToString(ci)));
            if (left >= 2) {
                ulong v = Read(data, pos, 2, bigEndian);
                l.Add(Row("int16", ((short)v).ToString(ci)));
                l.Add(Row("uint16", v.ToString(ci)));
                l.Add(Row("half", ((double)BitConverter.UInt16BitsToHalf((ushort)v)).ToString("G5", ci)));
            }
            if (left >= 3) {
                ulong v = Read(data, pos, 3, bigEndian);
                l.Add(Row("int24", (((long)v << 40) >> 40).ToString(ci)));
                l.Add(Row("uint24", v.ToString(ci)));
            }
            if (left >= 4) {
                ulong v = Read(data, pos, 4, bigEndian);
                l.Add(Row("int32", ((int)v).ToString(ci)));
                l.Add(Row("uint32", v.ToString(ci)));
                l.Add(Row("float", BitConverter.UInt32BitsToSingle((uint)v).ToString("G9", ci)));
                l.Add(Row("time_t", UnixTime((long)(uint)v)));
                l.Add(Row("DOS date", DosDateTime((uint)v)));
                l.Add(Row("IPv4", data[pos] + "." + data[pos + 1] + "." + data[pos + 2] + "." + data[pos + 3]));
            }
            if (left >= 8) {
                ulong v = Read(data, pos, 8, bigEndian);
                l.Add(Row("int64", ((long)v).ToString(ci)));
                l.Add(Row("uint64", v.ToString(ci)));
                l.Add(Row("double", BitConverter.UInt64BitsToDouble(v).ToString("G17", ci)));
                l.Add(Row("time64_t", UnixTime((long)v)));
                l.Add(Row("FILETIME", FileTime((long)v)));
            }
            int n;
            ulong u = Leb128(data, pos, false, out n);
            if (n > 0) {
                l.Add(Row("ULEB128", u.ToString(ci) + " (" + n + " byte" + (n == 1 ? ")" : "s)")));
                l.Add(Row("SLEB128", ((long)Leb128(data, pos, true, out n)).ToString(ci)));
            }
            l.Add(Row("ASCII", b >= 32 && b < 127 ? "'" + (char)b + "'" : b < 32 ? "control ^" + (char)(b + 64) : "-"));
            l.Add(Row("Latin-1", b >= 32 && b < 127 || b >= 0xA0 ? "'" + (char)b + "' U+" + b.ToString("X4") : "-"));
            l.Add(Row("UTF-8", Utf8At(data, pos)));
            if (left >= 2) {
                int c = (int)Read(data, pos, 2, bigEndian);
                l.Add(Row("UTF-16", (c >= 32 && (c < 0xD800 || c > 0xDFFF) ? "'" + (char)c + "' " : "") + "U+" + c.ToString("X4")));
            }
            if (left >= 16) {
                byte[] g = new byte[16];
                for (int i = 0; i < 16; i++) {
                    g[i] = data[pos + i];
                }
                l.Add(Row("GUID", new Guid(g).ToString()));
            }
            if (selEnd > pos + 1 && Math.Min(selEnd, data.Count) - pos > SumLimit) {
                l.Add(Row("selection", (Math.Min(selEnd, data.Count) - pos) + " bytes (too many for sum and CRC on every paint)"));
            } else if (selEnd > pos + 1) {
                int len = Math.Min(selEnd, data.Count) - pos;
                ulong sum = 0;
                uint crc = 0xFFFFFFFF;
                for (int i = 0; i < len; i++) {
                    byte x = data[pos + i];
                    sum += x;
                    crc ^= x;
                    for (int k = 0; k < 8; k++) {
                        crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
                    }
                }
                l.Add(Row("selection", len + " bytes"));
                l.Add(Row("sum", sum.ToString(ci) + " (8 bit: 0x" + (sum & 0xFF).ToString("X2") + ")"));
                l.Add(Row("CRC-32", (crc ^ 0xFFFFFFFF).ToString("X8")));
            }
            return l;
        }

        /// <summary>The most selected bytes that get a sum and a CRC (the readings are made again at every paint).</summary>
        const int SumLimit = 1 << 22;

        /// <summary>A name and its value.</summary>
        static KeyValuePair<string, string> Row(string name, string value) {
            return new KeyValuePair<string, string>(name, value);
        }

        /// <summary>n bytes from pos as an unsigned number in the byte order.</summary>
        static ulong Read(IList<byte> data, int pos, int n, bool big) {
            ulong v = 0;
            for (int k = 0; k < n; k++) {
                ulong b = data[pos + k];
                v |= big ? b << (8 * (n - 1 - k)) : b << (8 * k);
            }
            return v;
        }

        /// <summary>Seconds since 1970-01-01 as a UTC date and time ("-" out of range).</summary>
        static string UnixTime(long seconds) {
            if (seconds < -62135596800L || seconds > 253402300799L) {
                return "-";
            }
            return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
        }

        /// <summary>A Windows FILETIME (100 ns steps since 1601-01-01) as a UTC date and time ("-" out of range).</summary>
        static string FileTime(long ticks) {
            if (ticks < 0 || ticks > DateTime.MaxValue.Ticks - new DateTime(1601, 1, 1).Ticks) {
                return "-";
            }
            return new DateTime(1601, 1, 1).AddTicks(ticks).ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
        }

        /// <summary>A DOS date and time (as in ZIP and FAT: time in the low 16 bits, date in the high ones); "-" when not valid.</summary>
        static string DosDateTime(uint v) {
            uint time = v & 0xFFFF;
            uint date = v >> 16;
            int day = (int)(date & 31), month = (int)((date >> 5) & 15), year = 1980 + (int)(date >> 9);
            int sec = (int)(time & 31) * 2, min = (int)((time >> 5) & 63), hour = (int)(time >> 11);
            if (day < 1 || month < 1 || month > 12 || day > DateTime.DaysInMonth(year, month) || hour > 23 || min > 59 || sec > 59) {
                return "-";
            }
            return year.ToString("D4") + "-" + month.ToString("D2") + "-" + day.ToString("D2") + " " + hour.ToString("D2") + ":" + min.ToString("D2") + ":" + sec.ToString("D2");
        }

        /// <summary>A LEB128 number from pos (n: its length, 0 when it does not end within 10 bytes).</summary>
        static ulong Leb128(IList<byte> data, int pos, bool signed, out int n) {
            ulong v = 0;
            int shift = 0;
            for (n = 1; n <= 10 && pos + n - 1 < data.Count; n++) {
                byte b = data[pos + n - 1];
                v |= (ulong)(b & 0x7F) << shift;
                shift += 7;
                if ((b & 0x80) == 0) {
                    if (signed && shift < 64 && (b & 0x40) != 0) {
                        v |= ulong.MaxValue << shift;
                    }
                    return v;
                }
            }
            n = 0;
            return 0;
        }

        /// <summary>The UTF-8 character that starts at pos ("continuation byte" or "invalid" when none does).</summary>
        static string Utf8At(IList<byte> data, int pos) {
            byte b = data[pos];
            int len = b < 0x80 ? 1 : b < 0xC0 ? 0 : b < 0xE0 ? 2 : b < 0xF0 ? 3 : b < 0xF8 ? 4 : -1;
            if (len == 0) {
                return "continuation byte";
            }
            if (len < 0 || pos + len > data.Count) {
                return "invalid";
            }
            byte[] bytes = new byte[len];
            for (int i = 0; i < len; i++) {
                bytes[i] = data[pos + i];
            }
            string s;
            try {
                s = new UTF8Encoding(false, true).GetString(bytes);
            } catch (ArgumentException) {
                return "invalid";
            }
            int cp = char.ConvertToUtf32(s, 0);
            return (cp >= 32 && cp != 127 ? "'" + s + "' " : "") + "U+" + cp.ToString("X4") + " (" + len + " byte" + (len == 1 ? ")" : "s)");
        }

        /// <summary>Draws the byte order line and the name and value of each reading.</summary>
        public override void DrawContent(Screen s) {
            Theme t = App.Theme;
            Rect r = Inner;
            s.Fill(r, ' ', t.Tool);
            HexView h = View;
            if (h == null) {
                s.Text(r.X + 1, r.Y, Fit("Open a file in a hex view.", r.W - 1), t.Tool);
                _rows.Clear();
                return;
            }
            _rows = Interpret(h.Data, h.HasSelection ? h.SelStart : h.Pos, h.HasSelection ? h.SelEnd : h.Pos + 1, h.BigEndian);
            s.Text(r.X + 1, r.Y, Fit((h.BigEndian ? "big endian" : "little endian") + "  (Ctrl+E: other order)", r.W - 1), t.HelpHeading);
            int nameW = 9;
            for (int y = 1; y < r.H; y++) {
                int i = _top + y - 1;
                if (i >= _rows.Count) {
                    break;
                }
                s.Text(r.X + 1, r.Y + y, Fit(_rows[i].Key, nameW), t.HelpQuote);
                s.Text(r.X + 2 + nameW, r.Y + y, Fit(_rows[i].Value, r.W - 3 - nameW), t.Tool);
            }
        }

        /// <summary>A text cut to n columns ("…" at the end when cut).</summary>
        static string Fit(string s, int n) {
            if (n <= 0) {
                return "";
            }
            return s.Length <= n ? s : s.Substring(0, n - 1) + "…";
        }

        /// <summary>Vertical scroll bar: the readings.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            total = _rows.Count + 1;
            top = _top;
            visible = Inner.H;
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetVTop(int top) {
            _top = Math.Max(0, Math.Min(Math.Max(0, _rows.Count + 1 - Inner.H), top));
        }

        /// <summary>Keys: arrows and pages scroll, Ctrl+E switches the byte order of the hex view.</summary>
        public override bool OnKey(KeyEvent e) {
            switch (e.Code) {
                case KeyCode.Up: SetVTop(_top - 1); return true;
                case KeyCode.Down: SetVTop(_top + 1); return true;
                case KeyCode.PgUp: SetVTop(_top - Inner.H); return true;
                case KeyCode.PgDn: SetVTop(_top + Inner.H); return true;
                case KeyCode.Home: SetVTop(0); return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && char.ToUpperInvariant(e.Ch) == 'E') {
                SwitchOrder();
                return true;
            }
            return base.OnKey(e);
        }

        /// <summary>Mouse: the wheel scrolls, a click on the first line switches the byte order.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp) {
                SetVTop(_top - 3);
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                SetVTop(_top + 3);
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && e.Y == Inner.Y && Inner.Contains(e.X, e.Y)) {
                SwitchOrder();
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>The other byte order for the hex view (its values and the readings here).</summary>
        void SwitchOrder() {
            HexView h = View;
            if (h != null) {
                h.SetUnit(h.Unit, !h.BigEndian);
            }
        }
    }
}
