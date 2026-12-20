// Hand-written syntax colors for the editor: Forth, C and Markdown (the TextMate grammars of Languages.cs cover the
// rest; a program adds its own languages with SourceKinds.Register and LanguageServices.Set).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Source languages the editor colors.</summary>
    public enum Lang {
        /// <summary>Plain text, no colors.</summary>
        Plain,
        /// <summary>Forth.</summary>
        Forth,
        /// <summary>C.</summary>
        C,
        /// <summary>Markdown.</summary>
        Markdown
    }

    /// <summary>Colors one line at a time; State carries open block comments from line to line (C).</summary>
    public static class Highlight {
        static readonly HashSet<string> ForthWords = Words(
            ": ; code end-code if else then begin until while repeat again do ?do loop +loop leave unloop exit recurse " +
            "variable constant value create does> to immediate headerless [if] [else] [then] [ifdef] [ifndef] [defined] " +
            "[undefined] postpone literal ['] ' [char] char hex decimal allot , c, w, here");
        static readonly HashSet<string> CWords = Words(
            "auto break case char const continue default do double else enum extern float for goto if inline int long " +
            "register restrict return short signed sizeof static struct switch typedef union unsigned void volatile while " +
            "_Bool bool true false NULL uint8_t uint16_t uint32_t uint64_t int8_t int16_t int32_t int64_t size_t");

        /// <summary>The words of a hand-written language (C, Forth) for completion; null: none.</summary>
        public static string[] KeywordList(Lang l) {
            HashSet<string> h = l == Lang.C ? CWords : l == Lang.Forth ? ForthWords : null;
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
