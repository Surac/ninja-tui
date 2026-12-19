// Syntax colours of PicoBlaze source (KCPSM6 syntax) for the editor's language module "picoblaze" (style "picoblaze"
// of AsmLanguages; the instruction names come from the assembler).
using System;
using System.Collections.Generic;

namespace NjTui {

    // Colours one line of KCPSM6 source.
    public static class PbHighlight {
        static readonly HashSet<string> Directives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "ADDRESS", "CONSTANT", "NAMEREG", "STRING", "TABLE", "INST", "INCLUDE", "DEFAULT_JUMP", "ARCH", "MEMSIZE", "SCRATCHPAD"
        };

        // True for characters of names, numbers and suffixes ('d, 'b, 'upper ...).
        static bool IdChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '#' || c == '&' || c == '@' || c == '\'';
        }

        // True for a register name s0-sF.
        static bool IsReg(string w) {
            return w.Length == 2 && (w[0] == 's' || w[0] == 'S') && Uri.IsHexDigit(w[1]);
        }

        // True for a number: hex digits alone, or with 'd / 'b.
        static bool IsNumber(string w) {
            string n = w;
            if (n.EndsWith("'d", StringComparison.OrdinalIgnoreCase) || n.EndsWith("'b", StringComparison.OrdinalIgnoreCase)) {
                n = n.Substring(0, n.Length - 2);
            } else if (n.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                n = n.Substring(2);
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

        // The instruction names (from the assembler's language list, AsmLanguages), case ignored.
        public static readonly HashSet<string> Mnemonics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Comment ';', strings, label, instruction or directive (first word), registers, numbers.
        public static void Line(string s, byte[] a, Theme t, ref int state) {
            for (int k = 0; k < s.Length; k++) {
                a[k] = t.EditText;
            }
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
                    string w = s.Substring(i, j - i);
                    if (j < s.Length && s[j] == ':') {
                        i = j + 1;              // a label
                        continue;
                    }
                    if (first) {
                        Fill(a, i, j, Directives.Contains(w) ? t.EditDirective : Mnemonics.Contains(w) ? t.EditKeyword : t.EditText);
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

        // Paints a range.
        static void Fill(byte[] a, int from, int to, byte v) {
            for (int k = from; k < to && k < a.Length; k++) {
                a[k] = v;
            }
        }
    }
}
