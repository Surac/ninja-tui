// Formulas in rich text: one character that stands for a source written "$source$" in Markdown. It is shown as the
// text the program's delegate makes of the source, is edited as a whole and keeps the source through copying and undo.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    public sealed partial class RichDocument {
        Func<string, string> _formulaText;
        readonly Dictionary<int, string> _shown = new Dictionary<int, string>();     // link number to the shown text

        /// <summary>What a formula's source is shown as, one line (null: the source itself).</summary>
        public Func<string, string> FormulaText {
            get { return _formulaText; }
            set {
                _formulaText = value;
                _shown.Clear();
                for (int i = 0; i < Pars.Count; i++) {
                    Pars[i].Wrapped = null;
                    Pars[i].Wrapped2 = null;
                }
            }
        }

        /// <summary>The style of a formula's character.</summary>
        int FormulaStyle(string source) {
            return Formula | (LinkId("=" + source) << LinkShift);
        }

        /// <summary>The source of the formula a style value marks (null: no formula).</summary>
        internal string FormulaOf(int style) {
            int id = (style & ~Objects) >> LinkShift;
            return (style & Formula) != 0 && id > 0 && id <= _links.Count ? _links[id - 1].Substring(1) : null;
        }

        /// <summary>The text a formula is shown as: one column per code point, without line breaks.</summary>
        internal string FormulaShown(int style) {
            int id = (style & ~Objects) >> LinkShift;
            string shown;
            if (!_shown.TryGetValue(id, out shown)) {
                string source = FormulaOf(style) ?? "";
                shown = (_formulaText != null ? _formulaText(source) : null) ?? source;
                shown = shown.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
                if (shown.Length == 0) {
                    shown = source.Length > 0 ? source : "?";
                }
                _shown[id] = shown;
            }
            return shown;
        }

        /// <summary>The characters from to end of a paragraph as they read: formulas as shown, footnote marks left out.</summary>
        internal string Plain(RichPar p, int from, int to) {
            StringBuilder sb = new StringBuilder();
            for (int c = from; c < to; c++) {
                if ((p.Style[c] & Formula) != 0) {
                    sb.Append(FormulaShown(p.Style[c]));
                } else if (p.Text[c] != NoteChar) {
                    sb.Append(p.Text[c]);
                }
            }
            return sb.ToString();
        }

        /// <summary>A paragraph as a search reads it, formulas as their source; map gets the character of every place and,
        /// last, the paragraph's length.</summary>
        internal string Searched(RichPar p, List<int> map) {
            StringBuilder sb = new StringBuilder();
            for (int c = 0; c < p.Text.Length; c++) {
                string part = (p.Style[c] & Formula) != 0 ? FormulaOf(p.Style[c]) : null;
                if (part == null) {
                    map.Add(c);
                    sb.Append(p.Text[c]);
                } else {
                    for (int k = 0; k < part.Length; k++) {
                        map.Add(c);
                    }
                    sb.Append(part);
                }
            }
            map.Add(p.Text.Length);
            return sb.ToString();
        }

        /// <summary>Puts a formula before character c of paragraph r.</summary>
        internal void InsertFormula(int r, int c, string source) {
            Insert(r, c, NoteChar, FormulaStyle(source), -1);
        }

        /// <summary>Gives the formula at character c of paragraph r another source.</summary>
        internal void SetFormula(int r, int c, string source) {
            Own(r).Style[c] = FormulaStyle(source);
        }

        /// <summary>Reads "$source$" at s[i] into a formula character; the index behind it, or -1 when it is a plain dollar.
        /// As in Pandoc a formula opens before and closes behind a character that is no blank; "$5-$6" stays text.</summary>
        int ReadFormula(RichPar q, string s, int i) {
            if (i + 1 >= s.Length || char.IsWhiteSpace(s[i + 1]) || s[i + 1] == '$') {
                return -1;
            }
            for (int j = i + 2; j < s.Length; j++) {
                if (s[j] != '$' || s[j - 1] == '\\') {
                    continue;
                }
                if (char.IsWhiteSpace(s[j - 1]) || (j + 1 < s.Length && char.IsDigit(s[j + 1]) && char.IsDigit(s[i + 1]))) {
                    return -1;
                }
                q.Text.Append(NoteChar);
                q.Style.Add(FormulaStyle(s.Substring(i + 1, j - i - 1)));
                q.Color.Add(-1);
                return j + 1;
            }
            return -1;
        }
    }

    public sealed partial class RichMemo {
        static RichDocument _clipDoc;       // the document the copied paragraphs came from

        /// <summary>A formula was double clicked, or Enter pressed with the cursor before it; the argument is its source.
        /// The cursor then stands before it, so that SetFormula changes it.</summary>
        public event Action<string> FormulaClicked;

        /// <summary>What a formula's source is shown as, one line (the document's FormulaText).</summary>
        public Func<string, string> FormulaText {
            get { return _doc.FormulaText; }
            set { _doc.FormulaText = value; }
        }

        /// <summary>The column of the formula at or before the cursor (-1: none).</summary>
        int FormulaIndex() {
            RichPar p = _pars[_row];
            if (_col < p.Text.Length && (p.Style[_col] & RichDocument.Formula) != 0) {
                return _col;
            }
            return _col > 0 && _col <= p.Text.Length && (p.Style[_col - 1] & RichDocument.Formula) != 0 ? _col - 1 : -1;
        }

        /// <summary>The source of the formula at the cursor (null: none).</summary>
        public string FormulaAtCaret() {
            int k = FormulaIndex();
            return k < 0 ? null : _doc.FormulaOf(_pars[_row].Style[k]);
        }

        /// <summary>Puts a formula at the cursor (Features.Formula), as one step for Undo.</summary>
        public void InsertFormula(string source) {
            if (!Has(RichFeatures.Formula) || string.IsNullOrWhiteSpace(source) || _pars[_row].ImagePath != null || RichDocument.IsBreak(_pars[_row])) {
                return;
            }
            _doc.Break();
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _doc.InsertFormula(_row, _col, source.Trim());
            _col++;
            Changed();
        }

        /// <summary>Gives the formula at the cursor another source; an empty one removes the formula.</summary>
        public void SetFormula(string source) {
            int k = FormulaIndex();
            if (k < 0) {
                return;
            }
            _doc.Break();
            _doc.Begin(_row, _col, "");
            _ar = -1;
            if (string.IsNullOrWhiteSpace(source)) {
                _doc.Delete(_row, k, _row, k + 1);
                _col = k;
            } else {
                _doc.SetFormula(_row, k, source.Trim());
            }
            Changed();
        }

        /// <summary>Raises FormulaClicked for a double click on a formula; false when there is none under the pointer.</summary>
        bool FormulaPress(RichLine l, int x) {
            if (FormulaClicked == null) {
                return false;
            }
            RichPar p = _pars[l.Par];
            for (int c = 0; c < l.Length; c++) {
                if (x >= l.X[c] && x < l.X[c + 1]) {
                    string source = _doc.FormulaOf(p.Style[l.At + c]);
                    if (source == null) {
                        return false;
                    }
                    App.Capture = null;
                    Go(l.Par, l.At + c, false, false);
                    FormulaClicked(source);
                    return true;
                }
            }
            return false;
        }
    }
}
