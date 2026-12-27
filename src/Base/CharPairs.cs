// A character outside the Basic Multilingual Plane (an emoji) is two chars, a surrogate pair: the caret never stands
// between them and Backspace or Del takes both.
using System.Text;

namespace NjTui {

    /// <summary>Caret places in a string that do not split a surrogate pair.</summary>
    static class CharPairs {
        /// <summary>True when index c of s falls between the two halves of a surrogate pair.</summary>
        public static bool Inside(string s, int c) {
            return c > 0 && c < s.Length && char.IsLowSurrogate(s[c]) && char.IsHighSurrogate(s[c - 1]);
        }

        /// <summary>The same test in a text being built.</summary>
        public static bool Inside(StringBuilder s, int c) {
            return c > 0 && c < s.Length && char.IsLowSurrogate(s[c]) && char.IsHighSurrogate(s[c - 1]);
        }

        /// <summary>The same step in a text being built.</summary>
        public static int Step(StringBuilder s, int c, int dir) {
            c += dir;
            if (Inside(s, c)) {
                c += dir;
            }
            return c;
        }

        /// <summary>The same snap in a text being built.</summary>
        public static int Snap(StringBuilder s, int c) {
            return Inside(s, c) ? c - 1 : c;
        }

        /// <summary>The index one character on from c (dir 1) or back (-1), a surrogate pair counting as one.</summary>
        public static int Step(string s, int c, int dir) {
            c += dir;
            if (Inside(s, c)) {
                c += dir;
            }
            return c;
        }

        /// <summary>The index c itself, or the start of the pair it would split.</summary>
        public static int Snap(string s, int c) {
            return Inside(s, c) ? c - 1 : c;
        }
    }
}
