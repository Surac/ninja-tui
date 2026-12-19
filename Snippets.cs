// Snippets: a short word that Tab expands into a piece of code with places to fill in. They come from files
// (<language>.snippets in the snippets folders): one snippet per line, "prefix=body"; in the body \n is a line break,
// \t a tab, $1 $2 ... are the places Tab visits in turn, ${1:text} a place with a default text, $0 the end position.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One place of an expanded snippet.</summary>
    public sealed class SnipStop {
        /// <summary>1.., 0 = the end</summary>
        public int Index;
        /// <summary>Line of the place.</summary>
        public int Line;
        /// <summary>Column of the place.</summary>
        public int Col;
        /// <summary>Length of the place's text.</summary>
        public int Len;
        /// <summary>a repeated place: it shows the text of the first place with the same number</summary>
        public bool Mirror;
    }

    /// <summary>The snippet store.</summary>
    public static class Snippets {
        static readonly Dictionary<string, Dictionary<string, string>> _byKind = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Loads every *.snippets file of a folder; the file name (without extension) is the name of the language module.</summary>
        public static int LoadFolder(string dir) {
            int n = 0;
            if (!Directory.Exists(dir)) {
                return 0;
            }
            string[] files = Directory.GetFiles(dir, "*.snippets");
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length; i++) {
                string kind = Path.GetFileNameWithoutExtension(files[i]);
                Dictionary<string, string> d;
                if (!_byKind.TryGetValue(kind, out d)) {
                    d = new Dictionary<string, string>(StringComparer.Ordinal);
                    _byKind[kind] = d;
                }
                string[] lines;
                try {
                    lines = File.ReadAllLines(files[i]);
                } catch (Exception) {
                    continue;
                }
                for (int k = 0; k < lines.Length; k++) {
                    string l = lines[k];
                    int eq = l.IndexOf('=');
                    if (l.Length == 0 || l[0] == '#' || eq <= 0) {
                        continue;
                    }
                    d[l.Substring(0, eq).Trim()] = l.Substring(eq + 1);
                    n++;
                }
            }
            return n;
        }

        /// <summary>The body of the snippet of a language with this prefix, or null.</summary>
        public static string Find(string kind, string prefix) {
            Dictionary<string, string> d;
            string body;
            if (_byKind.TryGetValue(kind, out d) && d.TryGetValue(prefix, out body)) {
                return body;
            }
            return null;
        }

        /// <summary>The prefixes of a language, sorted.</summary>
        public static List<string> Prefixes(string kind) {
            List<string> l = new List<string>();
            Dictionary<string, string> d;
            if (_byKind.TryGetValue(kind, out d)) {
                l.AddRange(d.Keys);
                l.Sort(StringComparer.Ordinal);
            }
            return l;
        }

        /// <summary>
        /// Expands a body: the text to insert (lines after the first start with indent) and the places in it, relative to its start
        /// (Line 0 columns are relative to the insert column: the caller adds it).
        /// </summary>
        public static string Expand(string body, string indent, List<SnipStop> stops) {
            StringBuilder sb = new StringBuilder();
            int line = 0;
            int col = 0;
            Dictionary<int, string> firstDef = new Dictionary<int, string>();
            for (int i = 0; i < body.Length; i++) {
                char c = body[i];
                if (c == '\\' && i + 1 < body.Length && (body[i + 1] == 'n' || body[i + 1] == 't' || body[i + 1] == '\\' || body[i + 1] == '$')) {
                    char x = body[++i];
                    if (x == 'n') {
                        sb.Append('\n').Append(indent);
                        line++;
                        col = indent.Length;
                    } else {
                        sb.Append(x == 't' ? '\t' : x);
                        col++;
                    }
                } else if (c == '$' && i + 1 < body.Length && (char.IsDigit(body[i + 1]) || body[i + 1] == '{')) {
                    SnipStop st = new SnipStop();
                    st.Line = line;
                    st.Col = col;
                    string def = "";
                    int j = i + 1;
                    if (body[j] == '{') {
                        int close = body.IndexOf('}', j);
                        if (close < 0) {
                            sb.Append(c);
                            col++;
                            continue;
                        }
                        string inner = body.Substring(j + 1, close - j - 1);
                        int colon = inner.IndexOf(':');
                        string num = colon < 0 ? inner : inner.Substring(0, colon);
                        def = colon < 0 ? "" : inner.Substring(colon + 1);
                        int idx;
                        if (!int.TryParse(num, out idx)) {
                            sb.Append(c);
                            col++;
                            continue;
                        }
                        st.Index = idx;
                        i = close;
                    } else {
                        int k = j;
                        while (k < body.Length && char.IsDigit(body[k])) {
                            k++;
                        }
                        st.Index = int.Parse(body.Substring(j, k - j));
                        i = k - 1;
                    }
                    string known;
                    if (st.Index != 0 && firstDef.TryGetValue(st.Index, out known)) {
                        st.Mirror = true;
                        def = known;
                    } else {
                        firstDef[st.Index] = def;
                    }
                    st.Len = def.Length;
                    sb.Append(def);
                    col += def.Length;
                    stops.Add(st);
                } else {
                    sb.Append(c);
                    col++;
                }
            }
            // visiting order: 1, 2, ... then 0
            List<SnipStop> order = new List<SnipStop>();
            for (int i = 0; i < stops.Count; i++) {
                if (!stops[i].Mirror) {
                    order.Add(stops[i]);
                }
            }
            order.Sort(delegate(SnipStop a, SnipStop b) {
                int ka = a.Index == 0 ? int.MaxValue : a.Index;
                int kb = b.Index == 0 ? int.MaxValue : b.Index;
                return ka.CompareTo(kb);
            });
            for (int i = 0; i < stops.Count; i++) {
                if (stops[i].Mirror) {
                    order.Add(stops[i]);         // the repeated places come last; the editor keeps them apart
                }
            }
            stops.Clear();
            stops.AddRange(order);
            return sb.ToString();
        }
    }
}
