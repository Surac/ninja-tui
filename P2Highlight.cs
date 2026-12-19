// Syntax colours of PASM2 source (.p2asm) for the editor's language module "p2": comments start with ' (or {...} on one line).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Colours one line of PASM2 source.</summary>
    public static class P2Highlight {
        static readonly string[] Directives = { "org", "orgh", "orgf", "org", "res", "byte", "word", "long", "alignl", "alignw", "fit", "equ", "times", "file", "dat", "con" };
        static readonly string[] Registers = { "ptra", "ptrb", "pa", "pb", "dira", "dirb", "outa", "outb", "ina", "inb", "ijmp1", "ijmp2", "ijmp3", "iret1", "iret2", "iret3", "pr0", "pr1", "pr2", "pr3", "pr4", "pr5", "pr6", "pr7" };

        /// <summary>True for characters of names and numbers.</summary>
        static bool IdChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '$' || c == '%';
        }

        /// <summary>True when the word is in the list.</summary>
        static bool In(string[] list, string w) {
            for (int i = 0; i < list.Length; i++) {
                if (string.Equals(list[i], w, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The instruction names and the conditions (if_z, _ret_ ...), from the assembler's language list (AsmLanguages).</summary>
        public static readonly HashSet<string> Mnemonics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The condition prefixes (if_z, _ret_ ...).</summary>
        public static readonly HashSet<string> Conditions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Comment ', labels, conditions (if_z, _ret_), instructions, directives, registers, numbers.</summary>
        public static void Line(string s, byte[] a, Theme t, ref int state) {
            for (int k = 0; k < s.Length; k++) {
                a[k] = t.EditText;
            }
            int i = 0;
            bool mnemonic = true;
            while (i < s.Length) {
                char c = s[i];
                if (c == '\'') {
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
                    bool startOfLine = i == 0;
                    if (startOfLine && !Mnemonics.Contains(w) && !Conditions.Contains(w) && !In(Directives, w)) {
                        i = j;                  // a label in the first column
                        continue;
                    }
                    if (Conditions.Contains(w) && mnemonic) {
                        Fill(a, i, j, t.EditDirective);
                    } else if (mnemonic && Mnemonics.Contains(w)) {
                        Fill(a, i, j, t.EditKeyword);
                        mnemonic = false;
                    } else if (mnemonic && In(Directives, w)) {
                        Fill(a, i, j, t.EditDirective);
                        mnemonic = false;
                    } else if (In(Registers, w)) {
                        Fill(a, i, j, t.EditRegister);
                    } else if (char.IsDigit(w[0]) || w[0] == '$' || w[0] == '%') {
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
            for (int k = from; k < to && k < a.Length; k++) {
                a[k] = v;
            }
        }
    }
}
