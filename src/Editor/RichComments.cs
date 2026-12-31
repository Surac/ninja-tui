// Comments at places of a rich text. A comment is a link "comment:author|words#serial" (both percent-encoded) on the
// characters it is about, shown on a marker's background; the text itself stays as it is.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A comment and the characters it is about.</summary>
    public struct RichComment {
        /// <summary>Its number: names it to SetComment and RemoveComment as long as it exists</summary>
        public int Id;
        /// <summary>The paragraph</summary>
        public int Paragraph;
        /// <summary>The first character</summary>
        public int Column;
        /// <summary>The number of characters</summary>
        public int Length;
        /// <summary>Who wrote it ("" when not said)</summary>
        public string Author;
        /// <summary>The words of the comment</summary>
        public string Text;
    }

    public sealed partial class RichDocument {
        internal const int CommentBit = 1 << 28;    // the link of a character is a comment
        const string CommentScheme = "comment:";

        /// <summary>The link of comment number id (null when the text does not have it any more).</summary>
        string CommentLink(int id) {
            return id > 0 && id <= _links.Count && _links[id - 1].StartsWith(CommentScheme, StringComparison.Ordinal) ? _links[id - 1] : null;
        }

        /// <summary>The address of a new comment, different from every other.</summary>
        string CommentAddress(string author, string text) {
            string head = CommentScheme + Uri.EscapeDataString(author ?? "") + "|" + Uri.EscapeDataString(text) + "#";
            int serial = 1;
            while (_links.IndexOf(head + serial) >= 0) {
                serial++;
            }
            return head + serial;
        }

        /// <summary>The comments in the order of the text.</summary>
        public List<RichComment> Comments() {
            List<RichComment> l = new List<RichComment>();
            for (int i = 0; i < Pars.Count; i++) {
                List<int> style = Pars[i].Style;
                for (int c = 0; c < style.Count; c++) {
                    if ((style[c] & CommentBit) == 0) {
                        continue;
                    }
                    int id = (style[c] & ~CommentBit) >> LinkShift, end = c + 1;
                    while (end < style.Count && (style[end] & CommentBit) != 0 && (style[end] & ~CommentBit) >> LinkShift == id) {
                        end++;
                    }
                    string url = _links[id - 1];
                    int bar = url.IndexOf('|'), hash = url.LastIndexOf('#');
                    if (bar > 0 && hash > bar) {
                        l.Add(new RichComment {
                            Id = id, Paragraph = i, Column = c, Length = end - c,
                            Author = Uri.UnescapeDataString(url.Substring(CommentScheme.Length, bar - CommentScheme.Length)),
                            Text = Uri.UnescapeDataString(url.Substring(bar + 1, hash - bar - 1)) });
                    }
                    c = end - 1;
                }
            }
            return l;
        }

        /// <summary>Puts a comment on characters of a paragraph; false when the range is not inside it or holds a link, a
        /// footnote, an index mark or another comment. Needs the Comments feature.</summary>
        internal bool AddComment(int p, int column, int length, string author, string text) {
            if (!Has(RichFeatures.Comments) || string.IsNullOrEmpty(text) || p < 0 || p >= Pars.Count || column < 0 || length <= 0
                    || column + length > Pars[p].Style.Count) {
                return false;
            }
            for (int c = column; c < column + length; c++) {
                if ((Pars[p].Style[c] & (Note | IndexBit | CommentBit)) != 0 || IsLink(Pars[p].Style[c])) {
                    return false;
                }
            }
            RichPar q = Own(p);
            int link = LinkStyle(CommentAddress(author, text));
            for (int c = column; c < column + length; c++) {
                q.Style[c] = (q.Style[c] & ((1 << LinkShift) - 1)) | link;
            }
            Version++;
            return true;
        }

        /// <summary>Gives comment number id other words ("" or null takes it away); false when there is none.</summary>
        public bool SetComment(int id, string text) {
            string url = CommentLink(id);
            if (url == null) {
                return false;
            }
            int bar = url.IndexOf('|');
            int link = string.IsNullOrEmpty(text) ? 0
                : LinkStyle(CommentAddress(Uri.UnescapeDataString(url.Substring(CommentScheme.Length, bar - CommentScheme.Length)), text));
            bool found = false;
            for (int i = 0; i < Pars.Count; i++) {
                for (int c = 0; c < Pars[i].Style.Count; c++) {
                    if ((Pars[i].Style[c] & CommentBit) != 0 && (Pars[i].Style[c] & ~CommentBit) >> LinkShift == id) {
                        RichPar q = Own(i);
                        q.Style[c] = (q.Style[c] & ((1 << LinkShift) - 1)) | link;
                        found = true;
                    }
                }
            }
            if (found) {
                Version++;
            }
            return found;
        }
    }

    public sealed partial class RichMemo {
        /// <summary>The comments in the order of the text.</summary>
        public List<RichComment> Comments() {
            return _doc.Comments();
        }

        /// <summary>Puts a comment on the selection (within one paragraph), else on the word at the caret, as one undo step;
        /// false when there is nothing there or it holds a link, footnote, index mark or comment.</summary>
        public bool AddComment(string author, string text) {
            int p = _row, from = _col, to = _col;
            int r0, c0, r1, c1;
            if (Selection(out r0, out c0, out r1, out c1)) {
                if (r0 != r1) {
                    return false;
                }
                p = r0;
                from = c0;
                to = c1;
            } else {
                string words = _pars[p].Text.ToString();
                while (from > 0 && InWord(words[from - 1])) {
                    from--;
                }
                while (to < words.Length && InWord(words[to])) {
                    to++;
                }
            }
            if (to <= from) {
                return false;
            }
            bool done = false;
            ChangeParagraphs(delegate(RichDocument d) { done = d.AddComment(p, from, to - from, author, text); });
            return done;
        }

        /// <summary>Gives a comment other words, or takes it away (""), as one undo step.</summary>
        public bool SetComment(int id, string text) {
            bool done = false;
            ChangeParagraphs(delegate(RichDocument d) { done = d.SetComment(id, text); });
            return done;
        }

        /// <summary>The comment at the caret (null: none).</summary>
        public RichComment? CommentAtCaret {
            get {
                List<RichComment> all = _doc.Comments();
                for (int i = 0; i < all.Count; i++) {
                    if (all[i].Paragraph == _row && _col >= all[i].Column && _col <= all[i].Column + all[i].Length) {
                        return all[i];
                    }
                }
                return null;
            }
        }
    }
}
