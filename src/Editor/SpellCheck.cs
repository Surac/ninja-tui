// The hook for a spelling checker: the program knows its words and dictionaries; EditorBox and RichMemo mark what it
// calls misspelled and offer its suggestions on a right click.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A program's spelling checker (EditorBox.Spelling, RichMemo.Spelling). The controls ask about the words they
    /// show, at every drawing: IsMisspelled should be fast.</summary>
    public interface ISpellChecker {
        /// <summary>True when the word is to be marked.</summary>
        bool IsMisspelled(string word);

        /// <summary>Words to put in its place, the likeliest first (may be empty).</summary>
        IList<string> Suggest(string word);

        /// <summary>The user accepts the word: take it into the dictionary.</summary>
        void Add(string word);
    }

    /// <summary>The words of a line as a spelling checker sees them.</summary>
    static class SpellWords {
        internal const int Color = 0xFF5F5F;        // of a marked word, beside its underline
        const int MaxSuggestions = 8;

        /// <summary>The next word from character from on: letters with apostrophes between them. Words with digits or
        /// underscores (names of programs) are passed over.</summary>
        internal static bool Next(string s, ref int from, out int at, out int length) {
            while (from < s.Length) {
                while (from < s.Length && !Part(s, from)) {
                    from++;
                }
                at = from;
                bool name = false;
                while (from < s.Length && (Part(s, from) || (s[from] == '\'' || s[from] == '\u2019') && from > at && from + 1 < s.Length && char.IsLetter(s[from + 1]))) {
                    name = name || s[from] == '_' || char.IsDigit(s[from]);
                    from++;
                }
                length = from - at;
                if (length > 0 && !name) {
                    return true;
                }
            }
            at = 0;
            length = 0;
            return false;
        }

        /// <summary>True for a character that belongs to a word.</summary>
        static bool Part(string s, int i) {
            return char.IsLetterOrDigit(s[i]) || s[i] == '_' || char.GetUnicodeCategory(s[i]) == System.Globalization.UnicodeCategory.NonSpacingMark;
        }

        /// <summary>The misspelled word of a line that holds character c (false: none).</summary>
        internal static bool At(ISpellChecker spelling, string line, int c, out int at, out int length) {
            int from = 0;
            while (Next(line, ref from, out at, out length)) {
                if (c >= at && c < at + length) {
                    return spelling.IsMisspelled(line.Substring(at, length));
                }
            }
            return false;
        }

        /// <summary>Puts the suggestions for a misspelled word and "Add to Dictionary" into a menu.</summary>
        internal static void Offer(Menu m, ISpellChecker spelling, string word, Action<string> replace) {
            IList<string> words = spelling.Suggest(word);
            for (int i = 0; words != null && i < words.Count && i < MaxSuggestions; i++) {
                string w = words[i];
                m.Add(w.Replace("~", ""), "", null, "put it in place of " + word).Do(delegate() { replace(w); });
            }
            m.Add("Add to ~D~ictionary", "", null, "no longer mark " + word).Do(delegate() { spelling.Add(word); });
            m.Separator();
        }
    }
}
