// Assembler dialects of the editor's colours: the registers of one processor family. An "arch NAME" line switches
// the dialect for the lines below it (the line state carries it); without one the editor's start dialect applies.
using System;
using System.Collections.Generic;

namespace NjTui {
    public delegate bool WordTest(string word);

    // One processor family's registers for the assembler painter.
    public sealed class AsmDialect {
        public string Name;             // family name (x86, z80, m6502, ...)
        public string[] Archs;          // names an "arch" line or --arch uses for it, lower case
        public HashSet<string> Regs;    // register names (and condition codes), case ignored
        public WordTest IsReg;          // more registers by pattern (x0..x31, d0.w, ...), null: none

        // A dialect with its arch names and registers (space separated).
        public AsmDialect(string name, string archs, string regs, WordTest isReg) {
            Name = name;
            Archs = archs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Regs = new HashSet<string>(regs.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            IsReg = isReg;
        }

        // True for a register of this family.
        public bool Register(string w) {
            return Regs.Contains(w) || (IsReg != null && IsReg(w));
        }
    }

    // The registered dialects; index 0 is the default (x86, with the RISC-V names as before).
    public static class AsmDialects {
        static readonly List<AsmDialect> _all = new List<AsmDialect>();

        // Adds a dialect; one with the same name replaces the earlier one.
        public static void Register(AsmDialect d) {
            for (int i = 0; i < _all.Count; i++) {
                if (_all[i].Name == d.Name) {
                    _all[i] = d;
                    return;
                }
            }
            _all.Add(d);
        }

        // The dialect of a line state (0: the default), or null when none is registered.
        public static AsmDialect OfState(int state) {
            int i = state >> 1;
            if (i > 0 && i <= _all.Count) {
                return _all[i - 1];
            }
            return null;
        }

        // The line state that selects the dialect of an arch or family name (0: unknown, the default).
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
