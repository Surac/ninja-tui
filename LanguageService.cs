// The language service: what nj-tui knows about a language, behind one object per language module, shaped like the
// Language Server Protocol but in the process. It answers completion (snippets, keywords from the grammar and the
// module, symbols and words of the open texts), the symbols of a text, the definitions and the references of a name
// over the open texts. LanguageServices.For gives the service of a module (made on first use); a program replaces
// it for one language with LanguageServices.Set (its own analysis, or a client of a real language server).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What a completion item is.</summary>
    public enum CompletionKind {
        /// <summary>a word that stands in an open text</summary>
        Word,
        /// <summary>a word of the language</summary>
        Keyword,
        /// <summary>a named thing of an open text (function, class ...)</summary>
        Symbol,
        /// <summary>a snippet: a piece of code with places to fill in</summary>
        Snippet,
    }

    /// <summary>One proposal of a completion.</summary>
    public sealed class CompletionItem {
        /// <summary>The word that replaces the typed part (a snippet's prefix).</summary>
        public string Label;
        /// <summary>What it is.</summary>
        public CompletionKind Kind;
        /// <summary>A short word shown beside the label ("snippet", "keyword", "function", "word").</summary>
        public string Detail;
        /// <summary>A line about it for the status line (a snippet's description or first line); null: none.</summary>
        public string Info;
        /// <summary>The snippet body that is expanded in place of the label (Snippets format); null: the label is inserted.</summary>
        public string Snippet;
    }

    /// <summary>A place in an open text: a definition or a reference.</summary>
    public sealed class SourceLocation {
        /// <summary>The editor that holds the text.</summary>
        public EditorWindow View;
        /// <summary>Line (0-based).</summary>
        public int Line;
        /// <summary>Column of the name (0-based).</summary>
        public int Col;
        /// <summary>Length of the name.</summary>
        public int Length;
        /// <summary>What it is ("function", "class" ...; "" for a reference).</summary>
        public string Kind;
    }

    /// <summary>The language service of one language module; the methods are virtual so a program can refine them.</summary>
    public class LanguageService {
        /// <summary>The module served.</summary>
        public readonly SourceKind Kind;
        /// <summary>Texts longer than this many lines are not scanned for symbols or references (outline limit by default).</summary>
        public int MaxLines = SourceOutline.MaxLines;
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
        public virtual List<CompletionItem> Complete(EditorWindow e, string prefix, int line, int col) {
            List<CompletionItem> items = new List<CompletionItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> snips = Snippets.Prefixes(Kind.Name);
            for (int i = 0; i < snips.Count; i++) {
                if (snips[i].StartsWith(prefix, StringComparison.Ordinal) && seen.Add(snips[i])) {
                    CompletionItem it = new CompletionItem();
                    it.Label = snips[i];
                    it.Kind = CompletionKind.Snippet;
                    it.Detail = "snippet";
                    it.Snippet = Snippets.Find(Kind.Name, snips[i]);
                    it.Info = Snippets.About(Kind.Name, snips[i]) ?? FirstLine(it.Snippet);
                    items.Add(it);
                }
            }
            seen.Clear();                               // a keyword may share its word with a snippet
            seen.Add(prefix);
            List<string> keys = Keywords();
            for (int i = 0; i < keys.Count; i++) {
                if (keys[i].Length > prefix.Length && keys[i].StartsWith(prefix, StringComparison.Ordinal) && seen.Add(keys[i])) {
                    items.Add(Item(keys[i], CompletionKind.Keyword, "keyword"));
                }
            }
            List<EditorWindow> texts = Texts(e);
            for (int t = 0; t < texts.Count; t++) {
                List<SourceSymbol> syms = Symbols(texts[t].Lines);
                for (int i = 0; i < syms.Count; i++) {
                    string n = syms[i].Name;
                    if (n.Length > prefix.Length && n.StartsWith(prefix, StringComparison.Ordinal) && seen.Add(n)) {
                        items.Add(Item(n, CompletionKind.Symbol, syms[i].Kind.Length > 0 ? syms[i].Kind : "symbol"));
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
        public virtual List<SourceLocation> Definitions(EditorWindow e, string name) {
            List<SourceLocation> found = new List<SourceLocation>();
            List<EditorWindow> texts = Texts(e);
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
        public virtual List<SourceLocation> References(EditorWindow e, string name) {
            List<SourceLocation> found = new List<SourceLocation>();
            List<EditorWindow> texts = Texts(e);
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
                    if (Kind.Paint != null) {
                        if (attrs.Length < s.Length + 1) {
                            attrs = new byte[s.Length * 2 + 1];
                        }
                        Kind.Paint(s, attrs, th, ref state);
                    }
                    int at = s.IndexOf(name, StringComparison.Ordinal);
                    while (at >= 0) {
                        int end = at + name.Length;
                        bool whole = (at == 0 || !EditorWindow.IsWordChar(s[at - 1])) && (end >= s.Length || !EditorWindow.IsWordChar(s[end]));
                        bool code = Kind.Paint == null || attrs[at] != th.EditComment && attrs[at] != th.EditString;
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

        /// <summary>e, then the other open editors of this language (each text once, split views share one).</summary>
        protected List<EditorWindow> Texts(EditorWindow e) {
            List<EditorWindow> l = new List<EditorWindow>();
            List<List<string>> seen = new List<List<string>>();
            l.Add(e);
            seen.Add(e.Lines);
            for (int i = 0; i < e.App.Windows.Count; i++) {
                EditorWindow o = e.App.Windows[i] as EditorWindow;
                if (o != null && o.Kind == Kind && !seen.Contains(o.Lines)) {
                    seen.Add(o.Lines);
                    l.Add(o);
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
