// Text encodings for files the user edits: the Unicode forms (UTF-8, UTF-16, UTF-32, with or without byte order mark)
// and the single and multi byte code pages of .NET (ISO 8859, Windows, DOS, KOI8, Mac, Japanese, Chinese, Korean,
// EBCDIC), detected on load and kept on save. Code pages the runtime cannot give are left out of Names. A lone surrogate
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
            Encoding strict = Encoding.GetEncoding(e.CodePage == 65001 ? 65001 : e.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
            try {
                strict.GetByteCount(text);
                return true;
            } catch (EncoderFallbackException ex) {
                bad = ex.CharUnknown != '\0' ? ex.CharUnknown : ex.CharUnknownHigh;
                return false;
            }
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
