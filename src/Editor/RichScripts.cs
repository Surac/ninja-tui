// Superscript, subscript and line spacing of a rich text. A terminal cell has no half rows: raised and lowered letters are
// drawn with the Unicode characters made for them where there is one, else as they are.
using System;

namespace NjTui {

    public sealed partial class RichDocument {
        internal const int Superscript = 1 << 13, Subscript = 1 << 14;      // style bits below the link number
        internal const int MaxLineSpace = 3;

        /// <summary>The character a raised or lowered one is drawn with (itself where Unicode has none).</summary>
        internal static char ScriptChar(char c, int style) {
            if ((style & (Superscript | Subscript)) == 0) {
                return c;
            }
            const string plain = "0123456789+-=()";
            int at = plain.IndexOf(c);
            if ((style & Superscript) != 0) {
                if (at >= 0) {
                    return "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾"[at];
                }
                at = "abcdefghijklmnoprstuvwxyz".IndexOf(c);
                return at >= 0 ? "ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖʳˢᵗᵘᵛʷˣʸᶻ"[at] : c;
            }
            if (at >= 0) {
                return "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎"[at];
            }
            at = "aehijklmnoprstuvx".IndexOf(c);
            return at >= 0 ? "ₐₑₕᵢⱼₖₗₘₙₒₚᵣₛₜᵤᵥₓ"[at] : c;
        }

        /// <summary>The empty rows after every line of a paragraph.</summary>
        public int LineSpaceOf(int p) {
            return Pars[p].LineSpace;
        }

        /// <summary>Puts 0 to 3 empty rows after every line of a paragraph (0: single spacing, 1: double); needs the
        /// Layout feature.</summary>
        public void SetLineSpace(int p, int rows) {
            if (!Has(RichFeatures.Layout)) {
                return;
            }
            Own(p).LineSpace = Math.Max(0, Math.Min(MaxLineSpace, rows));
            Version++;
        }
    }

    public sealed partial class RichMemo {
        /// <summary>The empty rows after every line of a paragraph.</summary>
        public int LineSpaceOf(int p) {
            return _doc.LineSpaceOf(p);
        }

        /// <summary>Sets the line spacing of the paragraphs of the selection, else of the caret's, as one undo step
        /// (see RichDocument.SetLineSpace).</summary>
        public void SetLineSpace(int rows) {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                r0 = _row;
                r1 = _row;
            }
            ChangeParagraphs(delegate(RichDocument d) {
                for (int p = r0; p <= r1; p++) {
                    d.SetLineSpace(p, rows);
                }
            });
        }

        /// <summary>Raises the selection (or the next typed text), or puts it back when it is all raised.</summary>
        public void ToggleSuperscript() {
            if (Has(RichFeatures.Scripts)) {
                Style(RichDocument.Superscript);
            }
        }

        /// <summary>Lowers the selection, like ToggleSuperscript.</summary>
        public void ToggleSubscript() {
            if (Has(RichFeatures.Scripts)) {
                Style(RichDocument.Subscript);
            }
        }
    }
}
