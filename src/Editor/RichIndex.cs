// Index marks and the index block. A mark is a link "index:term" on the word it marks, drawn as ordinary text; the index
// block lists every term with the pages its marks stand on, as the table of contents lists the headings.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A term of the index with the paragraphs it is marked in.</summary>
    public struct RichIndexEntry {
        /// <summary>The term</summary>
        public string Term;
        /// <summary>The paragraphs with a mark of it, in the order of the text</summary>
        public List<int> Paragraphs;
    }

    /// <summary>One line of a table of contents or of an index: its words, how far it is indented and what it names.</summary>
    internal sealed class RichEntry {
        public string Text;
        public int Indent;
        public List<int> Paragraphs;
    }

    public sealed partial class RichDocument {
        internal const int IndexBit = 1 << 29;      // the link of a character is an index mark
        const string IndexScheme = "index:";

        /// <summary>The style bits of a link to an address: index marks and comments have a bit of their own, which keeps them
        /// from looking and acting like links.</summary>
        int LinkStyle(string url) {
            int mark = url == null ? 0 : url.StartsWith(IndexScheme, StringComparison.Ordinal) ? IndexBit
                : url.StartsWith(CommentScheme, StringComparison.Ordinal) ? CommentBit : 0;
            return (LinkId(url) << LinkShift) | mark;
        }

        /// <summary>A term as it sorts in an index: without case, umlauts as their letters (DIN 5007-1).</summary>
        static string SortKey(string term) {
            return term.ToUpperInvariant().Replace('Ä', 'A').Replace('Ö', 'O').Replace('Ü', 'U').Replace("ẞ", "SS").Replace("ß", "SS");
        }

        /// <summary>The marked terms in the order of an index.</summary>
        public List<RichIndexEntry> IndexEntries() {
            Dictionary<string, List<int>> found = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < Pars.Count; i++) {
                for (int c = 0; c < Pars[i].Style.Count; c++) {
                    if ((Pars[i].Style[c] & IndexBit) == 0) {
                        continue;
                    }
                    string term = LinkOf(Pars[i].Style[c]).Substring(IndexScheme.Length);
                    List<int> pars;
                    if (!found.TryGetValue(term, out pars)) {
                        found.Add(term, pars = new List<int>());
                    }
                    if (pars.Count == 0 || pars[pars.Count - 1] != i) {
                        pars.Add(i);
                    }
                }
            }
            List<RichIndexEntry> l = new List<RichIndexEntry>();
            foreach (KeyValuePair<string, List<int>> pair in found) {
                l.Add(new RichIndexEntry { Term = pair.Key, Paragraphs = pair.Value });
            }
            l.Sort(delegate(RichIndexEntry a, RichIndexEntry b) {
                int by = string.CompareOrdinal(SortKey(a.Term), SortKey(b.Term));
                return by != 0 ? by : string.CompareOrdinal(a.Term, b.Term);
            });
            return l;
        }

        /// <summary>The term the character c of paragraph p is marked with ("" for none).</summary>
        public string IndexTermAt(int p, int c) {
            if (p < 0 || p >= Pars.Count || c < 0 || c >= Pars[p].Style.Count || (Pars[p].Style[c] & IndexBit) == 0) {
                return "";
            }
            return LinkOf(Pars[p].Style[c]).Substring(IndexScheme.Length);
        }

        /// <summary>Marks characters of a paragraph with a term ("" takes marks away); false when the range is not inside it,
        /// holds a link or a footnote, or the term holds a line break or a bracket. Needs the Index feature.</summary>
        internal bool MarkIndex(int p, int column, int length, string term) {
            if (!Has(RichFeatures.Index) || term == null || term.IndexOfAny(new char[] { '\n', '(', ')', '<', '>' }) >= 0
                    || p < 0 || p >= Pars.Count || column < 0 || length <= 0 || column + length > Pars[p].Style.Count) {
                return false;
            }
            for (int c = column; c < column + length; c++) {
                if ((Pars[p].Style[c] & (Note | CommentBit)) != 0 || IsLink(Pars[p].Style[c])) {
                    return false;
                }
            }
            RichPar q = Own(p);
            int link = term.Length == 0 ? 0 : LinkStyle(IndexScheme + term);
            for (int c = column; c < column + length; c++) {
                q.Style[c] = (q.Style[c] & ((1 << LinkShift) - 1)) | link;
            }
            Version++;
            return true;
        }

        /// <summary>The lines of a table of contents or of an index block.</summary>
        internal List<RichEntry> EntriesOf(RichPar block) {
            List<RichEntry> l = new List<RichEntry>();
            if (block.Kind == (int)RichKind.Index) {
                List<RichIndexEntry> terms = IndexEntries();
                for (int i = 0; i < terms.Count; i++) {
                    l.Add(new RichEntry { Text = terms[i].Term, Paragraphs = terms[i].Paragraphs });
                }
                return l;
            }
            for (int i = 0; i < Pars.Count; i++) {
                RichPar h = Pars[i];
                if (h.Kind >= 1 && h.Kind <= block.Depth) {
                    string text = (h.Label != null ? h.Label + " " : "") + h.Text.ToString().Replace(NoteChar.ToString(), "").Replace('\n', ' ').Replace('\t', ' ');
                    l.Add(new RichEntry { Text = text, Indent = 2 * (h.Kind - 1), Paragraphs = new List<int> { i } });
                }
            }
            return l;
        }

        /// <summary>True for a block that lists entries: a table of contents or an index.</summary>
        internal static bool IsDirectory(RichPar p) {
            return p.Kind == (int)RichKind.Contents || p.Kind == (int)RichKind.Index;
        }
    }

    public sealed partial class RichMemo {
        /// <summary>The marked terms in the order of an index.</summary>
        public List<RichIndexEntry> IndexEntries() {
            return _doc.IndexEntries();
        }

        /// <summary>The term of the mark at the caret ("" for none).</summary>
        public string IndexTermAtCaret {
            get {
                string term = _doc.IndexTermAt(_row, _col);
                return term.Length > 0 ? term : _doc.IndexTermAt(_row, _col - 1);
            }
        }

        /// <summary>Marks the selection (within one paragraph), else the word at the caret, for the index; term null takes the
        /// marked words, "" takes a mark away. False when there is nothing to mark or the range holds a link or footnote.</summary>
        public bool MarkIndex(string term) {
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
                string text = _pars[p].Text.ToString();
                if (term != null && term.Length == 0) {             // taking away: the whole mark
                    int at = _doc.IndexTermAt(p, from).Length > 0 ? from : from - 1;
                    string marked = _doc.IndexTermAt(p, at);
                    if (marked.Length == 0) {
                        return false;
                    }
                    from = at;
                    to = at + 1;
                    while (_doc.IndexTermAt(p, from - 1) == marked) {
                        from--;
                    }
                    while (_doc.IndexTermAt(p, to) == marked) {
                        to++;
                    }
                } else {
                    while (from > 0 && InWord(text[from - 1])) {
                        from--;
                    }
                    while (to < text.Length && InWord(text[to])) {
                        to++;
                    }
                }
            }
            if (to <= from) {
                return false;
            }
            string named = term ?? _pars[p].Text.ToString(from, to - from);
            bool done = false;
            ChangeParagraphs(delegate(RichDocument d) { done = d.MarkIndex(p, from, to - from, named); });
            return done;
        }

        /// <summary>Puts an index block at the caret; needs the Index feature.</summary>
        public void InsertIndex() {
            if (!Has(RichFeatures.Index) || _pars[_row].Table) {
                return;
            }
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _doc.InsertIndex(ref _row, ref _col);
            _ar = -1;
            Changed();
        }
    }
}
