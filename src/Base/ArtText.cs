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

        /// <summary>A Markdown table of rows of cell texts; the first row stands as its head. Line breaks in a cell become
        /// &lt;br&gt; and what Markdown would read as marks gets a backslash.</summary>
        public static string Table(List<List<string>> rows) {
            int columns = 1;
            for (int r = 0; r < rows.Count; r++) {
                columns = Math.Max(columns, rows[r].Count);
            }
            StringBuilder sb = new StringBuilder();
            for (int r = 0; r < rows.Count; r++) {
                sb.Append(r > 0 ? "\n|" : "|");
                for (int c = 0; c < columns; c++) {
                    string cell = c < rows[r].Count ? rows[r][c] : "";
                    sb.Append(' ');
                    for (int i = 0; i < cell.Length; i++) {
                        char ch = cell[i];
                        bool word = ch == '_' && i > 0 && i + 1 < cell.Length && char.IsLetterOrDigit(cell[i - 1]) && char.IsLetterOrDigit(cell[i + 1]);
                        if (ch == '\n') {
                            sb.Append("<br>");
                            continue;
                        }
                        if (ch == '\\' || ch == '|' || ch == '*' || ch == '`' || ch == '[' || ch == '~' || ch == '_' && !word
                            || ch == '<' && string.CompareOrdinal(cell, i, "<br>", 0, 4) == 0) {
                            sb.Append('\\');
                        }
                        sb.Append(ch);
                    }
                    sb.Append(" |");
                }
                if (r == 0) {
                    sb.Append("\n|");
                    for (int c = 0; c < columns; c++) {
                        sb.Append(" --- |");
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>The cell texts of a Markdown table (the head row is the first); null when the text does not begin with
        /// one.</summary>
        public static List<List<string>> Cells(string markdown) {
            string[] lines = (markdown ?? "").Replace("\r", "").Split('\n');
            if (lines.Length < 2 || !lines[0].StartsWith("|", StringComparison.Ordinal) || !Separator(lines[1])) {
                return null;
            }
            List<List<string>> rows = new List<List<string>>();
            for (int k = 0; k < lines.Length && lines[k].StartsWith("|", StringComparison.Ordinal); k++) {
                if (k == 1) {
                    continue;
                }
                string line = lines[k].TrimEnd();
                List<string> row = new List<string>();
                StringBuilder cell = new StringBuilder();
                int blanks = 0;                         // blanks not yet known to stand inside the cell
                for (int i = 1; i < line.Length; i++) {
                    char ch = line[i];
                    if (ch == '|') {
                        row.Add(cell.ToString());
                        cell.Clear();
                        blanks = 0;
                        continue;
                    }
                    if (ch == ' ') {
                        blanks += cell.Length > 0 ? 1 : 0;
                        continue;
                    }
                    cell.Append(' ', blanks);
                    blanks = 0;
                    if (ch == '\\' && i + 1 < line.Length && line[i + 1] < 128 && !char.IsLetterOrDigit(line[i + 1]) && line[i + 1] != ' ') {
                        cell.Append(line[++i]);
                    } else if (string.CompareOrdinal(line, i, "<br>", 0, 4) == 0) {
                        cell.Append('\n');
                        i += 3;
                    } else {
                        cell.Append(ch);
                    }
                }
                if (cell.Length > 0) {
                    row.Add(cell.ToString());           // a row without its closing bar
                }
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>True for the line between a table's head and body: bars, dashes, colons and blanks.</summary>
        static bool Separator(string line) {
            return line.StartsWith("|", StringComparison.Ordinal) && line.Contains('-') && line.Replace("|", "").Replace("-", "").Replace(":", "").Trim().Replace(" ", "").Length == 0;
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
