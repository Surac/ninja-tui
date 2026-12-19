// Text encodings for files the user edits: UTF-8 (with or without byte order mark), UTF-16 and Latin-1, detected on load
// and kept on save. A lone surrogate (half of a character outside the Basic Multilingual Plane, for example after the
// editor split one) is written as U+FFFD.
using System;
using System.Text;

namespace NjTui {

    /// <summary>Shared encodings of the text UI.</summary>
    public static class TextEncoding {
        /// <summary>UTF-8 without a byte order mark; invalid bytes become U+FFFD.</summary>
        public static readonly Encoding Utf8 = new UTF8Encoding(false, false);
        /// <summary>Names of the file encodings the editor can read and write.</summary>
        public static readonly string[] Names = { "utf-8", "utf-8-bom", "utf-16le", "utf-16be", "latin1" };

        /// <summary>The name of an encoding for menus ("UTF-8 with BOM", "Latin-1 (ISO 8859-1)").</summary>
        public static string DisplayName(string enc) {
            switch (enc) {
                case "utf-8": return "UTF-8";
                case "utf-8-bom": return "UTF-8 with BOM";
                case "utf-16le": return "UTF-16 LE";
                case "utf-16be": return "UTF-16 BE";
                case "latin1": return "Latin-1 (ISO 8859-1)";
            }
            return enc;
        }

        /// <summary>
        /// Decodes file bytes: a byte order mark decides, else valid UTF-8 is UTF-8, else the bytes are Latin-1. name is the
        /// encoding's name from Names.
        /// </summary>
        public static string Decode(byte[] b, out string name) {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) {
                name = "utf-8-bom";
                return Utf8.GetString(b, 3, b.Length - 3);
            }
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) {
                name = "utf-16le";
                return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            }
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) {
                name = "utf-16be";
                return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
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
            switch (name) {
                case "utf-8-bom":
                case "utf-8":
                    int skip = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
                    return Utf8.GetString(b, skip, b.Length - skip);
                case "utf-16le":
                    int s16 = b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE ? 2 : 0;
                    return Encoding.Unicode.GetString(b, s16, b.Length - s16);
                case "utf-16be":
                    int s16b = b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF ? 2 : 0;
                    return Encoding.BigEndianUnicode.GetString(b, s16b, b.Length - s16b);
                case "latin1":
                    return Encoding.Latin1.GetString(b);
            }
            string dummy;
            return Decode(b, out dummy);
        }

        /// <summary>Encodes text in a named encoding, with the byte order mark the name asks for.</summary>
        public static byte[] Encode(string text, string name) {
            byte[] body;
            byte[] bom = new byte[0];
            switch (name) {
                case "utf-8-bom":
                    body = Utf8.GetBytes(text);
                    bom = new byte[] { 0xEF, 0xBB, 0xBF };
                    break;
                case "utf-16le":
                    body = Encoding.Unicode.GetBytes(text);
                    bom = new byte[] { 0xFF, 0xFE };
                    break;
                case "utf-16be":
                    body = Encoding.BigEndianUnicode.GetBytes(text);
                    bom = new byte[] { 0xFE, 0xFF };
                    break;
                case "latin1":
                    body = Encoding.Latin1.GetBytes(text);
                    break;
                default:
                    body = Utf8.GetBytes(text);
                    break;
            }
            byte[] r = new byte[bom.Length + body.Length];
            Array.Copy(bom, 0, r, 0, bom.Length);
            Array.Copy(body, 0, r, bom.Length, body.Length);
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
