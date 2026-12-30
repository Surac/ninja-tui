// RichMemo's wiki links and tags (WikiText) and the list of names offered after "[[".
using System;
using System.Collections.Generic;

namespace NjTui {

    public sealed partial class RichMemo {
        const int OfferRows = 8;

        List<string> _offers;           // the names offered after "[[" (null: no list)
        int _offer;                     // the chosen one
        int _offerTop;                  // the first one shown
        int _offerAt;                   // the column behind "[["
        Rect _offerBox;                 // where the list was drawn

        /// <summary>Shows [[Name]], [[Name#Heading]], [[Name|Text]] and #tag as links (the text stays editable): a click or
        /// Ctrl+Enter raises LinkClicked with "wiki:Name#Heading" or "tag:name". Off unless a program sets it.</summary>
        public bool WikiLinks { get; set; }

        /// <summary>The names for what was typed after "[[" (null or an empty list: none); Enter or Tab puts "Name]]" there.</summary>
        public Func<string, List<string>> WikiSuggest { get; set; }

        /// <summary>The target of the wiki link or tag at the cursor ("wiki:Name#Heading", "tag:name"), or null.</summary>
        public string WikiTargetAtCaret() {
            RichPar p = _pars[_row];
            WikiSpan span;
            return WikiLinks && Prose(p) && WikiText.At(p.Text.ToString(), _col, true, out span) && !InCode(p, span.Start) ? span.Target : null;
        }

        /// <summary>True when a character stands in inline code.</summary>
        static bool InCode(RichPar p, int c) {
            return (p.Style[c] & BgMask) >> BgShift == RichDocument.CodeBg;
        }

        /// <summary>Raises LinkClicked for a press on a wiki link or tag; false when there is none under the pointer.</summary>
        bool WikiClick(RichLine l, int x) {
            RichPar p = _pars[l.Par];
            if (!WikiLinks || LinkClicked == null || !Prose(p)) {
                return false;
            }
            for (int c = 0; c < l.Length; c++) {
                if (x >= l.X[c] && x < l.X[c + 1]) {
                    WikiSpan span;
                    if (!WikiText.At(p.Text.ToString(), l.At + c, false, out span) || InCode(p, span.Start)) {
                        return false;
                    }
                    App.Capture = null;
                    Go(l.Par, l.At + c, false, false);
                    LinkClicked(span.Target);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Colors the wiki links and tags of a line whose text's last row is screen row y.</summary>
        void MarkWiki(Screen s, Theme t, RichLine l, int y) {
            RichPar p = _pars[l.Par];
            if (!Prose(p) || y < s.Clip.Y || y >= s.Clip.Y + s.Clip.H) {
                return;
            }
            string text = p.Text.ToString();
            int from = 0;
            WikiSpan span;
            while (WikiText.Next(text, ref from, out span) && span.Start < l.At + l.Length) {
                if (InCode(p, span.Start)) {
                    continue;
                }
                for (int c = Math.Max(span.Start, l.At); c < Math.Min(span.Start + span.Length, l.At + l.Length); c++) {
                    int x = FrameX + (l.Span > 0 ? l.Shift : 0) + 1 + l.Indent + l.X[c - l.At];
                    for (int w = l.X[c - l.At + 1] - l.X[c - l.At] - 1; w >= 0; w--) {
                        if (x + w >= s.Clip.X && x + w < s.Clip.X + s.Clip.W) {
                            s.SetStyle(x + w, y, (p.Style[c] & 15) | Screen.StyleUnderline);
                            s.SetFgRgb(x + w, y, t.Rgb[t.HelpLink & 15]);
                        }
                    }
                }
            }
        }

        /// <summary>Asks for the names that fit what stands between "[[" and the cursor, or closes the list.</summary>
        void Offer() {
            List<string> names = null;
            int open = -1;
            if (WikiSuggest != null && _ar < 0) {
                string before = _pars[_row].Text.ToString(0, _col);
                open = before.LastIndexOf("[[", StringComparison.Ordinal);
                if (open >= 0 && before.IndexOfAny(new char[] { '[', ']', '\n' }, open + 2) < 0) {
                    names = WikiSuggest(before.Substring(open + 2));
                }
            }
            _offers = names != null && names.Count > 0 ? names : null;
            _offerAt = open + 2;
            _offer = 0;
            _offerTop = 0;
        }

        /// <summary>A key for the open list: the arrows choose, Enter or Tab takes, Esc closes.</summary>
        bool OfferKey(KeyEvent e) {
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Up:
                    _offer = (_offer + _offers.Count - 1) % _offers.Count;
                    return true;
                case KeyCode.Down:
                    _offer = (_offer + 1) % _offers.Count;
                    return true;
                case KeyCode.Enter:
                case KeyCode.Tab:
                    Take(_offers[_offer]);
                    return true;
                case KeyCode.Esc:
                    _offers = null;
                    return true;
            }
            return false;
        }

        /// <summary>Puts "Name]]" in place of what was typed after "[[".</summary>
        void Take(string name) {
            _offers = null;
            bool closed = string.CompareOrdinal(_pars[_row].Text.ToString(), _col, "]]", 0, 2) == 0;
            int to = _col;
            _col = _offerAt;
            Go(_row, to, true, false);          // the typed part is selected and replaced
            InsertText(closed ? name : name + "]]");
            _doc.Break();
            if (closed) {
                Go(_row, _col + 2, false, false);
            }
        }

        /// <summary>A press or the wheel on the open list; false when the pointer is elsewhere (a press then closes it).</summary>
        bool OfferMouse(KeyEvent e) {
            if (!_offerBox.Contains(e.X, e.Y)) {
                if (e.Mouse == MouseKind.Press) {
                    _offers = null;
                }
                return false;
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                _offer = Math.Max(0, Math.Min(_offers.Count - 1, _offer + (e.Mouse == MouseKind.WheelDown ? 1 : -1)));
            } else if (e.Mouse == MouseKind.Press && e.Button == 0) {
                Take(_offers[_offerTop + e.Y - _offerBox.Y]);
            }
            return true;
        }

        /// <summary>Draws the list under the cursor, above it where there is more room.</summary>
        void DrawOffers(Screen s, Theme t) {
            int below = TextY + Rows - s.CursorY - 1, above = s.CursorY - TextY;
            bool under = below >= Math.Min(OfferRows, _offers.Count) || below >= above;
            int rows = Math.Min(Math.Min(OfferRows, _offers.Count), Math.Max(1, under ? below : above));
            int width = 1;
            for (int i = 0; i < _offers.Count; i++) {
                width = Math.Max(width, _offers[i].Length);
            }
            width = Math.Min(width + 2, Math.Max(3, Width - 1));
            int x = Math.Max(Bounds.X, Math.Min(s.CursorX, Bounds.X + Width - 1 - width));
            int y = under ? s.CursorY + 1 : s.CursorY - rows;
            _offerTop = Math.Max(0, Math.Min(Math.Min(_offerTop, _offer), _offers.Count - rows));
            _offerTop = Math.Max(_offerTop, _offer - rows + 1);
            _offerBox = new Rect(x, y, width, rows);
            for (int i = 0; i < rows; i++) {
                byte a = _offerTop + i == _offer ? t.MenuSel : t.Menu;
                s.Fill(new Rect(x, y + i, width, 1), ' ', a);
                string name = _offers[_offerTop + i];
                name = name.Length > width - 2 ? name.Substring(0, Math.Max(0, width - 5)) + "..." : name;
                for (int k = 0; k < name.Length && k < width - 2; k++) {
                    s.Put(x + 1 + k, y + i, name[k], a);
                }
            }
        }
    }
}
