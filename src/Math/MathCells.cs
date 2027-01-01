// Sets a formula in character cells: fraction lines, roots, large signs and tall brackets over several rows.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>A rectangle of characters with the row its neighbours line up with.</summary>
    sealed class CellBox {
        public List<char[]> Rows = new List<char[]>();
        public int Width, Middle;

        /// <summary>The rows.</summary>
        public int Height {
            get { return Rows.Count; }
        }

        /// <summary>An empty box of a size.</summary>
        public CellBox(int width, int height, int middle) {
            Width = width;
            Middle = middle;
            for (int y = 0; y < height; y++) {
                char[] row = new char[width];
                Array.Fill(row, ' ');
                Rows.Add(row);
            }
        }

        /// <summary>One row of text.</summary>
        public CellBox(string text) : this(text.Length, 1, 0) {
            text.CopyTo(0, Rows[0], 0, text.Length);
        }

        /// <summary>Copies another box to a place.</summary>
        public void Draw(CellBox b, int x, int y) {
            for (int r = 0; r < b.Height; r++) {
                Array.Copy(b.Rows[r], 0, Rows[y + r], x, b.Width);
            }
        }

        /// <summary>Boxes side by side on their middle rows.</summary>
        public static CellBox Beside(List<CellBox> boxes) {
            int width = 0, above = 0, below = 0;
            for (int i = 0; i < boxes.Count; i++) {
                width += boxes[i].Width;
                above = Math.Max(above, boxes[i].Middle);
                below = Math.Max(below, boxes[i].Height - 1 - boxes[i].Middle);
            }
            CellBox all = new CellBox(width, above + below + 1, above);
            int x = 0;
            for (int i = 0; i < boxes.Count; i++) {
                all.Draw(boxes[i], x, above - boxes[i].Middle);
                x += boxes[i].Width;
            }
            return all;
        }
    }

    /// <summary>The layout of a formula in character cells.</summary>
    static class MathCells {
        const string Raised = "0⁰1¹2²3³4⁴5⁵6⁶7⁷8⁸9⁹+⁺−⁻=⁼(⁽)⁾nⁿiⁱ";
        const string Lowered = "0₀1₁2₂3₃4₄5₅6₆7₇8₈9₉+₊−₋=₌(₍)₎aₐeₑoₒxₓiᵢjⱼkₖnₙmₘ";

        /// <summary>The box of a node.</summary>
        public static CellBox Set(MathNode n) {
            switch (n.Kind) {
                case MathKind.Row:
                    return Row(n);
                case MathKind.Text:
                    return new CellBox(n.Value);
                case MathKind.Fraction:
                    return Fraction(Set(n.Items[0]), Set(n.Items[1]));
                case MathKind.Root:
                    return Root(n);
                case MathKind.Scripts:
                    return Scripts(n);
                case MathKind.Operator:
                    return Operator(n);
                case MathKind.Fence:
                    return Fence(Set(n.Items[0]), n.Open, n.Close);
                case MathKind.Matrix:
                    return Matrix(n);
                default:
                    return Accent(n);
            }
        }

        /// <summary>Items side by side, relations and binary signs with a blank on both sides.</summary>
        static CellBox Row(MathNode n) {
            List<CellBox> boxes = new List<CellBox>();
            for (int i = 0; i < n.Items.Count; i++) {
                MathNode item = n.Items[i];
                CellBox box = Set(item);
                bool binary = item.Spaced && i > 0 && !n.Items[i - 1].Spaced && i + 1 < n.Items.Count;
                if (binary) {
                    boxes.Add(new CellBox(" "));
                }
                boxes.Add(box);
                if (binary || i + 1 < n.Items.Count && (item.Value == "," || item.Kind == MathKind.Operator)) {
                    boxes.Add(new CellBox(" "));
                } else if (item.Kind == MathKind.Text && item.Value.Length > 1 && char.IsLetter(item.Value[0]) && i + 1 < n.Items.Count && n.Items[i + 1].Kind == MathKind.Text && !n.Items[i + 1].Spaced) {
                    boxes.Add(new CellBox(" "));                    // sin x
                }
            }
            return boxes.Count == 0 ? new CellBox(" ") : CellBox.Beside(boxes);
        }

        /// <summary>The numerator over a line over the denominator.</summary>
        static CellBox Fraction(CellBox top, CellBox under) {
            int width = Math.Max(top.Width, under.Width) + 2;
            CellBox b = new CellBox(width, top.Height + 1 + under.Height, top.Height);
            b.Draw(top, (width - top.Width) / 2, 0);
            Array.Fill(b.Rows[top.Height], '─');
            b.Draw(under, (width - under.Width) / 2, top.Height + 1);
            return b;
        }

        /// <summary>A root sign with a line over what is under it.</summary>
        static CellBox Root(MathNode n) {
            CellBox inner = Set(n.Items[0]);
            CellBox index = n.Index != null ? Set(n.Index) : null;
            int lead = index != null ? index.Width : 0;
            int extra = index != null ? Math.Max(0, index.Height - inner.Height) : 0;
            CellBox b = new CellBox(lead + 1 + inner.Width, inner.Height + 1 + extra, extra + 1 + inner.Middle);
            b.Draw(inner, lead + 1, extra + 1);
            b.Rows[extra][lead] = '┌';
            for (int x = lead + 1; x < b.Width; x++) {
                b.Rows[extra][x] = '─';
            }
            for (int y = extra + 1; y < b.Height; y++) {
                b.Rows[y][lead] = y == b.Height - 1 ? '√' : '│';
            }
            if (index != null) {
                b.Draw(index, 0, Math.Max(0, b.Height - 1 - index.Height));
            }
            return b;
        }

        /// <summary>The text of a one-row script in raised or lowered characters (null: some have none).</summary>
        static string Small(CellBox box, string forms) {
            if (box.Height != 1) {
                return null;
            }
            char[] made = new char[box.Width];
            for (int i = 0; i < box.Width; i++) {
                int k = forms.IndexOf(box.Rows[0][i]);
                if (k < 0 || k % 2 != 0) {
                    return null;
                }
                made[i] = forms[k + 1];
            }
            return new string(made);
        }

        /// <summary>A base with scripts: as Unicode's small characters where all have one, else above and below.</summary>
        static CellBox Scripts(MathNode n) {
            CellBox of = Set(n.Items[0]);
            CellBox high = n.High != null ? Set(n.High) : null;
            CellBox low = n.Low != null ? Set(n.Low) : null;
            string up = high != null ? Small(high, Raised) : null;
            string down = low != null ? Small(low, Lowered) : null;
            if (of.Height == 1 && (high == null || up != null) && (low == null || down != null)) {
                return CellBox.Beside(new List<CellBox> { of, new CellBox((down ?? "") + (up ?? "")) });
            }
            int above = high != null ? high.Height : 0;
            int below = low != null ? low.Height : 0;
            if (of.Height > 1) {                                    // the scripts stand beside the top and bottom rows
                above = Math.Max(0, above - 1);
                below = Math.Max(0, below - 1);
            }
            CellBox b = new CellBox(of.Width + Math.Max(high != null ? high.Width : 0, low != null ? low.Width : 0), above + of.Height + below, above + of.Middle);
            b.Draw(of, 0, above);
            if (high != null) {
                b.Draw(high, of.Width, 0);
            }
            if (low != null) {
                b.Draw(low, of.Width, b.Height - low.Height);
            }
            return b;
        }

        /// <summary>A large sign with its limits under and over it.</summary>
        static CellBox Operator(MathNode n) {
            CellBox sign;
            if (n.Value == "∑") {
                sign = Art("──┐", " > ", "──┘");
            } else if (n.Value == "∏") {
                sign = Art("┬─┬", "│ │", "┴ ┴");
            } else if (n.Value == "∫") {
                sign = Art("⌠", "│", "⌡");
            } else {
                sign = new CellBox(n.Value);
            }
            CellBox high = n.High != null ? Set(n.High) : null;
            CellBox low = n.Low != null ? Set(n.Low) : null;
            int width = Math.Max(sign.Width, Math.Max(high != null ? high.Width : 0, low != null ? low.Width : 0));
            int above = high != null ? high.Height : 0;
            CellBox b = new CellBox(width, above + sign.Height + (low != null ? low.Height : 0), above + sign.Middle);
            b.Draw(sign, (width - sign.Width) / 2, above);
            if (high != null) {
                b.Draw(high, (width - high.Width) / 2, 0);
            }
            if (low != null) {
                b.Draw(low, (width - low.Width) / 2, above + sign.Height);
            }
            return b;
        }

        /// <summary>A sign of three rows, lined up on its middle one.</summary>
        static CellBox Art(string top, string middle, string bottom) {
            CellBox b = new CellBox(top.Length, 3, 1);
            top.CopyTo(0, b.Rows[0], 0, top.Length);
            middle.CopyTo(0, b.Rows[1], 0, middle.Length);
            bottom.CopyTo(0, b.Rows[2], 0, bottom.Length);
            return b;
        }

        /// <summary>Brackets as tall as what they hold.</summary>
        static CellBox Fence(CellBox inner, char open, char close) {
            if (open == '{') {                                  // cases: a brace at the left only
                CellBox brace = new CellBox(inner.Width + 2, inner.Height, inner.Middle);
                brace.Draw(inner, 2, 0);
                for (int y = 0; y < brace.Height; y++) {
                    brace.Rows[y][0] = brace.Height == 1 ? '{' : y == 0 ? '⎧' : y == brace.Height - 1 ? '⎩' : y == brace.Height / 2 ? '⎨' : '⎪';
                }
                return brace;
            }
            CellBox b = new CellBox(inner.Width + 2, inner.Height, inner.Middle);
            b.Draw(inner, 1, 0);
            string left = open == '(' ? "⎛⎜⎝" : "⎡⎢⎣";
            string right = close == ')' ? "⎞⎟⎠" : "⎤⎥⎦";
            for (int y = 0; y < b.Height; y++) {
                int k = y == 0 ? 0 : y == b.Height - 1 ? 2 : 1;
                b.Rows[y][0] = b.Height == 1 ? open : left[k];
                b.Rows[y][b.Width - 1] = b.Height == 1 ? close : right[k];
            }
            return b;
        }

        /// <summary>Cells in columns between tall brackets.</summary>
        static CellBox Matrix(MathNode n) {
            List<List<CellBox>> cells = new List<List<CellBox>>();
            List<int> widths = new List<int>();
            for (int r = 0; r < n.Cells.Count; r++) {
                cells.Add(new List<CellBox>());
                for (int c = 0; c < n.Cells[r].Count; c++) {
                    CellBox box = Set(n.Cells[r][c]);
                    cells[r].Add(box);
                    if (c >= widths.Count) {
                        widths.Add(box.Width);
                    }
                    widths[c] = Math.Max(widths[c], box.Width);
                }
            }
            int gap = n.Value == "align" ? 0 : 2;
            int width = 0;
            for (int c = 0; c < widths.Count; c++) {
                width += widths[c] + (c > 0 ? gap : 0);
            }
            List<CellBox> lines = new List<CellBox>();
            int height = 0;
            for (int r = 0; r < cells.Count; r++) {
                List<CellBox> line = new List<CellBox>();
                for (int c = 0; c < cells[r].Count; c++) {
                    CellBox box = cells[r][c];
                    CellBox padded = new CellBox(widths[c] + (c > 0 ? gap : 0), box.Height, box.Middle);
                    int free = widths[c] - box.Width;
                    int shift = n.Value == "cases" ? 0 : n.Value == "align" ? (c % 2 == 0 && n.Cells[r].Count > 1 ? free : 0) : free / 2;
                    padded.Draw(box, (c > 0 ? gap : 0) + shift, 0);
                    line.Add(padded);
                }
                lines.Add(CellBox.Beside(line));
                height += lines[r].Height;
            }
            CellBox all = new CellBox(Math.Max(1, width), Math.Max(1, height), Math.Max(0, (height - 1) / 2));
            int y = 0;
            for (int r = 0; r < lines.Count; r++) {
                all.Draw(lines[r], 0, y);
                y += lines[r].Height;
            }
            return n.Value.Length > 0 ? all : Fence(all, '[', ']');
        }

        /// <summary>A line, arrow or hat in the row above.</summary>
        static CellBox Accent(MathNode n) {
            CellBox inner = Set(n.Items[0]);
            CellBox b = new CellBox(inner.Width, inner.Height + 1, inner.Middle + 1);
            b.Draw(inner, 0, 1);
            for (int x = 0; x < b.Width; x++) {
                b.Rows[0][x] = n.Value == "bar" ? '_' : n.Value == "vec" ? x == b.Width - 1 ? '→' : '─' : x == b.Width / 2 ? '^' : ' ';
            }
            return b;
        }
    }
}
