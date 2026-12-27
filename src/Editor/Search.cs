// Searching an editor's text beyond the next match: all matches (also across lines), only in the selection, marking
// them; and the commands on whole lines (duplicate, move, sort, remove, case and blanks).
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>One match of a search: from (Line, Column) up to, not including, (EndLine, EndColumn).</summary>
    public sealed class SearchHit {
        /// <summary>Line of the first character, from 0.</summary>
        public int Line { get; internal set; }
        /// <summary>Column (character index) of the first character.</summary>
        public int Column { get; internal set; }
        /// <summary>Line of the end.</summary>
        public int EndLine { get; internal set; }
        /// <summary>Column behind the last character.</summary>
        public int EndColumn { get; internal set; }
        /// <summary>The text that replaces the match (SearchOptions.Replace with its groups filled in).</summary>
        public string Replacement { get; internal set; }
    }

    public sealed partial class EditorBox {
        List<SearchHit> _found;                 // the marked matches (MarkAll)
        int _foundUndo, _foundGroup;            // the state of the text they belong to

        /// <summary>
        /// Every match of a search in the text, in order; with InSelection only those inside the selection. A search
        /// that can cross lines (\n in the text to find) looks at the whole text at once. Null: an invalid expression.
        /// </summary>
        public List<SearchHit> FindAll(SearchOptions o) {
            if (o.Find.Length == 0) {
                return new List<SearchHit>();
            }
            Regex re = o.Regex ? MakeRegex(o) : null;
            if (o.Regex && re == null) {
                return null;
            }
            List<SearchHit> hits = HitsIn(Lines, o, re);
            if (o.InSelection && HasSelection) {
                int sl1, sc1, sl2, sc2;
                SelRange(out sl1, out sc1, out sl2, out sc2);
                Within(hits, sl1, sc1, sl2, sc2);
            }
            return hits;
        }

        /// <summary>Takes away the matches that do not lie between (l1, c1) and (l2, c2).</summary>
        internal static void Within(List<SearchHit> hits, int l1, int c1, int l2, int c2) {
            hits.RemoveAll(delegate(SearchHit h) {
                return h.Line < l1 || h.Line == l1 && h.Column < c1 || h.EndLine > l2 || h.EndLine == l2 && h.EndColumn > c2;
            });
        }

        /// <summary>Every match in a list of lines, in order; re is the expression when the options ask for one.</summary>
        internal static List<SearchHit> HitsIn(IList<string> lines, SearchOptions o, Regex re) {
            List<SearchHit> hits = new List<SearchHit>();
            string find = o.Regex || !o.Extended ? o.Find : SearchOptions.Unescape(o.Find);
            string replace = o.Regex || o.Extended ? SearchOptions.Unescape(o.Replace) : o.Replace;
            StringBuilder sb = new StringBuilder();
            int[] starts = new int[lines.Count];
            bool across = o.SpansLines;
            if (across) {
                for (int l = 0; l < lines.Count; l++) {
                    starts[l] = sb.Length;
                    sb.Append(lines[l]);
                    if (l + 1 < lines.Count) {
                        sb.Append('\n');
                    }
                }
            }
            string whole = across ? sb.ToString() : null;
            int blocks = across ? 1 : lines.Count;
            List<int> at = new List<int>();
            List<int> len = new List<int>();
            for (int b = 0; b < blocks; b++) {
                string s = across ? whole : lines[b];
                if (re != null) {
                    MatchCollection mc = re.Matches(s);
                    for (int i = 0; i < mc.Count; i++) {
                        AddHit(hits, across, starts, b, mc[i].Index, mc[i].Length, mc[i].Result(replace));
                    }
                } else {
                    MatchesIn(s, find, o, at, len);
                    for (int i = 0; i < at.Count; i++) {
                        AddHit(hits, across, starts, b, at[i], len[i], replace);
                    }
                }
            }
            return hits;
        }

        /// <summary>Adds the match at an offset of the whole text (across) or of line b.</summary>
        static void AddHit(List<SearchHit> hits, bool across, int[] starts, int b, int index, int length, string replacement) {
            SearchHit h = new SearchHit();
            h.Replacement = replacement;
            if (!across) {
                h.Line = h.EndLine = b;
                h.Column = index;
                h.EndColumn = index + length;
            } else {
                int l = Array.BinarySearch(starts, index);
                h.Line = l >= 0 ? l : ~l - 1;
                h.Column = index - starts[h.Line];
                l = Array.BinarySearch(starts, index + length);
                h.EndLine = l >= 0 ? l : ~l - 1;
                h.EndColumn = index + length - starts[h.EndLine];
            }
            hits.Add(h);
        }

        /// <summary>The number of matches (FindAll).</summary>
        public int CountMatches(SearchOptions o) {
            List<SearchHit> hits = FindAll(o);
            return hits == null ? 0 : hits.Count;
        }

        /// <summary>Marks every match in the text until it changes or ClearMarks; returns their number.</summary>
        public int MarkAll(SearchOptions o) {
            _found = FindAll(o);
            _foundUndo = _undo.Count;
            _foundGroup = _group;
            return _found == null ? 0 : _found.Count;
        }

        /// <summary>Removes the marks of MarkAll.</summary>
        public void ClearMarks() {
            _found = null;
        }

        /// <summary>The marked matches, null when there are none or the text changed since.</summary>
        List<SearchHit> Marked() {
            if (_found != null && (_foundUndo != _undo.Count || _foundGroup != _group)) {
                _found = null;
            }
            return _found;
        }

        /// <summary>True when a character lies in a match of a list sorted by position; next walks along the list.</summary>
        static bool InHit(List<SearchHit> hits, int l, int c, ref int next) {
            while (next < hits.Count && (hits[next].EndLine < l || hits[next].EndLine == l && hits[next].EndColumn <= c)) {
                next++;
            }
            return next < hits.Count && (hits[next].Line < l || hits[next].Line == l && hits[next].Column <= c);
        }

        /// <summary>Puts other lines in place of lines l1 to l2 as one undo step; the cursor goes to (l, c).</summary>
        void ReplaceLines(int l1, int l2, List<string> with, int l, int c) {
            string old = TextRange(l1, 0, l2, Lines[l2].Length);
            string now = string.Join("\n", with);
            if (old != now) {
                _group++;
                _redo.Clear();
                _lastKind = "";
                AddUndo(false, l1, 0, old);
                RawDelete(l1, 0, l2, Lines[l2].Length);
                AddUndo(true, l1, 0, now);
                int el, ec;
                RawInsert(l1, 0, now, out el, out ec);
                Modified = true;
            }
            AnchorL = -1;
            CurL = Math.Max(0, Math.Min(l, Lines.Count - 1));
            CurC = Math.Max(0, Math.Min(c, Lines[CurL].Length));
            ScrollToCursor();
        }

        /// <summary>The lines of the selection, else (whole) all lines or the cursor's line.</summary>
        void LineScope(bool whole, out int l1, out int l2) {
            l1 = whole ? 0 : CurL;
            l2 = whole ? Lines.Count - 1 : CurL;
            if (HasSelection) {
                int c1, c2;
                SelRange(out l1, out c1, out l2, out c2);
                if (c2 == 0 && l2 > l1) {
                    l2--;
                }
            }
        }

        /// <summary>Puts a copy of the cursor line or the selected lines below them.</summary>
        public void DuplicateLines() {
            if (ReadOnly) {
                return;
            }
            int l1, l2;
            LineScope(false, out l1, out l2);
            List<string> with = Lines.GetRange(l1, l2 - l1 + 1);
            with.AddRange(Lines.GetRange(l1, l2 - l1 + 1));
            ReplaceLines(l1, l2, with, CurL + (l2 - l1 + 1), CurC);
        }

        /// <summary>Moves the cursor line or the selected lines one line up (dir below 0) or down.</summary>
        public void MoveLines(int dir) {
            int l1, l2;
            LineScope(false, out l1, out l2);
            if (ReadOnly || (dir < 0 ? l1 == 0 : l2 == Lines.Count - 1)) {
                return;
            }
            int step = dir < 0 ? -1 : 1;
            List<string> with = Lines.GetRange(l1, l2 - l1 + 1);
            if (dir < 0) {
                with.Add(Lines[l1 - 1]);
            } else {
                with.Insert(0, Lines[l2 + 1]);
            }
            bool selected = HasSelection;
            int al = AnchorL, ac = AnchorC, cl = CurL, cc = CurC;
            ReplaceLines(dir < 0 ? l1 - 1 : l1, dir < 0 ? l2 : l2 + 1, with, cl + step, cc);
            if (selected) {
                AnchorL = Math.Min(al + step, Lines.Count - 1);     // the moved lines stay selected
                AnchorC = ac;
            }
        }

        /// <summary>Removes the cursor line or the selected lines.</summary>
        public void DeleteLines() {
            if (ReadOnly) {
                return;
            }
            int l1, l2;
            LineScope(false, out l1, out l2);
            if (l2 + 1 < Lines.Count) {
                Delete(l1, 0, l2 + 1, 0, "");
            } else if (l1 > 0) {
                Delete(l1 - 1, Lines[l1 - 1].Length, l2, Lines[l2].Length, "");
                CurC = 0;
            } else {
                Delete(l1, 0, l2, Lines[l2].Length, "");
            }
            AnchorL = -1;
        }

        /// <summary>Sorts the selected lines, else all lines, by their characters (equal lines keep their order).</summary>
        public void SortLines(bool descending) {
            if (ReadOnly) {
                return;
            }
            int l1, l2;
            LineScope(true, out l1, out l2);
            if (l2 == Lines.Count - 1 && l2 > l1 && Lines[l2].Length == 0) {
                l2--;                                   // the empty line behind the last line end stays there
            }
            List<string> with = Lines.GetRange(l1, l2 - l1 + 1);
            with.Sort(delegate(string a, string b) { return descending ? string.CompareOrdinal(b, a) : string.CompareOrdinal(a, b); });
            ReplaceLines(l1, l2, with, CurL, CurC);
        }

        /// <summary>Removes the empty and blank lines of the selection, else of the whole text.</summary>
        public void RemoveEmptyLines() {
            FilterLines(false);
        }

        /// <summary>Removes every line that stood before, in the selection, else in the whole text.</summary>
        public void RemoveDuplicateLines() {
            FilterLines(true);
        }

        /// <summary>Keeps the lines that are not blank, or that did not stand before (duplicates).</summary>
        void FilterLines(bool duplicates) {
            if (ReadOnly) {
                return;
            }
            int l1, l2;
            LineScope(true, out l1, out l2);
            if (l2 == Lines.Count - 1 && l2 > l1 && Lines[l2].Length == 0) {
                l2--;
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> with = new List<string>();
            for (int l = l1; l <= l2; l++) {
                if (duplicates ? seen.Add(Lines[l]) : Lines[l].Trim().Length > 0) {
                    with.Add(Lines[l]);
                }
            }
            if (with.Count == 0) {
                with.Add("");
            }
            ReplaceLines(l1, l2, with, Math.Min(CurL, l1 + with.Count - 1), CurC);
        }

        /// <summary>Removes the blanks and tabs at the ends of the selected lines, else of all lines.</summary>
        public void TrimLineEnds() {
            if (ReadOnly) {
                return;
            }
            int l1, l2;
            LineScope(true, out l1, out l2);
            List<string> with = new List<string>();
            for (int l = l1; l <= l2; l++) {
                with.Add(Lines[l].TrimEnd(' ', '\t'));
            }
            ReplaceLines(l1, l2, with, CurL, CurC);
        }

        /// <summary>Turns the tabs of the selected lines, else of all lines, into blanks up to the tab stops.</summary>
        public void TabsToSpaces() {
            ConvertBlanks(false);
        }

        /// <summary>Turns the leading blanks of the selected lines, else of all lines, into tabs where they reach a tab stop.</summary>
        public void SpacesToTabs() {
            ConvertBlanks(true);
        }

        /// <summary>Tabs to blanks everywhere, or leading blanks to tabs.</summary>
        void ConvertBlanks(bool toTabs) {
            if (ReadOnly) {
                return;
            }
            int l1, l2;
            LineScope(true, out l1, out l2);
            List<string> with = new List<string>();
            StringBuilder sb = new StringBuilder();
            for (int l = l1; l <= l2; l++) {
                string s = Lines[l];
                sb.Clear();
                if (toTabs) {
                    int col = 0, i = 0;
                    while (i < s.Length && (s[i] == ' ' || s[i] == '\t')) {
                        col = s[i] == '\t' ? (col / Options.TabSize + 1) * Options.TabSize : col + 1;
                        i++;
                    }
                    sb.Append('\t', col / Options.TabSize).Append(' ', col % Options.TabSize).Append(s, i, s.Length - i);
                } else {
                    for (int i = 0; i < s.Length; i++) {
                        if (s[i] == '\t') {
                            sb.Append(' ', Options.TabSize - sb.Length % Options.TabSize);
                        } else {
                            sb.Append(s[i]);
                        }
                    }
                }
                with.Add(sb.ToString());
            }
            ReplaceLines(l1, l2, with, CurL, CurC);
        }

        /// <summary>Upper or lower case for the selection, else the word at the cursor.</summary>
        public void ChangeCase(bool upper) {
            if (ReadOnly) {
                return;
            }
            int l1 = CurL, c1 = CurC, l2 = CurL, c2 = CurC;
            if (HasSelection) {
                SelRange(out l1, out c1, out l2, out c2);
            } else {
                string s = Lines[CurL];
                c1 = c2 = Math.Min(CurC, s.Length);
                while (c1 > 0 && char.IsLetterOrDigit(s[c1 - 1])) {
                    c1--;
                }
                while (c2 < s.Length && char.IsLetterOrDigit(s[c2])) {
                    c2++;
                }
            }
            string old = TextRange(l1, c1, l2, c2);
            string now = upper ? old.ToUpperInvariant() : old.ToLowerInvariant();
            if (old.Length == 0 || old == now) {
                return;
            }
            bool selected = HasSelection;
            _group++;
            _redo.Clear();
            _lastKind = "";
            AddUndo(false, l1, c1, old);
            RawDelete(l1, c1, l2, c2);
            AddUndo(true, l1, c1, now);
            int el, ec;
            RawInsert(l1, c1, now, out el, out ec);
            CurL = el;
            CurC = ec;
            AnchorL = selected ? l1 : -1;
            AnchorC = c1;
            Modified = true;
        }
    }
}
