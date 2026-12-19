// Language modules of the editor and the IDE. Each module says which files it takes, how their lines are coloured,
// whether they are program code (breakpoint margin, debugger) and, for processors that need one, which board a build
// uses when no target is chosen. A new language or processor registers one module here; editor, help viewer and IDE
// ask the registry instead of testing file extensions themselves.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Colours one line: attrs gets one attribute per character; state carries open block comments to the next line.</summary>
    public delegate void LinePainter(string line, byte[] attrs, Theme t, ref int state);

    /// <summary>One language module.</summary>
    public sealed class SourceKind {
        /// <summary>short name</summary>
        public string Name;
        /// <summary>the name and other names a Markdown code block may give</summary>
        public string[] Names;
        /// <summary>the kind of text (assembler, Forth, C, Markdown, plain)</summary>
        public Lang Lang;
        /// <summary>file extensions with the dot, lower case</summary>
        public string[] Extensions;
        /// <summary>null: no colours</summary>
        public LinePainter Paint;
        /// <summary>program source: breakpoint margin and debugger</summary>
        public bool Code;
        /// <summary>the board a build uses when no target is chosen (null: the host or the target's)</summary>
        public string Board;
        /// <summary>what starts a comment to the end of the line (Ctrl+/), null: none</summary>
        public string LineComment;
        /// <summary>a line's colours depend on the lines above (C block comments, assembler arch lines)</summary>
        public bool Stateful;
        /// <summary>what typing adds: opening and closing characters in turn, for example "()[]{}\"\"''" (null: nothing)</summary>
        public string Pairs;
        /// <summary>the named things of a text (functions, classes ...) for Go to symbol; null: none</summary>
        public Func<List<string>, List<SourceSymbol>> Symbols;
        /// <summary>assembler: the dialect (AsmDialects) of the file's own CPU, null: the editor's</summary>
        public string Arch;
        /// <summary>the name shown in menus ("C++", "Python"); null: Name</summary>
        public string Title;
        /// <summary>opening and closing text of a block comment ({ "/*", "*/" }); null: none</summary>
        public string[] BlockComment;
        /// <summary>bracket pairs that make foldable blocks, opening and closing character in turn ("{}[]()"); null or "": none</summary>
        public string Brackets;
        /// <summary>regular expression of a line that opens a folding region ("#region"); null: none</summary>
        public string FoldStart;
        /// <summary>regular expression of a line that closes a folding region ("#endregion"); null: none</summary>
        public string FoldEnd;
        /// <summary>blocks are made by indentation only (Python, YAML): brackets do not fold</summary>
        public bool OffSide;
        /// <summary>file names this module takes without looking at the extension ("Makefile", "Dockerfile")</summary>
        public string[] FileNames = new string[0];
        /// <summary>regular expression the first line of a file matches for this module (a #! line); null: none</summary>
        public string FirstLine;
        /// <summary>root scope of the module's TextMate grammar ("source.cs"); null: a hand-written module</summary>
        public string Scope;
        /// <summary>words of the language that completion offers besides those LanguageService reads from the grammar; null: none</summary>
        public string[] Keywords;

        /// <summary>A module.</summary>
        public SourceKind(string names, Lang lang, string extensions, LinePainter paint, bool code, string board) {
            Names = names.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Name = Names[0];
            Lang = lang;
            Extensions = extensions.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Paint = paint;
            Code = code;
            Board = board;
            LineComment = lang == Lang.Asm ? ";" : lang == Lang.Forth ? "\\" : lang == Lang.C ? "//" : null;
            Stateful = lang == Lang.C || lang == Lang.Asm;
            Keywords = Highlight.KeywordList(lang);
        }
    }

    /// <summary>A named thing in a source text: where it is, its name and what it is.</summary>
    public sealed class SourceSymbol {
        /// <summary>Line (0-based).</summary>
        public int Line;
        /// <summary>Column (0-based).</summary>
        public int Col;
        /// <summary>The symbol's name.</summary>
        public string Name;
        /// <summary>for example "function", "class"</summary>
        public string Kind;
    }

    /// <summary>The registry of language modules.</summary>
    public static class SourceKinds {
        static readonly List<SourceKind> _all = new List<SourceKind>();
        /// <summary>Plain text: no colors, no symbols.</summary>
        public static readonly SourceKind Plain = new SourceKind("text", Lang.Plain, "", null, false, null);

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
        /// The built-in modules (a later registration of the same extension wins); a program adds its own with
        /// Register (ninja: one module per CPU family, see Xasm.Cpu.CpuModules.RegisterEditor).
        /// </summary>
        static SourceKinds() {
            Register(new SourceKind("asm nasm x86 riscv s gas", Lang.Asm, ".asm .s .inc .mac .nasm", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Asm, s, a, t, ref st); }, true, null));
            Register(new SourceKind("forth fs fth 4th", Lang.Forth, ".fs .fth .4th .forth", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Forth, s, a, t, ref st); }, true, null));
            Register(new SourceKind("c h cpp c++", Lang.C, ".c .h .cpp .hpp .cc", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.C, s, a, t, ref st); }, true, null));
            Named("c").Pairs = "()[]{}\"\"''";
            Register(new SourceKind("markdown md", Lang.Markdown, ".md", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Markdown, s, a, t, ref st); }, false, null));
        }

        /// <summary>Adds a module.</summary>
        public static void Register(SourceKind k) {
            _all.Add(k);
        }

        /// <summary>All modules in the order of registration.</summary>
        public static List<SourceKind> All {
            get { return _all; }
        }

        /// <summary>The name of a module for menus and the status line: its Title, else its name with a capital ("Plain text" for Plain).</summary>
        public static string DisplayName(SourceKind k) {
            if (k == null || k == Plain || string.IsNullOrEmpty(k.Name)) {
                return "Plain text";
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
            for (int i = _all.Count - 1; i >= 0; i--) {
                if (Array.IndexOf(_all[i].Extensions, e) >= 0) {
                    return _all[i];
                }
            }
            return Plain;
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
