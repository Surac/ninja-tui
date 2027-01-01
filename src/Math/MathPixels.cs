// Sets a formula with strokes, for pictures of any size: letters from LineFont, Greek letters and signs from here.
// Lengths are in em (the font size), y grows downward and 0 is the baseline of a box.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A stroke of a laid out formula: a polyline with its pen width.</summary>
    struct MathStroke {
        public double[][] Points;
        public double Pen;
    }

    /// <summary>Strokes in a box: Width to the right of 0, Up above the baseline and Down under it.</summary>
    sealed class MathPixelBox {
        public double Width, Up, Down;
        public List<MathStroke> Strokes = new List<MathStroke>();

        /// <summary>Adds another box's strokes, moved and scaled.</summary>
        public void Add(MathPixelBox b, double x, double y, double scale = 1) {
            for (int i = 0; i < b.Strokes.Count; i++) {
                double[][] from = b.Strokes[i].Points;
                double[][] to = new double[from.Length][];
                for (int k = 0; k < from.Length; k++) {
                    to[k] = new double[] { x + from[k][0] * scale, y + from[k][1] * scale };
                }
                Strokes.Add(new MathStroke { Points = to, Pen = b.Strokes[i].Pen * scale });
            }
        }

        /// <summary>Adds a line of the formula's own (fraction bar, bracket); the points are x, y pairs.</summary>
        public void Line(params double[] xy) {
            double[][] p = new double[xy.Length / 2][];
            for (int i = 0; i < p.Length; i++) {
                p[i] = new double[] { xy[2 * i], xy[2 * i + 1] };
            }
            Strokes.Add(new MathStroke { Points = p, Pen = MathPixels.Pen });
        }
    }

    /// <summary>The layout of a formula with strokes.</summary>
    static class MathPixels {
        /// <summary>The width of the pen.</summary>
        public const double Pen = 0.07;
        const double Unit = 0.7 / 16;           // of LineFont's grid: its capitals are 0.7 em high
        const double Advance = 11 * Unit;
        const double Axis = -0.3;               // fraction bars and brackets centre here
        const double Small = 0.7;               // scripts and limits

        // the same grid as LineFont: x 0..8, capitals y 0..16, small letters from 6, descenders to 20; ~ rounds a corner
        static readonly Dictionary<char, string> Signs = new Dictionary<char, string> {
            { 'α', "8,6 ~4,16 ~0,16 ~0,6 ~4,6 8,16" }, { 'β', "1,20 1,3 ~2,0 ~7,0 ~7,7.5 2,8;3,8 ~8,8 ~8,16 ~3,16 1,14" },
            { 'γ', "0,6 4,15 8,6;4,15 4,20" }, { 'δ', "7,1 ~2,0 ~2,4 ~8,10 ~8,16 ~0,16 ~0,8 4,7" }, { 'ε', "8,7 ~5,6 ~0,6 ~0,11 4,11;4,11 ~0,11 ~0,16 ~5,16 8,15" },
            { 'ζ', "2,0 7,0 ~0,9 ~0,16 ~6,16 ~6,19 4,20" }, { 'η', "0,7 2,6 2,16;2,9 ~4,6 ~7,6 ~7,9 7,20" },
            { 'θ', "~4,0 ~8,0 ~8,16 ~0,16 ~0,0 ~4,0;0,8 8,8" }, { 'ι', "3,6 ~3,16 6,15" }, { 'κ', "1,6 1,16;7,6 1,12;3,10.5 8,16" },
            { 'λ', "1,0 3,1 8,16;4,6 0,16" }, { 'μ', "1,6 1,20;1,13 ~2,16 ~5,16 7,13;7,6 7,14 8,16" }, { 'ν', "0,6 2,6 4,16 ~8,11 7,6" },
            { 'ξ', "7,0 ~1,0 ~1,7 5,7;5,7 ~0,8 ~0,16 ~7,16 ~7,19 5,20" }, { 'π', "0,8 ~1,6 8,6;2.5,6 2,16;6,6 ~6,16 8,15" },
            { 'ρ', "1,20 1,9 ~2,6 ~8,6 ~8,16 ~2,16 1,14" }, { 'σ', "8,6 4,6 ~0,6 ~0,16 ~7,16 ~7,6 4,6" }, { 'τ', "0,8 ~1,6 8,6;4,6 ~4,16 6,15" },
            { 'υ', "0,6 2,6 ~2,16 ~7,16 ~8,9 7,6" }, { 'φ', "4,3 4,20;4,6 ~0,6 ~0,15 ~8,15 ~8,6 4,6" }, { 'χ', "0,6 2,6 6,20 8,20;8,6 0,20" },
            { 'ψ', "0,6 1,6 ~1,15 ~7,15 ~7,6 8,6;4,3 4,20" }, { 'ω', "2,6 ~0,8 ~0,16 ~4,16 4,10;4,10 ~4,16 ~8,16 ~8,8 6,6" },
            { 'Γ', "1,16 1,0 8,0 8,3" }, { 'Δ', "4,0 8,16 0,16 4,0" }, { 'Θ', "~4,0 ~8,0 ~8,16 ~0,16 ~0,0 ~4,0;2,8 6,8" },
            { 'Λ', "0,16 4,0 8,16" }, { 'Ξ', "0,0 8,0;1.5,8 6.5,8;0,16 8,16" }, { 'Π', "0,0 8,0;1.5,0 1.5,16;6.5,0 6.5,16" },
            { 'Σ', "8,3 8,0 0,0 4.5,8 0,16 8,16 8,13" }, { 'Φ', "4,0 4,16;4,3 ~0,3 ~0,13 ~8,13 ~8,3 4,3;2,0 6,0;2,16 6,16" },
            { 'Ψ', "4,0 4,16;0,1 1,1 ~1,10 ~7,10 ~7,1 8,1" }, { 'Ω', "0,16 3,16 ~0,11 ~0,0 ~8,0 ~8,11 5,16 8,16" },
            { '∑', "8,2 8,0 0,0 5,8 0,16 8,16 8,14" }, { '∏', "0,0 8,0;1.5,0 1.5,16;6.5,0 6.5,16" }, { '∫', "7,0 ~4,-1 ~4,8 ~4,17 1,16" },
            { '∞', "4,10 ~2,7 ~0,7 ~0,13 ~2,13 4,10 ~6,7 ~8,7 ~8,13 ~6,13 4,10" }, { '≤', "8,2 0,7 8,12;0,15 8,15" },
            { '≥', "0,2 8,7 0,12;0,15 8,15" }, { '≠', "0,6 8,6;0,11 8,11;6,3 2,14" }, { '≈', "0,7 ~2,4 ~6,8 8,5;0,12 ~2,9 ~6,13 8,10" },
            { '→', "0,9 8,9;5,6 8,9 5,12" }, { '←', "0,9 8,9;3,6 0,9 3,12" }, { '⇒', "0,7 6,7;0,11 6,11;4,4 8,9 4,14" },
            { '−', "0,9 8,9" }, { '∂', "1,1 ~3,0 ~8,0 ~8,16 ~0,16 ~0,7 ~5,7 8,9" }, { '∇', "0,0 8,0 4,16 0,0" },
            { '∈', "8,4 ~0,4 ~0,14 8,14;0,9 7,9" }, { '∀', "0,0 4,16 8,0;2,8 6,8" }, { '∃', "0,0 8,0 8,16 0,16;1,8 8,8" },
            { '∪', "0,4 ~0,14 ~8,14 8,4" }, { '∩', "0,14 ~0,4 ~8,4 8,14" }, { '⊂', "8,4 ~0,4 ~0,14 8,14" }
        };
        static readonly Dictionary<char, double[][][]> Parsed = new Dictionary<char, double[][][]>();

        /// <summary>The strokes of a character in grid units; an unknown one is glyph 0.</summary>
        static IList<double[][]> Glyph(char c) {
            string shape;
            if (!Signs.TryGetValue(c, out shape)) {
                return LineFont.Strokes(LineFont.Has(c) ? c : BigFont.Glyph0);
            }
            double[][][] all;
            if (!Parsed.TryGetValue(c, out all)) {
                string[] parts = shape.Split(';');
                all = new double[parts.Length][][];
                for (int i = 0; i < parts.Length; i++) {
                    all[i] = LineFont.Stroke(parts[i]);
                }
                Parsed[c] = all;
            }
            return all;
        }

        /// <summary>A word in one size.</summary>
        static MathPixelBox Text(string s) {
            MathPixelBox b = new MathPixelBox { Up = 0.75, Down = 0.2 };
            for (int i = 0; i < s.Length; i++) {
                if (char.IsHighSurrogate(s[i])) {
                    continue;                           // the low half stands for the code point
                }
                if (s[i] != ' ') {
                    IList<double[][]> strokes = Glyph(s[i]);
                    for (int k = 0; k < strokes.Count; k++) {
                        double[][] to = new double[strokes[k].Length][];
                        for (int j = 0; j < to.Length; j++) {
                            to[j] = new double[] { b.Width + (strokes[k][j][0] + 1.5) * Unit, (strokes[k][j][1] - 16) * Unit };
                        }
                        b.Strokes.Add(new MathStroke { Points = to, Pen = Pen });
                    }
                }
                b.Width += s[i] == ' ' ? Advance / 2 : Advance;
            }
            return b;
        }

        /// <summary>The box of a node.</summary>
        public static MathPixelBox Set(MathNode n) {
            switch (n.Kind) {
                case MathKind.Row:
                    return Row(n);
                case MathKind.Text:
                    return Text(n.Value);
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

        /// <summary>Items side by side on one baseline.</summary>
        static MathPixelBox Row(MathNode n) {
            MathPixelBox all = new MathPixelBox { Up = 0.75, Down = 0.2 };
            for (int i = 0; i < n.Items.Count; i++) {
                MathNode item = n.Items[i];
                MathPixelBox b = Set(item);
                bool binary = item.Spaced && i > 0 && !n.Items[i - 1].Spaced && i + 1 < n.Items.Count;
                if (binary) {
                    all.Width += 0.22;
                }
                all.Add(b, all.Width, 0);
                all.Width += b.Width;
                all.Up = Math.Max(all.Up, b.Up);
                all.Down = Math.Max(all.Down, b.Down);
                if (binary || item.Value == "," || item.Kind == MathKind.Operator) {
                    all.Width += 0.22;
                } else if (item.Kind == MathKind.Text && item.Value.Length > 1 && char.IsLetter(item.Value[0]) && i + 1 < n.Items.Count && n.Items[i + 1].Kind == MathKind.Text && !n.Items[i + 1].Spaced) {
                    all.Width += 0.2;
                }
            }
            return all;
        }

        /// <summary>The numerator over a bar over the denominator.</summary>
        static MathPixelBox Fraction(MathPixelBox top, MathPixelBox under) {
            MathPixelBox b = new MathPixelBox { Width = Math.Max(top.Width, under.Width) + 0.3 };
            double up = Axis - 0.14 - top.Down, down = Axis + 0.14 + under.Up;
            b.Add(top, (b.Width - top.Width) / 2, up);
            b.Line(0.06, Axis, b.Width - 0.06, Axis);
            b.Add(under, (b.Width - under.Width) / 2, down);
            b.Up = top.Up - up;
            b.Down = down + under.Down;
            return b;
        }

        /// <summary>A root sign with a line over what is under it.</summary>
        static MathPixelBox Root(MathNode n) {
            MathPixelBox inner = Set(n.Items[0]);
            MathPixelBox index = n.Index != null ? Set(n.Index) : null;
            double lead = index != null ? Math.Max(0, index.Width * Small - 0.2) : 0;
            double top = -inner.Up - 0.14, bottom = inner.Down;
            MathPixelBox b = new MathPixelBox { Width = lead + 0.55 + inner.Width + 0.1, Up = -top + 0.05, Down = bottom };
            b.Add(inner, lead + 0.55, 0);
            b.Line(lead + 0.02, Axis + 0.05, lead + 0.12, Axis, lead + 0.27, bottom, lead + 0.46, top, b.Width - 0.02, top);
            if (index != null) {
                double y = Axis - 0.12 - index.Down * Small;
                b.Add(index, 0, y, Small);
                b.Up = Math.Max(b.Up, index.Up * Small - y);
            }
            return b;
        }

        /// <summary>A base with a smaller superscript and subscript behind it.</summary>
        static MathPixelBox Scripts(MathNode n) {
            MathPixelBox of = Set(n.Items[0]);
            MathPixelBox b = new MathPixelBox { Width = of.Width, Up = of.Up, Down = of.Down };
            b.Add(of, 0, 0);
            double wide = 0;
            if (n.High != null) {
                MathPixelBox high = Set(n.High);
                double y = -Math.Max(0.42, of.Up - 0.35);
                if (n.Low != null) {
                    y = Math.Min(y, -0.42);
                }
                b.Add(high, of.Width, y, Small);
                wide = high.Width * Small;
                b.Up = Math.Max(b.Up, high.Up * Small - y);
            }
            if (n.Low != null) {
                MathPixelBox low = Set(n.Low);
                double y = Math.Max(0.22, of.Down);
                b.Add(low, of.Width, y, Small);
                wide = Math.Max(wide, low.Width * Small);
                b.Down = Math.Max(b.Down, y + low.Down * Small);
            }
            b.Width += wide;
            return b;
        }

        /// <summary>A large sign with smaller limits under and over it.</summary>
        static MathPixelBox Operator(MathNode n) {
            bool large = n.Value.Length == 1;
            MathPixelBox sign = Text(n.Value);
            double scale = large ? 1.6 : 1;
            double shift = large ? Axis - scale * -0.35 : 0;            // a large sign centres on the axis
            double width = sign.Width * scale, up = sign.Up * scale - shift, down = large ? shift + 0.15 : sign.Down;
            MathPixelBox high = n.High != null ? Set(n.High) : null;
            MathPixelBox low = n.Low != null ? Set(n.Low) : null;
            MathPixelBox b = new MathPixelBox();
            b.Width = Math.Max(width, Math.Max(high != null ? high.Width * Small : 0, low != null ? low.Width * Small : 0));
            b.Add(sign, (b.Width - width) / 2, shift, scale);
            b.Up = up;
            b.Down = down;
            if (high != null) {
                double y = -up - high.Down * Small - 0.05;
                b.Add(high, (b.Width - high.Width * Small) / 2, y, Small);
                b.Up = high.Up * Small - y;
            }
            if (low != null) {
                double y = down + low.Up * Small + 0.05;
                b.Add(low, (b.Width - low.Width * Small) / 2, y, Small);
                b.Down = y + low.Down * Small;
            }
            return b;
        }

        /// <summary>Brackets as tall as what they hold.</summary>
        static MathPixelBox Fence(MathPixelBox inner, char open, char close) {
            double top = -inner.Up - 0.05, bottom = inner.Down + 0.02, middle = (top + bottom) / 2;
            double side = Math.Min(0.6, 0.3 + (bottom - top - 1) * 0.06);
            MathPixelBox b = new MathPixelBox { Width = inner.Width + 2 * side, Up = -top, Down = bottom };
            b.Add(inner, side, 0);
            double l = 0.06, r = b.Width - 0.06, in1 = side - 0.08;
            if (open == '{') {                                  // cases: a brace at the left only
                b.Line(l + in1, top, l + in1 * 0.5, top + 0.15, l + in1 * 0.5, middle - 0.15, l, middle, l + in1 * 0.5, middle + 0.15, l + in1 * 0.5, bottom - 0.15, l + in1, bottom);
            } else if (open == '(') {
                b.Line(l + in1, top, l + in1 * 0.3, top + (middle - top) * 0.45, l, middle, l + in1 * 0.3, bottom - (bottom - middle) * 0.45, l + in1, bottom);
                b.Line(r - in1, top, r - in1 * 0.3, top + (middle - top) * 0.45, r, middle, r - in1 * 0.3, bottom - (bottom - middle) * 0.45, r - in1, bottom);
            } else {
                b.Line(l + in1, top, l, top, l, bottom, l + in1, bottom);
                b.Line(r - in1, top, r, top, r, bottom, r - in1, bottom);
            }
            return b;
        }

        /// <summary>Cells in columns between tall brackets.</summary>
        static MathPixelBox Matrix(MathNode n) {
            List<List<MathPixelBox>> cells = new List<List<MathPixelBox>>();
            List<double> widths = new List<double>();
            for (int r = 0; r < n.Cells.Count; r++) {
                cells.Add(new List<MathPixelBox>());
                for (int c = 0; c < n.Cells[r].Count; c++) {
                    MathPixelBox box = Set(n.Cells[r][c]);
                    cells[r].Add(box);
                    if (c >= widths.Count) {
                        widths.Add(box.Width);
                    }
                    widths[c] = Math.Max(widths[c], box.Width);
                }
            }
            MathPixelBox all = new MathPixelBox();
            double y = 0;
            for (int r = 0; r < cells.Count; r++) {
                double up = 0, down = 0, x = 0;
                for (int c = 0; c < cells[r].Count; c++) {
                    up = Math.Max(up, cells[r][c].Up);
                    down = Math.Max(down, cells[r][c].Down);
                }
                y += up + (r > 0 ? 0.2 : 0);
                for (int c = 0; c < cells[r].Count; c++) {
                    double free = widths[c] - cells[r][c].Width;
                    double shift = n.Value == "cases" ? 0 : n.Value == "align" ? (c % 2 == 0 && cells[r].Count > 1 ? free : 0) : free / 2;
                    all.Add(cells[r][c], x + shift, y);
                    x += widths[c] + (n.Value == "align" ? 0 : 0.5);
                }
                y += down;
                all.Width = Math.Max(all.Width, x - (n.Value == "align" ? 0 : 0.5));
            }
            MathPixelBox centred = new MathPixelBox { Width = all.Width, Up = y / 2 - Axis, Down = y / 2 + Axis };
            centred.Add(all, 0, -centred.Up);
            return n.Value.Length > 0 ? centred : Fence(centred, '[', ']');
        }

        /// <summary>A bar, arrow or hat over an item.</summary>
        static MathPixelBox Accent(MathNode n) {
            MathPixelBox inner = Set(n.Items[0]);
            double y = -inner.Up - 0.08, w = inner.Width;
            MathPixelBox b = new MathPixelBox { Width = w, Up = inner.Up + 0.28, Down = inner.Down };
            b.Add(inner, 0, 0);
            if (n.Value == "bar") {
                b.Line(0.05, y, w - 0.05, y);
            } else if (n.Value == "vec") {
                b.Line(0.05, y, w - 0.05, y);
                b.Line(w - 0.2, y - 0.12, w - 0.05, y, w - 0.2, y + 0.12);
            } else {
                b.Line(w / 2 - 0.18, y, w / 2, y - 0.16, w / 2 + 0.18, y);
            }
            return b;
        }
    }
}
