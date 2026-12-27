// Syntax colours of PASM2 source (.p2asm) for a program's language module of the Propeller 2: comments start with ' (or {...} on one line).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Colours one line of PASM2 source.</summary>
    public static class P2Highlight {
        static readonly string[] Directives = UiData.Words("syntax/words/p2-directives.txt");
        static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> RegisterWords = new HashSet<string>(UiData.Words("syntax/words/p2-registers.txt"), StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();
        static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> DirectiveWords = new HashSet<string>(Directives, StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();

        /// <summary>True for characters of names and numbers.</summary>
        static bool IdChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '$' || c == '%';
        }

        /// <summary>The directives (completion).</summary>
        public static string[] DirectiveList() {
            return Directives;
        }

        /// <summary>True for an instruction, condition or directive (not a label at the start of a line).</summary>
        public static bool IsWord(string w) {
            return Mnemonics.Contains(w) || Conditions.Contains(w) || DirectiveWords.Contains(w);
        }

        /// <summary>The instruction names and the conditions (if_z, _ret_ ...), from the family table (AsmLanguages).</summary>
        public static readonly HashSet<string> Mnemonics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The condition prefixes (if_z, _ret_ ...).</summary>
        public static readonly HashSet<string> Conditions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Comment ', labels, conditions (if_z, _ret_), instructions, directives, registers, numbers.</summary>
        public static void Line(string s, byte[] a, Theme t, ref int state) {
            a.AsSpan(0, s.Length).Fill(t.EditText);
            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> mnemonics = Mnemonics.GetAlternateLookup<ReadOnlySpan<char>>();
            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> conditions = Conditions.GetAlternateLookup<ReadOnlySpan<char>>();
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
                    ReadOnlySpan<char> w = s.AsSpan(i, j - i);
                    bool startOfLine = i == 0;
                    if (startOfLine && !mnemonics.Contains(w) && !conditions.Contains(w) && !DirectiveWords.Contains(w)) {
                        i = j;                  // a label in the first column
                        continue;
                    }
                    if (mnemonic && conditions.Contains(w)) {
                        Fill(a, i, j, t.EditDirective);
                    } else if (mnemonic && mnemonics.Contains(w)) {
                        Fill(a, i, j, t.EditKeyword);
                        mnemonic = false;
                    } else if (mnemonic && DirectiveWords.Contains(w)) {
                        Fill(a, i, j, t.EditDirective);
                        mnemonic = false;
                    } else if (RegisterWords.Contains(w)) {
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
            to = Math.Min(to, a.Length);
            if (from < to) {
                a.AsSpan(from, to - from).Fill(v);
            }
        }
    }
}
