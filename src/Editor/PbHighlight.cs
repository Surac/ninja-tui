// Syntax colours of PicoBlaze source (KCPSM6 syntax) for a program's language module; the program fills in the
// instruction names (Mnemonics).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Colours one line of KCPSM6 source.</summary>
    public static class PbHighlight {
        static readonly HashSet<string> Directives = new HashSet<string>(UiData.Words("syntax/words/picoblaze-directives.txt"), StringComparer.OrdinalIgnoreCase);

        static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> DirectiveWords = Directives.GetAlternateLookup<ReadOnlySpan<char>>();

        /// <summary>The directives (completion).</summary>
        public static string[] DirectiveList() {
            string[] a = new string[Directives.Count];
            Directives.CopyTo(a);
            return a;
        }

        /// <summary>True for characters of names, numbers and suffixes ('d, 'b, 'upper ...).</summary>
        static bool IdChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '#' || c == '&' || c == '@' || c == '\'';
        }

        /// <summary>True for a register name s0-sF.</summary>
        static bool IsReg(ReadOnlySpan<char> w) {
            return w.Length == 2 && (w[0] == 's' || w[0] == 'S') && Uri.IsHexDigit(w[1]);
        }

        /// <summary>True for a number: hex digits alone, or with 'd / 'b.</summary>
        static bool IsNumber(ReadOnlySpan<char> w) {
            ReadOnlySpan<char> n = w;
            if (n.EndsWith("'d", StringComparison.OrdinalIgnoreCase) || n.EndsWith("'b", StringComparison.OrdinalIgnoreCase)) {
                n = n.Slice(0, n.Length - 2);
            } else if (n.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                n = n.Slice(2);
            }
            if (n.Length == 0) {
                return false;
            }
            for (int i = 0; i < n.Length; i++) {
                if (!Uri.IsHexDigit(n[i])) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The instruction names (from the family table, AsmLanguages), case ignored.</summary>
        public static readonly HashSet<string> Mnemonics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Comment ';', strings, label, instruction or directive (first word), registers, numbers.</summary>
        public static void Line(string s, byte[] a, Theme t, ref int state) {
            a.AsSpan(0, s.Length).Fill(t.EditText);
            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> mnemonics = Mnemonics.GetAlternateLookup<ReadOnlySpan<char>>();
            int i = 0;
            bool first = true;
            while (i < s.Length) {
                char c = s[i];
                if (c == ';') {
                    Fill(a, i, s.Length, t.EditComment);
                    return;
                }
                if (c == '"') {
                    int j = s.IndexOf('"', i + 1);
                    j = j < 0 ? s.Length : j + 1;
                    Fill(a, i, j, t.EditString);
                    i = j;
                    continue;
                }
                if (IdChar(c)) {
                    int j = i;
                    while (j < s.Length && IdChar(s[j])) {
                        j++;
                    }
                    ReadOnlySpan<char> w = s.AsSpan(i, j - i);
                    if (j < s.Length && s[j] == ':') {
                        i = j + 1;              // a label
                        continue;
                    }
                    if (first) {
                        Fill(a, i, j, DirectiveWords.Contains(w) ? t.EditDirective : mnemonics.Contains(w) ? t.EditKeyword : t.EditText);
                        first = false;
                    } else if (IsReg(w)) {
                        Fill(a, i, j, t.EditRegister);
                    } else if (IsNumber(w)) {
                        Fill(a, i, j, t.EditNumber);
                    }
                    i = j;
                    continue;
                }
                i++;
            }
        }

        /// <summary>Paints a range.</summary>
        static void Fill(byte[] a, int from, int to, byte v) {
            to = Math.Min(to, a.Length);
            if (from < to) {
                a.AsSpan(from, to - from).Fill(v);
            }
        }
    }
}
