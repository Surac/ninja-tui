// Language modules of the editor and the IDE. Each module says which files it takes, how their lines are coloured,
// whether they are program code (breakpoint margin, debugger) and, for processors that need one, which board a build
// uses when no target is chosen. A new language or processor registers one module here; editor, help viewer and IDE
// ask the registry instead of testing file extensions themselves.
using System;
using System.Collections.Generic;

namespace NjTui {

    // Colours one line: attrs gets one attribute per character; state carries open block comments to the next line.
    public delegate void LinePainter(string line, byte[] attrs, Theme t, ref int state);

    // One language module.
    public sealed class SourceKind {
        public string Name;             // short name
        public string[] Names;          // the name and other names a Markdown code block may give
        public Lang Lang;               // the kind of text (assembler, Forth, C, Markdown, plain)
        public string[] Extensions;     // file extensions with the dot, lower case
        public LinePainter Paint;       // null: no colours
        public bool Code;               // program source: breakpoint margin and debugger
        public string Board;            // the board a build uses when no target is chosen (null: the host or the target's)
        public string LineComment;      // what starts a comment to the end of the line (Ctrl+/), null: none
        public bool Stateful;           // a line's colours depend on the lines above (C block comments, assembler arch lines)
        public string Pairs;            // what typing adds: opening and closing characters in turn, for example "()[]{}\"\"''" (null: nothing)
        public Func<List<string>, List<SourceSymbol>> Symbols;   // the named things of a text (functions, classes ...) for Go to symbol; null: none
        public string Arch;             // assembler: the dialect (AsmDialects) of the file's own CPU, null: the editor's

        // A module.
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
        }
    }

    // A named thing in a source text: where it is, its name and what it is.
    public sealed class SourceSymbol {
        public int Line;
        public int Col;
        public string Name;
        public string Kind;                 // for example "function", "class"
    }

    // The registry of language modules.
    public static class SourceKinds {
        static readonly List<SourceKind> _all = new List<SourceKind>();
        public static readonly SourceKind Plain = new SourceKind("text", Lang.Plain, "", null, false, null);

        // The first module of a kind of text (Plain for Lang.Plain).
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

        // The built-in modules (a later registration of the same extension wins); a program adds its own with
        // Register (ninja: one module per CPU family, see Xasm.Cpu.CpuModules.RegisterEditor).
        static SourceKinds() {
            Register(new SourceKind("asm nasm x86 riscv s gas", Lang.Asm, ".asm .s .inc .mac .nasm", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Asm, s, a, t, ref st); }, true, null));
            Register(new SourceKind("forth fs fth 4th", Lang.Forth, ".fs .fth .4th .forth", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Forth, s, a, t, ref st); }, true, null));
            Register(new SourceKind("c h cpp c++", Lang.C, ".c .h .cpp .hpp .cc", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.C, s, a, t, ref st); }, true, null));
            Named("c").Pairs = "()[]{}\"\"''";
            Register(new SourceKind("markdown md", Lang.Markdown, ".md", delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Markdown, s, a, t, ref st); }, false, null));
        }

        // Adds a module.
        public static void Register(SourceKind k) {
            _all.Add(k);
        }

        // All modules in the order of registration.
        public static List<SourceKind> All {
            get { return _all; }
        }

        // The module of a file (Plain when none takes its extension).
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

        // The module of a name (the info string of a Markdown code block: "asm", "forth", "c", "picoblaze" ... or an
        // extension without the dot); Plain when unknown.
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
