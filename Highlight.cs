// Syntax colors for the editor: assembler (registers by dialect, AsmDialects.cs), Forth, C and Markdown.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Source languages the editor colors.</summary>
    public enum Lang {
        /// <summary>Plain text, no colors.</summary>
        Plain,
        /// <summary>Assembler (registers by dialect).</summary>
        Asm,
        /// <summary>Forth.</summary>
        Forth,
        /// <summary>C.</summary>
        C,
        /// <summary>Markdown.</summary>
        Markdown
    }

    /// <summary>Colors one line at a time; State carries open block comments from line to line (C).</summary>
    public static class Highlight {
        static readonly HashSet<string> AsmRegs = Words(
            "al cl dl bl ah ch dh bh ax cx dx bx sp bp si di eax ecx edx ebx esp ebp esi edi rax rcx rdx rbx rsp rbp rsi rdi " +
            "r8 r9 r10 r11 r12 r13 r14 r15 r8d r9d r10d r11d r12d r13d r14d r15d r8w r9w r10w r11w r12w r13w r14w r15w " +
            "r8b r9b r10b r11b r12b r13b r14b r15b spl bpl sil dil cs ds es fs gs ss rip eip ip cr0 cr2 cr3 cr4 dr0 dr1 dr2 dr3 dr6 dr7 " +
            "st0 st1 st2 st3 st4 st5 st6 st7 mm0 mm1 mm2 mm3 mm4 mm5 mm6 mm7 " +
            "zero ra gp tp t0 t1 t2 t3 t4 t5 t6 s0 s1 s2 s3 s4 s5 s6 s7 s8 s9 s10 s11 a0 a1 a2 a3 a4 a5 a6 a7 fp " +
            "byte word dword qword tword oword yword zword ptr rel abs short near far strict");
        static readonly HashSet<string> AsmDirectives = Words(
            "section segment global extern common bits org align alignb times equ db dw dd dq dt do dy dz resb resw resd resq " +
            "rest reso resy resz incbin struc endstruc istruc iend at default cpu arch option import export forth use " +
            "absolute float warning");
        static readonly HashSet<string> ForthWords = Words(
            ": ; code end-code if else then begin until while repeat again do ?do loop +loop leave unloop exit recurse " +
            "variable constant value create does> to immediate headerless [if] [else] [then] [ifdef] [ifndef] [defined] " +
            "[undefined] postpone literal ['] ' [char] char hex decimal allot , c, w, here");
        static readonly HashSet<string> CWords = Words(
            "auto break case char const continue default do double else enum extern float for goto if inline int long " +
            "register restrict return short signed sizeof static struct switch typedef union unsigned void volatile while " +
            "_Bool bool true false NULL uint8_t uint16_t uint32_t uint64_t int8_t int16_t int32_t int64_t size_t");

        /// <summary>The words of a hand-written language (C, Forth, assembler directives) for completion; null: none.</summary>
        public static string[] KeywordList(Lang l) {
            HashSet<string> h = l == Lang.C ? CWords : l == Lang.Forth ? ForthWords : l == Lang.Asm ? AsmDirectives : null;
            if (h == null) {
                return null;
            }
            string[] a = new string[h.Count];
            h.CopyTo(a);
            Array.Sort(a, StringComparer.Ordinal);
            return a;
        }

        /// <summary>A set of lower-case words.</summary>
        static HashSet<string> Words(string s) {
            HashSet<string> h = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] w = s.Split(' ');
            for (int i = 0; i < w.Length; i++) {
                if (w[i].Length > 0) {
                    h.Add(w[i]);
                }
            }
            return h;
        }

        /// <summary>Language from a file name.</summary>
        public static Lang Of(string file) {
            return SourceKinds.Of(file).Lang;
        }

        /// <summary>Fills attrs (one per character) for a line; state is 1 inside a C block comment.</summary>
        public static void Line(Lang lang, string s, byte[] attrs, Theme t, ref int state) {
            for (int i = 0; i < s.Length; i++) {
                attrs[i] = t.EditText;
            }
            switch (lang) {
                case Lang.Asm: Asm(s, attrs, t, ref state); break;
                case Lang.Forth: Forth(s, attrs, t); break;
                case Lang.C: CLine(s, attrs, t, ref state); break;
                case Lang.Markdown: Markdown(s, attrs, t); break;
            }
        }

        /// <summary>Paints a range.</summary>
        static void Paint(byte[] a, int from, int to, byte v) {
            for (int i = from; i < to && i < a.Length; i++) {
                a[i] = v;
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
                if (c == ';') {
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
                    string w = s.Substring(i, j - i);
                    if (j < s.Length && s[j] == '\'' && dialect != null && dialect.Regs.Contains(w + "'")) {
                        j++;                                    // Z80 af'
                        w += "'";
                    }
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
                        Paint(a, i, j, AsmDirectives.Contains(w) ? t.EditDirective : t.EditKeyword);
                        first = false;
                        arch = w.Equals("arch", StringComparison.OrdinalIgnoreCase);
                    } else if (arch) {
                        state = AsmDialects.StateOf(w);
                        arch = false;
                    } else if (IsAsmReg(dialect, w)) {
                        Paint(a, i, j, t.EditRegister);
                    } else if (AsmDirectives.Contains(w)) {
                        Paint(a, i, j, t.EditDirective);
                    }
                    i = j;
                    continue;
                }
                i++;
            }
        }

        /// <summary>A register of the dialect (null: x86 and RISC-V names); "d0.w" and "af'" count by their register name.</summary>
        static bool IsAsmReg(AsmDialect d, string w) {
            if (d == null) {
                return AsmRegs.Contains(w) || IsVecReg(w);
            }
            if (d.Register(w)) {
                return true;
            }
            int dot = w.IndexOf('.');
            if (dot > 0 && d.Register(w.Substring(0, dot))) {
                return true;
            }
            return false;
        }

        /// <summary>xmm0..31, ymm, zmm, k0-7, RISC-V x0-x31, f0-f31, v0-v31.</summary>
        static bool IsVecReg(string w) {
            string l = w.ToLowerInvariant();
            string[] pre = { "xmm", "ymm", "zmm", "tmm", "k", "x", "f", "v", "ft", "fs", "fa" };
            for (int p = 0; p < pre.Length; p++) {
                if (l.StartsWith(pre[p], StringComparison.Ordinal) && l.Length > pre[p].Length && l.Length <= pre[p].Length + 2) {
                    bool digits = true;
                    for (int i = pre[p].Length; i < l.Length; i++) {
                        if (!char.IsDigit(l[i])) {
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

        /// <summary>Forth: "\ " comments, "( )" comments, strings, numbers, defining and control words, CODE bodies as text.</summary>
        static void Forth(string s, byte[] a, Theme t) {
            int i = 0;
            bool defName = false;
            while (i < s.Length) {
                while (i < s.Length && s[i] == ' ' || i < s.Length && s[i] == '\t') {
                    i++;
                }
                if (i >= s.Length) {
                    break;
                }
                int j = i;
                while (j < s.Length && s[j] != ' ' && s[j] != '\t') {
                    j++;
                }
                string w = s.Substring(i, j - i);
                if (w == "\\") {
                    Paint(a, i, s.Length, t.EditComment);
                    return;
                }
                if (w == "(" || w == ".(") {
                    int e = s.IndexOf(')', j);
                    e = e < 0 ? s.Length : e + 1;
                    Paint(a, i, e, t.EditComment);
                    i = e;
                    continue;
                }
                if (w == ".\"" || w == "S\"" || w == "s\"" || w == "C\"" || w == "c\"" || w == "ABORT\"" || w == "abort\"") {
                    int e = j + 1 < s.Length ? s.IndexOf('"', j + 1) : -1;
                    e = e < 0 ? s.Length : e + 1;
                    Paint(a, i, j, t.EditKeyword);
                    Paint(a, j, e, t.EditString);
                    i = e;
                    continue;
                }
                if (defName) {
                    Paint(a, i, j, t.EditDirective);
                    defName = false;
                } else if (ForthWords.Contains(w)) {
                    Paint(a, i, j, t.EditKeyword);
                    string l = w.ToLowerInvariant();
                    defName = l == ":" || l == "code" || l == "variable" || l == "constant" || l == "value" || l == "create";
                } else if (IsNumber(w)) {
                    Paint(a, i, j, t.EditNumber);
                }
                i = j;
            }
        }

        /// <summary>Forth number forms: 123, -5, $FF, #10, %101, 'c'.</summary>
        static bool IsNumber(string w) {
            if (w.Length == 0) {
                return false;
            }
            int i = 0;
            if (w[0] == '$' || w[0] == '#' || w[0] == '%') {
                i = 1;
            }
            if (i < w.Length && w[i] == '-') {
                i++;
            }
            if (i >= w.Length) {
                return false;
            }
            for (; i < w.Length; i++) {
                if (!Uri.IsHexDigit(w[i])) {
                    return false;
                }
            }
            return char.IsDigit(w[w.Length - 1]) || w[0] == '$';
        }

        /// <summary>C: comments, strings, numbers, keywords, preprocessor lines.</summary>
        static void CLine(string s, byte[] a, Theme t, ref int state) {
            int i = 0;
            string trimmed = s.TrimStart();
            if (state == 0 && trimmed.StartsWith("#", StringComparison.Ordinal)) {
                Paint(a, 0, s.Length, t.EditDirective);
            }
            while (i < s.Length) {
                if (state == 1) {
                    int e = s.IndexOf("*/", i, StringComparison.Ordinal);
                    int end = e < 0 ? s.Length : e + 2;
                    Paint(a, i, end, t.EditComment);
                    if (e < 0) {
                        return;
                    }
                    state = 0;
                    i = end;
                    continue;
                }
                char c = s[i];
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') {
                    Paint(a, i, s.Length, t.EditComment);
                    return;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') {
                    state = 1;
                    continue;
                }
                if (c == '"' || c == '\'') {
                    int j = i + 1;
                    while (j < s.Length && s[j] != c) {
                        if (s[j] == '\\') {
                            j++;
                        }
                        j++;
                    }
                    Paint(a, i, j + 1, t.EditString);
                    i = j + 1;
                    continue;
                }
                if (char.IsLetterOrDigit(c) || c == '_') {
                    int j = i;
                    while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) {
                        j++;
                    }
                    string w = s.Substring(i, j - i);
                    if (char.IsDigit(c)) {
                        Paint(a, i, j, t.EditNumber);
                    } else if (CWords.Contains(w)) {
                        Paint(a, i, j, t.EditKeyword);
                    }
                    i = j;
                    continue;
                }
                i++;
            }
        }

        /// <summary>Markdown: headings, code spans and table bars.</summary>
        static void Markdown(string s, byte[] a, Theme t) {
            if (s.StartsWith("#", StringComparison.Ordinal)) {
                Paint(a, 0, s.Length, t.EditKeyword);
                return;
            }
            bool code = false;
            for (int i = 0; i < s.Length; i++) {
                if (s[i] == '`') {
                    code = !code;
                    a[i] = t.EditString;
                    continue;
                }
                if (code) {
                    a[i] = t.EditString;
                } else if (s[i] == '|') {
                    a[i] = t.EditDirective;
                }
            }
        }
    }
}
