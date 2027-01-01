// What a program needs to correct text as it is typed: RichMemo reports every typed character with the word it ended,
// and replaces a range of a paragraph in an undo step of its own, so that Undo brings back what was typed.
using System;

namespace NjTui {

    /// <summary>A character typed into a RichMemo.</summary>
    public struct RichTyped {
        /// <summary>The paragraph it went into (for Enter: the paragraph it ended)</summary>
        public int Paragraph;
        /// <summary>Where it stands in the paragraph (for Enter: the length of the ended paragraph)</summary>
        public int Column;
        /// <summary>The character: a tab for Tab, a line feed for Enter and Shift+Enter</summary>
        public char Character;
        /// <summary>The word the character ended ("" when it ended none): letters, digits and inner apostrophes</summary>
        public string Word;
        /// <summary>Where that word begins in the paragraph; it ends where the character stands, but for closing apostrophes</summary>
        public int WordStart;
    }

    public sealed partial class RichMemo {
        /// <summary>Raised after a character was typed (not for pasted or inserted text). A handler may change the text with Replace.</summary>
        public event Action<RichTyped> Typed;

        /// <summary>Whether a character belongs to a word.</summary>
        static bool InWord(char c) {
            return char.IsLetterOrDigit(c) || c == '\'' || c == '’';
        }

        /// <summary>What a character typed at a column of a line means: the word it ended, if any.</summary>
        internal static RichTyped TypedAt(string text, int paragraph, int column, char c) {
            RichTyped typed = new RichTyped { Paragraph = paragraph, Column = column, Character = c, Word = "", WordStart = column };
            if (!InWord(c)) {
                int end = column;
                while (end > 0 && (text[end - 1] == '\'' || text[end - 1] == '’')) {
                    end--;
                }
                int start = end;
                while (start > 0 && InWord(text[start - 1])) {
                    start--;
                }
                while (start < end && (text[start] == '\'' || text[start] == '’')) {
                    start++;
                }
                typed.Word = text.Substring(start, end - start);
                typed.WordStart = start;
            }
            return typed;
        }

        /// <summary>Reports the character typed before the caret (at the end of the paragraph above for a new paragraph).</summary>
        void ReportTyped(char c, int paragraph, int column) {
            if (Typed == null || paragraph < 0 || paragraph >= _pars.Count || column < 0 || column > _pars[paragraph].Text.Length) {
                return;
            }
            RichTyped typed = TypedAt(_pars[paragraph].Text.ToString(), paragraph, column, c);
            Typed(typed);
        }

        /// <summary>Replaces characters of a paragraph in an undo step of its own; the new text looks like the first replaced
        /// character (like the one before it where nothing is replaced). The caret stays at its place in the text. False when
        /// the range is not inside the paragraph, holds a footnote, or the new text a line break.</summary>
        public bool Replace(int paragraph, int column, int length, string text) {
            if (paragraph < 0 || paragraph >= _pars.Count || column < 0 || length < 0 || text == null || text.IndexOf('\n') >= 0) {
                return false;
            }
            RichPar p = _pars[paragraph];
            if (column + length > p.Text.Length || p.ImagePath != null || RichDocument.IsBreak(p)
                    || p.Text.ToString(column, length).IndexOf(RichDocument.NoteChar) >= 0) {
                return false;
            }
            int like = length > 0 ? column : column - 1;
            int style = like >= 0 && like < p.Style.Count ? p.Style[like] : 0;
            int color = like >= 0 && like < p.Color.Count ? p.Color[like] : -1;
            _doc.Break();
            _doc.Begin(_row, _col, "");
            for (int i = 0; i < length; i++) {
                _doc.Remove(paragraph, column);
            }
            if (text.Length > 0) {
                _doc.Insert(paragraph, column, text, style, color);
            }
            if (_row == paragraph && _col > column) {
                _col = _col >= column + length ? _col + text.Length - length : column + text.Length;
            }
            _ar = -1;
            _doc.Break();
            Changed();
            return true;
        }
    }
}
