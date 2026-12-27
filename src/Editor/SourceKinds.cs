// Language modules of the editor and the IDE. Each module says which files it takes, how their lines are coloured,
// whether they are program code (breakpoint margin, debugger) and, for processors that need one, which board a build
// uses when no target is chosen. A new language or processor registers one module here; editor, help viewer and IDE
// ask the registry instead of testing file extensions themselves.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What a language says a character of a line is (SourceKind.Classify).</summary>
    public enum TextClass {
        /// <summary>Plain code and text</summary>
        Text,
        /// <summary>In a comment</summary>
        Comment,
        /// <summary>In a string or character literal</summary>
        String,
        /// <summary>A number or constant</summary>
        Number,
        /// <summary>A keyword</summary>
        Keyword,
        /// <summary>A name or directive the grammar marks</summary>
        Name,
        /// <summary>A processor register</summary>
        Register,
        /// <summary>Marked as an error by the grammar</summary>
        Error
    }

    /// <summary>Colours one line: attrs gets one attribute per character; state carries open block comments to the next line.</summary>
    public delegate void LinePainter(string line, byte[] attrs, Theme t, ref int state);

    /// <summary>
    /// Colours one line as LinePainter does, for one thread of its own, and adds the named things of the line to symbols
    /// (null: not wanted; a module without its own scanner adds none).
    /// </summary>
    public delegate void LineScanner(string line, int number, byte[] attrs, Theme t, ref int state, List<SourceSymbol> symbols);

    /// <summary>One language module.</summary>
    public sealed class SourceKind {
        /// <summary>Short name</summary>
        public string Name { get; set; }
        /// <summary>The name and other names a Markdown code block may give</summary>
        public string[] Names { get; set; }
        /// <summary>The hand-written painter the module uses (Forth, C, Markdown; Plain for grammar and program modules)</summary>
        public Lang Lang { get; set; }
        /// <summary>File extensions with the dot, lower case</summary>
        public string[] Extensions { get; set; }
        /// <summary>Null: no colours</summary>
        public LinePainter Paint { get; set; }
        /// <summary>Program source: breakpoint margin and debugger</summary>
        public bool Code { get; set; }
        /// <summary>What starts a comment to the end of the line (Ctrl+/), null: none</summary>
        public string LineComment { get; set; }
        /// <summary>A line's colours depend on the lines above (C block comments, assembler arch lines)</summary>
        public bool Stateful { get; set; }
        /// <summary>What typing adds: opening and closing characters in turn, for example "()[]{}\"\"''" (null: nothing)</summary>
        public string Pairs { get; set; }
        /// <summary>The named things of a text (functions, classes ...) for Go to symbol; null: none</summary>
        public Func<List<string>, List<SourceSymbol>> Symbols { get; set; }
        /// <summary>The name shown in menus ("C++", "Python"); null: Name</summary>
        public string Title { get; set; }
        /// <summary>Opening and closing text of a block comment ({ "/*", "*/" }); null: none</summary>
        public string[] BlockComment { get; set; }
        /// <summary>Bracket pairs that make foldable blocks, opening and closing character in turn ("{}[]()"); null or "": none</summary>
        public string Brackets { get; set; }
        /// <summary>Regular expression of a line that opens a folding region ("#region"); null: none</summary>
        public string FoldStart { get; set; }
        /// <summary>Regular expression of a line that closes a folding region ("#endregion"); null: none</summary>
        public string FoldEnd { get; set; }
        /// <summary>Blocks are made by indentation only (Python, YAML): brackets do not fold</summary>
        public bool OffSide { get; set; }
        /// <summary>File names this module takes without looking at the extension ("Makefile", "Dockerfile")</summary>
        public string[] FileNames { get; set; } = new string[0];
        /// <summary>Regular expression the first line of a file matches for this module (a #! line); null: none</summary>
        public string FirstLine { get; set; }
        /// <summary>Root scope of the module's TextMate grammar ("source.cs"); null: a hand-written module</summary>
        public string Scope { get; set; }
        /// <summary>Words of the language that completion offers besides those LanguageService reads from the grammar; null: none</summary>
        public string[] Keywords { get; set; }

        /// <summary>Characters that belong to a word of this language besides letters, digits, _ and $ (CSS and Lisp: "-").</summary>
        public string WordChars { get; set; } = "";

        /// <summary>The second colour layer: what names mean (a program sets it; null: syntax colours only).</summary>
        public SemanticProvider Semantics { get; set; }

        /// <summary>Makes a scanner that shares nothing with other threads; null: Paint may run on several threads</summary>
        public Func<LineScanner> NewScanner { get; set; }

        /// <summary>A theme whose syntax colours are the numbers of TextClass.</summary>
        public static readonly Theme Probe = MakeProbe();

        /// <summary>Builds Probe.</summary>
        static Theme MakeProbe() {
            Theme p = new Theme();
            p.EditText = (byte)TextClass.Text;
            p.EditComment = (byte)TextClass.Comment;
            p.EditString = (byte)TextClass.String;
            p.EditNumber = (byte)TextClass.Number;
            p.EditKeyword = (byte)TextClass.Keyword;
            p.EditDirective = (byte)TextClass.Name;
            p.EditRegister = (byte)TextClass.Register;
            p.EditError = (byte)TextClass.Error;
            return p;
        }

        /// <summary>
        /// The class of each character of a line. state is the paint state at the line's start (0 at the top of a text) and
        /// comes back as the next line's; lines of a language with block comments or long strings are classified in order.
        /// </summary>
        public TextClass[] Classify(string line, ref int state) {
            TextClass[] r = new TextClass[line.Length];
            if (Paint == null) {
                return r;
            }
            byte[] attrs = new byte[line.Length + 1];
            Paint(line, attrs, Probe, ref state);
            for (int i = 0; i < r.Length; i++) {
                r[i] = attrs[i] <= (byte)TextClass.Error ? (TextClass)attrs[i] : TextClass.Text;
            }
            return r;
        }

        /// <summary>True for a character of a word of this language.</summary>
        public bool IsWordChar(char c) {
            return EditorBox.IsWordChar(c) || WordChars.IndexOf(c) >= 0;
        }

        /// <summary>The word at a column (also one that ends there) and where it starts; null when there is none.</summary>
        public string WordAt(string line, int column, out int start) {
            start = Math.Max(0, Math.Min(column, line.Length));
            if ((start >= line.Length || !IsWordChar(line[start])) && start > 0 && IsWordChar(line[start - 1])) {
                start--;
            }
            if (start >= line.Length || !IsWordChar(line[start])) {
                return null;
            }
            int end = start;
            while (start > 0 && IsWordChar(line[start - 1])) {
                start--;
            }
            while (end < line.Length && IsWordChar(line[end])) {
                end++;
            }
            return line.Substring(start, end - start);
        }

        /// <summary>Every place where word stands as a whole word; codeOnly leaves out comments and strings. View is null in the results.</summary>
        public List<SourceLocation> FindWord(IList<string> lines, string word, bool codeOnly) {
            List<SourceLocation> found = new List<SourceLocation>();
            if (string.IsNullOrEmpty(word)) {
                return found;
            }
            int state = 0;
            for (int k = 0; k < lines.Count; k++) {
                string s = lines[k];
                TextClass[] c = codeOnly ? Classify(s, ref state) : null;
                int at = s.IndexOf(word, StringComparison.Ordinal);
                while (at >= 0) {
                    int end = at + word.Length;
                    if ((at == 0 || !IsWordChar(s[at - 1])) && (end >= s.Length || !IsWordChar(s[end]))
                        && (c == null || c[at] != TextClass.Comment && c[at] != TextClass.String)) {
                        SourceLocation l = new SourceLocation();
                        l.Line = k;
                        l.Col = at;
                        l.Length = word.Length;
                        l.Kind = "";
                        found.Add(l);
                    }
                    at = s.IndexOf(word, end, StringComparison.Ordinal);
                }
            }
            return found;
        }

        /// <summary>A module.</summary>
        public SourceKind(string names, Lang lang, string extensions, LinePainter paint, bool code) {
            Names = names.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Name = Names[0];
            Lang = lang;
            Extensions = extensions.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Paint = paint;
            Code = code;
            LineComment = lang == Lang.Forth ? "\\" : lang == Lang.C ? "//" : null;
            if (lang == Lang.Asm) {
                LineComment = ";";
            }
            Stateful = lang == Lang.C || lang == Lang.Asm;
            Keywords = lang == Lang.Asm ? AsmHighlight.DirectiveList() : Highlight.KeywordList(lang);
        }
    }

    /// <summary>A named thing in a source text: where it is, its name and what it is.</summary>
    public sealed class SourceSymbol {
        /// <summary>Line (0-based).</summary>
        public int Line { get; set; }
        /// <summary>Column (0-based).</summary>
        public int Col { get; set; }
        /// <summary>The symbol's name.</summary>
        public string Name { get; set; }
        /// <summary>For example "function", "class"</summary>
        public string Kind { get; set; }
    }

    /// <summary>The registry of language modules.</summary>
    public static class SourceKinds {
        static readonly List<SourceKind> _all = new List<SourceKind>();
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SourceKind> _byExtension = new System.Collections.Concurrent.ConcurrentDictionary<string, SourceKind>();     // Of(): extension -> module, cleared by Register
        /// <summary>Plain text: no colors, no symbols.</summary>
        public static readonly SourceKind Plain = new SourceKind("text", Lang.Plain, "", null, false);

        /// <summary>The first module of a kind of text (Plain for Lang.Plain).</summary>
        public static SourceKind ForLang(Lang l) {
            if (l == Lang.Plain) {
                return Plain;                   // grammar modules are Lang.Plain too: plain text must not get one of them
            }
            for (int i = 0; i < _all.Count; i++) {
                if (_all[i].Lang == l) {
                    return _all[i];
                }
            }
            return Plain;
        }

        /// <summary>
        /// The built-in hand-written modules (a later registration of the same extension wins); a program adds its own
        /// with Register and gives them a LanguageService of their own with LanguageServices.Set.
        /// </summary>
        static SourceKinds() {
            Register(new SourceKind("forth fs fth 4th", Lang.Forth, ".fs .fth .4th .forth", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Forth, s, a, t, ref st); }, true));
            Register(new SourceKind("c h cpp c++", Lang.C, ".c .h .cpp .hpp .cc", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.C, s, a, t, ref st); }, true));
            Named("c").Pairs = "()[]{}\"\"''";
            Register(new SourceKind("markdown md", Lang.Markdown, ".md", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Markdown, s, a, t, ref st); }, false));
            Register(new SourceKind("asm nasm x86 riscv s gas", Lang.Asm, ".asm .s .inc .mac .nasm", AsmHighlight.Line, true));
        }

        /// <summary>Adds a module.</summary>
        public static void Register(SourceKind k) {
            _all.Add(k);
            _byExtension.Clear();
        }

        /// <summary>All modules in the order of registration.</summary>
        public static List<SourceKind> All {
            get { return _all; }
        }

        /// <summary>The name of a module for menus and the status line: its Title, else its name with a capital ("Plain Text" for Plain).</summary>
        public static string DisplayName(SourceKind k) {
            if (k == null || k == Plain || string.IsNullOrEmpty(k.Name)) {
                return "Plain Text";
            }
            if (k.Title != null) {
                return k.Title;
            }
            return char.ToUpperInvariant(k.Name[0]) + k.Name.Substring(1);
        }

        /// <summary>The module of a file (Plain when none takes its extension).</summary>
        public static SourceKind Of(string file) {
            if (file == null) {
                return Plain;
            }
            string e = System.IO.Path.GetExtension(file).ToLowerInvariant();
            SourceKind found;
            if (_byExtension.TryGetValue(e, out found)) {
                return found;
            }
            found = Plain;
            for (int i = _all.Count - 1; i >= 0; i--) {
                if (Array.IndexOf(_all[i].Extensions, e) >= 0) {
                    found = _all[i];
                    break;
                }
            }
            _byExtension[e] = found;
            return found;
        }

        /// <summary>
        /// The module of a name (the info string of a Markdown code block: "asm", "forth", "c", "picoblaze" ... or an
        /// extension without the dot); Plain when unknown.
        /// </summary>
        public static SourceKind Named(string name) {
            if (name == null) {
                return Plain;
            }
            string n = name.Trim().ToLowerInvariant();
            for (int i = _all.Count - 1; i >= 0; i--) {
                if (Array.IndexOf(_all[i].Names, n) >= 0 || Array.IndexOf(_all[i].Extensions, "." + n) >= 0) {
                    return _all[i];
                }
            }
            return Plain;
        }
    }
}
