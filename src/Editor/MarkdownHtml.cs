// Markdown as an HTML page (export): headings, paragraphs, emphasis, code, links, pictures, lists, tables, quotes, rules
// and fenced code; a ```njart block becomes an inline SVG; HTML comments (an object's full part) are left out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>Converts Markdown to HTML.</summary>
    public static class MarkdownHtml {
        /// <summary>What the lines being read belong to.</summary>
        enum Block {
            /// <summary>Nothing open</summary>
            None,
            /// <summary>A paragraph</summary>
            Paragraph,
            /// <summary>A quote</summary>
            Quote,
            /// <summary>A table</summary>
            Table,
            /// <summary>Lists, possibly nested</summary>
            List
        }

        /// <summary>A whole HTML page (UTF-8) with the title and a small style of its own.</summary>
        public static string Page(string markdown, string title) {
            return "<!DOCTYPE html>\n<html>\n<head>\n<meta charset=\"utf-8\">\n<title>" + Escape(title ?? "") + "</title>\n"
                + "<style>body{max-width:50em;margin:2em auto;padding:0 1em;font-family:sans-serif;line-height:1.5}"
                + "pre{background:#f4f4f4;padding:.6em;overflow:auto}table{border-collapse:collapse}"
                + "td,th{border:1px solid #999;padding:.2em .6em}blockquote{border-left:4px solid #ccc;margin:0;padding-left:1em}"
                + "img{max-width:100%}</style>\n</head>\n<body>\n" + Body(markdown) + "</body>\n</html>\n";
        }

        /// <summary>The HTML of the text alone, without head and body.</summary>
        public static string Body(string markdown) {
            string[] lines = (markdown ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            StringBuilder html = new StringBuilder();
            Block block = Block.None;
            List<KeyValuePair<int, string>> lists = new List<KeyValuePair<int, string>>();  // indent and tag of the open lists
            for (int i = 0; i < lines.Length; i++) {
                string line = lines[i];
                string trim = line.Trim();
                if (trim.StartsWith("<!--", StringComparison.Ordinal)) {
                    while (i < lines.Length - 1 && lines[i].IndexOf("-->", StringComparison.Ordinal) < 0) {
                        i++;
                    }
                    continue;
                }
                if (trim.StartsWith("```", StringComparison.Ordinal)) {
                    Close(html, ref block, lists);
                    string language = trim.Substring(3).Trim();
                    StringBuilder code = new StringBuilder();
                    for (i++; i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal); i++) {
                        code.Append(lines[i]).Append('\n');
                    }
                    NjArtPicture picture = language == "njart" ? NjArtPicture.Decode(code.ToString()) : null;
                    if (picture != null) {
                        Svg(html, picture);
                    } else {
                        html.Append("<pre><code>").Append(Escape(code.ToString())).Append("</code></pre>\n");
                    }
                    continue;
                }
                if (trim.Length == 0) {
                    Close(html, ref block, lists);
                    continue;
                }
                int level = 0;
                while (level < trim.Length && trim[level] == '#') {
                    level++;
                }
                if (level >= 1 && level <= 6 && level < trim.Length && trim[level] == ' ') {
                    Close(html, ref block, lists);
                    html.Append("<h" + level + ">").Append(Inline(trim.Substring(level + 1).Trim())).Append("</h" + level + ">\n");
                    continue;
                }
                if (trim == "---" || trim == "***" || trim == "___") {
                    Close(html, ref block, lists);
                    html.Append("<hr>\n");
                    continue;
                }
                if (trim[0] == '>') {
                    if (block != Block.Quote) {
                        Close(html, ref block, lists);
                        html.Append("<blockquote>\n");
                        block = Block.Quote;
                    }
                    html.Append("<p>").Append(Inline(trim.Substring(1).Trim())).Append("</p>\n");
                    continue;
                }
                if (trim[0] == '|') {
                    bool head = block != Block.Table && i + 1 < lines.Length && IsRule(lines[i + 1]);
                    if (block != Block.Table) {
                        Close(html, ref block, lists);
                        html.Append("<table>\n");
                        block = Block.Table;
                    }
                    Row(html, trim, head ? "th" : "td");
                    if (head) {
                        i++;
                    }
                    continue;
                }
                int indent = line.Length - line.TrimStart().Length;
                int marker = Marker(trim);
                if (marker > 0) {
                    string tag = char.IsDigit(trim[0]) ? "ol" : "ul";
                    if (block != Block.List) {
                        Close(html, ref block, lists);
                        block = Block.List;
                    }
                    while (lists.Count > 0 && indent < lists[lists.Count - 1].Key) {
                        html.Append("</li>\n</" + lists[lists.Count - 1].Value + ">\n");
                        lists.RemoveAt(lists.Count - 1);
                    }
                    if (lists.Count == 0 || indent > lists[lists.Count - 1].Key) {
                        html.Append("<" + tag + ">\n");
                        lists.Add(new KeyValuePair<int, string>(indent, tag));
                    } else {
                        html.Append("</li>\n");
                    }
                    html.Append("<li>").Append(Inline(trim.Substring(marker).Trim()));
                    continue;
                }
                if (block == Block.List && indent > 0) {
                    html.Append('\n').Append(Inline(trim));         // the item goes on
                    continue;
                }
                if (block != Block.Paragraph) {
                    Close(html, ref block, lists);
                    html.Append("<p>");
                    block = Block.Paragraph;
                } else {
                    html.Append(lines[i - 1].EndsWith("  ", StringComparison.Ordinal) ? "<br>\n" : "\n");
                }
                html.Append(Inline(trim));
            }
            Close(html, ref block, lists);
            return html.ToString();
        }

        /// <summary>Ends what is open.</summary>
        static void Close(StringBuilder html, ref Block block, List<KeyValuePair<int, string>> lists) {
            switch (block) {
                case Block.Paragraph:
                    html.Append("</p>\n");
                    break;
                case Block.Quote:
                    html.Append("</blockquote>\n");
                    break;
                case Block.Table:
                    html.Append("</table>\n");
                    break;
                case Block.List:
                    for (int i = lists.Count - 1; i >= 0; i--) {
                        html.Append("</li>\n</" + lists[i].Value + ">\n");
                    }
                    lists.Clear();
                    break;
                case Block.None:
                    break;
            }
            block = Block.None;
        }

        /// <summary>The length of a list marker at the start of a line ("- ", "12. "); 0: none.</summary>
        static int Marker(string line) {
            if (line.Length > 1 && (line[0] == '-' || line[0] == '*' || line[0] == '+') && line[1] == ' ') {
                return 2;
            }
            int n = 0;
            while (n < line.Length && char.IsDigit(line[n])) {
                n++;
            }
            return n > 0 && n + 1 < line.Length && (line[n] == '.' || line[n] == ')') && line[n + 1] == ' ' ? n + 2 : 0;
        }

        /// <summary>True for the line of dashes under a table's head.</summary>
        static bool IsRule(string line) {
            string t = line.Trim();
            return t.Length > 1 && t[0] == '|' && t.IndexOf('-') >= 0 && t.Trim('|', '-', ':', ' ').Length == 0;
        }

        /// <summary>One table row.</summary>
        static void Row(StringBuilder html, string line, string cell) {
            string inner = line.Substring(1);
            if (inner.EndsWith("|", StringComparison.Ordinal) && !inner.EndsWith("\\|", StringComparison.Ordinal)) {
                inner = inner.Substring(0, inner.Length - 1);
            }
            html.Append("<tr>");
            StringBuilder text = new StringBuilder();
            for (int i = 0; i <= inner.Length; i++) {
                if (i == inner.Length || inner[i] == '|') {
                    html.Append("<" + cell + ">").Append(Inline(text.ToString().Trim())).Append("</" + cell + ">");
                    text.Clear();
                } else if (inner[i] == '\\' && i + 1 < inner.Length && inner[i + 1] == '|') {
                    text.Append('|');
                    i++;
                } else {
                    text.Append(inner[i]);
                }
            }
            html.Append("</tr>\n");
        }

        /// <summary>Emphasis, code, links and pictures inside a line; everything else is escaped.</summary>
        static string Inline(string text) {
            StringBuilder html = new StringBuilder();
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                int end;
                if (c == '\\' && i + 1 < text.Length && char.IsPunctuation(text[i + 1])) {
                    html.Append(Escape(text[i + 1].ToString()));
                    i++;
                    continue;
                }
                if (c == '`' && (end = text.IndexOf('`', i + 1)) > i) {
                    html.Append("<code>").Append(Escape(text.Substring(i + 1, end - i - 1))).Append("</code>");
                    i = end;
                    continue;
                }
                bool picture = c == '!' && i + 1 < text.Length && text[i + 1] == '[';
                if (picture || c == '[') {
                    int open = picture ? i + 1 : i;
                    int close = text.IndexOf("](", open + 1, StringComparison.Ordinal);
                    end = close > 0 ? text.IndexOf(')', close + 2) : -1;
                    if (end > 0) {
                        string label = text.Substring(open + 1, close - open - 1);
                        string target = text.Substring(close + 2, end - close - 2);
                        if (target.TrimStart().StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)) {
                            target = "";
                        }
                        html.Append(picture ? "<img src=\"" + Escape(target) + "\" alt=\"" + Escape(label) + "\">"
                            : "<a href=\"" + Escape(target) + "\">" + Inline(label) + "</a>");
                        i = end;
                        continue;
                    }
                }
                if (c == '*' || c == '_' || c == '~') {
                    int n = i + 1 < text.Length && text[i + 1] == c ? 2 : 1;
                    string mark = new string(c, n);
                    bool inWord = c == '_' && i > 0 && char.IsLetterOrDigit(text[i - 1]);
                    end = i + n < text.Length && text[i + n] != ' ' && !inWord && (c != '~' || n == 2) ? text.IndexOf(mark, i + n + 1, StringComparison.Ordinal) : -1;
                    if (end > 0) {
                        string tag = c == '~' ? "del" : n == 2 ? "strong" : "em";
                        html.Append("<" + tag + ">").Append(Inline(text.Substring(i + n, end - i - n))).Append("</" + tag + ">");
                        i = end + n - 1;
                        continue;
                    }
                }
                html.Append(Escape(c.ToString()));
            }
            return html.ToString();
        }

        /// <summary>A njart picture as SVG: a rectangle for each run of pixels of one color.</summary>
        static void Svg(StringBuilder html, NjArtPicture p) {
            html.Append("<p><svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 " + p.W + " " + p.H + "\" width=\"" + p.W + "\" height=\"" + p.H
                + "\" shape-rendering=\"crispEdges\" role=\"img\" aria-label=\"" + Escape(p.Alt) + "\">");
            for (int y = 0; y < p.H; y++) {
                for (int x = 0; x < p.W;) {
                    int i = y * p.W + x, run = 1;
                    while (x + run < p.W && p.Cover[i + run] == p.Cover[i] && p.Index[i + run] == p.Index[i]) {
                        run++;
                    }
                    if (p.Cover[i] > 0) {
                        html.Append("<rect x=\"" + x + "\" y=\"" + y + "\" width=\"" + run + "\" height=\"1\" fill=\"#" + ColorModels.Xterm(p.Index[i]).ToString("x6") + "\"");
                        if (p.Cover[i] < 255) {
                            html.Append(" fill-opacity=\"" + (p.Cover[i] / 255.0).ToString("0.###", CultureInfo.InvariantCulture) + "\"");
                        }
                        html.Append("/>");
                    }
                    x += run;
                }
            }
            html.Append("</svg></p>\n");
        }

        /// <summary>The characters HTML gives a meaning written as entities.</summary>
        static string Escape(string text) {
            return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }
    }
}
