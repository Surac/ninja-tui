// Text encodings for files the user edits: the Unicode forms (UTF-8, UTF-16, UTF-32, with or without byte order mark)
// and the single and multi byte code pages of .NET (ISO 8859, Windows, DOS, KOI8, Mac, Japanese, Chinese, Korean,
// EBCDIC), the historic ones too (ISO 646 national variants, T.61, ISO 6937, the old DOS, Mac and EBCDIC pages, ISCII,
// the Taiwanese and Korean pre-Unicode sets) and three terminal sets as tables of their own (DEC Multinational and DEC
// Special Graphics from the VT220 Programmer Reference Manual, chapter 2; HP Roman-8 from its 1985 definition),
// detected on load and kept on save. Code pages the runtime cannot give are left out of Names. A lone surrogate
// (half of a character outside the Basic Multilingual Plane) is written as U+FFFD; a character a code page lacks
// becomes '?' (CanEncode tells before saving).
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>Shared encodings of the text UI.</summary>
    public static class TextEncoding {
        /// <summary>UTF-8 without a byte order mark; invalid bytes become U+FFFD.</summary>
        public static readonly Encoding Utf8 = new UTF8Encoding(false, false);

        /// <summary>One file encoding: its name, how menus and the status bar show it, its code page and byte order mark.</summary>
        sealed class Entry {
            public string Name;
            public string Display;
            public string Label;
            public int CodePage;
            public byte[] Bom;
            public Encoding Enc;
        }

        static readonly List<Entry> _all = new List<Entry>();
        static readonly Dictionary<string, Entry> _byName = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Names of the file encodings the editor can read and write, in menu order (Unicode first).</summary>
        public static readonly string[] Names;

        static TextEncoding() {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            byte[] none = new byte[0];
            Add("utf-8", "UTF-8", "UTF-8", 65001, none);
            Add("utf-8-bom", "UTF-8 with BOM", "UTF-8 BOM", 65001, new byte[] { 0xEF, 0xBB, 0xBF });
            Add("utf-16le", "UTF-16 LE", "UTF-16 LE", 1200, new byte[] { 0xFF, 0xFE });
            Add("utf-16be", "UTF-16 BE", "UTF-16 BE", 1201, new byte[] { 0xFE, 0xFF });
            Add("utf-16le-nobom", "UTF-16 LE without BOM", "UTF-16 LE", 1200, none);
            Add("utf-16be-nobom", "UTF-16 BE without BOM", "UTF-16 BE", 1201, none);
            Add("utf-32le", "UTF-32 LE", "UTF-32 LE", 12000, new byte[] { 0xFF, 0xFE, 0x00, 0x00 });
            Add("utf-32be", "UTF-32 BE", "UTF-32 BE", 12001, new byte[] { 0x00, 0x00, 0xFE, 0xFF });
            Add("ascii", "US-ASCII", "ASCII", 20127, none);
            Add("latin1", "Latin-1 (ISO 8859-1)", "Latin-1", 28591, none);
            Add("iso-8859-2", "Central European (ISO 8859-2)", "ISO 8859-2", 28592, none);
            Add("iso-8859-3", "South European (ISO 8859-3)", "ISO 8859-3", 28593, none);
            Add("iso-8859-4", "Baltic (ISO 8859-4)", "ISO 8859-4", 28594, none);
            Add("iso-8859-5", "Cyrillic (ISO 8859-5)", "ISO 8859-5", 28595, none);
            Add("iso-8859-6", "Arabic (ISO 8859-6)", "ISO 8859-6", 28596, none);
            Add("iso-8859-7", "Greek (ISO 8859-7)", "ISO 8859-7", 28597, none);
            Add("iso-8859-8", "Hebrew (ISO 8859-8)", "ISO 8859-8", 28598, none);
            Add("iso-8859-9", "Turkish (ISO 8859-9)", "ISO 8859-9", 28599, none);
            Add("iso-8859-13", "Estonian (ISO 8859-13)", "ISO 8859-13", 28603, none);
            Add("iso-8859-15", "Latin-9 (ISO 8859-15)", "ISO 8859-15", 28605, none);
            Add("windows-1250", "Central European (Windows-1250)", "Windows-1250", 1250, none);
            Add("windows-1251", "Cyrillic (Windows-1251)", "Windows-1251", 1251, none);
            Add("windows-1252", "Western (Windows-1252)", "Windows-1252", 1252, none);
            Add("windows-1253", "Greek (Windows-1253)", "Windows-1253", 1253, none);
            Add("windows-1254", "Turkish (Windows-1254)", "Windows-1254", 1254, none);
            Add("windows-1255", "Hebrew (Windows-1255)", "Windows-1255", 1255, none);
            Add("windows-1256", "Arabic (Windows-1256)", "Windows-1256", 1256, none);
            Add("windows-1257", "Baltic (Windows-1257)", "Windows-1257", 1257, none);
            Add("windows-1258", "Vietnamese (Windows-1258)", "Windows-1258", 1258, none);
            Add("windows-874", "Thai (Windows-874)", "Windows-874", 874, none);
            Add("ibm437", "DOS US (CP437)", "CP437", 437, none);
            Add("ibm850", "DOS Western (CP850)", "CP850", 850, none);
            Add("ibm852", "DOS Central European (CP852)", "CP852", 852, none);
            Add("ibm855", "DOS Cyrillic (CP855)", "CP855", 855, none);
            Add("ibm857", "DOS Turkish (CP857)", "CP857", 857, none);
            Add("ibm858", "DOS Western with Euro (CP858)", "CP858", 858, none);
            Add("ibm866", "DOS Russian (CP866)", "CP866", 866, none);
            Add("koi8-r", "Russian (KOI8-R)", "KOI8-R", 20866, none);
            Add("koi8-u", "Ukrainian (KOI8-U)", "KOI8-U", 21866, none);
            Add("macintosh", "Mac Roman", "Mac Roman", 10000, none);
            Add("x-mac-cyrillic", "Mac Cyrillic", "Mac Cyrillic", 10007, none);
            Add("shift_jis", "Japanese (Shift JIS)", "Shift JIS", 932, none);
            Add("euc-jp", "Japanese (EUC-JP)", "EUC-JP", 51932, none);
            Add("iso-2022-jp", "Japanese (ISO-2022-JP)", "ISO-2022-JP", 50220, none);
            Add("gbk", "Simplified Chinese (GBK)", "GBK", 936, none);
            Add("gb18030", "Simplified Chinese (GB18030)", "GB18030", 54936, none);
            Add("big5", "Traditional Chinese (Big5)", "Big5", 950, none);
            Add("euc-kr", "Korean (EUC-KR)", "EUC-KR", 51949, none);
            Add("ibm037", "EBCDIC US (CP037)", "EBCDIC 037", 37, none);
            Add("ibm1047", "EBCDIC Latin-1 (CP1047)", "EBCDIC 1047", 1047, none);
            // historic sets
            Add("x-ia5", "ISO 646 IRV (IA5)", "ISO 646", 20105, none);
            Add("x-ia5-german", "ISO 646 German (DIN 66003)", "ISO 646-DE", 20106, none);
            Add("x-ia5-swedish", "ISO 646 Swedish (SEN 850200)", "ISO 646-SE", 20107, none);
            Add("x-ia5-norwegian", "ISO 646 Norwegian (NS 4551)", "ISO 646-NO", 20108, none);
            Add("x-cp20261", "Teletex (T.61)", "T.61", 20261, none);
            Add("x-cp20269", "ISO 6937", "ISO 6937", 20269, none);
            AddTable("dec-mcs", "DEC Multinational (VT220)", "DEC MCS", DecMcs());
            AddTable("dec-special-graphics", "DEC Special Graphics (VT100)", "DEC SG", DecSpecialGraphics());
            AddTable("hp-roman8", "HP Roman-8", "Roman-8", HpRoman8());
            Add("ibm737", "DOS Greek (CP737)", "CP737", 737, none);
            Add("ibm775", "DOS Baltic (CP775)", "CP775", 775, none);
            Add("ibm860", "DOS Portuguese (CP860)", "CP860", 860, none);
            Add("ibm861", "DOS Icelandic (CP861)", "CP861", 861, none);
            Add("dos-862", "DOS Hebrew (CP862)", "CP862", 862, none);
            Add("ibm863", "DOS French Canadian (CP863)", "CP863", 863, none);
            Add("ibm864", "DOS Arabic (CP864)", "CP864", 864, none);
            Add("ibm865", "DOS Nordic (CP865)", "CP865", 865, none);
            Add("ibm869", "DOS Modern Greek (CP869)", "CP869", 869, none);
            Add("dos-720", "DOS Arabic (CP720)", "CP720", 720, none);
            Add("asmo-708", "Arabic (ASMO 708)", "ASMO 708", 708, none);
            Add("x-mac-ce", "Mac Central European", "Mac CE", 10029, none);
            Add("x-mac-greek", "Mac Greek", "Mac Greek", 10006, none);
            Add("x-mac-turkish", "Mac Turkish", "Mac Turkish", 10081, none);
            Add("x-mac-icelandic", "Mac Icelandic", "Mac Icelandic", 10079, none);
            Add("x-mac-romanian", "Mac Romanian", "Mac Romanian", 10010, none);
            Add("x-mac-croatian", "Mac Croatian", "Mac Croatian", 10082, none);
            Add("x-mac-ukrainian", "Mac Ukrainian", "Mac Ukrainian", 10017, none);
            Add("x-mac-arabic", "Mac Arabic", "Mac Arabic", 10004, none);
            Add("x-mac-hebrew", "Mac Hebrew", "Mac Hebrew", 10005, none);
            Add("x-mac-thai", "Mac Thai", "Mac Thai", 10021, none);
            Add("x-mac-japanese", "Mac Japanese", "Mac Japanese", 10001, none);
            Add("x-mac-chinesesimp", "Mac Simplified Chinese", "Mac GB", 10008, none);
            Add("x-mac-chinesetrad", "Mac Traditional Chinese", "Mac Big5", 10002, none);
            Add("x-mac-korean", "Mac Korean", "Mac Korean", 10003, none);
            Add("ibm500", "EBCDIC International (CP500)", "EBCDIC 500", 500, none);
            Add("ibm273", "EBCDIC Germany (CP273)", "EBCDIC 273", 20273, none);
            Add("ibm277", "EBCDIC Denmark-Norway (CP277)", "EBCDIC 277", 20277, none);
            Add("ibm278", "EBCDIC Finland-Sweden (CP278)", "EBCDIC 278", 20278, none);
            Add("ibm280", "EBCDIC Italy (CP280)", "EBCDIC 280", 20280, none);
            Add("ibm284", "EBCDIC Spain (CP284)", "EBCDIC 284", 20284, none);
            Add("ibm285", "EBCDIC UK (CP285)", "EBCDIC 285", 20285, none);
            Add("ibm290", "EBCDIC Japanese Katakana (CP290)", "EBCDIC 290", 20290, none);
            Add("ibm297", "EBCDIC France (CP297)", "EBCDIC 297", 20297, none);
            Add("ibm420", "EBCDIC Arabic (CP420)", "EBCDIC 420", 20420, none);
            Add("ibm423", "EBCDIC Greek (CP423)", "EBCDIC 423", 20423, none);
            Add("ibm424", "EBCDIC Hebrew (CP424)", "EBCDIC 424", 20424, none);
            Add("ibm870", "EBCDIC Latin-2 (CP870)", "EBCDIC 870", 870, none);
            Add("ibm871", "EBCDIC Icelandic (CP871)", "EBCDIC 871", 20871, none);
            Add("cp875", "EBCDIC Modern Greek (CP875)", "EBCDIC 875", 875, none);
            Add("ibm880", "EBCDIC Cyrillic Russian (CP880)", "EBCDIC 880", 20880, none);
            Add("ibm905", "EBCDIC Turkish (CP905)", "EBCDIC 905", 20905, none);
            Add("ibm1026", "EBCDIC Turkish Latin-5 (CP1026)", "EBCDIC 1026", 1026, none);
            Add("cp1025", "EBCDIC Cyrillic Serbian-Bulgarian (CP1025)", "EBCDIC 1025", 21025, none);
            Add("ibm-thai", "EBCDIC Thai (CP838)", "EBCDIC 838", 20838, none);
            Add("x-ebcdic-koreanextended", "EBCDIC Korean Extended (CP833)", "EBCDIC 833", 20833, none);
            Add("ibm01140", "EBCDIC US with Euro (CP1140)", "EBCDIC 1140", 1140, none);
            Add("ibm01141", "EBCDIC Germany with Euro (CP1141)", "EBCDIC 1141", 1141, none);
            Add("ibm01142", "EBCDIC Denmark-Norway with Euro (CP1142)", "EBCDIC 1142", 1142, none);
            Add("ibm01143", "EBCDIC Finland-Sweden with Euro (CP1143)", "EBCDIC 1143", 1143, none);
            Add("ibm01144", "EBCDIC Italy with Euro (CP1144)", "EBCDIC 1144", 1144, none);
            Add("ibm01145", "EBCDIC Spain with Euro (CP1145)", "EBCDIC 1145", 1145, none);
            Add("ibm01146", "EBCDIC UK with Euro (CP1146)", "EBCDIC 1146", 1146, none);
            Add("ibm01147", "EBCDIC France with Euro (CP1147)", "EBCDIC 1147", 1147, none);
            Add("ibm01148", "EBCDIC International with Euro (CP1148)", "EBCDIC 1148", 1148, none);
            Add("ibm01149", "EBCDIC Icelandic with Euro (CP1149)", "EBCDIC 1149", 1149, none);
            Add("johab", "Korean (Johab)", "Johab", 1361, none);
            Add("iso-2022-kr", "Korean (ISO-2022-KR)", "ISO-2022-KR", 50225, none);
            Add("hz-gb-2312", "Simplified Chinese (HZ)", "HZ", 52936, none);
            Add("x-chinese-cns", "Traditional Chinese (CNS)", "CNS", 20000, none);
            Add("x-chinese-eten", "Traditional Chinese (ETEN)", "ETEN", 20002, none);
            Add("x-cp20001", "Taiwan (TCA)", "TCA", 20001, none);
            Add("x-cp20003", "Taiwan (IBM 5550)", "IBM 5550", 20003, none);
            Add("x-cp20004", "Taiwan (TeleText)", "TeleText TW", 20004, none);
            Add("x-cp20005", "Taiwan (Wang)", "Wang TW", 20005, none);
            Add("x-iscii-de", "ISCII Devanagari", "ISCII DE", 57002, none);
            Add("x-iscii-be", "ISCII Bengali", "ISCII BE", 57003, none);
            Add("x-iscii-ta", "ISCII Tamil", "ISCII TA", 57004, none);
            Add("x-iscii-te", "ISCII Telugu", "ISCII TE", 57005, none);
            Add("x-iscii-as", "ISCII Assamese", "ISCII AS", 57006, none);
            Add("x-iscii-or", "ISCII Oriya", "ISCII OR", 57007, none);
            Add("x-iscii-ka", "ISCII Kannada", "ISCII KA", 57008, none);
            Add("x-iscii-ma", "ISCII Malayalam", "ISCII MA", 57009, none);
            Add("x-iscii-gu", "ISCII Gujarati", "ISCII GU", 57010, none);
            Add("x-iscii-pa", "ISCII Punjabi", "ISCII PA", 57011, none);
            Names = new string[_all.Count];
            for (int i = 0; i < _all.Count; i++) {
                Names[i] = _all[i].Name;
            }
        }

        /// <summary>Adds an encoding when the runtime has its code page.</summary>
        static void Add(string name, string display, string label, int cp, byte[] bom) {
            Encoding enc;
            try {
                enc = cp == 65001 ? Utf8 : Encoding.GetEncoding(cp);
            } catch (ArgumentException) {
                return;
            } catch (NotSupportedException) {
                return;
            }
            Entry e = new Entry();
            e.Name = name;
            e.Display = display;
            e.Label = label;
            e.CodePage = cp;
            e.Bom = bom;
            e.Enc = enc;
            _all.Add(e);
            _byName[name] = e;
        }

        /// <summary>Adds an encoding of a table of its own (TableCharset); its code page is 0.</summary>
        static void AddTable(string name, string display, string label, char[] map) {
            Entry e = new Entry();
            e.Name = name;
            e.Display = display;
            e.Label = label;
            e.Bom = new byte[0];
            e.Enc = new TableCharset(map);
            _all.Add(e);
            _byName[name] = e;
        }

        /// <summary>A table of 256 characters: bytes 0x00-0x9F as in Latin-1 (C0, ASCII, C1), the rest U+FFFD.</summary>
        static char[] Ascii8() {
            char[] m = new char[256];
            for (int i = 0; i < 256; i++) {
                m[i] = i < 0xA0 ? (char)i : '\uFFFD';
            }
            return m;
        }

        /// <summary>DEC Multinational Character Set (VT220 Programmer Reference Manual, table 2-3): Latin-1 with gaps.</summary>
        static char[] DecMcs() {
            char[] m = Ascii8();
            for (int i = 0xA1; i < 0x100; i++) {
                m[i] = (char)i;
            }
            int[] blank = { 0xA0, 0xA4, 0xA6, 0xAC, 0xAD, 0xAE, 0xAF, 0xB4, 0xB8, 0xBE, 0xD0, 0xDE, 0xF0, 0xFE, 0xFF };
            for (int i = 0; i < blank.Length; i++) {
                m[blank[i]] = '\uFFFD';
            }
            m[0xA8] = '\u00A4';
            m[0xD7] = '\u0152';
            m[0xDD] = '\u0178';
            m[0xF7] = '\u0153';
            m[0xFD] = '\u00FF';
            return m;
        }

        /// <summary>DEC Special Graphics (VT100 line drawing): ASCII with 0x5F-0x7E replaced, no upper half.</summary>
        static char[] DecSpecialGraphics() {
            char[] m = Ascii8();
            for (int i = 0x80; i < 0x100; i++) {
                m[i] = '\uFFFD';
            }
            string g = " \u25C6\u2592\u2409\u240C\u240D\u240A\u00B0\u00B1\u2424\u240B\u2518\u2510\u250C\u2514\u253C" +
                "\u23BA\u23BB\u2500\u23BC\u23BD\u251C\u2524\u2534\u252C\u2502\u2264\u2265\u03C0\u2260\u00A3\u00B7";
            for (int i = 0; i < g.Length; i++) {
                m[0x5F + i] = g[i];
            }
            return m;
        }

        /// <summary>HP Roman-8 (1985): the upper half from 0xA0.</summary>
        static char[] HpRoman8() {
            char[] m = Ascii8();
            string g = "\u00A0\u00C0\u00C2\u00C8\u00CA\u00CB\u00CE\u00CF\u00B4\u02CB\u02C6\u00A8\u02DC\u00D9\u00DB\u20A4" +
                "\u00AF\u00DD\u00FD\u00B0\u00C7\u00E7\u00D1\u00F1\u00A1\u00BF\u00A4\u00A3\u00A5\u00A7\u0192\u00A2" +
                "\u00E2\u00EA\u00F4\u00FB\u00E1\u00E9\u00F3\u00FA\u00E0\u00E8\u00F2\u00F9\u00E4\u00EB\u00F6\u00FC" +
                "\u00C5\u00EE\u00D8\u00C6\u00E5\u00ED\u00F8\u00E6\u00C4\u00EC\u00D6\u00DC\u00C9\u00EF\u00DF\u00D4" +
                "\u00C1\u00C3\u00E3\u00D0\u00F0\u00CD\u00CC\u00D3\u00D2\u00D5\u00F5\u0160\u0161\u00DA\u0178\u00FF" +
                "\u00DE\u00FE\u00B7\u00B5\u00B6\u00BE\u00AD\u00BC\u00BD\u00AA\u00BA\u00AB\u25A0\u00BB\u00B1\uFFFD";
            for (int i = 0; i < g.Length; i++) {
                m[0xA0 + i] = g[i];
            }
            return m;
        }

        /// <summary>
        /// A single-byte character set from a table of 256 characters (U+FFFD: the byte is unused); a character the
        /// table lacks is written as '?'. The first byte of a character wins when two bytes show the same one.
        /// </summary>
        sealed class TableCharset : Encoding {
            readonly char[] _map;
            readonly Dictionary<char, byte> _back = new Dictionary<char, byte>();

            /// <summary>Set from its table.</summary>
            public TableCharset(char[] map) {
                _map = map;
                for (int i = 0; i < 256; i++) {
                    if (map[i] != '\uFFFD' && !_back.ContainsKey(map[i])) {
                        _back[map[i]] = (byte)i;
                    }
                }
            }

            /// <summary>The index of the first character the set lacks; -1 when it has all.</summary>
            public int Missing(string s) {
                for (int i = 0; i < s.Length; i++) {
                    if (!_back.ContainsKey(s[i])) {
                        return i;
                    }
                }
                return -1;
            }

            /// <inheritdoc/>
            public override int GetByteCount(char[] chars, int index, int count) {
                return count;
            }

            /// <inheritdoc/>
            public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) {
                for (int i = 0; i < charCount; i++) {
                    byte b;
                    bytes[byteIndex + i] = _back.TryGetValue(chars[charIndex + i], out b) ? b : (byte)'?';
                }
                return charCount;
            }

            /// <inheritdoc/>
            public override int GetCharCount(byte[] bytes, int index, int count) {
                return count;
            }

            /// <inheritdoc/>
            public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) {
                for (int i = 0; i < byteCount; i++) {
                    chars[charIndex + i] = _map[bytes[byteIndex + i]];
                }
                return byteCount;
            }

            /// <inheritdoc/>
            public override int GetMaxByteCount(int charCount) {
                return charCount;
            }

            /// <inheritdoc/>
            public override int GetMaxCharCount(int byteCount) {
                return byteCount;
            }
        }

        /// <summary>The entry of a name; UTF-8 for an unknown one.</summary>
        static Entry Get(string name) {
            Entry e;
            if (name != null && _byName.TryGetValue(name, out e)) {
                return e;
            }
            return _byName["utf-8"];
        }

        /// <summary>True when the name is one of Names (case ignored).</summary>
        public static bool Known(string name) {
            return name != null && _byName.ContainsKey(name);
        }

        /// <summary>The name of an encoding for menus ("UTF-8 with BOM", "Cyrillic (Windows-1251)").</summary>
        public static string DisplayName(string enc) {
            Entry e;
            return enc != null && _byName.TryGetValue(enc, out e) ? e.Display : enc;
        }

        /// <summary>The short name of an encoding for the status bar ("UTF-8 BOM", "Windows-1251").</summary>
        public static string Label(string enc) {
            Entry e;
            return enc != null && _byName.TryGetValue(enc, out e) ? e.Label : (enc ?? "").ToUpperInvariant();
        }

        /// <summary>True when the bytes start with the byte order mark bom.</summary>
        static bool Starts(byte[] b, byte[] bom) {
            if (bom.Length == 0 || b.Length < bom.Length) {
                return false;
            }
            for (int i = 0; i < bom.Length; i++) {
                if (b[i] != bom[i]) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Decodes file bytes: a byte order mark decides (UTF-32 before UTF-16, whose mark is its start), else valid UTF-8
        /// is UTF-8, else the bytes are Latin-1. name is the encoding's name from Names.
        /// </summary>
        public static string Decode(byte[] b, out string name) {
            string[] marked = { "utf-8-bom", "utf-32le", "utf-32be", "utf-16le", "utf-16be" };
            for (int i = 0; i < marked.Length; i++) {
                Entry e;
                if (_byName.TryGetValue(marked[i], out e) && Starts(b, e.Bom)) {
                    name = e.Name;
                    return e.Enc.GetString(b, e.Bom.Length, b.Length - e.Bom.Length);
                }
            }
            try {
                string s = new UTF8Encoding(false, true).GetString(b);
                name = "utf-8";
                return s;
            } catch (ArgumentException) {
                name = "latin1";
                return Encoding.Latin1.GetString(b);
            }
        }

        /// <summary>Decodes file bytes as a named encoding (Reopen with encoding): a byte order mark of that encoding is skipped.</summary>
        public static string DecodeAs(byte[] b, string name) {
            if (!Known(name)) {
                string dummy;
                return Decode(b, out dummy);
            }
            Entry e = Get(name);
            byte[] bom = e.Bom;
            if (bom.Length == 0) {
                // an encoding without a mark of its own still skips the mark of its Unicode form (utf-8 reads "EF BB BF")
                Entry m;
                string marked = name == "utf-8" ? "utf-8-bom" : name.EndsWith("-nobom", StringComparison.Ordinal) ? name.Substring(0, name.Length - 6) : null;
                if (marked != null && _byName.TryGetValue(marked, out m)) {
                    bom = m.Bom;
                }
            }
            int skip = Starts(b, bom) ? bom.Length : 0;
            return e.Enc.GetString(b, skip, b.Length - skip);
        }

        /// <summary>Encodes text in a named encoding, with the byte order mark the name asks for.</summary>
        public static byte[] Encode(string text, string name) {
            Entry e = Get(name);
            byte[] body = e.Enc.GetBytes(text);
            byte[] r = new byte[e.Bom.Length + body.Length];
            Array.Copy(e.Bom, 0, r, 0, e.Bom.Length);
            Array.Copy(body, 0, r, e.Bom.Length, body.Length);
            return r;
        }

        /// <summary>The .NET encoding of a name (UTF-8 for an unknown one): for decoders of a byte stream.</summary>
        public static Encoding Of(string name) {
            return Get(name).Enc;
        }

        /// <summary>Encodes text in a named encoding without a byte order mark (a search pattern, a piece of a file).</summary>
        public static byte[] EncodeBody(string text, string name) {
            return Get(name).Enc.GetBytes(text);
        }

        /// <summary>
        /// True when every character of the text survives the encoding; else bad is the first one that does not (a code
        /// page without it, or a lone surrogate).
        /// </summary>
        public static bool CanEncode(string text, string name, out char bad) {
            bad = '\0';
            Entry e = Get(name);
            TableCharset table = e.Enc as TableCharset;
            if (table != null) {
                int at = table.Missing(text);
                bad = at < 0 ? '\0' : text[at];
                return at < 0;
            }
            Encoding strict = Encoding.GetEncoding(e.CodePage == 65001 ? 65001 : e.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
            try {
                strict.GetByteCount(text);
                return true;
            } catch (EncoderFallbackException ex) {
                bad = ex.CharUnknown != '\0' ? ex.CharUnknown : ex.CharUnknownHigh;
                return false;
            }
        }

        static readonly Dictionary<string, bool[]> _repertoire = new Dictionary<string, bool[]>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The characters of the Basic Multilingual Plane an encoding holds (index: the code point; a character that comes
        /// back unchanged from its bytes), null for an encoding that holds them all (UTF-8, UTF-16, UTF-32, GB18030).
        /// </summary>
        public static bool[] Repertoire(string name) {
            Entry e = Get(name);
            if (e.CodePage == 65001 || e.CodePage == 1200 || e.CodePage == 1201 || e.CodePage == 12000 || e.CodePage == 12001 || e.CodePage == 54936) {
                return null;
            }
            bool[] r;
            if (_repertoire.TryGetValue(e.Name, out r)) {
                return r;
            }
            r = new bool[0x10000];
            char[] one = new char[1];
            for (int c = 0; c < 0x10000; c++) {
                if (c >= 0xD800 && c <= 0xDFFF) {
                    continue;
                }
                one[0] = (char)c;
                byte[] b = e.Enc.GetBytes(one);
                string back = e.Enc.GetString(b);
                r[c] = back.Length == 1 && back[0] == c;
            }
            _repertoire[e.Name] = r;
            return r;
        }

        /// <summary>The line end that most lines of a text have ("\n", "\r\n" or "\r"); "\n" when it has none.</summary>
        public static string DetectLineEnd(string text) {
            int crlf = 0;
            int lf = 0;
            int cr = 0;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\r') {
                    if (i + 1 < text.Length && text[i + 1] == '\n') {
                        crlf++;
                        i++;
                    } else {
                        cr++;
                    }
                } else if (text[i] == '\n') {
                    lf++;
                }
            }
            if (crlf > lf && crlf >= cr) {
                return "\r\n";
            }
            if (cr > lf) {
                return "\r";
            }
            return "\n";
        }
    }
}
