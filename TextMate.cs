// TextMate grammars (JSON) as data-driven syntax colouring: a grammar file is a language, no C# painter needed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>One rule of a grammar: a match, a begin/end (or begin/while) region, or a list of patterns.</summary>
    sealed class TmRule {
        /// <summary>scope of the whole match or region</summary>
        public string Name;
        /// <summary>scope of the text between begin and end</summary>
        public string ContentName;
        public string MatchSrc;
        public string BeginSrc;
        public string EndSrc;
        public string WhileSrc;
        public Regex Match;
        public Regex Begin;
        /// <summary>Match and Begin with \G made to fail: used where the scan is not at the anchor</summary>
        public Regex MatchNoG;
        public Regex BeginNoG;
        public bool Compiled;
        public bool ApplyEndLast;
        /// <summary>the grammar the rule comes from: its "#name" includes look in that repository (null: not known yet)</summary>
        public TmGrammar Owner;
        public string Include;
        public Dictionary<int, TmCap> Captures = new Dictionary<int, TmCap>();
        public Dictionary<int, TmCap> BeginCaptures = new Dictionary<int, TmCap>();
        public Dictionary<int, TmCap> EndCaptures = new Dictionary<int, TmCap>();
        public List<TmRule> Patterns = new List<TmRule>();
        /// <summary>Patterns with every include resolved</summary>
        public List<TmRule> Flat;
        public bool IsRegion { get { return BeginSrc != null; } }
    }

    /// <summary>A capture group of a rule: its scope and, optionally, patterns that colour the captured text.</summary>
    sealed class TmCap {
        public string Name;
        public List<TmRule> Patterns = new List<TmRule>();
        /// <summary>a rule that holds Patterns, to scan the captured text with</summary>
        public TmRule Pseudo;
    }

    /// <summary>An open begin/end region on the stack of a line.</summary>
    sealed class TmFrame {
        public TmRule Rule;
        /// <summary>the end (or while) pattern with the begin captures filled in</summary>
        public Regex End;
        /// <summary>End with \G made to fail</summary>
        public Regex EndNoG;
        public bool IsWhile;
        /// <summary>the begin match took the whole rest of its line: \G holds at the start of the next line</summary>
        public bool CapturedEol;
        /// <summary>the anchor before the region began, back in force when it ends on the same line</summary>
        public int Anchor;
        /// <summary>colour of the region (-1: inherited)</summary>
        public int NameAttr;
        /// <summary>colour of the text inside</summary>
        public int ContentAttr;
        public string Key;
    }

    /// <summary>A loaded grammar: scope name, file types and the rules.</summary>
    public sealed class TmGrammar {
        /// <summary>The grammar's name.</summary>
        public string Name;
        /// <summary>The grammar's root scope ("source.c").</summary>
        public string ScopeName;
        /// <summary>File extensions the grammar is for.</summary>
        public string[] FileTypes = new string[0];
        /// <summary>non-standard key "ninjaPairs": characters typing closes, opening and closing in turn</summary>
        public string Pairs;
        /// <summary>non-standard key "lineComment": what Ctrl+/ inserts</summary>
        public string LineComment;
        internal TmRule Root = new TmRule();
        internal Dictionary<string, TmRule> Repository = new Dictionary<string, TmRule>(StringComparer.Ordinal);
        internal List<List<TmFrame>> Stacks = new List<List<TmFrame>>();
        internal Dictionary<string, int> StackIds = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    /// <summary>Loads grammars and colours lines with them.</summary>
    public static class TextMate {
        static readonly Dictionary<string, TmGrammar> ByScope = new Dictionary<string, TmGrammar>(StringComparer.Ordinal);
        static readonly object Lock = new object();
        [ThreadStatic] static List<SourceSymbol> _symbols;      // set while Symbols scans: the entity.name tokens go here
        [ThreadStatic] static int _symbolLine;
        /// <summary>patterns .NET could not compile (for tests and diagnostics)</summary>
        public static readonly List<string> Failures = new List<string>();

        /// <summary>Loads a grammar from JSON text; throws on malformed JSON.</summary>
        public static TmGrammar Parse(string json) {
            TmGrammar g = new TmGrammar();
            JsonDocumentOptions o = new JsonDocumentOptions();
            o.CommentHandling = JsonCommentHandling.Skip;
            o.AllowTrailingCommas = true;
            using (JsonDocument d = JsonDocument.Parse(json, o)) {
                JsonElement r = d.RootElement;
                g.Name = Str(r, "name");
                g.ScopeName = Str(r, "scopeName");
                g.LineComment = Str(r, "lineComment");
                g.Pairs = Str(r, "ninjaPairs");
                JsonElement ft;
                if (r.TryGetProperty("fileTypes", out ft) && ft.ValueKind == JsonValueKind.Array) {
                    List<string> l = new List<string>();
                    foreach (JsonElement e in ft.EnumerateArray()) {
                        l.Add(e.GetString());
                    }
                    g.FileTypes = l.ToArray();
                }
                JsonElement repo;
                if (r.TryGetProperty("repository", out repo) && repo.ValueKind == JsonValueKind.Object) {
                    foreach (JsonProperty p in repo.EnumerateObject()) {
                        g.Repository[p.Name] = Rule(p.Value);
                    }
                }
                g.Root = Rule(r);
            }
            g.Stacks.Add(new List<TmFrame>());
            g.StackIds[""] = 0;
            return g;
        }

        /// <summary>Loads a grammar that an include names but nobody registered yet (Languages sets it); null: none.</summary>
        public static Func<string, TmGrammar> Resolve;

        /// <summary>Registers a grammar so that "include": "source.x" and file types find it.</summary>
        public static void Register(TmGrammar g) {
            lock (Lock) {
                if (g.ScopeName != null) {
                    ByScope[g.ScopeName] = g;
                }
            }
        }

        /// <summary>Loads every *.tmLanguage.json of a folder and registers each as a source kind; returns how many were loaded.</summary>
        public static int LoadFolder(string dir) {
            int n = 0;
            if (!Directory.Exists(dir)) {
                return 0;
            }
            string[] files = Directory.GetFiles(dir, "*.tmLanguage.json");
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length; i++) {
                try {
                    TmGrammar g = Parse(File.ReadAllText(files[i]));
                    Register(g);
                    string stem = Path.GetFileName(files[i]);
                    stem = stem.Substring(0, stem.Length - ".tmLanguage.json".Length);
                    StringBuilder ext = new StringBuilder();
                    for (int k = 0; k < g.FileTypes.Length; k++) {
                        ext.Append(g.FileTypes[k].StartsWith(".") ? "" : ".").Append(g.FileTypes[k].ToLowerInvariant()).Append(' ');
                    }
                    TmGrammar gram = g;
                    SourceKind kind = new SourceKind(stem + " " + (g.Name ?? "").ToLowerInvariant(), Lang.Plain, ext.ToString().Trim(),
                        delegate(string s, byte[] a, Theme t, ref int st) { Line(gram, s, a, t, ref st); }, true, null);
                    kind.Stateful = true;
                    kind.LineComment = g.LineComment;
                    kind.Symbols = delegate(List<string> lines) { return Symbols(gram, lines); };
                    kind.Pairs = g.Pairs ?? "()[]{}\"\"''";
                    SourceKinds.Register(kind);
                    n++;
                } catch (Exception) {
                    // a broken grammar file is skipped; the editor falls back to plain text
                }
            }
            return n;
        }

        /// <summary>The named things (scopes entity.name.*) of a text, in text order.</summary>
        public static List<SourceSymbol> Symbols(TmGrammar g, List<string> lines) {
            List<SourceSymbol> found = new List<SourceSymbol>();
            Theme t = new Theme();
            lock (Lock) {
                _symbols = found;
                try {
                    int state = 0;
                    byte[] attrs = new byte[256];
                    for (int i = 0; i < lines.Count; i++) {
                        if (attrs.Length < lines[i].Length + 1) {
                            attrs = new byte[lines[i].Length * 2 + 1];
                        }
                        _symbolLine = i;
                        LineLocked(g, lines[i], attrs, t, ref state);
                    }
                } finally {
                    _symbols = null;
                }
            }
            return found;
        }

        /// <summary>Records a token of a scope entity.name.* while Symbols scans.</summary>
        static void NoteSymbol(string scope, string text, int from, int to) {
            if (_symbols == null || scope == null || to <= from || to > text.Length) {
                return;
            }
            string[] parts = scope.Split(' ');
            for (int i = 0; i < parts.Length; i++) {
                if (parts[i].StartsWith("entity.name.", StringComparison.Ordinal)) {
                    string[] seg = parts[i].Split('.');
                    SourceSymbol s = new SourceSymbol();
                    s.Line = _symbolLine;
                    s.Col = from;
                    s.Name = text.Substring(from, to - from).Trim();
                    s.Kind = seg.Length > 2 ? seg[2] : "";
                    if (s.Name.Length > 0 && !_symbols.Exists(delegate(SourceSymbol o) { return o.Line == s.Line && o.Col == s.Col; })) {
                        _symbols.Add(s);
                    }
                    return;
                }
            }
        }

        /// <summary>Compiles every match and begin pattern of a grammar; the patterns .NET cannot read are listed in Failures.</summary>
        public static int CheckAll(TmGrammar g) {
            int before = Failures.Count;
            List<TmRule> todo = new List<TmRule>(g.Repository.Values);
            todo.Add(g.Root);
            HashSet<TmRule> seen = new HashSet<TmRule>();
            while (todo.Count > 0) {
                TmRule r = todo[todo.Count - 1];
                todo.RemoveAt(todo.Count - 1);
                if (!seen.Add(r)) {
                    continue;
                }
                Prepare(r);
                todo.AddRange(r.Patterns);
            }
            return Failures.Count - before;
        }

        /// <summary>Reads a string property or null.</summary>
        static string Str(JsonElement e, string key) {
            JsonElement v;
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out v) && v.ValueKind == JsonValueKind.String) {
                return v.GetString();
            }
            return null;
        }

        /// <summary>Reads a captures object: group number to scope name and patterns.</summary>
        static void ReadCaptures(JsonElement e, string key, Dictionary<int, TmCap> into) {
            JsonElement c;
            if (!e.TryGetProperty(key, out c) || c.ValueKind != JsonValueKind.Object) {
                return;
            }
            foreach (JsonProperty p in c.EnumerateObject()) {
                int idx;
                if (int.TryParse(p.Name, out idx)) {
                    TmCap cap = new TmCap();
                    cap.Name = Str(p.Value, "name");
                    JsonElement pats;
                    if (p.Value.TryGetProperty("patterns", out pats) && pats.ValueKind == JsonValueKind.Array) {
                        foreach (JsonElement pe in pats.EnumerateArray()) {
                            cap.Patterns.Add(Rule(pe));
                        }
                        cap.Pseudo = new TmRule();
                        cap.Pseudo.Patterns = cap.Patterns;
                    }
                    if (cap.Name != null || cap.Patterns.Count > 0) {
                        into[idx] = cap;
                    }
                }
            }
        }

        /// <summary>Builds a rule from its JSON object.</summary>
        static TmRule Rule(JsonElement e) {
            TmRule r = new TmRule();
            r.Name = Str(e, "name");
            r.ContentName = Str(e, "contentName");
            r.MatchSrc = Str(e, "match");
            r.BeginSrc = Str(e, "begin");
            r.EndSrc = Str(e, "end");
            r.WhileSrc = Str(e, "while");
            r.Include = Str(e, "include");
            JsonElement v;
            if (e.TryGetProperty("applyEndPatternLast", out v) && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() == 1))) {
                r.ApplyEndLast = true;
            }
            ReadCaptures(e, "captures", r.Captures);
            ReadCaptures(e, "beginCaptures", r.BeginCaptures);
            ReadCaptures(e, "endCaptures", r.EndCaptures);
            if (r.BeginSrc != null) {
                if (r.BeginCaptures.Count == 0) {
                    r.BeginCaptures = r.Captures;
                }
                if (r.EndCaptures.Count == 0) {
                    r.EndCaptures = r.Captures;
                }
            }
            if (e.TryGetProperty("patterns", out v) && v.ValueKind == JsonValueKind.Array) {
                foreach (JsonElement p in v.EnumerateArray()) {
                    r.Patterns.Add(Rule(p));
                }
            }
            return r;
        }

        /// <summary>Index of the parenthesis that closes the one at open; -1 when there is none.</summary>
        static int FindClose(string p, int open) {
            int depth = 0;
            bool cls = false;
            for (int i = open; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\') {
                    i++;
                } else if (cls) {
                    if (c == ']') {
                        cls = false;
                    }
                } else if (c == '[') {
                    cls = true;
                    if (i + 1 < p.Length && p[i + 1] == '^') {
                        i++;
                    }
                    if (i + 1 < p.Length && p[i + 1] == ']') {
                        i++;
                    }
                } else if (c == '(') {
                    depth++;
                } else if (c == ')') {
                    depth--;
                    if (depth == 0) {
                        return i;
                    }
                }
            }
            return -1;
        }

        /// <summary>The pattern text with every capturing group made non-capturing.</summary>
        static string NoCapture(string p) {
            StringBuilder b = new StringBuilder();
            bool cls = false;
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\' && i + 1 < p.Length) {
                    b.Append(c).Append(p[i + 1]);
                    i++;
                    continue;
                }
                if (cls) {
                    if (c == ']') {
                        cls = false;
                    }
                } else if (c == '[') {
                    cls = true;
                } else if (c == '(') {
                    if (i + 1 < p.Length && p[i + 1] != '?') {
                        b.Append("(?:");
                        continue;
                    }
                    if (i + 2 < p.Length && p[i + 1] == '?' && p[i + 2] == '<' && i + 3 < p.Length && p[i + 3] != '=' && p[i + 3] != '!') {
                        int gt = p.IndexOf('>', i);
                        if (gt > 0) {
                            b.Append("(?:");
                            i = gt;
                            continue;
                        }
                    }
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>Replaces \g&lt;name&gt; (a call of a named group, recursive in Oniguruma) by the group's text, to a depth of 3.</summary>
        static string InlineCalls(string p) {
            for (int round = 0; round < 4 && p.IndexOf("\\g<", StringComparison.Ordinal) >= 0; round++) {
                StringBuilder b = new StringBuilder();
                int i = 0;
                while (i < p.Length) {
                    if (p[i] == '\\' && i + 2 < p.Length && p[i + 1] == 'g' && p[i + 2] == '<') {
                        int gt = p.IndexOf('>', i);
                        string name = gt > 0 ? p.Substring(i + 3, gt - i - 3) : "";
                        int def = p.IndexOf("(?<" + name + ">", StringComparison.Ordinal);
                        int close = def >= 0 ? FindClose(p, def) : -1;
                        if (round == 3 || close < 0) {
                            b.Append("(?!)");
                        } else {
                            b.Append("(?:").Append(NoCapture(p.Substring(def, close - def + 1))).Append(')');
                        }
                        i = gt > 0 ? gt + 1 : i + 3;
                        continue;
                    }
                    if (p[i] == '\\' && i + 1 < p.Length) {
                        b.Append(p[i]).Append(p[i + 1]);
                        i += 2;
                        continue;
                    }
                    b.Append(p[i]);
                    i++;
                }
                p = b.ToString();
            }
            return p;
        }

        /// <summary>Replaces the absence operator (?~X) by (?:(?!X).)*.</summary>
        static string AbsenceOps(string p) {
            int k;
            while ((k = p.IndexOf("(?~", StringComparison.Ordinal)) >= 0) {
                int close = FindClose(p, k);
                if (close < 0) {
                    break;
                }
                p = p.Substring(0, k) + "(?:(?!" + p.Substring(k + 3, close - k - 3) + ").)*" + p.Substring(close + 1);
            }
            return p;
        }

        /// <summary>Turns named groups into numbered ones (Oniguruma numbers all groups from left to right, .NET numbers the named last).</summary>
        static string Unname(string p) {
            if (p.IndexOf("\\k<", StringComparison.Ordinal) >= 0) {
                return p;
            }
            StringBuilder b = new StringBuilder();
            bool cls = false;
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\' && i + 1 < p.Length) {
                    b.Append(c).Append(p[i + 1]);
                    i++;
                    continue;
                }
                if (cls) {
                    if (c == ']') {
                        cls = false;
                    }
                } else if (c == '[') {
                    cls = true;
                } else if (c == '(' && i + 3 < p.Length && p[i + 1] == '?' && p[i + 2] == '<' && p[i + 3] != '=' && p[i + 3] != '!') {
                    int gt = p.IndexOf('>', i);
                    if (gt > 0) {
                        b.Append('(');
                        i = gt;
                        continue;
                    }
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>
        /// Oniguruma's Unicode spellings in .NET terms: \x{HHHH} (also several code points in one), property names
        /// (\p{Alphabetic}, \p{Cntrl} ...), a bare \p; characters above U+FFFF inside a class are dropped (a .NET class
        /// holds UTF-16 units only), code points above U+FFFF in a class range end at U+FFFF.
        /// </summary>
        static string Unicode(string p) {
            StringBuilder b = new StringBuilder();
            int cls = 0;
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\' && i + 1 < p.Length) {
                    char n = p[i + 1];
                    if (n == 'x' && i + 2 < p.Length && p[i + 2] == '{') {
                        int end = p.IndexOf('}', i + 3);
                        if (end > 0) {
                            string[] cps = p.Substring(i + 3, end - i - 3).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            for (int k = 0; k < cps.Length; k++) {
                                int v;
                                if (!int.TryParse(cps[k], System.Globalization.NumberStyles.HexNumber, null, out v)) {
                                    v = 0xFFFF;
                                }
                                if (v > 0xFFFF && cls == 0) {
                                    string pair = char.ConvertFromUtf32(Math.Min(v, 0x10FFFF));
                                    b.Append("\\u").Append(((int)pair[0]).ToString("X4")).Append("\\u").Append(((int)pair[1]).ToString("X4"));
                                } else {
                                    b.Append("\\u").Append(Math.Min(v, 0xFFFF).ToString("X4"));
                                }
                            }
                            i = end;
                            continue;
                        }
                    }
                    if (n == 'N' && cls == 0) {
                        b.Append("[^\\n]");     // Oniguruma: any character but a line break
                        i++;
                        continue;
                    }
                    if (n == 'R') {
                        b.Append(cls > 0 ? "\\r\\n" : "(?:\\r\\n|\\n|\\r)");
                        i++;
                        continue;
                    }
                    if ((n == 'p' || n == 'P') && (i + 2 >= p.Length || p[i + 2] != '{')) {
                        b.Append(n);            // a bare \p is the letter p
                        i++;
                        continue;
                    }
                    if ((n == 'p' || n == 'P') && p[i + 2] == '{') {
                        int end = p.IndexOf('}', i + 3);
                        if (end > 0) {
                            string name = p.Substring(i + 3, end - i - 3);
                            bool neg = n == 'P';
                            if (name.StartsWith("^")) {
                                neg = !neg;
                                name = name.Substring(1);
                            }
                            string rep;
                            // Oniguruma ignores case, blanks, "_" and "-" in property names
                            switch (name.ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "")) {
                                case "alphabetic": case "alpha": case "letter": rep = "L"; break;
                                case "cntrl": case "control": rep = "Cc"; break;
                                case "surrogate": rep = "Cs"; break;
                                case "number": rep = "N"; break;
                                case "upper": case "uppercase": rep = "Lu"; break;
                                case "lower": case "lowercase": rep = "Ll"; break;
                                case "punct": case "punctuation": rep = "P"; break;
                                case "digit": rep = "Nd"; break;
                                case "space": case "whitespace": rep = "Zs"; break;
                                case "print": case "graph": rep = "C"; neg = !neg; break;
                                case "word": rep = null; b.Append(neg ? "\\W" : "\\w"); break;
                                case "alnum":
                                    rep = null;
                                    if (cls > 0) {
                                        b.Append(neg ? "\\P{L}" : "\\p{L}\\p{N}");   // inside a class a negated union cannot be written
                                    } else {
                                        b.Append(neg ? "[^\\p{L}\\p{N}]" : "[\\p{L}\\p{N}]");
                                    }
                                    break;
                                default: rep = name; break;
                            }
                            if (rep != null) {
                                b.Append(neg ? "\\P{" : "\\p{").Append(rep).Append('}');
                            }
                            i = end;
                            continue;
                        }
                    }
                    b.Append(c).Append(n);
                    i++;
                    continue;
                }
                if (c == '[') {
                    cls++;
                } else if (c == ']' && cls > 0) {
                    cls--;
                }
                if (cls > 0 && char.IsHighSurrogate(c) && i + 1 < p.Length) {
                    // drop an astral character, and the range it starts when it ends at one too
                    i++;
                    if (i + 3 < p.Length && p[i + 1] == '-' && char.IsHighSurrogate(p[i + 2])) {
                        i += 3;
                    }
                    continue;
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>Oniguruma class unions ("[[a-z][^\x00-\x7F]]", "[x[^y]]") as alternations of plain classes.</summary>
        static string Unions(string p) {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\' && i + 1 < p.Length) {
                    b.Append(c).Append(p[i + 1]);
                    i++;
                    continue;
                }
                if (c != '[') {
                    b.Append(c);
                    continue;
                }
                int end = ClassEnd(p, i);
                if (end < 0) {
                    b.Append(p, i, p.Length - i);
                    break;
                }
                string body = p.Substring(i + 1, end - i - 1);
                if (!HasNested(body) || body.StartsWith("^")) {
                    b.Append(p, i, end - i + 1);
                    i = end;
                    continue;
                }
                // split the body into its own characters and the nested classes
                List<string> alts = new List<string>();
                StringBuilder own = new StringBuilder();
                for (int k = 0; k < body.Length; k++) {
                    if (body[k] == '\\' && k + 1 < body.Length) {
                        own.Append(body[k]).Append(body[k + 1]);
                        k++;
                    } else if (body[k] == '[' && !(k + 1 < body.Length && body[k + 1] == ':')) {
                        int e2 = ClassEnd(body, k);
                        if (e2 < 0) {
                            own.Append(body, k, body.Length - k);
                            break;
                        }
                        alts.Add(Unions(body.Substring(k, e2 - k + 1)));
                        k = e2;
                    } else {
                        own.Append(body[k]);
                    }
                }
                b.Append("(?:");
                if (own.Length > 0) {
                    b.Append('[').Append(own).Append(']');
                    if (alts.Count > 0) {
                        b.Append('|');
                    }
                }
                b.Append(string.Join("|", alts)).Append(')');
                i = end;
            }
            return b.ToString();
        }

        /// <summary>True when a class body holds another class (not a POSIX [:name:]).</summary>
        static bool HasNested(string body) {
            for (int k = 0; k < body.Length; k++) {
                if (body[k] == '\\') {
                    k++;
                } else if (body[k] == '[' && !(k + 1 < body.Length && body[k + 1] == ':')) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Index of the ']' that closes the class opened at open (nested classes counted); -1 when none.</summary>
        static int ClassEnd(string p, int open) {
            int depth = 0;
            for (int i = open; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\') {
                    i++;
                } else if (c == '[') {
                    if (i + 1 < p.Length && p[i + 1] == ':') {
                        int e = p.IndexOf(":]", i + 2, StringComparison.Ordinal);
                        if (e > 0) {
                            i = e + 1;
                            continue;
                        }
                    }
                    depth++;
                    if (i + 1 < p.Length && p[i + 1] == '^') {
                        i++;
                    }
                    if (i + 1 < p.Length && p[i + 1] == ']') {
                        i++;            // a ']' right after the opening is a literal
                    }
                } else if (c == ']') {
                    depth--;
                    if (depth == 0) {
                        return i;
                    }
                }
            }
            return -1;
        }

        /// <summary>Converts an Oniguruma pattern to a .NET pattern (POSIX classes, \h, possessive quantifiers, \z).</summary>
        static string Convert(string p) {
            p = p.Replace("[[:^xdigit:]]", "[^0-9a-fA-F]").Replace("[[:^space:]]", "\\S").Replace("[[:^digit:]]", "\\D").Replace("[[:^alpha:]]", "[^a-zA-Z]");
            p = Regex.Replace(p, "\\{(\\d+),0\\}", "{0,$1}");       // Oniguruma reads {n,0} as {0,n}
            p = Unions(Unicode(Unname(AbsenceOps(InlineCalls(p)))));
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\' && i + 1 < p.Length) {
                    char n = p[i + 1];
                    if (n == 'h') {
                        b.Append("[0-9a-fA-F]");
                    } else if (n == 'H') {
                        b.Append("[^0-9a-fA-F]");
                    } else if (n == '_') {
                        b.Append('_');
                    } else if (n == 'z') {
                        b.Append("\\z");
                    } else if (n == 'Z') {
                        b.Append("(?=\\n?\\z)");
                    } else {
                        b.Append(c).Append(n);
                    }
                    i++;
                    continue;
                }
                if (c == '[' && i + 1 < p.Length && p[i + 1] == ':') {
                    int end = p.IndexOf(":]", i + 2, StringComparison.Ordinal);
                    if (end > 0) {
                        string name = p.Substring(i + 2, end - i - 2);
                        string rep = null;
                        switch (name) {
                            case "alpha": rep = "a-zA-Z"; break;
                            case "digit": rep = "0-9"; break;
                            case "alnum": rep = "a-zA-Z0-9"; break;
                            case "upper": rep = "A-Z"; break;
                            case "lower": rep = "a-z"; break;
                            case "space": rep = "\\s"; break;
                            case "xdigit": rep = "0-9a-fA-F"; break;
                            case "word": rep = "\\w"; break;
                            case "punct": rep = "!-/:-@\\[-`{-~"; break;
                        }
                        if (rep != null) {
                            b.Append(rep);
                            i = end + 1;
                            continue;
                        }
                    }
                }
                if (c == '+' && i > 0 && (p[i - 1] == '+' || p[i - 1] == '*' || p[i - 1] == '?' || p[i - 1] == '}') && !(i > 1 && p[i - 2] == '\\')) {
                    continue;       // a possessive quantifier becomes a greedy one
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>
        /// Longest time one pattern may take on one line. Some grammars have patterns that backtrack for ever on odd text
        /// (Oniguruma stops them by a search limit); such a pattern counts as not matching.
        /// </summary>
        static readonly TimeSpan MatchTime = TimeSpan.FromMilliseconds(50);

        /// <summary>
        /// Runs a pattern from pos; a pattern that runs out of time gives no match. found remembers, per pattern, the
        /// position of its last search on this text and what it found: a search from there that found nothing, or
        /// found a match at or after pos, is the answer from pos too (the first match from an earlier position that
        /// lies at or after pos is the first one from pos), so most patterns run once per line instead of once per token. found is null for a pattern with \G.
        /// </summary>
        static Match Find(Regex rx, string text, int pos, Dictionary<Regex, (int From, Match Hit)> found) {
            (int From, Match Hit) last;
            if (found != null && found.TryGetValue(rx, out last) && last.From <= pos && (!last.Hit.Success || last.Hit.Index >= pos)) {
                return last.Hit;
            }
            Match m;
            try {
                m = rx.Match(text, pos);
            } catch (RegexMatchTimeoutException) {
                if (Failures.Count < 1000) {
                    Failures.Add("timeout: " + rx.ToString().Substring(0, Math.Min(rx.ToString().Length, 300)));
                }
                m = Match.Empty;
            }
            if (found != null) {
                found[rx] = (pos, m);
            }
            return m;
        }

        /// <summary>Compiles a pattern; null when .NET cannot read it.</summary>
        static Regex Compile(string src) {
            if (src == null) {
                return null;
            }
            try {
                return new Regex(Convert(src), RegexOptions.CultureInvariant, MatchTime);
            } catch (ArgumentException ex) {
                Failures.Add(ex.Message.Replace("\n", " ").Substring(0, Math.Min(ex.Message.Length, 400)));
                return null;
            }
        }

        /// <summary>Compiles the patterns of a rule once.</summary>
        static void Prepare(TmRule r) {
            if (r.Compiled) {
                return;
            }
            r.Compiled = true;
            r.Match = Compile(r.MatchSrc);
            r.Begin = Compile(r.BeginSrc);
            r.MatchNoG = HasG(r.MatchSrc) ? Compile(NoG(r.MatchSrc)) : r.Match;
            r.BeginNoG = HasG(r.BeginSrc) ? Compile(NoG(r.BeginSrc)) : r.Begin;
        }

        /// <summary>True when a pattern uses \G (the anchor: where the last begin or while match ended).</summary>
        static bool HasG(string src) {
            return src != null && NoG(src) != src;
        }

        /// <summary>
        /// The pattern with every \G replaced by a group that never matches. As in vscode-textmate, \G holds only at
        /// the anchor; .NET would take it as the scan's start position instead.
        /// </summary>
        static string NoG(string src) {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < src.Length; i++) {
                if (src[i] == '\\' && i + 1 < src.Length) {
                    if (src[i + 1] == 'G') {
                        b.Append("(?!)");
                    } else {
                        b.Append(src[i]).Append(src[i + 1]);
                    }
                    i++;
                    continue;
                }
                b.Append(src[i]);
            }
            return b.ToString();
        }

        /// <summary>Resolves a rule's patterns, following includes, into a flat list of match and region rules.</summary>
        static List<TmRule> Flat(TmGrammar g, TmRule r) {
            if (r.Flat != null) {
                return r.Flat;
            }
            List<TmRule> l = new List<TmRule>();
            r.Flat = l;
            AddFlat(r.Owner ?? g, r.Patterns, l, 0);
            return l;
        }

        /// <summary>Adds rules to a list, replacing include rules by what they name.</summary>
        static void AddFlat(TmGrammar g, List<TmRule> src, List<TmRule> into, int depth) {
            if (depth > 16) {
                return;
            }
            for (int i = 0; i < src.Count; i++) {
                TmRule r = src[i];
                if (r.Include != null) {
                    string inc = r.Include;
                    TmGrammar owner = g;
                    TmRule target = null;
                    if (inc == "$self" || inc == "$base") {
                        AddFlat(g, g.Root.Patterns, into, depth + 1);
                        continue;
                    }
                    if (inc.StartsWith("#")) {
                        g.Repository.TryGetValue(inc.Substring(1), out target);
                    } else {
                        int hash = inc.IndexOf('#');
                        string scope = hash >= 0 ? inc.Substring(0, hash) : inc;
                        lock (Lock) {
                            ByScope.TryGetValue(scope, out owner);
                        }
                        if (owner == null && Resolve != null) {
                            owner = Resolve(scope);
                        }
                        if (owner == null) {
                            continue;
                        }
                        if (hash >= 0) {
                            owner.Repository.TryGetValue(inc.Substring(hash + 1), out target);
                        } else {
                            AddFlat(owner, owner.Root.Patterns, into, depth + 1);
                            continue;
                        }
                    }
                    if (target == null) {
                        continue;
                    }
                    if (target.Owner == null) {
                        target.Owner = owner;
                    }
                    if (target.MatchSrc == null && target.BeginSrc == null) {
                        AddFlat(owner, target.Patterns, into, depth + 1);
                    } else {
                        into.Add(target);
                    }
                } else if (r.MatchSrc != null || r.BeginSrc != null) {
                    if (r.Owner == null) {
                        r.Owner = g;
                    }
                    into.Add(r);
                } else {
                    AddFlat(g, r.Patterns, into, depth + 1);
                }
            }
        }

        /// <summary>The editor colour for a scope name, -1 when the scope has none.</summary>
        static int AttrOf(string scope, Theme t) {
            if (scope == null) {
                return -1;
            }
            int kind;
            if (!ScopeKinds.TryGetValue(scope, out kind)) {
                kind = KindOf(scope);
                ScopeKinds[scope] = kind;
            }
            switch (kind) {
                case 1: return t.EditComment;
                case 2: return t.EditString;
                case 3: return t.EditNumber;
                case 4: return t.EditKeyword;
                case 5: return t.EditDirective;
                case 6: return t.EditRegister;
                case 7: return t.EditError;
                default: return -1;
            }
        }

        /// <summary>The colour kind of each scope name seen (AttrOf); scope names come from the grammars, so the table stays small.</summary>
        static readonly Dictionary<string, int> ScopeKinds = new Dictionary<string, int>();

        /// <summary>
        /// The colour kind of a scope name (0 none, 1 comment, 2 string, 3 number or constant, 4 keyword, 5 name or
        /// directive, 6 register, 7 error); of several space-separated scopes the last one with a kind wins.
        /// </summary>
        static int KindOf(string scope) {
            string[] parts = scope.Split(' ');
            int res = 0;
            for (int i = 0; i < parts.Length; i++) {
                string s = parts[i];
                if (Starts(s, "comment")) {
                    res = 1;
                } else if (Starts(s, "string") || Starts(s, "constant.character")) {
                    res = 2;
                } else if (Starts(s, "constant.numeric") || Starts(s, "constant.language") || Starts(s, "keyword.other.unit")) {
                    res = 3;
                } else if (Starts(s, "keyword") || Starts(s, "storage")) {
                    res = 4;
                } else if (Starts(s, "entity.name") || Starts(s, "support") || Starts(s, "meta.preprocessor") || Starts(s, "punctuation.definition.directive")) {
                    res = 5;
                } else if (Starts(s, "variable.language") || Starts(s, "variable.parameter")) {
                    res = 6;
                } else if (Starts(s, "invalid")) {
                    res = 7;
                } else if (Starts(s, "constant")) {
                    res = 3;
                }
            }
            return res;
        }

        /// <summary>Ordinal StartsWith (the culture-aware one is slow and wrong for scope names).</summary>
        static bool Starts(string s, string head) {
            return s.StartsWith(head, StringComparison.Ordinal);
        }

        /// <summary>Fills a range of attrs with a colour when it has one.</summary>
        static void Paint(byte[] a, int from, int to, int attr, int len) {
            if (attr < 0) {
                return;
            }
            for (int i = from; i < to && i < len; i++) {
                a[i] = (byte)attr;
            }
        }

        /// <summary>
        /// Most regions open at once; more (text that opens but never closes them) would make every line a new, longer
        /// interned stack and the memory grow with the square of the lines.
        /// </summary>
        const int MaxOpenRegions = 32;

        /// <summary>Interns the stack of open regions as a number for the line state.</summary>
        static int StackId(TmGrammar g, List<TmFrame> st) {
            StringBuilder k = new StringBuilder();
            for (int i = 0; i < st.Count; i++) {
                k.Append(st[i].Key).Append('\u0001');
            }
            string key = k.ToString();
            int id;
            if (!g.StackIds.TryGetValue(key, out id)) {
                id = g.Stacks.Count;
                g.Stacks.Add(new List<TmFrame>(st));
                g.StackIds[key] = id;
            }
            return id;
        }

        /// <summary>Replaces \1..\9 in an end pattern by the escaped text of the begin match's groups.</summary>
        static string FillBackrefs(string end, Match m) {
            if (end.IndexOf('\\') < 0) {
                return end;
            }
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < end.Length; i++) {
                if (end[i] == '\\' && i + 1 < end.Length && char.IsDigit(end[i + 1])) {
                    int gi = end[i + 1] - '0';
                    b.Append(gi < m.Groups.Count ? Regex.Escape(m.Groups[gi].Value) : "");
                    i++;
                } else if (end[i] == '\\' && i + 1 < end.Length) {
                    b.Append(end[i]).Append(end[i + 1]);
                    i++;
                } else {
                    b.Append(end[i]);
                }
            }
            return b.ToString();
        }

        /// <summary>Colours one line; state is the interned stack of open regions from the lines above (0: none).</summary>
        public static void Line(TmGrammar g, string s, byte[] attrs, Theme t, ref int state) {
            lock (Lock) {
                LineLocked(g, s, attrs, t, ref state);
            }
        }

        /// <summary>The work of Line.</summary>
        static void LineLocked(TmGrammar g, string s, byte[] attrs, Theme t, ref int state) {
            int len = s.Length;
            string text = s + "\n";
            for (int i = 0; i < len && i < attrs.Length; i++) {
                attrs[i] = t.EditText;          // text no rule matches keeps the editor's text colour
            }
            List<TmFrame> st = new List<TmFrame>();
            if (state > 0 && state < g.Stacks.Count) {
                st.AddRange(g.Stacks[state]);
            }
            int pos = 0;
            Dictionary<Regex, (int From, Match Hit)> found = new Dictionary<Regex, (int From, Match Hit)>();
            int anchor = st.Count > 0 && st[st.Count - 1].CapturedEol ? 0 : -1;
            // begin/while regions that no longer hold end here; each while match moves the position and the anchor on
            for (int i = 0; i < st.Count; i++) {
                if (st[i].IsWhile) {
                    Regex w = anchor == pos ? st[i].End : st[i].EndNoG;
                    Match wm = w == null ? null : Find(w, text, pos, null);
                    if (wm == null || !wm.Success) {
                        st.RemoveRange(i, st.Count - i);
                        break;
                    }
                    Paint(attrs, pos, Math.Min(wm.Index + wm.Length, len), st[i].ContentAttr, len);
                    pos = Math.Max(pos, wm.Index + wm.Length);
                    anchor = pos;
                }
            }
            Tokenize(g, text, pos, len, st, attrs, t, 0, anchor, found);
            state = st.Count == 0 ? 0 : StackId(g, st);
        }

        /// <summary>Scans text from pos to paintLen with the stack of open regions, colouring attrs; depth counts nested capture scans.</summary>
        static void Tokenize(TmGrammar g, string text, int pos, int len, List<TmFrame> st, byte[] attrs, Theme t, int depth, int anchor, Dictionary<Regex, (int From, Match Hit)> found) {
            int guard = 0;
            while (pos <= len && guard++ < 4 * (len + 8)) {
                TmFrame top = st.Count > 0 ? st[st.Count - 1] : null;
                TmRule scopeRule = top != null ? top.Rule : g.Root;
                int baseAttr = top != null ? top.ContentAttr : -1;
                // the earliest match among the end pattern and the rules of the region
                Match best = null;
                TmRule bestRule = null;
                bool bestIsEnd = false;
                Regex end = top == null || top.IsWhile ? null : (anchor == pos ? top.End : top.EndNoG);
                // a pattern with \G depends on where its search starts: it cannot take an earlier search's answer
                Dictionary<Regex, (int From, Match Hit)> endFound = end != null && top.End == top.EndNoG ? found : null;
                if (end != null && !top.Rule.ApplyEndLast) {
                    Match em = Find(end, text, pos, endFound);
                    if (em.Success) {
                        best = em;
                        bestIsEnd = true;
                    }
                }
                List<TmRule> flat = Flat(g, scopeRule);
                // a match right at pos cannot be beaten (a later rule needs an earlier match): the rest need not run
                for (int i = 0; i < flat.Count && (best == null || best.Index > pos); i++) {
                    TmRule r = flat[i];
                    Prepare(r);
                    Regex rx = r.IsRegion ? (anchor == pos ? r.Begin : r.BeginNoG) : (anchor == pos ? r.Match : r.MatchNoG);
                    if (rx == null) {
                        continue;
                    }
                    bool withG = r.IsRegion ? r.Begin != r.BeginNoG : r.Match != r.MatchNoG;
                    Match m = Find(rx, text, pos, withG ? null : found);
                    if (m.Success && (best == null || m.Index < best.Index)) {
                        best = m;
                        bestRule = r;
                        bestIsEnd = false;
                    }
                }
                if (end != null && top.Rule.ApplyEndLast) {
                    Match em = Find(end, text, pos, endFound);
                    if (em.Success && (best == null || em.Index < best.Index)) {
                        best = em;
                        bestRule = null;
                        bestIsEnd = true;
                    }
                }
                if (best == null) {
                    Paint(attrs, pos, len, baseAttr, len);
                    break;
                }
                int depthBefore = st.Count;
                int ms = best.Index;
                int me = best.Index + best.Length;
                Paint(attrs, pos, Math.Min(ms, len), baseAttr, len);
                if (bestIsEnd) {
                    Paint(attrs, ms, Math.Min(me, len), top.NameAttr >= 0 ? top.NameAttr : baseAttr, len);
                    PaintCaptures(top.Rule.Owner ?? g, text, attrs, best, top.Rule.EndCaptures, t, len, depth);
                    st.RemoveAt(st.Count - 1);
                    anchor = top.Anchor;
                } else if (bestRule.IsRegion) {
                    int parentAttr = baseAttr;
                    TmFrame f = new TmFrame();
                    f.Rule = bestRule;
                    f.NameAttr = AttrOf(bestRule.Name, t);
                    int ca = AttrOf(bestRule.ContentName, t);
                    f.ContentAttr = ca >= 0 ? ca : (f.NameAttr >= 0 ? f.NameAttr : parentAttr);
                    f.IsWhile = bestRule.WhileSrc != null;
                    string filled = FillBackrefs(bestRule.WhileSrc ?? bestRule.EndSrc ?? "$^", best);
                    f.End = Compile(filled);
                    f.EndNoG = HasG(filled) ? Compile(NoG(filled)) : f.End;
                    f.CapturedEol = me >= text.Length;
                    f.Anchor = anchor;
                    anchor = me;
                    f.Key = RuleKey(g, bestRule) + "|" + (bestRule.EndSrc ?? bestRule.WhileSrc ?? "") + "|" + filled + (f.CapturedEol ? "|eol" : "");
                    Paint(attrs, ms, Math.Min(me, len), f.NameAttr >= 0 ? f.NameAttr : parentAttr, len);
                    PaintCaptures(bestRule.Owner ?? g, text, attrs, best, bestRule.BeginCaptures, t, len, depth);
                    if (st.Count >= MaxOpenRegions) {
                        st.RemoveAt(0);         // text that never closes its regions: the outermost one is forgotten
                    }
                    st.Add(f);
                } else {
                    int a = AttrOf(bestRule.Name, t);
                    Paint(attrs, ms, Math.Min(me, len), a >= 0 ? a : baseAttr, len);
                    NoteSymbol(bestRule.Name, text, ms, Math.Min(me, len));
                    PaintCaptures(bestRule.Owner ?? g, text, attrs, best, bestRule.Captures, t, len, depth);
                }
                // an empty match that leaves the stack as it was must move on, or the line would loop for ever
                if (me > pos || st.Count != depthBefore) {
                    pos = me;
                } else {
                    pos = me + 1;
                }
            }
        }

        /// <summary>Paints the captured groups of a match with their scopes, and scans them with their own patterns.</summary>
        static void PaintCaptures(TmGrammar g, string text, byte[] attrs, Match m, Dictionary<int, TmCap> caps, Theme t, int len, int depth) {
            if (caps.Count == 0) {
                return;
            }
            List<int> keys = new List<int>(caps.Keys);
            keys.Sort();
            for (int i = 0; i < keys.Count; i++) {
                int gi = keys[i];
                if (gi >= m.Groups.Count) {
                    continue;
                }
                Group gr = m.Groups[gi];
                if (!gr.Success || gr.Length == 0) {
                    continue;
                }
                TmCap cap = caps[gi];
                int a = AttrOf(cap.Name, t);
                Paint(attrs, gr.Index, gr.Index + gr.Length, a, len);
                NoteSymbol(cap.Name, text, gr.Index, Math.Min(gr.Index + gr.Length, len));
                if (cap.Pseudo != null && depth < 4) {
                    List<TmFrame> sub = new List<TmFrame>();
                    TmFrame f = new TmFrame();
                    if (cap.Pseudo.Owner == null) {
                        cap.Pseudo.Owner = g;       // g is the grammar of the rule whose captures these are
                    }
                    f.Rule = cap.Pseudo;
                    f.NameAttr = a;
                    f.ContentAttr = a;
                    sub.Add(f);
                    int limit = gr.Index + gr.Length;
                    Tokenize(g, text.Substring(0, limit), gr.Index, limit, sub, attrs, t, depth + 1, -1, new Dictionary<Regex, (int From, Match Hit)>());
                }
            }
        }

        /// <summary>A short identity of a rule for the interned stack key (its position in the grammar's flat lists is not stable).</summary>
        static string RuleKey(TmGrammar g, TmRule r) {
            return (r.Name ?? "") + "/" + (r.ContentName ?? "") + "/" + (r.BeginSrc ?? "");
        }
    }
}
