// Snippets: a short word that Tab expands into a piece of code with places to fill in. The built-in ones are embedded
// in nj-tui.dll (src/NjTui/Snippets/<language>.snippets, read on first use); LoadFolder adds files of the same form
// from a folder, whose snippets win over built-in ones with the same prefix. One snippet per line, "prefix=body"; a
// line "# text" before it is its description; in the body \n is a line break, \t a tab (one indent step), $1 $2 ...
// are the places Tab visits in turn, ${1:text} a place with a default text, $0 the end position.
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
        static readonly object Lock = new object();
        static readonly Dictionary<string, Dictionary<string, string>> _byKind = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> _about = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // "kind\nprefix" to description
        static bool _builtIn;

        /// <summary>Reads the snippets embedded in nj-tui.dll (once; later calls do nothing) and returns how many there are.</summary>
        public static int LoadBuiltIn() {
            lock (Lock) {
                if (_builtIn) {
                    return 0;
                }
                _builtIn = true;
                int n = 0;
                System.Reflection.Assembly a = typeof(Snippets).Assembly;
                string[] names = a.GetManifestResourceNames();
                Array.Sort(names, StringComparer.Ordinal);
                for (int i = 0; i < names.Length; i++) {
                    const string Head = "nj-tui/snippets/";
                    if (!names[i].StartsWith(Head, StringComparison.Ordinal) || !names[i].EndsWith(".snippets", StringComparison.Ordinal)) {
                        continue;
                    }
                    string kind = names[i].Substring(Head.Length, names[i].Length - Head.Length - ".snippets".Length);
                    using (Stream s = a.GetManifestResourceStream(names[i])) {
                        using (StreamReader r = new StreamReader(s, Encoding.UTF8)) {
                            n += Take(kind, r.ReadToEnd().Split('\n'), false);
                        }
                    }
                }
                return n;
            }
        }

        /// <summary>Loads every *.snippets file of a folder; the file name (without extension) is the name of the language module.</summary>
        public static int LoadFolder(string dir) {
            LoadBuiltIn();
            int n = 0;
            if (!Directory.Exists(dir)) {
                return 0;
            }
            string[] files = Directory.GetFiles(dir, "*.snippets");
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length; i++) {
                string[] lines;
                try {
                    lines = File.ReadAllLines(files[i]);
                } catch (Exception) {
                    continue;
                }
                lock (Lock) {
                    n += Take(Path.GetFileNameWithoutExtension(files[i]), lines, true);
                }
            }
            return n;
        }

        /// <summary>Adds the snippets of the lines of one file to a language; over: they replace ones with the same prefix.</summary>
        static int Take(string kind, string[] lines, bool over) {
            Dictionary<string, string> d;
            if (!_byKind.TryGetValue(kind, out d)) {
                d = new Dictionary<string, string>(StringComparer.Ordinal);
                _byKind[kind] = d;
            }
            int n = 0;
            string about = null;
            for (int k = 0; k < lines.Length; k++) {
                string l = lines[k].TrimEnd('\r');
                int eq = l.IndexOf('=');
                if (l.Length > 0 && l[0] == '#') {
                    about = l.Substring(1).Trim();
                    continue;
                }
                if (eq <= 0) {
                    about = null;
                    continue;
                }
                string prefix = l.Substring(0, eq).Trim();
                if (over || !d.ContainsKey(prefix)) {
                    d[prefix] = l.Substring(eq + 1);
                    if (about != null) {
                        _about[kind + "\n" + prefix] = about;
                    } else {
                        _about.Remove(kind + "\n" + prefix);
                    }
                    n++;
                }
                about = null;
            }
            return n;
        }

        /// <summary>Adds or replaces one snippet of a language in code (description may be null).</summary>
        public static void Add(string kind, string prefix, string body, string description) {
            LoadBuiltIn();
            lock (Lock) {
                Take(kind, new string[] { description != null ? "# " + description : "", prefix + "=" + body }, true);
            }
        }

        /// <summary>The body of the snippet of a language with this prefix, or null.</summary>
        public static string Find(string kind, string prefix) {
            LoadBuiltIn();
            lock (Lock) {
                Dictionary<string, string> d;
                string body;
                if (_byKind.TryGetValue(kind, out d) && d.TryGetValue(prefix, out body)) {
                    return body;
                }
                return null;
            }
        }

        /// <summary>The description of a snippet (its "# text" line), or null.</summary>
        public static string About(string kind, string prefix) {
            LoadBuiltIn();
            lock (Lock) {
                string s;
                return _about.TryGetValue(kind + "\n" + prefix, out s) ? s : null;
            }
        }

        /// <summary>The prefixes of a language, sorted.</summary>
        public static List<string> Prefixes(string kind) {
            LoadBuiltIn();
            List<string> l = new List<string>();
            lock (Lock) {
                Dictionary<string, string> d;
                if (_byKind.TryGetValue(kind, out d)) {
                    l.AddRange(d.Keys);
                }
            }
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        /// <summary>The languages that have snippets, sorted.</summary>
        public static List<string> Languages() {
            LoadBuiltIn();
            List<string> l = new List<string>();
            lock (Lock) {
                foreach (KeyValuePair<string, Dictionary<string, string>> kv in _byKind) {
                    if (kv.Value.Count > 0) {
                        l.Add(kv.Key);
                    }
                }
            }
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        /// <summary>
        /// Expands a body: the text to insert (lines after the first start with indent) and the places in it, relative to its start
        /// (Line 0 columns are relative to the insert column: the caller adds it).
        /// </summary>
        public static string Expand(string body, string indent, List<SnipStop> stops) {
            return Expand(body, indent, "\t", stops);
        }

        /// <summary>Expand with unit for each \t of the body (one indent step: a tab or spaces).</summary>
        public static string Expand(string body, string indent, string unit, List<SnipStop> stops) {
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
                        if (x == 't') {
                            sb.Append(unit);
                            col += unit.Length;
                        } else {
                            sb.Append(x);
                            col++;
                        }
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
                        int idx;
                        if (!int.TryParse(body.Substring(j, k - j), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out idx)) {
                            sb.Append(c);       // too long a number, or digits of another script: plain text
                            col++;
                            continue;
                        }
                        st.Index = idx;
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
