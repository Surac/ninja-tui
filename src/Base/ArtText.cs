// The exchange text of the programs: Markdown that shows an object, and below it, in a comment, the object in full.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>One object read from an exchange text.</summary>
    public sealed class ArtPart {
        /// <summary>What the full part is, as "njcalc" or "vcard".</summary>
        public string Kind;
        /// <summary>The visible Markdown that belongs to the object.</summary>
        public string Visible;
        /// <summary>The object in full, as the program's own file has it (lines end in LF).</summary>
        public string Full;
        /// <summary>Further words of the head, as "src=A1:B3" (empty: none).</summary>
        public string Attributes;
        /// <summary>The visible part was edited after the object was written: it counts, the full part is out of date.</summary>
        public bool Changed;
    }

    /// <summary>Writes and reads "visible Markdown, then &lt;!-- art kind lines=N crc=X --&gt; with the object in full".</summary>
    public static class ArtText {
        /// <summary>How the head line of a full part begins.</summary>
        public const string Start = "<!-- art ";

        /// <summary>The exchange text of an object: the visible Markdown and, when full is not null, the comment below it.
        /// attributes are further words of the head (no line ends, no "--&gt;"; null: none).</summary>
        public static string Compose(string visible, string kind, string full, string attributes) {
            string seen = (visible ?? "").Replace("\r", "").TrimEnd('\n');
            if (full == null) {
                return seen;
            }
            StringBuilder sb = new StringBuilder(seen);
            sb.Append('\n').Append(Start).Append(kind);
            sb.Append(" lines=").Append(seen.Split('\n').Length);
            sb.Append(" crc=").Append(Check(seen).ToString("x8", CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(attributes)) {
                sb.Append(' ').Append(attributes);
            }
            string body = full.Replace("\r", "").TrimEnd('\n');
            sb.Append('\n').Append(Regex.Replace(body, @"--(\\*)>", @"--$1\>"));      // nothing in the object ends the comment
            sb.Append("\n-->");
            return sb.ToString();
        }

        /// <summary>The objects with a full part in a text, in their order; a text without one gives an empty list.</summary>
        public static List<ArtPart> Read(string text) {
            List<ArtPart> found = new List<ArtPart>();
            string[] lines = (text ?? "").Replace("\r", "").Split('\n');
            int free = 0;                                       // the first line no object has taken
            for (int i = 0; i < lines.Length; i++) {
                int end = End(lines, i);
                if (end < 0) {
                    continue;
                }
                string head = lines[i].Substring(Start.Length);
                if (end == i) {
                    head = head.Substring(0, head.Length - 3);
                }
                ArtPart part = new ArtPart { Kind = "", Attributes = "" };
                int count = i - free;
                uint check = 0;
                bool checkGiven = false;
                string[] words = head.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int w = 0; w < words.Length; w++) {
                    int number;
                    if (w == 0) {
                        part.Kind = words[w];
                    } else if (words[w].StartsWith("lines=", StringComparison.Ordinal) && int.TryParse(words[w].Substring(6), out number)) {
                        count = Math.Max(0, Math.Min(number, i - free));
                    } else if (words[w].StartsWith("crc=", StringComparison.Ordinal)) {
                        checkGiven = uint.TryParse(words[w].Substring(4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out check);
                    } else {
                        part.Attributes += (part.Attributes.Length > 0 ? " " : "") + words[w];
                    }
                }
                part.Visible = string.Join("\n", lines, i - count, count);
                part.Changed = checkGiven && check != Check(part.Visible);
                string body = end - i > 1 ? string.Join("\n", lines, i + 1, end - i - 1) : "";
                part.Full = Regex.Replace(body, @"--(\\*)\\>", "--$1>");
                found.Add(part);
                i = end;
                free = end + 1;
            }
            return found;
        }

        /// <summary>The last line of the full part that begins at line i (-1: none begins there, or it never ends).</summary>
        internal static int End(IList<string> lines, int i) {
            if (!lines[i].StartsWith(Start, StringComparison.Ordinal)) {
                return -1;
            }
            for (int k = i; k < lines.Count; k++) {
                if (lines[k].EndsWith("-->", StringComparison.Ordinal)) {
                    return k;
                }
            }
            return -1;
        }

        /// <summary>CRC-32 (as in ZIP) of the UTF-8 bytes of a visible part.</summary>
        static uint Check(string visible) {
            byte[] bytes = Encoding.UTF8.GetBytes(visible);
            uint c = 0xFFFFFFFF;
            for (int i = 0; i < bytes.Length; i++) {
                c = FileTransfer.Crc32(c, bytes[i]);
            }
            return ~c;
        }
    }
}
