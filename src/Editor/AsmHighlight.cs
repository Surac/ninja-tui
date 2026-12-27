// The assembler painter of the editor: comment ';', strings, numbers, labels,
// the first word as mnemonic or directive, the registers of the line state's dialect (AsmDialects); an "arch NAME"
// line sets the dialect for the lines below.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Colours assembler source one line at a time.</summary>
    public static class AsmHighlight {
        static readonly HashSet<string> AsmRegs = Words(UiData.Words("syntax/words/asm-registers.txt"));
        static readonly HashSet<string> AsmDirectives = Words(UiData.Words("syntax/words/asm-directives.txt"));
        static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> RegWords = AsmRegs.GetAlternateLookup<ReadOnlySpan<char>>();
        static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> DirectiveWords = AsmDirectives.GetAlternateLookup<ReadOnlySpan<char>>();
        /// <summary>The directives of the common assembler syntax, sorted (completion).</summary>
        public static string[] DirectiveList() {
            string[] a = new string[AsmDirectives.Count];
            AsmDirectives.CopyTo(a);
            Array.Sort(a, StringComparer.Ordinal);
            return a;
        }

        /// <summary>The registers of a dialect (null: the x86 and RISC-V names of the common module), for completion.</summary>
        public static IEnumerable<string> RegisterList(AsmDialect d) {
            return d != null ? d.Regs : AsmRegs;
        }

        /// <summary>A set of words, case ignored.</summary>
        static HashSet<string> Words(string[] w) {
            return new HashSet<string>(w, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Fills attrs (one per character) for a line; state carries the dialect of an "arch" line.</summary>
        public static void Line(string s, byte[] attrs, Theme t, ref int state) {
            attrs.AsSpan(0, s.Length).Fill(t.EditText);
            Asm(s, attrs, t, ref state);
        }

        /// <summary>Paints a range.</summary>
        static void Paint(byte[] a, int from, int to, byte v) {
            to = Math.Min(to, a.Length);
            if (from < to) {
                a.AsSpan(from, to - from).Fill(v);
            }
        }

        /// <summary>True for identifier characters of assembler source.</summary>
        static bool IdChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '$' || c == '%' || c == '@' || c == '?' || c == '#';
        }

        /// <summary>
        /// Assembler: comment ';', strings, numbers, label, the first word (mnemonic or directive), registers of the
        /// line state's dialect (AsmDialects); an "arch NAME" line sets the dialect for the lines below.
        /// </summary>
        static void Asm(string s, byte[] a, Theme t, ref int state) {
            int i = 0;
            bool first = true;
            bool arch = false;
            AsmDialect dialect = AsmDialects.OfState(state);
            while (i < s.Length) {
                char c = s[i];
                if (c == (dialect != null ? dialect.Comment : ';')) {
                    Paint(a, i, s.Length, t.EditComment);
                    return;
                }
                if (c == '"' || c == '\'' || c == '`') {
                    int j = i + 1;
                    while (j < s.Length && s[j] != c) {
                        if (s[j] == '\\' && c == '`') {
                            j++;
                        }
                        j++;
                    }
                    Paint(a, i, j + 1, t.EditString);
                    i = j + 1;
                    continue;
                }
                if (IdChar(c)) {
                    int j = i;
                    while (j < s.Length && IdChar(s[j])) {
                        j++;
                    }
                    if (j < s.Length && s[j] == '\'' && dialect != null && dialect.Regs.GetAlternateLookup<ReadOnlySpan<char>>().Contains(s.AsSpan(i, j - i + 1))) {
                        j++;                                    // Z80 af'
                    }
                    ReadOnlySpan<char> w = s.AsSpan(i, j - i);
                    bool label = j < s.Length && s[j] == ':';
                    if (char.IsDigit(c) || (c == '$' && w.Length > 1 && Uri.IsHexDigit(w[1]))) {
                        Paint(a, i, j, t.EditNumber);
                    } else if (c == '%') {
                        Paint(a, i, j, t.EditDirective);
                        first = false;
                    } else if (label) {
                        Paint(a, i, j + 1, t.EditText);
                        j++;
                    } else if (first) {
                        Paint(a, i, j, DirectiveWords.Contains(w) ? t.EditDirective : t.EditKeyword);
                        first = false;
                        arch = w.Equals("arch", StringComparison.OrdinalIgnoreCase);
                    } else if (arch) {
                        state = AsmDialects.StateOf(w.ToString());
                        arch = false;
                    } else if (IsAsmReg(dialect, w)) {
                        Paint(a, i, j, t.EditRegister);
                    } else if (DirectiveWords.Contains(w)) {
                        Paint(a, i, j, t.EditDirective);
                    }
                    i = j;
                    continue;
                }
                i++;
            }
        }

        /// <summary>A register of the dialect (null: x86 and RISC-V names); "d0.w" and "af'" count by their register name.</summary>
        static bool IsAsmReg(AsmDialect d, ReadOnlySpan<char> w) {
            if (d == null) {
                return RegWords.Contains(w) || IsVecReg(w);
            }
            if (d.Register(w, null)) {
                return true;
            }
            int dot = w.IndexOf('.');
            if (dot > 0 && d.Register(w.Slice(0, dot), null)) {
                return true;
            }
            return false;
        }

        static readonly string[] VecPrefixes = { "xmm", "ymm", "zmm", "tmm", "k", "x", "f", "v", "ft", "fs", "fa" };

        /// <summary>xmm0..31, ymm, zmm, k0-7, RISC-V x0-x31, f0-f31, v0-v31 (case ignored).</summary>
        static bool IsVecReg(ReadOnlySpan<char> w) {
            if (w.Length < 2 || w.Length > 5 || !char.IsDigit(w[w.Length - 1])) {
                return false;
            }
            for (int p = 0; p < VecPrefixes.Length; p++) {
                string pre = VecPrefixes[p];
                if (w.Length > pre.Length && w.Length <= pre.Length + 2 && w.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) {
                    bool digits = true;
                    for (int i = pre.Length; i < w.Length; i++) {
                        if (w[i] < '0' || w[i] > '9') {
                            digits = false;
                        }
                    }
                    if (digits) {
                        return true;
                    }
                }
            }
            return false;
        }

    }
}
