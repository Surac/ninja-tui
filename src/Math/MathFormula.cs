// A formula as a thing of its own, like a picture: its size in cells, its characters, its pixels and its drawing on a
// screen (Sixel where the screen shows pictures, else characters).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>
    /// Formulas set like in a book. A source is one line: x^2, a_(n+1), (a+b)/2, sqrt(x), root(3, x), sum_(i=1)^n,
    /// prod, int_0^1, lim_(x-&gt;0), alpha ... Omega, &lt;= &gt;= != -&gt; +- inf, sin, vec(a), bar(x), hat(x),
    /// [[a,b],[c,d]]; LaTeX's \frac{a}{b}, \sqrt[3]{x}, \alpha and braces work too.
    /// </summary>
    public static class MathFormula {
        /// <summary>A picture path that starts like this is a formula: the rest is its source (RichMemo).</summary>
        public const string Scheme = "formula:";
        const int Kept = 64;                    // drawn pictures kept for the next frame
        static readonly Dictionary<(string, int, int, int, int, int, int, int, int), (string Data, long Key)> Pictures = new Dictionary<(string, int, int, int, int, int, int, int, int), (string Data, long Key)>();
        static long _keys = 0x4D41544800000000;

        /// <summary>The formula in character cells, one string a row, all of the same length.</summary>
        public static string[] Lines(string source) {
            CellBox box = MathCells.Set(MathParser.Parse(source));
            string[] lines = new string[box.Height];
            for (int i = 0; i < lines.Length; i++) {
                lines[i] = new string(box.Rows[i]);
            }
            return lines;
        }

        /// <summary>The formula in one line, for the middle of a sentence: as set where one row holds it, else with "/",
        /// "^" and "_".</summary>
        public static string Inline(string source) {
            string[] lines = Lines(source);
            return lines.Length == 1 ? lines[0].Trim() : Linear(MathParser.Parse(source));
        }

        /// <summary>The formula in LaTeX notation (without the $ signs).</summary>
        public static string Latex(string source) {
            return Latex(MathParser.Parse(source)).Trim();
        }

        /// <summary>A node written in one line.</summary>
        static string Linear(MathNode n) {
            switch (n.Kind) {
                case MathKind.Row:
                    string row = "";
                    for (int i = 0; i < n.Items.Count; i++) {
                        row += n.Items[i].Spaced && i > 0 && !n.Items[i - 1].Spaced ? " " + Linear(n.Items[i]) + " " : Linear(n.Items[i]);
                    }
                    return row;
                case MathKind.Text:
                    return n.Value;
                case MathKind.Fraction:
                    return Held(n.Items[0]) + "/" + Held(n.Items[1]);
                case MathKind.Root:
                    return (n.Index != null ? Linear(n.Index) : "") + "√(" + Linear(n.Items[0]) + ")";
                case MathKind.Scripts:
                    return Linear(n.Items[0]) + (n.Low != null ? "_" + Held(n.Low) : "") + (n.High != null ? "^" + Held(n.High) : "");
                case MathKind.Operator:
                    return n.Value + (n.Low != null ? "_" + Held(n.Low) : "") + (n.High != null ? "^" + Held(n.High) : "") + " ";
                case MathKind.Fence:
                    return n.Open + Linear(n.Items[0]) + (n.Close == '\0' ? "" : n.Close.ToString());
                case MathKind.Matrix:
                    string all = "";
                    for (int r = 0; r < n.Cells.Count; r++) {
                        all += r > 0 ? "; " : "";
                        for (int c = 0; c < n.Cells[r].Count; c++) {
                            all += (c > 0 ? (n.Value == "align" ? "" : ", ") : "") + Linear(n.Cells[r][c]);
                        }
                    }
                    return n.Value.Length > 0 ? all : "[" + all + "]";
                default:
                    return n.Value + "(" + Linear(n.Items[0]) + ")";
            }
        }

        /// <summary>A part in brackets where it is more than one sign or word.</summary>
        static string Held(MathNode n) {
            string s = Linear(n);
            return n.Kind == MathKind.Text || n.Kind == MathKind.Fence || n.Kind == MathKind.Row && n.Items.Count <= 1 ? s : "(" + s + ")";
        }

        /// <summary>A node in LaTeX notation.</summary>
        static string Latex(MathNode n) {
            switch (n.Kind) {
                case MathKind.Row:
                    string row = "";
                    for (int i = 0; i < n.Items.Count; i++) {
                        row += Latex(n.Items[i]);
                    }
                    return row;
                case MathKind.Text:
                    return LatexText(n.Value);
                case MathKind.Fraction:
                    return "\\frac{" + Latex(n.Items[0]) + "}{" + Latex(n.Items[1]) + "}";
                case MathKind.Root:
                    return "\\sqrt" + (n.Index != null ? "[" + Latex(n.Index) + "]" : "") + "{" + Latex(n.Items[0]) + "}";
                case MathKind.Scripts:
                    return Latex(n.Items[0]) + (n.Low != null ? "_{" + Latex(n.Low) + "}" : "") + (n.High != null ? "^{" + Latex(n.High) + "}" : "");
                case MathKind.Operator:
                    string name = n.Value == "∑" ? "\\sum" : n.Value == "∏" ? "\\prod" : n.Value == "∫" ? "\\int" : "\\" + n.Value;
                    return name + (n.Low != null ? "_{" + Latex(n.Low) + "}" : "") + (n.High != null ? "^{" + Latex(n.High) + "}" : "") + " ";
                case MathKind.Fence:
                    if (n.Open == '{') {
                        return "\\begin{cases}" + LatexCells(n.Items[0]) + "\\end{cases}";
                    }
                    return "\\left" + n.Open + Latex(n.Items[0]) + "\\right" + n.Close;
                case MathKind.Matrix:
                    string kind = n.Value == "align" ? "aligned" : n.Value == "cases" ? "cases" : "bmatrix";
                    return "\\begin{" + kind + "}" + LatexCells(n) + "\\end{" + kind + "}";
                default:
                    return "\\" + n.Value + "{" + Latex(n.Items[0]) + "}";
            }
        }

        /// <summary>The cells of a matrix: "&amp;" between columns, "\\" between lines.</summary>
        static string LatexCells(MathNode n) {
            string all = "";
            for (int r = 0; r < n.Cells.Count; r++) {
                all += r > 0 ? " \\\\ " : "";
                for (int c = 0; c < n.Cells[r].Count; c++) {
                    all += (c > 0 ? " & " : "") + Latex(n.Cells[r][c]);
                }
            }
            return all;
        }

        /// <summary>A sign or word as LaTeX writes it.</summary>
        static string LatexText(string s) {
            string[] signs = { "α", "alpha", "β", "beta", "γ", "gamma", "δ", "delta", "ε", "epsilon", "ζ", "zeta", "η", "eta", "θ", "theta", "ι", "iota",
                "κ", "kappa", "λ", "lambda", "μ", "mu", "ν", "nu", "ξ", "xi", "π", "pi", "ρ", "rho", "σ", "sigma", "τ", "tau", "υ", "upsilon", "φ", "phi",
                "χ", "chi", "ψ", "psi", "ω", "omega", "Γ", "Gamma", "Δ", "Delta", "Θ", "Theta", "Λ", "Lambda", "Ξ", "Xi", "Π", "Pi", "Σ", "Sigma",
                "Φ", "Phi", "Ψ", "Psi", "Ω", "Omega", "∞", "infty", "∂", "partial", "∇", "nabla", "·", "cdot", "×", "times", "÷", "div", "±", "pm",
                "≤", "le", "≥", "ge", "≠", "ne", "≈", "approx", "→", "to", "←", "leftarrow", "⇒", "Rightarrow", "∈", "in", "∀", "forall", "∃", "exists",
                "∪", "cup", "∩", "cap", "⊂", "subset" };
            for (int i = 0; i < signs.Length; i += 2) {
                if (s == signs[i]) {
                    return "\\" + signs[i + 1] + " ";
                }
            }
            if (s == "−") {
                return "-";
            }
            if (s == "sin" || s == "cos" || s == "tan" || s == "cot" || s == "sinh" || s == "cosh" || s == "tanh" || s == "arcsin" || s == "arccos"
                    || s == "arctan" || s == "log" || s == "ln" || s == "exp" || s == "det" || s == "gcd") {
                return "\\" + s + " ";
            }
            return s.Length > 1 && s.IndexOf(' ') >= 0 ? "\\text{" + s + "}" : s.Replace("{", "\\{").Replace("}", "\\}").Replace("%", "\\%").Replace("#", "\\#").Replace("&", "\\&");
        }

        /// <summary>The columns and rows of the formula in character cells.</summary>
        public static void Measure(string source, out int columns, out int rows) {
            CellBox box = MathCells.Set(MathParser.Parse(source));
            columns = box.Width;
            rows = box.Height;
        }

        /// <summary>The formula as a picture of width x height pixels, centred: each pixel's ink from 0 to 255. Its font is
        /// at most em pixels high and smaller where the picture would not hold it.</summary>
        public static byte[] Cover(string source, int width, int height, int em) {
            byte[] ink = new byte[Math.Max(0, width) * Math.Max(0, height)];
            if (ink.Length == 0) {
                return ink;
            }
            MathPixelBox box = MathPixels.Set(MathParser.Parse(source));
            double scale = Math.Min(em, Math.Min(width / Math.Max(0.1, box.Width + 0.2), height / Math.Max(0.1, box.Up + box.Down + 0.1)));
            double left = (width - box.Width * scale) / 2, base1 = (height - (box.Up + box.Down) * scale) / 2 + box.Up * scale;
            for (int i = 0; i < box.Strokes.Count; i++) {
                double[][] p = box.Strokes[i].Points;
                double half = Math.Max(1.0, box.Strokes[i].Pen * scale) / 2;
                for (int k = 0; k < p.Length; k++) {
                    int to = Math.Min(p.Length - 1, k + 1);
                    if (k == to && p.Length > 1) {
                        break;
                    }
                    Segment(ink, width, height, left + p[k][0] * scale, base1 + p[k][1] * scale, left + p[to][0] * scale, base1 + p[to][1] * scale, half);
                }
            }
            return ink;
        }

        /// <summary>A line with round ends and smooth edges.</summary>
        static void Segment(byte[] ink, int w, int h, double x0, double y0, double x1, double y1, double half) {
            double dx = x1 - x0, dy = y1 - y0, length = dx * dx + dy * dy;
            int right = Math.Min(w - 1, (int)(Math.Max(x0, x1) + half + 1)), bottom = Math.Min(h - 1, (int)(Math.Max(y0, y1) + half + 1));
            for (int y = Math.Max(0, (int)(Math.Min(y0, y1) - half - 1)); y <= bottom; y++) {
                for (int x = Math.Max(0, (int)(Math.Min(x0, x1) - half - 1)); x <= right; x++) {
                    double px = x + 0.5 - x0, py = y + 0.5 - y0;
                    double t = length > 0 ? Math.Clamp((px * dx + py * dy) / length, 0, 1) : 0;
                    double ex = px - t * dx, ey = py - t * dy;
                    double cover = half + 0.5 - Math.Sqrt(ex * ex + ey * ey);
                    if (cover > 0) {
                        byte v = (byte)(Math.Min(1, cover) * 255);
                        if (v > ink[y * w + x]) {
                            ink[y * w + x] = v;
                        }
                    }
                }
            }
        }

        /// <summary>Draws a formula into a rectangle, centred and within the screen's clip, in the colors of attr: as a
        /// Sixel picture where the screen shows pictures, else in characters.</summary>
        public static void Draw(Screen s, Rect r, string source, byte attr) {
            int left = Math.Max(r.X, Math.Max(s.Clip.X, 0)), right = Math.Min(r.X + r.W, Math.Min(s.Clip.X + s.Clip.W, s.Width));
            int top = Math.Max(r.Y, Math.Max(s.Clip.Y, 0)), bottom = Math.Min(r.Y + r.H, Math.Min(s.Clip.Y + s.Clip.H, s.Height));
            if (left >= right || top >= bottom) {
                return;
            }
            s.Fill(new Rect(left, top, right - left, bottom - top), ' ', attr);
            // a picture on the last row would scroll the screen
            if (s.HasSixel && s.GraphicsAllowed && s.Rgb != null && s.Rgb.Length >= 16 && bottom < s.Height
                && (s.Uses(SixelUse.Pictures) || s.Resolve(SixelUse.Pictures) == PixelRaster.Sixel)) {
                DrawPicture(s, r, new Rect(left, top, right - left, bottom - top), source, attr);
                return;
            }
            string[] lines = Lines(source);
            int x = r.X + Math.Max(0, (r.W - (lines.Length > 0 ? lines[0].Length : 0)) / 2);
            int y = r.Y + Math.Max(0, (r.H - lines.Length) / 2);
            for (int row = 0; row < lines.Length; row++) {
                for (int i = 0; i < lines[row].Length; i++) {
                    if (x + i >= left && x + i < right && y + row >= top && y + row < bottom) {
                        s.Put(x + i, y + row, lines[row][i], attr);
                    }
                }
            }
        }

        /// <summary>The visible cells of the formula's picture.</summary>
        static void DrawPicture(Screen s, Rect r, Rect seen, string source, byte attr) {
            int cw = Math.Max(1, s.CellPixelW), ch = Math.Max(1, s.CellPixelH);
            var name = (source, r.W, r.H, seen.X - r.X, seen.Y - r.Y, seen.W, seen.H, s.Rgb[attr & 15] * 31 + s.Rgb[(attr >> 4) & 15], cw * 4096 + ch);
            (string Data, long Key) picture;
            if (!Pictures.TryGetValue(name, out picture)) {
                // a taller rectangle than the formula needs sets it larger
                int columns, rows;
                Measure(source, out columns, out rows);
                int em = (int)(ch * Math.Max(1.0, (double)r.H / Math.Max(1, rows)));
                int w = r.W * cw;
                byte[] ink = Cover(source, w, r.H * ch, em);
                int fore = s.Rgb[attr & 15], back = s.Rgb[(attr >> 4) & 15];
                int[] colors = new int[16];
                for (int step = 0; step < 16; step++) {
                    for (int shift = 0; shift <= 16; shift += 8) {
                        colors[step] |= ((((fore >> shift) & 255) * step + ((back >> shift) & 255) * (15 - step)) / 15) << shift;
                    }
                }
                int pw = seen.W * cw, ph = seen.H * ch, ox = (seen.X - r.X) * cw, oy = (seen.Y - r.Y) * ch;
                int[] px = new int[pw * ph];
                for (int y = 0; y < ph; y++) {
                    for (int x = 0; x < pw; x++) {
                        px[y * pw + x] = colors[(ink[(oy + y) * w + ox + x] + 8) / 17];
                    }
                }
                picture = (SixelCodec.Encode(px, pw, ph), ++_keys);
                if (Pictures.Count >= Kept) {
                    Pictures.Clear();
                }
                Pictures[name] = picture;
            }
            s.Spend(SixelUse.Pictures, picture.Data.Length);
            s.AddGraphic(seen.X, seen.Y, seen.W, seen.H, picture.Data, picture.Key);
        }
    }
}
