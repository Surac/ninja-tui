// The language service: what nj-tui knows about a language, behind one object per language module, shaped like the
// Language Server Protocol but in the process. It answers completion (snippets, keywords from the grammar and the
// module, symbols and words of the open texts), the symbols of a text, the definitions and the references of a name
// over the open texts, and what the editor windows ask while they work: colours (Paint), comments, typed pairs,
// snippets and the foldable blocks (BlockEnd). LanguageServices.For gives the service of a module (made on first use); a program replaces
// it for one language with LanguageServices.Set (its own analysis, or a client of a real language server).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What a completion item is.</summary>
    public enum CompletionKind {
        /// <summary>A word that stands in an open text</summary>
        Word,
        /// <summary>A word of the language</summary>
        Keyword,
        /// <summary>A named thing of an open text (function, class ...)</summary>
        Symbol,
        /// <summary>A snippet: a piece of code with places to fill in</summary>
        Snippet,
    }

    /// <summary>One proposal of a completion.</summary>
    public sealed class CompletionItem {
        /// <summary>The word that replaces the typed part (a snippet's prefix).</summary>
        public string Label { get; set; }
        /// <summary>What it is.</summary>
        public CompletionKind Kind { get; set; }
        /// <summary>A short word shown beside the label ("snippet", "keyword", "function", "word").</summary>
        public string Detail { get; set; }
        /// <summary>A line about it for the status line (a snippet's description or first line); null: none.</summary>
        public string Info { get; set; }
        /// <summary>The snippet body that is expanded in place of the label (Snippets format); null: the label is inserted.</summary>
        public string Snippet { get; set; }
    }

    /// <summary>What a program knows of the files of a project, for completion (LanguageServices.Index).</summary>
    public interface ICompletionIndex {
        /// <summary>True when only members of a type fit at column col (after "." or "->").</summary>
        bool IsMemberPlace(EditorBox e, int line, int col);
        /// <summary>The members that fit at column col and start with prefix.</summary>
        List<CompletionItem> Members(EditorBox e, string prefix, int line, int col);
        /// <summary>The names of the project's files that start with prefix.</summary>
        List<CompletionItem> Names(EditorBox e, string prefix);
    }

    /// <summary>A place in an open text: a definition or a reference.</summary>
    public sealed class SourceLocation {
        /// <summary>The editor that holds the text.</summary>
        public EditorBox View { get; set; }
        /// <summary>Line (0-based).</summary>
        public int Line { get; set; }
        /// <summary>Column of the name (0-based).</summary>
        public int Col { get; set; }
        /// <summary>Length of the name.</summary>
        public int Length { get; set; }
        /// <summary>What it is ("function", "class" ...; "" for a reference).</summary>
        public string Kind { get; set; }
    }

    /// <summary>The language service of one language module; the methods are virtual so a program can refine them.</summary>
    public class LanguageService {
        /// <summary>The module served.</summary>
        public readonly SourceKind Kind;
        /// <summary>Texts longer than this many lines are not scanned for symbols or references (outline limit by default).</summary>
        public int MaxLines { get; set; } = SourceOutline.MaxLines;
        List<string> _keywords;

        /// <summary>A service for a module.</summary>
        public LanguageService(SourceKind kind) {
            Kind = kind;
        }

        /// <summary>The words of the language: the module's Keywords and the keyword words of its TextMate grammar, sorted (read once).</summary>
        public virtual List<string> Keywords() {
            if (_keywords != null) {
                return _keywords;
            }
            List<string> l = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (Kind.Keywords != null) {
                for (int i = 0; i < Kind.Keywords.Length; i++) {
                    if (seen.Add(Kind.Keywords[i])) {
                        l.Add(Kind.Keywords[i]);
                    }
                }
            }
            if (Kind.Scope != null) {
                TmGrammar g = Languages.Grammar(Kind.Scope);
                if (g != null) {
                    List<string> w = TextMate.Keywords(g);
                    for (int i = 0; i < w.Count; i++) {
                        if (seen.Add(w[i])) {
                            l.Add(w[i]);
                        }
                    }
                }
            }
            l.Sort(StringComparer.Ordinal);
            _keywords = l;
            return l;
        }

        /// <summary>
        /// The named things a text declares (functions, classes, sections ...): the module's symbols of the kinds the
        /// outline lists, where a declaration stands (not every call); empty when the module has none.
        /// </summary>
        public virtual List<SourceSymbol> Symbols(List<string> lines) {
            List<SourceSymbol> l = new List<SourceSymbol>();
            if (Kind.Symbols == null || lines.Count > MaxLines) {
                return l;
            }
            List<SourceSymbol> all = Kind.Symbols(lines);
            for (int i = 0; i < all.Count; i++) {
                if (SourceOutline.Listed(all[i].Kind) && SourceOutline.Declares(lines, all[i])) {
                    l.Add(all[i]);
                }
            }
            return l;
        }

        /// <summary>
        /// The proposals for the word part prefix that starts at column col of line line in e: snippets, keywords, symbols
        /// of the open texts of this language, then words of the open texts (the nearest first); each label once.
        /// </summary>
        public virtual List<CompletionItem> Complete(EditorBox e, string prefix, int line, int col) {
            List<CompletionItem> items = new List<CompletionItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> snips = SnippetNames();
            for (int i = 0; i < snips.Count; i++) {
                if (snips[i].StartsWith(prefix, StringComparison.Ordinal) && seen.Add(snips[i])) {
                    CompletionItem it = new CompletionItem();
                    it.Label = snips[i];
                    it.Kind = CompletionKind.Snippet;
                    it.Detail = "snippet";
                    it.Snippet = Snippet(snips[i]);
                    it.Info = SnippetAbout(snips[i]) ?? FirstLine(it.Snippet);
                    items.Add(it);
                }
            }
            ICompletionIndex index = LanguageServices.Index;
            if (index != null && index.IsMemberPlace(e, line, col)) {
                return index.Members(e, prefix, line, col);
            }
            seen.Clear();                               // a keyword may share its word with a snippet
            seen.Add(prefix);
            List<string> keys = Keywords();
            for (int i = 0; i < keys.Count; i++) {
                if (keys[i].Length > prefix.Length && keys[i].StartsWith(prefix, StringComparison.Ordinal) && seen.Add(keys[i])) {
                    items.Add(Item(keys[i], CompletionKind.Keyword, "keyword"));
                }
            }
            List<EditorBox> texts = Texts(e);
            for (int t = 0; t < texts.Count; t++) {
                List<SourceSymbol> syms = Symbols(texts[t].Lines);
                for (int i = 0; i < syms.Count; i++) {
                    string n = syms[i].Name;
                    if (n.Length > prefix.Length && n.StartsWith(prefix, StringComparison.Ordinal) && seen.Add(n)) {
                        items.Add(Item(n, CompletionKind.Symbol, syms[i].Kind.Length > 0 ? syms[i].Kind : "symbol"));
                    }
                }
            }
            if (index != null) {
                List<CompletionItem> names = index.Names(e, prefix);
                for (int i = 0; i < names.Count; i++) {
                    if (seen.Add(names[i].Label)) {
                        items.Add(names[i]);
                    }
                }
            }
            List<string> words = e.CompletionWords(prefix, col);
            for (int i = 0; i < words.Count; i++) {
                if (seen.Add(words[i])) {
                    items.Add(Item(words[i], CompletionKind.Word, "word"));
                }
            }
            return items;
        }

        /// <summary>The definitions of name in the open texts of this language (e's own first): symbols with that name.</summary>
        public virtual List<SourceLocation> Definitions(EditorBox e, string name) {
            List<SourceLocation> found = new List<SourceLocation>();
            List<EditorBox> texts = Texts(e);
            for (int t = 0; t < texts.Count; t++) {
                List<SourceSymbol> syms = Symbols(texts[t].Lines);
                for (int i = 0; i < syms.Count; i++) {
                    if (syms[i].Name == name) {
                        SourceLocation l = new SourceLocation();
                        l.View = texts[t];
                        l.Line = syms[i].Line;
                        l.Col = syms[i].Col;
                        l.Length = name.Length;
                        l.Kind = syms[i].Kind;
                        found.Add(l);
                    }
                }
            }
            return found;
        }

        /// <summary>Every use of name as a whole word in the open texts of this language (e's own first), not in comments or strings.</summary>
        public virtual List<SourceLocation> References(EditorBox e, string name) {
            List<SourceLocation> found = new List<SourceLocation>();
            if (name == null || name.Length == 0) {
                return found;                   // an empty name is found everywhere: the search would never end
            }
            List<EditorBox> texts = Texts(e);
            Theme th = new Theme();
            for (int t = 0; t < texts.Count; t++) {
                List<string> lines = texts[t].Lines;
                if (lines.Count > MaxLines) {
                    continue;
                }
                int state = 0;
                byte[] attrs = new byte[256];
                for (int k = 0; k < lines.Count; k++) {
                    string s = lines[k];
                    if (Colors) {
                        if (attrs.Length < s.Length + 1) {
                            attrs = new byte[s.Length * 2 + 1];
                        }
                        Paint(s, attrs, th, ref state);
                    }
                    int at = s.IndexOf(name, StringComparison.Ordinal);
                    while (at >= 0) {
                        int end = at + name.Length;
                        bool whole = (at == 0 || !EditorBox.IsWordChar(s[at - 1])) && (end >= s.Length || !EditorBox.IsWordChar(s[end]));
                        bool code = !Colors || attrs[at] != th.EditComment && attrs[at] != th.EditString;
                        if (whole && code) {
                            SourceLocation l = new SourceLocation();
                            l.View = texts[t];
                            l.Line = k;
                            l.Col = at;
                            l.Length = name.Length;
                            l.Kind = "";
                            found.Add(l);
                        }
                        at = s.IndexOf(name, end, StringComparison.Ordinal);
                    }
                }
            }
            return found;
        }

        /// <summary>True when the module colours its lines (Paint does more than plain text).</summary>
        public virtual bool Colors {
            get { return Kind.Paint != null; }
        }

        /// <summary>Who names the semantic tokens of the module's texts; null: nobody.</summary>
        public virtual SemanticProvider Semantics {
            get { return Kind.Semantics; }
        }

        /// <summary>A line's colours depend on the lines above: Paint carries a state from line to line.</summary>
        public virtual bool Stateful {
            get { return Kind.Stateful; }
        }

        /// <summary>The paint state before the first line of a text (e: its editor, null for a code block in help): 0 unless a program's service knows more (an assembler's CPU).</summary>
        public virtual int StartState(EditorBox e) {
            return 0;
        }

        /// <summary>Lines longer than this are not coloured (minified files): colouring a line takes time in proportion to its length, and a key typed in it paints it again.</summary>
        public const int MaxPaintLength = 10000;

        /// <summary>Colours one line: an attribute per character into attrs; state comes from the line above and goes to the next. A line longer than MaxPaintLength gets the text colour and leaves the state as it is.</summary>
        public virtual void Paint(string line, byte[] attrs, Theme t, ref int state) {
            if (Kind.Paint != null && line.Length <= MaxPaintLength) {
                Kind.Paint(line, attrs, t, ref state);
                return;
            }
            for (int i = 0; i < line.Length; i++) {
                attrs[i] = t.EditText;
            }
        }

        /// <summary>What starts a comment to the end of the line (null: none).</summary>
        public virtual string LineComment {
            get { return Kind.LineComment; }
        }

        /// <summary>Opening and closing text of a block comment (null: none).</summary>
        public virtual string[] BlockComment {
            get { return Kind.BlockComment; }
        }

        /// <summary>What typing adds: opening and closing characters in turn (null: nothing).</summary>
        public virtual string Pairs {
            get { return Kind.Pairs; }
        }

        /// <summary>True when the module names the things of a text (Symbols gives something).</summary>
        public virtual bool HasSymbols {
            get { return Kind.Symbols != null; }
        }

        /// <summary>The body of the snippet with this prefix (Snippets of the module's name), or null.</summary>
        public virtual string Snippet(string prefix) {
            return Snippets.Find(Kind.Name, prefix);
        }

        /// <summary>The prefixes of the module's snippets, sorted.</summary>
        public virtual List<string> SnippetNames() {
            return Snippets.Prefixes(Kind.Name);
        }

        /// <summary>The description of a snippet, or null.</summary>
        public virtual string SnippetAbout(string prefix) {
            return Snippets.About(Kind.Name, prefix);
        }

        /// <summary>
        /// The last line of the foldable block that line l of lines opens; -1 when it opens none. The language decides
        /// (SourceKind): a folding region (#region ... #endregion), a Markdown heading (up to the next heading of the
        /// same or a higher level), a block comment, a bracket left open at the end of the line (the block ends
        /// before the line that closes it when that line starts with the closing bracket), else the lines below
        /// with a deeper indentation.
        /// </summary>
        public virtual int BlockEnd(List<string> lines, int l, int tabSize) {
            if (l < 0 || l >= lines.Count) {
                return -1;
            }
            SourceKind k = Kind;
            int end = RegionEnd(k, lines, l);
            if (end < 0 && Array.IndexOf(k.Names, "markdown") >= 0) {
                end = HeadingEnd(lines, l);
            }
            if (end < 0) {
                end = CommentEnd(k, lines, l);
            }
            if (end < 0 && !k.OffSide && !string.IsNullOrEmpty(k.Brackets)) {
                end = BracketEnd(k, lines, l);
            }
            if (end < 0) {
                end = IndentEnd(lines, l, tabSize);
            }
            return end > l ? end : -1;
        }

        /// <summary>Folding region: the line that closes the region line l opens (nested regions counted); -1 when none.</summary>
        static int RegionEnd(SourceKind k, List<string> lines, int l) {
            if (k.FoldStart == null || k.FoldEnd == null || !LineMatches(k.FoldStart, lines[l])) {
                return -1;
            }
            int depth = 0;
            for (int i = l + 1; i < lines.Count && i < l + 20000; i++) {
                if (LineMatches(k.FoldStart, lines[i])) {
                    depth++;
                } else if (LineMatches(k.FoldEnd, lines[i])) {
                    if (depth == 0) {
                        return i;
                    }
                    depth--;
                }
            }
            return -1;
        }

        /// <summary>Tests a folding pattern of the language; a pattern .NET cannot read never matches.</summary>
        static bool LineMatches(string pattern, string line) {
            try {
                return System.Text.RegularExpressions.Regex.IsMatch(line, pattern, System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(20));
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>Markdown heading level of a line (1-6), 0 when it is no heading.</summary>
        static int HeadingLevel(string s) {
            int n = 0;
            while (n < s.Length && s[n] == '#') {
                n++;
            }
            return n >= 1 && n <= 6 && (n == s.Length || s[n] == ' ') ? n : 0;
        }

        /// <summary>Markdown: a heading folds to the line before the next heading of the same or a higher level (code fences skipped).</summary>
        static int HeadingEnd(List<string> lines, int l) {
            int level = HeadingLevel(lines[l]);
            if (level == 0) {
                return -1;
            }
            bool fence = false;
            int last = l;
            for (int i = l + 1; i < lines.Count; i++) {
                string s = lines[i];
                if (s.TrimStart().StartsWith("```")) {
                    fence = !fence;
                }
                if (!fence) {
                    int h = HeadingLevel(s);
                    if (h > 0 && h <= level) {
                        break;
                    }
                }
                if (s.Trim().Length > 0) {
                    last = i;
                }
            }
            return last;
        }

        /// <summary>A block comment that starts on line l and ends on a later line: that line; -1 otherwise.</summary>
        static int CommentEnd(SourceKind k, List<string> lines, int l) {
            if (k.BlockComment == null) {
                return -1;
            }
            string open = k.BlockComment[0];
            string close = k.BlockComment[1];
            string s = lines[l];
            int at = s.TrimStart().StartsWith(open, StringComparison.Ordinal) ? s.IndexOf(open, StringComparison.Ordinal) : -1;
            if (at < 0 || s.IndexOf(close, at + open.Length, StringComparison.Ordinal) >= 0) {
                return -1;
            }
            for (int i = l + 1; i < lines.Count && i < l + 20000; i++) {
                if (lines[i].IndexOf(close, StringComparison.Ordinal) >= 0) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// A bracket of the language that line l leaves open: the block ends at the line that closes it, or the line
        /// before when that line starts with the closing bracket (so "}" stays visible). Strings and comments are skipped.
        /// </summary>
        static int BracketEnd(SourceKind k, List<string> lines, int l) {
            List<char> stack = new List<char>();
            BracketScan scan = new BracketScan();
            Brackets(k, lines[l], scan, stack, -1);
            if (stack.Count == 0) {
                return -1;
            }
            int want = stack.Count - 1;         // the last bracket left open on line l
            for (int i = l + 1; i < lines.Count && i < l + 20000; i++) {
                int closedAt = Brackets(k, lines[i], scan, stack, want);
                if (closedAt >= 0) {
                    string t = lines[i];
                    int first = 0;
                    while (first < t.Length && (t[first] == ' ' || t[first] == '\t')) {
                        first++;
                    }
                    return first == closedAt ? i - 1 : i;
                }
            }
            return -1;
        }

        /// <summary>Scanner state that BracketEnd carries from line to line: inside a block comment or a string.</summary>
        sealed class BracketScan {
            public bool InComment;
            public char InString;
        }

        /// <summary>
        /// Runs the brackets of one line through a stack; returns the column where the stack falls back to depth
        /// want (the bracket that opened the block closes), -1 when it does not.
        /// </summary>
        static int Brackets(SourceKind k, string s, BracketScan sc, List<char> stack, int want) {
            string br = k.Brackets;
            string line = k.LineComment;
            string bo = k.BlockComment != null ? k.BlockComment[0] : null;
            string bc = k.BlockComment != null ? k.BlockComment[1] : null;
            sc.InString = '\0';             // strings do not run over line ends here
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (sc.InComment) {
                    if (bc != null && string.CompareOrdinal(s, i, bc, 0, bc.Length) == 0) {
                        sc.InComment = false;
                        i += bc.Length - 1;
                    }
                    continue;
                }
                if (sc.InString != '\0') {
                    if (c == '\\') {
                        i++;
                    } else if (c == sc.InString) {
                        sc.InString = '\0';
                    }
                    continue;
                }
                if (line != null && line.Length > 0 && string.CompareOrdinal(s, i, line, 0, line.Length) == 0) {
                    return -1;
                }
                if (bo != null && string.CompareOrdinal(s, i, bo, 0, bo.Length) == 0) {
                    sc.InComment = true;
                    i += bo.Length - 1;
                    continue;
                }
                if (c == '"' || c == '`' || (c == '\'' && !(i > 0 && char.IsLetterOrDigit(s[i - 1])))) {
                    sc.InString = c;
                    continue;
                }
                int p = br.IndexOf(c);
                if (p < 0) {
                    continue;
                }
                if (p % 2 == 0) {
                    stack.Add(c);
                } else if (stack.Count > 0) {
                    stack.RemoveAt(stack.Count - 1);
                    if (want >= 0 && stack.Count == want) {
                        return i;
                    }
                }
            }
            return -1;
        }

        /// <summary>The last line of the block below a line (deeper indentation); -1 when the line has none.</summary>
        static int IndentEnd(List<string> lines, int l, int tabSize) {
            int ind = IndentOf(lines[l], tabSize);
            if (ind < 0) {
                return -1;
            }
            int end = -1;
            for (int i = l + 1; i < lines.Count; i++) {
                int n = IndentOf(lines[i], tabSize);
                if (n < 0) {
                    continue;
                }
                if (n <= ind) {
                    break;
                }
                end = i;
            }
            return end;
        }

        /// <summary>The column of the first character of a line (tabs to tabSize stops); -1 for a blank line.</summary>
        static int IndentOf(string s, int tabSize) {
            int col = 0;
            for (int i = 0; i < s.Length; i++) {
                if (s[i] == ' ') {
                    col++;
                } else if (s[i] == '\t') {
                    col = (col / tabSize + 1) * tabSize;
                } else {
                    return col;
                }
            }
            return -1;
        }

        /// <summary>e, then the other open editors of this language (each text once, split views share one).</summary>
        protected List<EditorBox> Texts(EditorBox e) {
            List<EditorBox> l = new List<EditorBox>();
            List<List<string>> seen = new List<List<string>>();
            l.Add(e);
            seen.Add(e.Lines);
            for (int i = 0; i < e.App.Windows.Count; i++) {
                EditorWindow o = e.App.Windows[i] as EditorWindow;
                if (o != null && o.Current.Kind == Kind && !seen.Contains(o.Current.Lines)) {
                    seen.Add(o.Current.Lines);
                    l.Add(o.Current);
                }
            }
            return l;
        }

        /// <summary>A plain completion item.</summary>
        static CompletionItem Item(string label, CompletionKind kind, string detail) {
            CompletionItem it = new CompletionItem();
            it.Label = label;
            it.Kind = kind;
            it.Detail = detail;
            return it;
        }

        /// <summary>The first line of a snippet body, its places shown by their default text.</summary>
        static string FirstLine(string body) {
            if (body == null) {
                return null;
            }
            List<SnipStop> stops = new List<SnipStop>();
            string s = Snippets.Expand(body, "", " ", stops);
            int nl = s.IndexOf('\n');
            return nl < 0 ? s : s.Substring(0, nl) + " ...";
        }
    }

    /// <summary>The language services of the modules.</summary>
    public static class LanguageServices {
        static readonly Dictionary<SourceKind, LanguageService> _by = new Dictionary<SourceKind, LanguageService>();
        static readonly object Lock = new object();

        /// <summary>The program's index of project files that completion asks too; null: the open texts only.</summary>
        public static ICompletionIndex Index;

        /// <summary>The service of a module (a LanguageService made on first use unless Set gave another).</summary>
        public static LanguageService For(SourceKind kind) {
            lock (Lock) {
                LanguageService s;
                if (!_by.TryGetValue(kind, out s)) {
                    s = new LanguageService(kind);
                    _by[kind] = s;
                }
                return s;
            }
        }

        /// <summary>Puts a program's own service in place for its module (service.Kind).</summary>
        public static void Set(LanguageService service) {
            lock (Lock) {
                _by[service.Kind] = service;
            }
        }
    }
}
