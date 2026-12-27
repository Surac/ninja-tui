// Assembler dialects of the editor's colours: the registers of one processor family. An "arch NAME" line switches
// the dialect for the lines below it (the line state carries it); without one the editor's start dialect applies.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Tells whether a word is a register (or another special word) of an assembler dialect.</summary>
    public delegate bool WordTest(string word);

    /// <summary>One processor family's registers for the assembler painter.</summary>
    public sealed class AsmDialect {
        /// <summary>family name (x86, z80, m6502, ...)</summary>
        public string Name;
        /// <summary>names an "arch" line or --arch uses for it, lower case</summary>
        public string[] Archs;
        /// <summary>register names (and condition codes), case ignored</summary>
        public HashSet<string> Regs;
        /// <summary>more registers by a test of the program's own, null: none</summary>
        public WordTest IsReg;
        /// <summary>the character that starts a comment (";", PDP-8 and PDP-9 "/")</summary>
        public char Comment = ';';
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _regs;      // Regs searched without making a string
        string[][] _prefixes;       // Numbered, parsed: the prefixes of each group
        int[] _max;                 // and its largest number
        string _numbered;

        /// <summary>A dialect with its arch names and registers (space separated).</summary>
        public AsmDialect(string name, string archs, string regs, WordTest isReg) {
            Name = name;
            Archs = archs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Regs = new HashSet<string>(regs.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            _regs = Regs.GetAlternateLookup<ReadOnlySpan<char>>();
            IsReg = isReg;
        }

        /// <summary>Numbered registers as "PREFIXES:MAX" groups ("x f v:31,ft:11": x0..x31, f0..f31, v0..v31, ft0..ft11); null: none.</summary>
        public string Numbered {
            get { return _numbered; }
            set {
                _numbered = value;
                _prefixes = null;
                _max = null;
                if (value == null) {
                    return;
                }
                string[] groups = value.Split(',');
                _prefixes = new string[groups.Length][];
                _max = new int[groups.Length];
                for (int i = 0; i < groups.Length; i++) {
                    int colon = groups[i].LastIndexOf(':');
                    _prefixes[i] = colon > 0 ? groups[i].Substring(0, colon).Split(' ', StringSplitOptions.RemoveEmptyEntries) : new string[0];
                    _max[i] = colon > 0 ? int.Parse(groups[i].Substring(colon + 1), System.Globalization.CultureInfo.InvariantCulture) : 0;
                }
            }
        }

        /// <summary>True for a register of this family.</summary>
        public bool Register(string w) {
            return Register(w.AsSpan(), w);
        }

        /// <summary>Register for a part of a line; whole is the same text when it is already a string, else null.</summary>
        internal bool Register(ReadOnlySpan<char> w, string whole) {
            if (_regs.Contains(w) || IsNumbered(w)) {
                return true;
            }
            return IsReg != null && IsReg(whole ?? w.ToString());
        }

        /// <summary>True for a prefix of a Numbered group followed by its number, without a leading zero.</summary>
        bool IsNumbered(ReadOnlySpan<char> w) {
            if (_prefixes == null || w.Length < 2 || !char.IsAsciiDigit(w[w.Length - 1])) {
                return false;
            }
            for (int g = 0; g < _prefixes.Length; g++) {
                for (int i = 0; i < _prefixes[g].Length; i++) {
                    string p = _prefixes[g][i];
                    int digits = w.Length - p.Length;
                    if (digits < 1 || digits > 2) {
                        continue;
                    }
                    int k = 0;
                    while (k < p.Length && char.ToLowerInvariant(w[k]) == p[k]) {
                        k++;
                    }
                    if (k < p.Length || !char.IsAsciiDigit(w[k]) || digits == 2 && (w[k] == '0' || !char.IsAsciiDigit(w[k + 1]))) {
                        continue;
                    }
                    int n = digits == 1 ? w[k] - '0' : (w[k] - '0') * 10 + (w[k + 1] - '0');
                    if (n <= _max[g]) {
                        return true;
                    }
                }
            }
            return false;
        }
    }
    /// <summary>The registered dialects; index 0 is the default (x86, with the RISC-V names as before).</summary>
    public static class AsmDialects {
        static readonly List<AsmDialect> _all = new List<AsmDialect>();

        /// <summary>Adds a dialect; one with the same name replaces the earlier one.</summary>
        public static void Register(AsmDialect d) {
            for (int i = 0; i < _all.Count; i++) {
                if (_all[i].Name == d.Name) {
                    _all[i] = d;
                    return;
                }
            }
            _all.Add(d);
        }

        /// <summary>The dialect of a line state (0: the default), or null when none is registered.</summary>
        public static AsmDialect OfState(int state) {
            int i = state >> 1;
            if (i > 0 && i <= _all.Count) {
                return _all[i - 1];
            }
            return null;
        }

        /// <summary>The line state that selects the dialect of an arch or family name (0: unknown, the default).</summary>
        public static int StateOf(string arch) {
            if (string.IsNullOrEmpty(arch)) {
                return 0;
            }
            string a = arch.Trim().ToLowerInvariant();
            int colon = a.IndexOf(':');
            if (colon > 0) {
                a = a.Substring(0, colon);
            }
            for (int i = 0; i < _all.Count; i++) {
                if (_all[i].Name == a || Array.IndexOf(_all[i].Archs, a) >= 0) {
                    return (i + 1) << 1;
                }
            }
            return 0;
        }
    }
}
