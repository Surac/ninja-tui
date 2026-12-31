// Jump marks, captions and cross references of a rich text. A paragraph can carry a mark (its anchor) and be a caption,
// numbered within its category. A reference is a link "ref:kind:anchor#serial" whose text the document keeps up to date:
// the number, the page or the words of the marked paragraph.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What a cross reference shows of its target.</summary>
    public enum RichReference {
        /// <summary>The target's number: of a caption, a numbered heading or a numbered item</summary>
        Number,
        /// <summary>The page the target starts on</summary>
        Page,
        /// <summary>The target's words</summary>
        Text
    }

    /// <summary>A paragraph a reference can point at.</summary>
    public struct RichTarget {
        /// <summary>The paragraph</summary>
        public int Paragraph;
        /// <summary>Its mark</summary>
        public string Anchor;
        /// <summary>What stands before its words ("Figure 2:", "1.3", "4."; "" for none)</summary>
        public string Label;
        /// <summary>Its words</summary>
        public string Text;
    }

    public sealed partial class RichDocument {
        const string ReferenceScheme = "ref:";

        /// <summary>The mark of a paragraph ("" for none).</summary>
        public string AnchorOf(int p) {
            return Pars[p].Anchor ?? "";
        }

        /// <summary>Gives a paragraph a mark ("" takes it away); false when another paragraph has it or it holds a blank,
        /// a quote, a colon, # or a bracket. Needs the References feature.</summary>
        public bool SetAnchor(int p, string name) {
            if (!Has(RichFeatures.References) || name == null || name.IndexOfAny(new char[] { ' ', '"', ':', '#', '(', ')', '\n' }) >= 0) {
                return false;
            }
            int other = FindAnchor(name);
            if (other >= 0 && other != p) {
                return false;
            }
            Own(p).Anchor = name.Length == 0 ? null : name;
            Version++;
            return true;
        }

        /// <summary>The paragraph with a mark (-1: none).</summary>
        public int FindAnchor(string name) {
            for (int i = 0; !string.IsNullOrEmpty(name) && i < Pars.Count; i++) {
                if (Pars[i].Anchor == name) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The caption category of a paragraph ("" when it is none).</summary>
        public string CaptionOf(int p) {
            return Pars[p].Caption ?? "";
        }

        /// <summary>Makes a paragraph a caption of a category ("Figure", "Table", any word of the program's), numbered
        /// within it; "" ends it. List items, headings and tables stay what they are. Needs the References feature.</summary>
        public void SetCaption(int p, string category) {
            if (!Has(RichFeatures.References) || category == null || category.IndexOfAny(new char[] { '"', '\n' }) >= 0) {
                return;
            }
            RichPar q = Pars[p];
            if (category.Length > 0 && (q.Bullet || q.Number || q.Table || q.ImagePath != null || q.Kind != 0)) {
                return;
            }
            Own(p).Caption = category.Length == 0 ? null : category;
            Version++;
        }

        /// <summary>The paragraphs with a mark, in the order of the text.</summary>
        public List<RichTarget> Targets() {
            List<RichTarget> l = new List<RichTarget>();
            Renumber();
            for (int i = 0; i < Pars.Count; i++) {
                if (Pars[i].Anchor != null) {
                    l.Add(new RichTarget { Paragraph = i, Anchor = Pars[i].Anchor, Label = Pars[i].Label ?? "", Text = Pars[i].Text.ToString() });
                }
            }
            return l;
        }

        /// <summary>Puts a reference to a mark before character c of paragraph r and returns the characters it takes (0
        /// without the References and Link features). It shows "??" while the mark does not exist.</summary>
        internal int InsertReference(int r, int c, string anchor, RichReference kind, int style, int color) {
            if (!Has(RichFeatures.References) || !Has(RichFeatures.Link) || string.IsNullOrEmpty(anchor)) {
                return 0;
            }
            string head = ReferenceScheme + kind.ToString().ToLowerInvariant() + ":" + anchor + "#";
            int serial = 1;
            while (_links.IndexOf(head + serial) >= 0) {
                serial++;
            }
            Renumber();
            string shown = Shown(kind, FindAnchor(anchor), null) ?? "?";
            Insert(r, c, shown, (style & ((1 << LinkShift) - 1)) | (LinkId(head + serial) << LinkShift), color);
            return shown.Length;
        }

        /// <summary>The mark a reference's link names (null: the address is no reference).</summary>
        internal static string ReferenceTarget(string url) {
            if (url == null || !url.StartsWith(ReferenceScheme, StringComparison.Ordinal)) {
                return null;
            }
            int colon = url.IndexOf(':', ReferenceScheme.Length), hash = url.LastIndexOf('#');
            return colon < 0 || hash <= colon ? null : url.Substring(colon + 1, hash - colon - 1);
        }

        /// <summary>What a reference shows for the paragraph target (null: leave it as it is, the page is not known).</summary>
        string Shown(RichReference kind, int target, Func<int, int> pageOf) {
            if (target < 0) {
                return "??";
            }
            if (kind == RichReference.Page) {
                return pageOf == null ? null : pageOf(target).ToString();
            }
            RichPar q = Pars[target];
            string words = q.Text.ToString().Replace(NoteChar.ToString(), "").Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (kind == RichReference.Number) {
                if (q.Caption != null || q.Number) {
                    return Format(q.Count, q.Number ? q.ListStyle : '\0');
                }
                if (q.Label != null) {
                    return q.Label.TrimEnd('.', ')');
                }
            }
            return words.Length == 0 ? "??" : words;
        }

        /// <summary>Writes into every reference what its target shows now; pageOf gives the page of a paragraph (null: page
        /// references stay). replaced hears of every text that changed: paragraph, start, old and new length. True when
        /// something changed.</summary>
        public bool UpdateReferences(Func<int, int> pageOf, Action<int, int, int, int> replaced = null) {
            if (!Has(RichFeatures.References)) {
                return false;
            }
            bool changed = false;
            Renumber();
            for (int i = 0; i < Pars.Count; i++) {
                for (int c = 0; c < Pars[i].Style.Count; c++) {
                    string url = LinkOf(Pars[i].Style[c]), anchor = ReferenceTarget(url);
                    if (anchor == null) {
                        continue;
                    }
                    int end = c + 1;
                    while (end < Pars[i].Style.Count && LinkOf(Pars[i].Style[end]) == url) {
                        end++;
                    }
                    int colon = url.IndexOf(':', ReferenceScheme.Length);
                    RichReference kind;
                    string shown = Enum.TryParse(url.Substring(ReferenceScheme.Length, colon - ReferenceScheme.Length), true, out kind)
                        ? Shown(kind, FindAnchor(anchor), pageOf) : null;
                    if (shown != null && shown != Pars[i].Text.ToString(c, end - c)) {
                        int style = Pars[i].Style[c], color = Pars[i].Color[c];
                        RichPar q = Own(i);
                        q.Text.Remove(c, end - c);
                        q.Style.RemoveRange(c, end - c);
                        q.Color.RemoveRange(c, end - c);
                        Insert(i, c, shown, style, color);
                        if (replaced != null) {
                            replaced(i, c, end - c, shown.Length);
                        }
                        end = c + shown.Length;
                        changed = true;
                    }
                    c = end - 1;
                }
            }
            if (changed) {
                Version++;
            }
            return changed;
        }
    }

    public sealed partial class RichMemo {
        /// <summary>The mark of a paragraph ("" for none).</summary>
        public string AnchorOf(int p) {
            return _doc.AnchorOf(p);
        }

        /// <summary>Gives a paragraph a mark as an undo step (see RichDocument.SetAnchor).</summary>
        public bool SetAnchor(int p, string name) {
            bool done = false;
            ChangeParagraphs(delegate(RichDocument d) { done = d.SetAnchor(p, name); });
            return done;
        }

        /// <summary>The caption category of a paragraph ("" when it is none).</summary>
        public string CaptionOf(int p) {
            return _doc.CaptionOf(p);
        }

        /// <summary>Makes the caret's paragraph a caption of a category, or ends it ("") (see RichDocument.SetCaption).</summary>
        public void SetCaption(string category) {
            int p = _row;
            ChangeParagraphs(delegate(RichDocument d) { d.SetCaption(p, category); });
        }

        /// <summary>The paragraphs with a mark, in the order of the text.</summary>
        public List<RichTarget> Targets() {
            return _doc.Targets();
        }

        /// <summary>Puts a cross reference to a mark at the caret; false without the References and Link features.</summary>
        public bool InsertReference(string anchor, RichReference kind) {
            if (!Has(RichFeatures.References) || !Has(RichFeatures.Link) || string.IsNullOrEmpty(anchor)
                    || _pars[_row].ImagePath != null || RichDocument.IsBreak(_pars[_row])) {
                return false;
            }
            _doc.Break();
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _col += _doc.InsertReference(_row, _col, anchor, kind, _pendStyle, _pendColor);
            _doc.Break();
            Changed();
            return true;
        }

        /// <summary>Brings the references up to date, the caret staying at its place in the text.</summary>
        bool RefreshReferences(Func<int, int> pageOf) {
            return _doc.UpdateReferences(pageOf, delegate(int p, int at, int before, int after) {
                if (_row == p && _col > at) {
                    _col = _col >= at + before ? _col + after - before : at + after;
                }
                if (_ar == p && _ac > at) {
                    _ac = _ac >= at + before ? _ac + after - before : at + after;
                }
            });
        }

        /// <summary>The first and end character of the reference that holds character c of a paragraph; false for none.</summary>
        bool ReferenceRun(int p, int c, out int first, out int end) {
            first = end = c;
            if (c < 0 || c >= _pars[p].Style.Count) {
                return false;
            }
            string url = _doc.LinkOf(_pars[p].Style[c]);
            if (RichDocument.ReferenceTarget(url) == null) {
                return false;
            }
            while (first > 0 && _doc.LinkOf(_pars[p].Style[first - 1]) == url) {
                first--;
            }
            while (end < _pars[p].Style.Count && _doc.LinkOf(_pars[p].Style[end]) == url) {
                end++;
            }
            return true;
        }
    }
}
