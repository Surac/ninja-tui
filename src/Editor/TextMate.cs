// TextMate grammars (JSON) as data-driven syntax colouring: a grammar file is a language, no C# painter needed.
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>One rule of a grammar: a match, a begin/end (or begin/while) region, or a list of patterns.</summary>
    sealed class TmRule {
        /// <summary>Scope of the whole match or region</summary>
        public string Name;
        /// <summary>Scope of the text between begin and end</summary>
        public string ContentName;
        public string MatchSrc;
        public string BeginSrc;
        public string EndSrc;
        public string WhileSrc;
        /// <summary>The match (or begin) pattern, compiled on first use</summary>
        public TmRx Pat;
        /// <summary>Pat with \G made to fail: used where the scan is not at the anchor (Pat itself when it has no \G)</summary>
        public TmRx PatNoG;
        public bool Compiled;
        public bool ApplyEndLast;
        /// <summary>The grammar the rule comes from: its "#name" includes look in that repository (null: not known yet)</summary>
        public TmGrammar Owner;
        public string Include;
        /// <summary>No captures, shared by all rules without (never written)</summary>
        public static readonly TmCaps NoCaptures = new TmCaps();
        /// <summary>No patterns, shared by all rules without (never written)</summary>
        public static readonly List<TmRule> NoPatterns = new List<TmRule>();
        public TmCaps Captures = NoCaptures;
        public TmCaps BeginCaptures = NoCaptures;
        public TmCaps EndCaptures = NoCaptures;
        public List<TmRule> Patterns = NoPatterns;
        /// <summary>Number of the rule's identity in the stack keys (0: not numbered yet)</summary>
        public int Key;
        /// <summary>Patterns with every include resolved</summary>
        public List<TmRule> Flat;
        public bool IsRegion { get { return BeginSrc != null; } }
    }

    /// <summary>A compiled pattern, where the scan knows it can match, and its last search on the current text.</summary>
    sealed class TmRx {
        public Regex Rx;
        /// <summary>Characters a match can start with (FirstExcept: the ASCII ones it cannot); null: any</summary>
        public SearchValues<char> First;
        public bool FirstExcept;
        /// <summary>Every match has one of these at or after its start; null: no such characters</summary>
        public SearchValues<char> Need;
        /// <summary>Matches only at the start of the text</summary>
        public bool Bol;
        /// <summary>Uses \G: its result depends on where the search starts, so it is never taken from an earlier search</summary>
        public bool WithG;
        /// <summary>Starts with \A: matches on the first line of a document only</summary>
        public bool FirstLineOnly;
        /// <summary>Names a character beyond U+FFFF, so it searches the line as it is (see TextMate.Stand)</summary>
        public bool Astral;
        /// <summary>The last search: on which text (TextMate's stamp), from where, and the match found (Index -1: none)</summary>
        public int Stamp;
        public int From;
        public int Index;
        public int Length;
        /// <summary>The pattern as compiled into Rx, and how often it has been run (see TextMate.Hot)</summary>
        public string Source;
        public int Runs;
    }

    /// <summary>A capture group of a rule: its scope and, optionally, patterns that colour the captured text.</summary>
    sealed class TmCap {
        public string Name;
        public List<TmRule> Patterns = TmRule.NoPatterns;
        /// <summary>A rule that holds Patterns, to scan the captured text with</summary>
        public TmRule Pseudo;
    }

    /// <summary>The captures of a rule in the order of their group numbers.</summary>
    sealed class TmCaps : List<KeyValuePair<int, TmCap>> {
    }

    /// <summary>An open begin/end region on the stack of a line.</summary>
    sealed class TmFrame {
        public TmRule Rule;
        /// <summary>The end (or while) pattern with the begin captures filled in</summary>
        public TmRx End;
        /// <summary>End with \G made to fail</summary>
        public TmRx EndNoG;
        public bool IsWhile;
        /// <summary>The begin match took the whole rest of its line: \G holds at the start of the next line</summary>
        public bool CapturedEol;
        /// <summary>The anchor before the region began, back in force when it ends on the same line</summary>
        public int Anchor;
        /// <summary>Colour of the region (-1: inherited)</summary>
        public int NameAttr;
        /// <summary>Colour around the region: what its end match has when the region has no colour of its own</summary>
        public int OuterAttr;
        /// <summary>Colour of the text inside</summary>
        public int ContentAttr;
        public string Key;
        /// <summary>The search stamp of the line that opened the region, and where on it</summary>
        public int EnterStamp;
        public int Enter;
    }

    /// <summary>A loaded grammar: scope name, file types and the rules.</summary>
    public sealed class TmGrammar {
        /// <summary>The grammar's name.</summary>
        public string Name { get; set; }
        /// <summary>The grammar's root scope ("source.c").</summary>
        public string ScopeName { get; set; }
        /// <summary>File extensions the grammar is for.</summary>
        public string[] FileTypes { get; set; } = new string[0];
        /// <summary>Non-standard key "ninjaPairs": characters typing closes, opening and closing in turn</summary>
        public string Pairs { get; set; }
        /// <summary>Non-standard key "lineComment": what Ctrl+/ inserts</summary>
        public string LineComment { get; set; }
        /// <summary>Set for a private grammar: loads the private copy of an included grammar; null: the shared grammars</summary>
        internal Func<string, TmGrammar> Load;
        internal TmRule Root = new TmRule();
        /// <summary>The rules outside every region when the grammar has injections: Root's, then the injected; else null</summary>
        internal TmRule Top;
        internal Dictionary<string, TmRule> Repository = new Dictionary<string, TmRule>(StringComparer.Ordinal);
        internal List<List<TmFrame>> Stacks = new List<List<TmFrame>>();
        internal Dictionary<string, int> StackIds = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Compiled end and while patterns by their text (begin captures filled in): End, then EndNoG</summary>
        internal Dictionary<string, TmRx[]> Ends = new Dictionary<string, TmRx[]>(StringComparer.Ordinal);
    }

    /// <summary>Loads grammars and colours lines with them.</summary>
    public static class TextMate {
        static readonly Dictionary<string, TmGrammar> ByScope = new Dictionary<string, TmGrammar>(StringComparer.Ordinal);
        static readonly object Lock = new object();
        [ThreadStatic] static List<SourceSymbol> _symbols;      // set while Symbols scans: the entity.name tokens go here
        [ThreadStatic] static int _symbolLine;
        /// <summary>Patterns .NET could not compile (for tests and diagnostics)</summary>
        public static readonly List<string> Failures = new List<string>();

        /// <summary>Loads a grammar from JSON text; throws on malformed JSON.</summary>
        public static TmGrammar Parse(string json) {
            TmGrammar g = new TmGrammar();
            JsonDocumentOptions o = new JsonDocumentOptions();
            o.CommentHandling = JsonCommentHandling.Skip;
            o.AllowTrailingCommas = true;
            try {
                ReadGrammar(g, json, o);
            } catch (InvalidOperationException ex) {                // JSON of another shape than a grammar
                throw new FormatException("not a TextMate grammar: " + ex.Message, ex);
            }
            g.Stacks.Add(new List<TmFrame>());
            g.StackIds[""] = 0;
            return g;
        }

        /// <summary>Reads the parts of a grammar's JSON into g.</summary>
        static void ReadGrammar(TmGrammar g, string json, JsonDocumentOptions o) {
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
                JsonElement injections;
                if (r.TryGetProperty("injections", out injections) && injections.ValueKind == JsonValueKind.Object) {
                    ReadInjections(g, injections);
                }
            }
        }

        /// <summary>
        /// Takes the injections of low priority ("R:...", as HTML's lone '&lt;'): they join the rules outside every region,
        /// where the grammar's own come first. Regions do not take them.
        /// </summary>
        static void ReadInjections(TmGrammar g, JsonElement injections) {
            foreach (JsonProperty p in injections.EnumerateObject()) {
                if (!p.Name.StartsWith("R:", StringComparison.Ordinal)) {
                    continue;
                }
                if (g.Top == null) {
                    TmRule self = new TmRule();
                    self.Include = "$self";
                    g.Top = new TmRule();
                    g.Top.Patterns = new List<TmRule>();
                    g.Top.Patterns.Add(self);
                    g.Top.Owner = g;
                }
                g.Top.Patterns.Add(Rule(p.Value));
            }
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
            if (!FileSystem.Of(dir).FolderExists(dir)) {
                return 0;
            }
            string[] files = FileSystem.Of(dir).Files(dir, "*.tmLanguage.json").ToArray();
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length; i++) {
                try {
                    TmGrammar g = Parse(TextStore.Current.ReadText(files[i]));
                    Register(g);
                    string stem = Path.GetFileName(files[i]);
                    stem = stem.Substring(0, stem.Length - ".tmLanguage.json".Length);
                    StringBuilder ext = new StringBuilder();
                    for (int k = 0; k < g.FileTypes.Length; k++) {
                        ext.Append(g.FileTypes[k].StartsWith(".") ? "" : ".").Append(g.FileTypes[k].ToLowerInvariant()).Append(' ');
                    }
                    TmGrammar gram = g;
                    SourceKind kind = new SourceKind(stem + " " + (g.Name ?? "").ToLowerInvariant(), Lang.Plain, ext.ToString().Trim(),
                        delegate(string s, byte[] a, Theme t, ref int st) { Line(gram, s, a, t, ref st); }, true);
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

        /// <summary>
        /// The keywords of a grammar: the plain words of the match patterns whose scope is a keyword, storage type or
        /// modifier, language constant or variable, or support type, and of short match, begin and end patterns whose captures
        /// have such a scope (a pattern "\b(if|else|while)\b" gives if, else, while), sorted.
        /// </summary>
        public static List<string> Keywords(TmGrammar g) {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> words = new List<string>();
            HashSet<TmRule> done = new HashSet<TmRule>();
            List<TmRule> todo = new List<TmRule>();
            todo.Add(g.Root);
            foreach (KeyValuePair<string, TmRule> kv in g.Repository) {
                todo.Add(kv.Value);
            }
            while (todo.Count > 0) {
                TmRule r = todo[todo.Count - 1];
                todo.RemoveAt(todo.Count - 1);
                if (r == null || !done.Add(r)) {
                    continue;
                }
                todo.AddRange(r.Patterns);
                string pat = r.MatchSrc ?? r.BeginSrc;
                int limit = 100;                                        // a short pattern holds the keyword
                if (pat != null) {
                    string plain = Regex.Replace(pat, "\\(\\?<\\d+>", "(");     // numbered groups read like plain ones
                    if (plain != pat) {
                        limit = 130;                                    // numbered groups stand once per quote variant
                        pat = plain;
                    }
                }
                if (pat != null && (KeywordScope(r.Name) && r.MatchSrc != null || pat.Length <= limit && (KeywordCapture(r.Captures) || KeywordCapture(r.BeginCaptures)))) {
                    PlainWords(pat, words, seen);
                }
                if (r.EndSrc != null && r.EndSrc.Length <= 100 && KeywordCapture(r.EndCaptures)) {
                    PlainWords(r.EndSrc, words, seen);
                }
            }
            words.Sort(StringComparer.Ordinal);
            return words;
        }

        /// <summary>True when one of the captures has a keyword scope (a short pattern then holds the keyword: "\b(if)\b\s*(?=\()").</summary>
        static bool KeywordCapture(TmCaps caps) {
            foreach (KeyValuePair<int, TmCap> c in caps) {
                if (KeywordScope(c.Value.Name)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True for a scope whose matches are words of the language (keyword, storage, constant.language ...).</summary>
        static bool KeywordScope(string scope) {
            if (scope == null || scope.Contains("doc", StringComparison.Ordinal) || scope.Contains("doxygen", StringComparison.Ordinal) || scope.Contains("comment", StringComparison.Ordinal)) {
                return false;                           // tags of documentation comments (@param, \brief) are no words of the language
            }
            string[] p = { "keyword.control", "keyword.other", "keyword.operator.new", "keyword.operator.expression", "keyword.operator.word",
                           "keyword.operator.logical.python", "storage.type", "storage.modifier", "constant.language", "variable.language", "support.type.primitive",
                           "support.type.builtin", "support.function.builtin", "keyword.declaration", "keyword.function", "keyword.type" };
            for (int i = 0; i < p.Length; i++) {
                if (scope.StartsWith(p[i], StringComparison.Ordinal) || scope.Contains(" " + p[i], StringComparison.Ordinal)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Adds the words of the plain alternatives of a pattern ("if|else|while" in a group) to words.</summary>
        static void PlainWords(string pat, List<string> words, HashSet<string> seen) {
            // every run of letters between |, ( and ) that is a whole alternative: no regex characters next to it
            int i = 0;
            while (i < pat.Length) {
                char c = pat[i];
                if (!(char.IsLetter(c) || c == '_')) {
                    i++;
                    continue;
                }
                int j = i;
                while (j < pat.Length && (char.IsLetterOrDigit(pat[j]) || pat[j] == '_' || pat[j] == '-' && j + 1 < pat.Length && char.IsLetter(pat[j + 1]))) {
                    j++;
                }
                bool before = i == 0 || pat[i - 1] == '|' || pat[i - 1] == '(' || (i >= 2 && pat[i - 2] == '\\' && pat[i - 1] == 'b') || (i >= 3 && pat[i - 3] == '(' && pat[i - 2] == '?' && pat[i - 1] == ':');
                bool after = j == pat.Length || pat[j] == '|' || pat[j] == ')' || (j + 1 < pat.Length && pat[j] == '\\' && pat[j + 1] == 'b');
                if (!before && i >= 1 && pat[i - 1] == ')') {
                    int open = pat.LastIndexOf("(?<", i - 1, StringComparison.Ordinal);   // a lookbehind right before: (?<!\w)if
                    before = open >= 0 && pat.IndexOf(')', open) == i - 1 && (pat[open + 3] == '!' || pat[open + 3] == '=');
                }
                if (!after && j + 2 < pat.Length && pat[j] == '(' && pat[j + 1] == '?' && (pat[j + 2] == '!' || pat[j + 2] == '=')) {
                    after = true;                       // a lookahead right after: if(?!\w)
                }
                if (i >= 1 && pat[i - 1] == '\\') {
                    before = false;                     // \s, \w, \b ... are no words
                }
                if (before && after && j - i >= 2 && j - i <= 30) {
                    string w = pat.Substring(i, j - i);
                    if (seen.Add(w)) {
                        words.Add(w);
                    }
                }
                i = j;
            }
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
                    s.Name = (_asIs ?? text).Substring(from, to - from).Trim();
                    s.Kind = seg.Length > 2 ? seg[2] : "";
                    // lines are scanned in order, so only the symbols at the end of the list can lie on this line
                    bool known = false;
                    for (int k = _symbols.Count - 1; k >= 0 && !known && _symbols[k].Line == s.Line; k--) {
                        known = _symbols[k].Col == s.Col;
                    }
                    if (s.Name.Length > 0 && !known) {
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
                if (r.Pat != null) {
                    Ready(r.Pat);
                }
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

        /// <summary>One copy of a string for all rules and all copies of a grammar; scope names and patterns repeat a lot.</summary>
        static string Shared(string s) {
            return s == null ? null : string.Intern(s);
        }

        /// <summary>Reads a captures object: group number to scope name and patterns.</summary>
        static TmCaps ReadCaptures(JsonElement e, string key) {
            JsonElement c;
            if (!e.TryGetProperty(key, out c) || c.ValueKind != JsonValueKind.Object) {
                return TmRule.NoCaptures;
            }
            TmCaps into = new TmCaps();
            foreach (JsonProperty p in c.EnumerateObject()) {
                int idx;
                if (int.TryParse(p.Name, out idx)) {
                    TmCap cap = new TmCap();
                    cap.Name = Shared(Str(p.Value, "name"));
                    JsonElement pats;
                    if (p.Value.TryGetProperty("patterns", out pats) && pats.ValueKind == JsonValueKind.Array) {
                        cap.Patterns = new List<TmRule>();
                        foreach (JsonElement pe in pats.EnumerateArray()) {
                            cap.Patterns.Add(Rule(pe));
                        }
                        cap.Pseudo = new TmRule();
                        cap.Pseudo.Patterns = cap.Patterns;
                    }
                    if (cap.Name != null || cap.Patterns.Count > 0) {
                        into.Add(new KeyValuePair<int, TmCap>(idx, cap));
                    }
                }
            }
            if (into.Count == 0) {
                return TmRule.NoCaptures;
            }
            into.Sort(delegate(KeyValuePair<int, TmCap> a, KeyValuePair<int, TmCap> b) { return a.Key.CompareTo(b.Key); });
            into.TrimExcess();
            return into;
        }

        /// <summary>Builds a rule from its JSON object.</summary>
        static TmRule Rule(JsonElement e) {
            TmRule r = new TmRule();
            r.Name = Shared(Str(e, "name"));
            r.ContentName = Shared(Str(e, "contentName"));
            r.MatchSrc = Shared(Str(e, "match"));
            r.BeginSrc = Shared(Str(e, "begin"));
            r.EndSrc = Shared(Str(e, "end"));
            r.WhileSrc = Shared(Str(e, "while"));
            r.Include = Shared(Str(e, "include"));
            if (r.MatchSrc != null && r.MatchSrc.Length == 0) {
                r.MatchSrc = null;          // an empty "match" or "begin" is no pattern, as in VS Code
            }
            if (r.BeginSrc != null && r.BeginSrc.Length == 0) {
                r.BeginSrc = null;
            }
            JsonElement v;
            if (e.TryGetProperty("applyEndPatternLast", out v) && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() == 1))) {
                r.ApplyEndLast = true;
            }
            r.Captures = ReadCaptures(e, "captures");
            r.BeginCaptures = ReadCaptures(e, "beginCaptures");
            r.EndCaptures = ReadCaptures(e, "endCaptures");
            if (r.BeginSrc != null) {
                if (r.BeginCaptures.Count == 0) {
                    r.BeginCaptures = r.Captures;
                }
                if (r.EndCaptures.Count == 0) {
                    r.EndCaptures = r.Captures;
                }
            }
            if (e.TryGetProperty("patterns", out v) && v.ValueKind == JsonValueKind.Array) {
                r.Patterns = new List<TmRule>(v.GetArrayLength());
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

        /// <summary>Index of the '(' of the capturing group with this number; -1 when there is none.</summary>
        static int GroupStart(string p, int number) {
            bool cls = false;
            int count = 0;
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\') {
                    i++;
                } else if (cls) {
                    cls = c != ']';
                } else if (c == '[') {
                    cls = true;
                } else if (c == '(' && i + 1 < p.Length) {
                    bool named = p[i + 1] == '?' && i + 3 < p.Length && p[i + 2] == '<' && p[i + 3] != '=' && p[i + 3] != '!';
                    if (p[i + 1] != '?' || named) {
                        count++;
                        if (count == number) {
                            return i;
                        }
                    }
                }
            }
            return -1;
        }

        /// <summary>Replaces \g&lt;name&gt; or \g&lt;number&gt; (a call of a group, recursive in Oniguruma) by the group's text, to a depth of 3.</summary>
        static string InlineCalls(string p) {
            for (int round = 0; round < 4 && p.IndexOf("\\g<", StringComparison.Ordinal) >= 0; round++) {
                StringBuilder b = new StringBuilder();
                int i = 0;
                while (i < p.Length) {
                    if (p[i] == '\\' && i + 2 < p.Length && p[i + 1] == 'g' && p[i + 2] == '<') {
                        int gt = p.IndexOf('>', i);
                        string name = gt > 0 ? p.Substring(i + 3, gt - i - 3) : "";
                        int def = p.IndexOf("(?<" + name + ">", StringComparison.Ordinal);
                        int number;
                        if (def < 0 && int.TryParse(name, out number)) {
                            def = GroupStart(p, number);
                        }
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
                } else if (c == '(' && i + 3 < p.Length && p[i + 1] == '?' && p[i + 2] == '<' && p[i + 3] != '=' && p[i + 3] != '!' && !char.IsAsciiDigit(p[i + 3])) {   // (?<2>...) keeps its number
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
                                case "blank":
                                    rep = null;
                                    if (cls > 0) {
                                        b.Append(neg ? "\\S" : "\\t\\p{Zs}");
                                    } else {
                                        b.Append(neg ? "[^\\t\\p{Zs}]" : "[\\t\\p{Zs}]");
                                    }
                                    break;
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

        /// <summary>Oniguruma class unions ("[[a-z][^\x00-\x7F]]", "[x[^y]]") as alternations of plain classes, intersections ("[a&amp;&amp;[^b]]") as subtractions.</summary>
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
                int and = TopAnd(body);
                if (and >= 0) {
                    b.Append(Intersection(body.Substring(0, and), body.Substring(and + 2)));
                    i = end;
                    continue;
                }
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

        /// <summary>Index of the "&amp;&amp;" of a class body outside its nested classes; -1 when none.</summary>
        static int TopAnd(string body) {
            for (int k = 0; k + 1 < body.Length; k++) {
                if (body[k] == '\\') {
                    k++;
                } else if (body[k] == '[') {
                    int e = ClassEnd(body, k);
                    if (e < 0) {
                        return -1;
                    }
                    k = e;
                } else if (body[k] == '&' && body[k + 1] == '&') {
                    return k;
                }
            }
            return -1;
        }

        /// <summary>The intersection of two class operands as a .NET subtraction: A and B is A without (not B).</summary>
        static string Intersection(string left, string right) {
            bool notLeft;
            bool notRight;
            string a = Operand(left, out notLeft);
            string c = Operand(right, out notRight);
            if (notLeft && !notRight) {
                return "[" + c + "-[" + a + "]]";         // (not A) and B is B without A
            }
            return "[" + (notLeft ? "^" : "") + a + "-[" + (notRight ? "" : "^") + c + "]]";
        }

        /// <summary>The characters of one side of an intersection: the body of a lone nested class, or the text itself.</summary>
        static string Operand(string text, out bool negated) {
            negated = false;
            if (text.Length >= 2 && text[0] == '[' && ClassEnd(text, 0) == text.Length - 1) {
                text = text.Substring(1, text.Length - 2);
                if (text.StartsWith("^")) {
                    negated = true;
                    text = text.Substring(1);
                }
            }
            if (text.StartsWith("]")) {
                text = "\\" + text;
            }
            return text;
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
            p = p.Replace("[[:^xdigit:]]", "[^0-9a-fA-F]").Replace("[[:^space:]]", "\\S").Replace("[[:^digit:]]", "\\D").Replace("[[:^alpha:]]", "[^\\p{L}\\p{Nl}]");
            p = Regex.Replace(p, "\\{,(\\d+)\\}", "{0,$1}");           // {,n} is {0,n}; .NET would read the text "{,n}"
            p = Regex.Replace(p, "\\{(\\d+),0\\}", "{0,$1}");       // Oniguruma reads {n,0} as {0,n}
            p = Regex.Replace(p, "\\{(\\d+),(\\d+)\\}", delegate(Match q) {     // and {n,m} with n > m as {m,n}
                int lo = int.Parse(q.Groups[1].Value);
                int hi = int.Parse(q.Groups[2].Value);
                return lo > hi ? "{" + hi + "," + lo + "}" : q.Value;
            });
            p = Unions(Unicode(Unname(AbsenceOps(InlineCalls(p)))));
            StringBuilder b = new StringBuilder();
            int classEnd = -1;          // the ']' of the class at work
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '[' && i > classEnd) {
                    classEnd = ClassEnd(p, i);
                }
                if (c == '\\' && i + 1 < p.Length) {
                    char n = p[i + 1];
                    if (n == '-' && i < classEnd && i + 3 < p.Length && p[i + 2] == '-' && p[i + 3] != ']') {
                        b.Append("\\x2D");       // .NET reads "\--z" as two characters, not as a range
                    } else if (n == 'h') {
                        b.Append(i < classEnd ? "0-9a-fA-F" : "[0-9a-fA-F]");
                    } else if (n == 'H') {
                        b.Append("[^0-9a-fA-F]");
                    } else if ("EFIJLMQTUV".IndexOf(n) >= 0) {
                        b.Append(n);            // a letter without a meaning is itself in Oniguruma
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
                            case "alpha": rep = "\\p{L}\\p{Nl}"; break;      // Unicode, as Oniguruma reads the POSIX names
                            case "ascii": rep = "\\x00-\\x7F"; break;
                            case "^ascii": rep = "\\x80-\\uFFFF"; break;
                            case "digit": rep = "\\d"; break;
                            case "alnum": rep = "\\p{L}\\p{Nl}\\d"; break;
                            case "upper": rep = "\\p{Lu}"; break;
                            case "lower": rep = "\\p{Ll}"; break;
                            case "space": rep = "\\s"; break;
                            case "xdigit": rep = "0-9a-fA-F"; break;
                            case "word": rep = "\\w"; break;
                            case "punct": rep = "\\p{P}"; break;
                        }
                        if (rep != null) {
                            b.Append(rep);
                            i = end + 1;
                            continue;
                        }
                    }
                }
                if (c == '+' && i > 0 && p[i - 1] == '}' && EndsRepeat(p, i - 1)) {
                    continue;       // {n,m}+ is a greedy repeat; in "\p{L}+" the plus repeats the class
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>True when the '}' at close ends a counted repeat such as {2} or {1,3}, not a property or a literal.</summary>
        static bool EndsRepeat(string p, int close) {
            int k = close - 1;
            while (k >= 0 && (char.IsAsciiDigit(p[k]) || p[k] == ',')) {
                k--;
            }
            return k >= 0 && k < close - 1 && p[k] == '{' && !(k > 0 && p[k - 1] == '\\');
        }

        /// <summary>
        /// Longest time one pattern may take on one line. Some grammars have patterns that backtrack for ever on odd text
        /// (Oniguruma stops them by a search limit); such a pattern counts as not matching.
        /// </summary>
        static readonly TimeSpan MatchTime = TimeSpan.FromMilliseconds(50);

        const int LongLine = 20000;     // a line of this length or more is not tokenized: it stays uncoloured and
                                        // the open regions go on (VS Code's editor.maxTokenizationLineLength)
        const long LineTime = 500;      // ms one line may take: many slow patterns add up; its rest then stays uncoloured
        [ThreadStatic]
        static string _asIs;            // the line at work before its stand-ins; null when it has none
        [ThreadStatic]
        static bool _firstLine;         // the line at work is the first of its document (state 0 comes in)
        [ThreadStatic]
        static long _deadline;          // when the line at work has to be done

        /// <summary>Counts the texts scanned; a pattern's remembered search (TmRx.Stamp) holds for one text only.</summary>
        static int _stamp;              // numbers each searched text, unique over all threads

        /// <summary>
        /// The first match of a pattern from pos: its index (-1: none) and length, without making a Match object. The
        /// pattern runs only from the next character a match can start with (TmRx.First), and not at all past the line
        /// start when it matches only there (Bol). Its last search on this text is the answer again when it started at
        /// or before pos and found nothing, or a match at or after pos (the first match from an earlier position that
        /// lies at or after pos is the first one from pos too): most patterns run once per line instead of once per
        /// token. A pattern that runs out of time gives no match.
        /// </summary>
        static int Find(TmRx x, string text, int pos, int stamp, out int length) {
            if (x.FirstLineOnly && !_firstLine) {
                length = 0;
                return -1;
            }
            if (!x.WithG && x.Stamp == stamp && x.From <= pos && (x.Index < 0 || x.Index >= pos)) {
                length = x.Length;
                return x.Index;
            }
            int index = -1;
            length = 0;
            int from = pos;
            if (x.Bol && pos > 0 || x.Need != null && text.AsSpan(pos).IndexOfAny(x.Need) < 0) {
                from = -1;
            } else if (x.First != null && pos < text.Length) {
                ReadOnlySpan<char> rest = text.AsSpan(pos);
                int k = x.FirstExcept ? rest.IndexOfAnyExcept(x.First) : rest.IndexOfAny(x.First);
                from = k < 0 ? -1 : (x.WithG ? pos : pos + k);     // with \G the search must start at pos
            }
            if (from >= 0) {
                Ready(x);
                if (x.Runs < HotRuns && ++x.Runs == HotRuns) {
                    x.Rx = Hot(x);
                }
                // a quick pattern can run out of time too (first run, a busy machine, a garbage collection): it gets a
                // second try; LineTime still bounds a line with really slow patterns
                for (int attempt = 0; attempt < 2; attempt++) {
                    try {
                        foreach (ValueMatch vm in x.Rx.EnumerateMatches(Hay(x, text).AsSpan(0, text.Length), from)) {
                            index = vm.Index;
                            length = vm.Length;
                            if (_asIs != null && index + length < text.Length && index + length > 0 && char.IsSurrogatePair(_asIs, index + length - 1)) {
                                length++;       // a character beyond U+FFFF is never cut in two
                            }
                            break;
                        }
                        break;
                    } catch (RegexMatchTimeoutException) {
                        if (attempt == 1 && Failures.Count < 1000) {
                            string s = x.Rx.ToString();
                            lock (Failures) {
                                Failures.Add("timeout: " + s.Substring(0, Math.Min(s.Length, 300)));
                            }
                        }
                    }
                }
            }
            x.Stamp = stamp;
            x.From = pos;
            x.Index = index;
            x.Length = length;
            return index;
        }

        const int HotRuns = 4000;      // a pattern run this often (a long text) is worth compiling to code
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Regex>> HotRx = new System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Regex>>(StringComparer.Ordinal);

        /// <summary>The compiled form of a much used pattern, made once for all copies of a grammar.</summary>
        static Regex Hot(TmRx x) {
            string source = x.Source;
            return HotRx.GetOrAdd(source, delegate(string s) {
                return new Lazy<Regex>(delegate() { return new Regex(s, RegexOptions.CultureInvariant | RegexOptions.Compiled, MatchTime); });
            }).Value;
        }

        /// <summary>The Match object (with groups) of a pattern's last search, made only when groups are needed.</summary>
        static Match Groups(TmRx x, string text) {
            try {
                return x.Rx.Match(Hay(x, text), x.WithG || x.Index < 0 ? x.From : x.Index);      // from the match itself: no second search
            } catch (RegexMatchTimeoutException) {
                return Match.Empty;
            }
        }

        // end patterns carry captured text (heredoc names), so the shared tables stop growing at some point
        const int MaxShared = 32768;
        static readonly Regex Never = new Regex("(?!)", RegexOptions.CultureInvariant, MatchTime);
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex> Compiled = new System.Collections.Concurrent.ConcurrentDictionary<string, Regex>(StringComparer.Ordinal);

        /// <summary>True when a pattern holds half of a surrogate pair, as a character or as \uD8xx to \uDFxx.</summary>
        static bool NamesAstral(string source) {
            for (int i = 0; i < source.Length; i++) {
                if (char.IsSurrogate(source[i])) {
                    return true;
                }
                if (source[i] == 'u' && i > 0 && source[i - 1] == '\\' && i + 2 < source.Length && source[i + 1] == 'D' && "89ABCDEF".IndexOf(source[i + 2]) >= 0) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The text a pattern searches: the line with its stand-ins, or the line as it is (TmRx.Astral).</summary>
        static string Hay(TmRx x, string text) {
            return x.Astral && _asIs != null ? _asIs : text;
        }

        /// <summary>True for a spacing or enclosing mark.</summary>
        static bool IsOtherMark(char c) {
            System.Globalization.UnicodeCategory kind = char.GetUnicodeCategory(c);
            return kind == System.Globalization.UnicodeCategory.SpacingCombiningMark || kind == System.Globalization.UnicodeCategory.EnclosingMark;
        }

        /// <summary>
        /// Oniguruma takes a character beyond U+FFFF as one, .NET as two halves that no \p{..} knows. Both halves are
        /// replaced by one BMP character of the same kind (letter, mark, number, symbol), so that the classes take the
        /// pair as a whole. Positions stay as they are.
        /// </summary>
        static string Stand(string s) {
            char[] c = null;
            for (int i = 0; i + 1 < s.Length; i++) {      // the last character is the line end
                if (!char.IsSurrogatePair(s[i], s[i + 1])) {
                    if (s[i] >= '\u0900' && IsOtherMark(s[i])) {
                        if (c == null) {
                            c = s.ToCharArray();
                        }
                        c[i] = '\u0300';        // .NET's \w lacks the spacing and enclosing marks, Oniguruma's has them
                    }
                    continue;
                }
                System.Globalization.UnicodeCategory kind = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(s, i);
                char stand = '\u2600';
                if (kind <= System.Globalization.UnicodeCategory.LowercaseLetter || kind == System.Globalization.UnicodeCategory.ModifierLetter || kind == System.Globalization.UnicodeCategory.OtherLetter) {
                    stand = '\u4E00';
                } else if (kind >= System.Globalization.UnicodeCategory.NonSpacingMark && kind <= System.Globalization.UnicodeCategory.EnclosingMark) {
                    stand = '\u0300';
                }
                if (c == null) {
                    c = s.ToCharArray();
                }
                c[i] = stand;
                c[i + 1] = stand;
                i++;
            }
            return c == null ? s : new string(c);
        }

        /// <summary>Makes a pattern's Regex when it first has to run; rules with the same pattern share it.</summary>
        static void Ready(TmRx x) {
            if (x.Rx != null) {
                return;
            }
            Regex rx;
            if (!Compiled.TryGetValue(x.Source, out rx)) {
                try {
                    rx = new Regex(x.Source, RegexOptions.CultureInvariant, MatchTime);
                } catch (ArgumentException ex) {
                    lock (Failures) {
                        Failures.Add(ex.Message.Replace("\n", " ").Substring(0, Math.Min(ex.Message.Length, 400)));
                    }
                    rx = Never;
                }
                if (Compiled.Count < MaxShared) {
                    rx = Compiled.GetOrAdd(x.Source, rx);
                }
            }
            x.Rx = rx;
        }

        /// <summary>A pattern with its start characters, needed characters and line-start flag, not yet compiled.</summary>
        static TmRx MakeRx(string src, bool withG) {
            TmRx read;
            if (!Translated.TryGetValue(src, out read)) {
                read = new TmRx();
                read.Source = Possessive(Convert(src));
                if (read.Source == src) {
                    read.Source = src;         // unchanged by the translation: one string is enough
                }
                RegexFacts.Of(read.Source, out read.First, out read.FirstExcept, out read.Need, out read.Bol);
                if (Translated.Count < MaxShared) {
                    read = Translated.GetOrAdd(src, read);
                }
            }
            TmRx x = new TmRx();        // its own search state; the rest is shared by all copies of a grammar
            x.Source = read.Source;
            x.First = read.First;
            x.FirstExcept = read.FirstExcept;
            x.Need = read.Need;
            x.Bol = read.Bol;
            x.WithG = withG;
            x.FirstLineOnly = read.Source.StartsWith("\\A", StringComparison.Ordinal);
            x.Astral = NamesAstral(read.Source);
            x.Stamp = -1;
            return x;
        }

        /// <summary>Each pattern translated and read once; these entries hold no search state.</summary>
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TmRx> Translated = new System.Collections.Concurrent.ConcurrentDictionary<string, TmRx>(StringComparer.Ordinal);

        /// <summary>True when a counted quantifier {n}, {n,}, {,m} or {n,m} starts at i.</summary>
        static bool RepeatsAt(string p, int i) {
            int k = i + 1;
            bool digit = false;
            while (k < p.Length && (char.IsDigit(p[k]) || p[k] == ',')) {
                digit |= p[k] != ',';
                k++;
            }
            return digit && k < p.Length && p[k] == '}';
        }

        /// <summary>
        /// Turns the possessive quantifiers (*+, ++, ?+), which .NET lacks, into atomic groups, and puts a group around a
        /// repeat that is repeated again (x+{0,1}).
        /// </summary>
        static string Possessive(string p) {
            List<int[]> found = new List<int[]>();          // atom start, the '+' of the quantifier
            List<int> starts = new List<int>();             // where each open group starts
            int atom = -1;                                  // where the last atom starts
            int repeated = -1;                              // where the last '*' or '+' was, and what it repeats
            int repeatedAtom = -1;
            List<int> opens = new List<int>();              // where to put groups around a repeat that is repeated again
            List<int> closes = new List<int>();
            for (int i = 0; i < p.Length; i++) {
                char c = p[i];
                if (c == '\\' && i + 1 < p.Length) {
                    atom = i;
                    if ((p[i + 1] == 'p' || p[i + 1] == 'P') && i + 2 < p.Length && p[i + 2] == '{' && p.IndexOf('}', i) > 0) {
                        i = p.IndexOf('}', i);
                    } else {
                        i += p[i + 1] == 'u' ? 5 : p[i + 1] == 'x' ? 3 : 1;
                    }
                } else if (c == '[') {
                    int end = ClassEnd(p, i);
                    if (end < 0) {
                        break;
                    }
                    atom = i;
                    i = end;
                } else if (c == '(') {
                    starts.Add(i);
                    atom = -1;
                } else if (c == ')' && starts.Count > 0) {
                    atom = starts[starts.Count - 1];
                    starts.RemoveAt(starts.Count - 1);
                } else if ((c == '*' || c == '+' || c == '?') && atom >= 0) {
                    if (c != '?') {
                        repeated = i;
                        repeatedAtom = atom;
                    }
                    if (i + 1 < p.Length && p[i + 1] == '+') {
                        found.Add(new int[] { atom, i + 1 });
                        i++;
                    } else if (i + 1 < p.Length && p[i + 1] == '?') {
                        i++;
                    }
                    atom = -1;
                } else if (c == '{' && repeated == i - 1 && RepeatsAt(p, i)) {
                    opens.Add(repeatedAtom);        // x+{0,1}: Oniguruma repeats the repeat, .NET needs a group
                    closes.Add(i);
                } else {
                    atom = i;
                }
            }
            if (found.Count == 0 && opens.Count == 0) {
                return p;
            }
            StringBuilder b = new StringBuilder(p.Length);
            for (int i = 0; i < p.Length; i++) {
                for (int k = found.Count - 1; k >= 0; k--) {        // outer groups were found last: they open first
                    if (found[k][0] == i) {
                        b.Append("(?>");
                    }
                }
                for (int k = 0; k < closes.Count; k++) {
                    if (closes[k] == i) {
                        b.Append(')');
                    }
                    if (opens[k] == i) {
                        b.Append("(?:");
                    }
                }
                bool dropped = false;
                for (int k = 0; k < found.Count; k++) {
                    if (found[k][1] == i) {
                        dropped = true;
                        b.Append(')');
                    }
                }
                if (!dropped) {
                    b.Append(p[i]);
                }
            }
            return b.ToString();
        }

        /// <summary>Compiles the patterns of a rule once.</summary>
        static void Prepare(TmRule r) {
            if (r.Compiled) {
                return;
            }
            r.Compiled = true;
            string src = r.MatchSrc ?? r.BeginSrc;
            if (src == null) {
                return;
            }
            bool g = HasG(src);
            r.Pat = MakeRx(src, g);
            r.PatNoG = g ? MakeRx(NoG(src), false) : r.Pat;
        }

        /// <summary>The compiled end (or while) pattern of a region and its \G-less form, shared by all regions with the same text.</summary>
        static TmRx[] EndRx(TmGrammar g, string filled) {
            TmRx[] e;
            if (g.Ends.TryGetValue(filled, out e)) {
                return e;
            }
            if (g.Ends.Count > 4096) {
                g.Ends.Clear();         // ends with many different captured texts (heredoc names ...)
            }
            bool withG = HasG(filled);
            TmRx end = MakeRx(filled, withG);
            e = new TmRx[] { end, withG ? MakeRx(NoG(filled), false) : end };
            g.Ends[filled] = e;
            return e;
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
                        if (g.Load != null) {
                            owner = g.Load(scope);      // a private grammar includes private copies only
                        } else {
                            lock (Lock) {
                                ByScope.TryGetValue(scope, out owner);
                            }
                            if (owner == null && Resolve != null) {
                                owner = Resolve(scope);
                            }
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
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> ScopeKinds = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();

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
            for (int i = from; i < to && i < len && i < a.Length; i++) {     // a capture can hold the added line end
                a[i] = (byte)attr;
            }
        }

        /// <summary>
        /// Most regions open at once; more (text that opens but never closes them) would make every line a new, longer
        /// interned stack and the memory grow with the square of the lines.
        /// </summary>
        const int MaxOpenRegions = 200;     // nested JSON opens three regions a level

        /// <summary>Interns the stack of open regions as a number for the line state.</summary>
        static int StackId(TmGrammar g, List<TmFrame> st) {
            StringBuilder k = new StringBuilder();
            for (int i = 0; i < st.Count; i++) {
                k.Append(st[i].Key).Append('\u0001');
            }
            string key = st.Count == 0 ? "\u0002" : k.ToString();    // no region open, yet not the first line: not 0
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

        /// <summary>
        /// Colours one line with a private grammar (one that only the calling thread uses, so no lock is taken) and adds
        /// the named things of the line to symbols (null: not wanted).
        /// </summary>
        internal static void LinePrivate(TmGrammar g, string s, int line, byte[] attrs, Theme t, ref int state, List<SourceSymbol> symbols) {
            _symbols = symbols;
            _symbolLine = line;
            try {
                LineLocked(g, s, attrs, t, ref state);
            } finally {
                _symbols = null;
            }
        }

        [ThreadStatic]
        static List<TmFrame> _lineStack;    // the open regions of the line at work, reused from line to line

        /// <summary>True when two stacks hold the same frames.</summary>
        static bool Same(List<TmFrame> a, List<TmFrame> b) {
            if (a.Count != b.Count) {
                return false;
            }
            for (int i = 0; i < a.Count; i++) {
                if (a[i] != b[i]) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The work of Line.</summary>
        static void LineLocked(TmGrammar g, string s, byte[] attrs, Theme t, ref int state) {
            int len = s.Length;
            string text = s + "\n";
            string stood = Stand(text);
            _asIs = ReferenceEquals(stood, text) ? null : text;
            text = stood;
            for (int i = 0; i < len && i < attrs.Length; i++) {
                attrs[i] = t.EditText;          // text no rule matches keeps the editor's text colour
            }
            if (len >= LongLine) {
                return;
            }
            List<TmFrame> st = _lineStack;
            if (st == null) {
                st = new List<TmFrame>();
                _lineStack = st;
            }
            st.Clear();
            List<TmFrame> before = null;
            if (state > 0 && state < g.Stacks.Count) {
                before = g.Stacks[state];
                st.AddRange(before);
            }
            int stamp = System.Threading.Interlocked.Increment(ref _stamp);
            _firstLine = state == 0;    // after a line the state is never 0 again, also with no region open
            _deadline = Environment.TickCount64 + LineTime;
            int pos = 0;
            int anchor = st.Count > 0 && st[st.Count - 1].CapturedEol ? 0 : -1;
            // begin/while regions that no longer hold end here; each while match moves the position and the anchor on
            for (int i = 0; i < st.Count; i++) {
                if (st[i].IsWhile) {
                    TmRx w = anchor == pos ? st[i].End : st[i].EndNoG;
                    int wl = 0;
                    int wi = w == null ? -1 : Find(w, text, pos, stamp, out wl);
                    if (wi < 0) {
                        st.RemoveRange(i, st.Count - i);
                        break;
                    }
                    Paint(attrs, pos, Math.Min(wi + wl, len), st[i].ContentAttr, len);
                    pos = Math.Max(pos, wi + wl);
                    anchor = pos;
                }
            }
            Tokenize(g, text, pos, len, st, attrs, t, 0, anchor, stamp);
            if (before == null || !Same(before, st)) {
                state = StackId(g, st);      // most lines leave the open regions as they were
            }
        }

        /// <summary>True when a region of this rule was already entered at this place: pushing it again would never end.</summary>
        static bool EnteredHere(List<TmFrame> st, TmRule rule, int pos, int stamp) {
            for (int i = st.Count - 1; i >= 0 && st[i].EnterStamp == stamp && st[i].Enter == pos; i--) {
                if (st[i].Rule == rule) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Scans text from pos to paintLen with the stack of open regions, colouring attrs; depth counts nested capture scans.</summary>
        static void Tokenize(TmGrammar g, string text, int pos, int len, List<TmFrame> st, byte[] attrs, Theme t, int depth, int anchor, int stamp) {
            int guard = 0;
            while (pos <= text.Length && guard++ < 4 * (len + 8) && Environment.TickCount64 < _deadline) {
                TmFrame top = st.Count > 0 ? st[st.Count - 1] : null;
                TmRule scopeRule = top != null ? top.Rule : g.Top ?? g.Root;
                int baseAttr = top != null ? top.ContentAttr : -1;
                // the earliest match among the end pattern and the rules of the region
                TmRx best = null;
                int bi = -1;
                int bl = 0;
                TmRule bestRule = null;
                bool bestIsEnd = false;
                TmRx end = top == null || top.IsWhile ? null : (anchor == pos ? top.End : top.EndNoG);
                int ei;
                int el;
                if (end != null && !top.Rule.ApplyEndLast) {
                    ei = Find(end, text, pos, stamp, out el);
                    if (ei >= 0) {
                        best = end;
                        bi = ei;
                        bl = el;
                        bestIsEnd = true;
                    }
                }
                List<TmRule> flat = Flat(g, scopeRule);
                // a match right at pos cannot be beaten (a later rule needs an earlier match): the rest need not run
                for (int i = 0; i < flat.Count && (best == null || bi > pos) && Environment.TickCount64 < _deadline; i++) {
                    TmRule r = flat[i];
                    Prepare(r);
                    TmRx rx = anchor == pos ? r.Pat : r.PatNoG;
                    if (rx == null) {
                        continue;
                    }
                    int ml;
                    int mi = Find(rx, text, pos, stamp, out ml);
                    if (mi >= 0 && (best == null || mi < bi)) {
                        best = rx;
                        bi = mi;
                        bl = ml;
                        bestRule = r;
                        bestIsEnd = false;
                    }
                }
                if (end != null && top.Rule.ApplyEndLast) {
                    ei = Find(end, text, pos, stamp, out el);
                    if (ei >= 0 && (best == null || ei < bi)) {
                        best = end;
                        bi = ei;
                        bl = el;
                        bestRule = null;
                        bestIsEnd = true;
                    }
                }
                if (best == null) {
                    Paint(attrs, pos, len, baseAttr, len);
                    break;
                }
                int depthBefore = st.Count;
                int ms = bi;
                int me = bi + bl;
                Paint(attrs, pos, Math.Min(ms, len), baseAttr, len);
                if (bestIsEnd) {
                    if (me <= pos && top.EnterStamp == stamp && top.Enter == pos) {
                        Paint(attrs, pos, len, baseAttr, len);     // opened and closed without moving on: as VS Code, stop here
                        break;
                    }
                    Paint(attrs, ms, Math.Min(me, len), top.NameAttr >= 0 ? top.NameAttr : top.OuterAttr, len);
                    if (top.Rule.EndCaptures.Count > 0) {
                        PaintCaptures(top.Rule.Owner ?? g, text, attrs, Groups(best, text), top.Rule.EndCaptures, t, len, depth, top.NameAttr >= 0 ? top.NameAttr : top.OuterAttr);
                    }
                    st.RemoveAt(st.Count - 1);
                    anchor = top.EnterStamp == stamp ? top.Anchor : -1;     // a region of an earlier line has no anchor here
                } else if (bestRule.IsRegion) {
                    int parentAttr = baseAttr;
                    TmFrame f = new TmFrame();
                    f.Rule = bestRule;
                    f.NameAttr = AttrOf(bestRule.Name, t);
                    f.OuterAttr = parentAttr;
                    int ca = AttrOf(bestRule.ContentName, t);
                    f.ContentAttr = ca >= 0 ? ca : (f.NameAttr >= 0 ? f.NameAttr : parentAttr);
                    f.IsWhile = bestRule.WhileSrc != null;
                    string endSrc = bestRule.WhileSrc ?? bestRule.EndSrc ?? "";     // no end: it ends at once, as in VS Code
                    // the groups are needed for the begin captures and for back references in the end pattern
                    Match bm = bestRule.BeginCaptures.Count > 0 || endSrc.IndexOf('\\') >= 0 ? Groups(best, text) : null;
                    string filled = bm != null ? FillBackrefs(endSrc, bm) : endSrc;
                    TmRx[] ends = EndRx(g, filled);
                    f.End = ends[0];
                    f.EndNoG = ends[1];
                    if (me <= pos && EnteredHere(st, bestRule, pos, stamp)) {
                        Paint(attrs, pos, len, baseAttr, len);     // the same region again without moving on: as VS Code, stop
                        break;
                    }
                    f.EnterStamp = stamp;
                    f.Enter = pos;
                    f.CapturedEol = me >= text.Length;
                    f.Anchor = anchor;
                    anchor = me;
                    f.Key = RuleKey(bestRule) + "|" + (filled == endSrc ? "" : filled) + (f.CapturedEol ? "|eol" : "");
                    Paint(attrs, ms, Math.Min(me, len), f.NameAttr >= 0 ? f.NameAttr : parentAttr, len);
                    if (bestRule.BeginCaptures.Count > 0) {
                        PaintCaptures(bestRule.Owner ?? g, text, attrs, bm, bestRule.BeginCaptures, t, len, depth, f.NameAttr >= 0 ? f.NameAttr : parentAttr);
                    }
                    if (st.Count >= MaxOpenRegions) {
                        st.RemoveAt(0);         // text that never closes its regions: the outermost one is forgotten
                    }
                    st.Add(f);
                } else {
                    int a = AttrOf(bestRule.Name, t);
                    Paint(attrs, ms, Math.Min(me, len), a >= 0 ? a : baseAttr, len);
                    NoteSymbol(bestRule.Name, text, ms, Math.Min(me, len));
                    if (bestRule.Captures.Count > 0) {
                        PaintCaptures(bestRule.Owner ?? g, text, attrs, Groups(best, text), bestRule.Captures, t, len, depth, a >= 0 ? a : baseAttr);
                    }
                    if (me <= pos) {
                        // a match that neither moves on nor opens or closes a region would repeat for ever: as VS Code,
                        // close the region it is in and leave the rest of the line
                        if (st.Count > 0) {
                            st.RemoveAt(st.Count - 1);
                        }
                        Paint(attrs, pos, len, st.Count > 0 ? st[st.Count - 1].ContentAttr : -1, len);
                        break;
                    }
                }
                pos = me;
            }
        }

        /// <summary>Paints the captured groups of a match with their scopes, and scans them with their own patterns.</summary>
        static void PaintCaptures(TmGrammar g, string text, byte[] attrs, Match m, TmCaps caps, Theme t, int len, int depth, int around) {
            if (caps.Count == 0) {
                return;
            }
            for (int i = 0; i < caps.Count; i++) {
                int gi = caps[i].Key;
                if (gi >= m.Groups.Count) {
                    continue;
                }
                Group gr = m.Groups[gi];
                if (!gr.Success || gr.Length == 0) {
                    continue;
                }
                TmCap cap = caps[i].Value;
                int a = AttrOf(cap.Name, t);
                if (cap.Pseudo != null) {
                    // VS Code scans such a group with its own name on the rule's scopes, not on those of an outer group
                    a = a >= 0 ? a : (around >= 0 ? around : t.EditText);
                }
                Paint(attrs, Math.Max(gr.Index, m.Index), gr.Index + gr.Length, a, len);
                NoteSymbol(cap.Name, text, gr.Index, Math.Min(gr.Index + gr.Length, len));
                if (cap.Pseudo != null && depth < 4) {
                    List<TmFrame> sub = new List<TmFrame>();
                    TmFrame f = new TmFrame();
                    if (cap.Pseudo.Owner == null) {
                        cap.Pseudo.Owner = g;       // g is the grammar of the rule whose captures these are
                    }
                    f.Rule = cap.Pseudo;
                    f.NameAttr = a;
                    f.OuterAttr = a;
                    f.ContentAttr = a;
                    sub.Add(f);
                    int limit = gr.Index + gr.Length;
                    Tokenize(g, text.Substring(0, limit), gr.Index, limit, sub, attrs, t, depth + 1, -1, System.Threading.Interlocked.Increment(ref _stamp));
                }
            }
        }

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> RuleKeys = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        static int _ruleKeys;

        /// <summary>A short identity of a rule for the interned stack key: rules with the same scopes and patterns share it.</summary>
        static int RuleKey(TmRule r) {
            if (r.Key == 0) {
                string what = (r.Name ?? "") + "/" + (r.ContentName ?? "") + "/" + (r.BeginSrc ?? "") + "|" + (r.EndSrc ?? r.WhileSrc ?? "");
                r.Key = RuleKeys.GetOrAdd(what, delegate(string w) { return System.Threading.Interlocked.Increment(ref _ruleKeys); });
            }
            return r.Key;
        }
    }
}
