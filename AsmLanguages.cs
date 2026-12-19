// The editor's assembler languages as plain data: one entry per processor family (its registers and its source
// files), sent by the assembler as `njbuild languages --json` and registered here, so the editor colours every CPU
// without linking an assembler.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>One kind of source file of a processor family.</summary>
    public sealed class AsmSource {
        /// <summary>the names of the language module (space separated): family, arch, extensions</summary>
        public string Names;
        /// <summary>file extensions with the dot</summary>
        public string[] Extensions;
        /// <summary>the --arch of these files</summary>
        public string Arch;
        /// <summary>the board a build uses when no target is chosen, null: none</summary>
        public string Board;
    }

    /// <summary>One processor family for the editor.</summary>
    public sealed class AsmLanguage {
        /// <summary>family name (z80, m68k, ...)</summary>
        public string Family;
        /// <summary>arch and CPU names an "arch" line may use (space separated)</summary>
        public string Names;
        /// <summary>register names and condition codes (space separated)</summary>
        public string Registers;
        /// <summary>numbered registers: "PREFIXES:MAX" groups, e.g. "x f v:31 ft:11" (null: none)</summary>
        public string Numbered;
        /// <summary>the painter: null for the common assembler painter, "picoblaze" or "p2"</summary>
        public string Style;
        /// <summary>what starts a comment (null: the painter's own)</summary>
        public string LineComment;
        /// <summary>style picoblaze/p2: the instruction names</summary>
        public string[] Mnemonics;
        /// <summary>style p2: the condition prefixes (if_z, _ret_ ...)</summary>
        public string[] Conditions;
        /// <summary>The source file kinds of the language.</summary>
        public AsmSource[] Sources;
    }

    /// <summary>Registers AsmLanguage entries with the editor (AsmDialects and SourceKinds).</summary>
    public static class AsmLanguages {

        /// <summary>Registers one family: its register dialect and one language module per kind of source file.</summary>
        public static void Register(AsmLanguage l) {
            if (l.Style == "picoblaze" || l.Style == "p2") {
                RegisterStyled(l);
                return;
            }
            if ((l.Registers != null && l.Registers.Length > 0) || l.Numbered != null) {
                string spec = l.Numbered;
                WordTest test = spec == null ? null : delegate(string w) { return NumberedSpec(w, spec); };
                AsmDialects.Register(new AsmDialect(l.Family, l.Names ?? "", l.Registers ?? "", test));
            }
            AsmSource[] src = l.Sources ?? new AsmSource[0];
            for (int k = 0; k < src.Length; k++) {
                SourceKind kind = new SourceKind(src[k].Names, Lang.Asm, string.Join(" ", src[k].Extensions),
                    delegate(string s, byte[] a, Theme t, ref int st) { Highlight.Line(Lang.Asm, s, a, t, ref st); },
                    true, src[k].Board);
                kind.Arch = src[k].Arch;
                SourceKinds.Register(kind);
            }
        }

        /// <summary>The families with a painter of their own (PicoBlaze, Propeller 2): their word lists and language module.</summary>
        static void RegisterStyled(AsmLanguage l) {
            LinePainter paint;
            if (l.Style == "picoblaze") {
                AddAll(PbHighlight.Mnemonics, l.Mnemonics);
                paint = PbHighlight.Line;
            } else {
                AddAll(P2Highlight.Mnemonics, l.Mnemonics);
                AddAll(P2Highlight.Conditions, l.Conditions);
                paint = P2Highlight.Line;
            }
            AsmSource[] src = l.Sources ?? new AsmSource[0];
            for (int k = 0; k < src.Length; k++) {
                SourceKind kind = new SourceKind(src[k].Names, Lang.Asm, string.Join(" ", src[k].Extensions), paint, true, src[k].Board);
                kind.LineComment = l.LineComment ?? kind.LineComment;
                if (l.Style == "p2") {
                    kind.Arch = src[k].Arch;
                }
                SourceKinds.Register(kind);
            }
        }

        /// <summary>Adds the words of a list (null: none) to a set.</summary>
        static void AddAll(HashSet<string> set, string[] words) {
            if (words == null) {
                return;
            }
            for (int i = 0; i < words.Length; i++) {
                set.Add(words[i]);
            }
        }

        /// <summary>True when the word matches one group of a "PREFIXES:MAX" spec ("x f v:31 ft:11": x0..x31, f0..f31, v0..v31, ft0..ft11).</summary>
        public static bool NumberedSpec(string w, string spec) {
            string[] groups = spec.Split(',');
            for (int i = 0; i < groups.Length; i++) {
                int colon = groups[i].LastIndexOf(':');
                if (colon > 0 && Numbered(w, groups[i].Substring(0, colon), int.Parse(groups[i].Substring(colon + 1), System.Globalization.CultureInfo.InvariantCulture))) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True for a prefix (one of the space separated list) followed by a number from 0 to max ("r12", "d7").</summary>
        public static bool Numbered(string w, string prefixes, int max) {
            string l = w.ToLowerInvariant();
            string[] p = prefixes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < p.Length; i++) {
                if (l.Length > p[i].Length && l.Length <= p[i].Length + 2 && l.StartsWith(p[i], StringComparison.Ordinal)) {
                    int n = 0;
                    bool digits = true;
                    for (int k = p[i].Length; k < l.Length; k++) {
                        if (l[k] < '0' || l[k] > '9') {
                            digits = false;
                            break;
                        }
                        n = n * 10 + (l[k] - '0');
                    }
                    if (digits && n <= max && !(l.Length == p[i].Length + 2 && l[p[i].Length] == '0')) {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
