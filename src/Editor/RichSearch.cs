// Searching a rich memo with the editor's search settings: all matches (also across paragraphs), the next one, marking
// and replacing them. A paragraph counts as a line.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NjTui {

    public sealed partial class RichMemo {
        List<SearchHit> _marks;                 // the marked matches (MarkAll)
        Regex _rx;                              // the last search expression, with its pattern and options
        string _rxPattern;
        RegexOptions _rxOptions;

        /// <summary>
        /// Every match of a search, in order; Line is the paragraph. With InSelection only those inside the selection.
        /// Null: an invalid expression.
        /// </summary>
        public List<SearchHit> FindAll(SearchOptions o) {
            if (o.Find.Length == 0) {
                return new List<SearchHit>();
            }
            Regex re = null;
            if (o.Regex) {
                try {
                    re = EditorBox.Expression(o, ref _rx, ref _rxPattern, ref _rxOptions);
                } catch (ArgumentException ex) {
                    App.MessageBox("Error", "Invalid regular expression:\n" + ex.Message, "O~K~");
                    return null;
                }
            }
            List<string> lines = new List<string>(_pars.Count);
            List<List<int>> maps = new List<List<int>>(_pars.Count);
            for (int i = 0; i < _pars.Count; i++) {
                List<int> map = new List<int>();
                lines.Add(_doc.Searched(_pars[i], map));    // formulas are searched as their source
                maps.Add(map);
            }
            List<SearchHit> hits = EditorBox.HitsIn(lines, o, re);
            for (int i = 0; i < hits.Count; i++) {
                SearchHit h = hits[i];
                h.Column = maps[h.Line][h.Column];
                h.EndColumn = h.EndColumn == 0 ? 0 : maps[h.EndLine][h.EndColumn - 1] + 1;
                hits[i] = h;
            }
            int r0, c0, r1, c1;
            if (o.InSelection && Selection(out r0, out c0, out r1, out c1)) {
                EditorBox.Within(hits, r0, c0, r1, c1);
            }
            return hits;
        }

        /// <summary>The number of matches (FindAll).</summary>
        public int CountMatches(SearchOptions o) {
            List<SearchHit> hits = FindAll(o);
            return hits == null ? 0 : hits.Count;
        }

        /// <summary>Marks every match until the text changes or ClearMarks; returns their number.</summary>
        public int MarkAll(SearchOptions o) {
            _marks = FindAll(o);
            return _marks == null ? 0 : _marks.Count;
        }

        /// <summary>Removes the marks of MarkAll.</summary>
        public void ClearMarks() {
            _marks = null;
        }

        /// <summary>True when a character of a paragraph lies in a match.</summary>
        internal static bool Marks(List<SearchHit> hits, int par, int c) {
            int low = 0, high = hits.Count;
            while (low < high) {                // the first match that ends behind the character
                int mid = (low + high) / 2;
                SearchHit h = hits[mid];
                if (h.EndLine < par || h.EndLine == par && h.EndColumn <= c) {
                    low = mid + 1;
                } else {
                    high = mid;
                }
            }
            return low < hits.Count && (hits[low].Line < par || hits[low].Line == par && hits[low].Column <= c);
        }

        /// <summary>Selects the next match after the selection (backward: the one before it) and scrolls there; with
        /// Wrap it goes on at the other end. False when there is none.</summary>
        public bool Find(SearchOptions o, bool backward) {
            bool inSelection = o.InSelection;
            o.InSelection = false;              // the selection is the last match found
            List<SearchHit> hits = FindAll(o);
            o.InSelection = inSelection;
            if (hits == null || hits.Count == 0) {
                return false;
            }
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                r0 = r1 = _row;
                c0 = c1 = _col;
            }
            SearchHit found = null;
            for (int i = 0; i < hits.Count && found == null; i++) {
                SearchHit h = hits[backward ? hits.Count - 1 - i : i];
                bool fits = backward ? h.Line < r0 || h.Line == r0 && h.Column < c0 : h.Line > r1 || h.Line == r1 && h.Column >= c1;
                if (fits) {
                    found = h;
                }
            }
            if (found == null && o.Wrap) {
                found = hits[backward ? hits.Count - 1 : 0];
            }
            if (found == null) {
                return false;
            }
            Select(found.Line, found.Column, found.EndLine, found.EndColumn);
            Rewrap();
            int k = CaretLine();
            if (k < _top || k > _top && k >= LineAtRow(Rows - 1)) {
                _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), k - Rows / 3 / _lines[k].Rows));
            }
            return true;
        }

        /// <summary>Replaces every match (InSelection: of the selection), each in the style of its first character, as one
        /// step for Undo; returns their number.</summary>
        public int ReplaceAll(SearchOptions o) {
            List<SearchHit> hits = FindAll(o);
            if (hits == null || hits.Count == 0) {
                return 0;
            }
            _doc.Begin(_row, _col, "");
            int replaced = 0, p0 = 0, k0 = 0, p1 = _pars.Count - 1, k1 = int.MaxValue;
            if (o.InSelection && !Selection(out p0, out k0, out p1, out k1)) {
                return 0;
            }
            // inside formulas the source is replaced; a match that only reaches into one is left alone
            Regex re = o.Regex ? EditorBox.Expression(o, ref _rx, ref _rxPattern, ref _rxOptions) : null;
            for (int r = p0; r <= p1; r++) {
                for (int c = r == p0 ? k0 : 0; c < _pars[r].Text.Length && (r < p1 || c < k1); c++) {
                    string source = _doc.FormulaOf(_pars[r].Style[c]);
                    if (source == null) {
                        continue;
                    }
                    List<SearchHit> inner = EditorBox.HitsIn(new List<string> { source }, o, re);
                    for (int i = inner.Count - 1; i >= 0; i--) {
                        source = source.Substring(0, inner[i].Column) + inner[i].Replacement + source.Substring(inner[i].EndColumn);
                    }
                    if (inner.Count > 0) {
                        _doc.SetFormula(r, c, source);
                        replaced += inner.Count;
                    }
                }
            }
            for (int i = hits.Count - 1; i >= 0; i--) {     // from the end: the places before stay
                SearchHit h = hits[i];
                if (TouchesFormula(h)) {
                    continue;
                }
                replaced++;
                _ar = h.Line;
                _ac = h.Column;
                _row = h.EndLine;
                _col = h.EndColumn;
                if (!DeleteSelection()) {
                    _ar = -1;
                    _row = h.Line;
                    _col = h.Column;
                }
                InsertAtCaret(h.Replacement);
            }
            _doc.End(_row, _col);
            Changed();
            return replaced;
        }

        /// <summary>True when a match holds a formula's character or a part of its source.</summary>
        bool TouchesFormula(SearchHit h) {
            for (int r = h.Line; r <= h.EndLine; r++) {
                int to = r == h.EndLine ? h.EndColumn : _pars[r].Text.Length;
                for (int c = r == h.Line ? h.Column : 0; c < to && c < _pars[r].Text.Length; c++) {
                    if ((_pars[r].Style[c] & RichDocument.Formula) != 0) {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
