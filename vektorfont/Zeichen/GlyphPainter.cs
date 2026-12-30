using System;
using System.Collections.Generic;
using BlockFont;

namespace FontMischer {
    // Kinds of output
    internal enum ViewKind {
        Half,
        Quad,
        Sext,
        Sixel
    }

    // Font that is tried first; the others fill the gaps
    internal enum Typeface {
        HandForm,
        Helvetica,
        Unifont
    }

    // Where the form of a character comes from
    internal enum FormOrigin {
        HandForm,
        Vector,
        Geometry,
        Symbol,
        Helvetica,
        Unifont,
        Nothing
    }

    // Renders characters in one size and style, as they appear in the terminal
    internal sealed class GlyphPainter {
        // Characters that look the same as a character that is already drawn: the first string shows the character, the second one its model
        private const string Twins = "\u0410\u0412\u0415\u041a\u041c\u041d\u041e\u0420\u0421\u0422\u0425\u0406\u0408\u0405\u0407\u0401\u0430\u0435\u043e\u0440\u0441\u0443\u0445\u0456\u0458\u0455\u0457\u0451"
            + "\u0391\u0392\u0395\u0396\u0397\u0399\u039a\u039c\u039d\u039f\u03a1\u03a4\u03a5\u03a7\u03bf\u03aa\u03ab\u03bc\u2126\u2206\u0417\u03ba\u03bd\u03a6\u0393\u03a0\u0386\u0388\u038a\u038c\u038e\u03cc\u0384\u2211\u220f\u2225\u2219\u0387";
        private const string Models = "ABEKMHOPCTXIJS\u00cf\u00cbaeopcyxijs\u00ef\u00eb"
            + "ABEZHIKMNOPTYXo\u00cf\u0178\u00b5\u03a9\u03943\u043av\u0424\u0413\u041f\u00c1\u00c9\u00cd\u00d3\u00dd\u00f3\u00b4\u03a3\u041f\u2016\u00b7\u00b7";

        // Smallest share of ink that sets a pixel in block graphics
        private const double InkLimit = 0.4;

        internal readonly ViewKind Kind;
        internal readonly int Rows;
        internal readonly int Columns;

        // Size in terminal cells; 0 for Sixel
        internal readonly int CellsWide;
        internal readonly int CellsHigh;

        // True if the letters are the hand-made ones, false if they are computed from the vectors
        internal readonly bool HandMade;

        // Highest value of a pixel
        internal readonly int Levels;
        private readonly TerminalRaster terminal;
        private readonly ComputedRaster computed;
        private readonly SixelRaster sixel;
        // The same size in the regular style, for signs
        private GlyphPainter upright;
        private readonly Typeface face;
        private readonly BlockFont.FontStyle style;
        private readonly CellSpec cell = new CellSpec();
        private readonly Dictionary<int, byte[,]> cache = new Dictionary<int, byte[,]>();

        // Prepares a size: cells for block graphics, pixels for Sixel; throws an ArgumentException if the box is too small
        internal GlyphPainter(ViewKind kind, int width, int height, BlockFont.FontStyle style, Typeface face) {
            Kind = kind;
            this.face = face;
            this.style = style;
            if (kind == ViewKind.Sixel) {
                // The renderer needs at least two cells, so half of the box is one cell
                sixel = new SixelRaster(2, style, width / 2, height / 2, true);
                Rows = sixel.BoxRows;
                Columns = sixel.BoxColumns;
                Levels = sixel.Levels;
            } else {
                CellsWide = width;
                CellsHigh = height;
                Columns = width * 2;
                Rows = height * (kind == ViewKind.Sext ? 3 : 2);
                terminal = width == height ? FindHandForms((CellKind)(int)kind, width, style) : null;
                HandMade = terminal != null;
                if (terminal == null) {
                    computed = new ComputedRaster(kind == ViewKind.Half ? width : Columns, Rows, FindPixelShape(kind), style);
                }
                Levels = 1;
            }
            cell.Width = kind == ViewKind.Half ? Columns / 2 : Columns;
            cell.PixelShape = FindPixelShape(kind);
            cell.Height = Rows;
            // The capital H shows where the capitals stand
            byte[,] capital = RenderHandForm('H');
            int first = Rows;
            int last = 0;
            for (int r = 0; r < Rows; r++) {
                for (int c = 0; c < Columns; c++) {
                    if (capital[r, c] > 0) {
                        first = Math.Min(first, r);
                        last = r;
                    }
                }
            }
            cell.CapTop = first;
            cell.CapRows = last - first + 1;
            cell.Columns = kind == ViewKind.Sixel ? (int)Math.Round(Columns * 0.72) : cell.Width < 5 ? cell.Width : cell.Width - 1;
            int stroke = kind == ViewKind.Sixel ? Math.Max(1, Math.Min((int)Math.Round(cell.CapRows / 9.0), cell.Columns / 4)) : 1;
            cell.Stem = computed == null ? stroke : computed.Stem;
            cell.Bar = computed == null ? stroke : computed.Bar;
        }

        // Width of a pixel divided by its height, for a terminal cell with 10 x 20 pixels
        private static double FindPixelShape(ViewKind kind) {
            return kind == ViewKind.Quad ? 0.5 : kind == ViewKind.Sext ? 0.75 : 1.0;
        }

        // Finds the hand-made font of a size, or null
        private static TerminalRaster FindHandForms(CellKind kind, int size, BlockFont.FontStyle style) {
            try {
                return new TerminalRaster(kind, size, style);
            } catch (ArgumentException) {
                return null;
            }
        }

        // Tells where the form of a character comes from
        internal static FormOrigin FindOrigin(int codePoint) {
            if (codePoint == ' ' || (codePoint < 0x10000 && FontData.FileOrder.IndexOf(FindModel(codePoint)) >= 0)) {
                return FormOrigin.HandForm;
            }
            if (codePoint < 0x10000 && BlockRenderer.HasCharacter(FindModel(codePoint))) {
                return FormOrigin.Vector;
            }
            if (codePoint == MixModel.SubstituteCode) {
                return FormOrigin.Symbol;
            }
            if (GeometryForms.Render(codePoint, 8, 16, 1, 1) != null) {
                return FormOrigin.Geometry;
            }
            CellSpec probe = new CellSpec();
            probe.Width = 8;
            probe.Height = 16;
            probe.CapTop = 3;
            probe.CapRows = 10;
            probe.Columns = 7;
            probe.Stem = 1;
            probe.Bar = 1;
            if (codePoint < 0x10000 && SymbolForms.Render((char)codePoint, probe) != null) {
                return FormOrigin.Symbol;
            }
            if (SignForms.Render(codePoint, probe) != null) {
                return FormOrigin.Symbol;
            }
            if (HerosForms.Render(codePoint, BlockFont.FontStyle.Regular, probe) != null) {
                return FormOrigin.Helvetica;
            }
            return UnifontForms.Render(codePoint, probe) != null ? FormOrigin.Unifont : FormOrigin.Nothing;
        }

        // Returns the character whose form is used
        internal static char FindModel(int codePoint) {
            int index = Twins.IndexOf((char)codePoint);
            return index < 0 ? (char)codePoint : Models[index];
        }

        // Renders a character into its box; the values go from 0 to Levels
        internal byte[,] Render(int codePoint) {
            byte[,] box;
            if (!cache.TryGetValue(codePoint, out box)) {
                box = null;
                if (face == Typeface.HandForm && Kind != ViewKind.Sixel) {
                    // Signs look the same in every style
                    box = HandSymbols.Find(Kind, CellsWide, CellsHigh, codePoint, Rows, Columns);
                    box = box ?? DistinctForms.Find(Kind, CellsWide, CellsHigh, codePoint >= 0x2000 ? 0 : (int)style, codePoint, Rows, Columns);
                }
                if (box == null) {
                    box = Draw(codePoint);
                }
                cache.Add(codePoint, box);
            }
            return box;
        }

        // Draws all characters, waits for the optimizer and draws them again with the finished forms
        internal void Refine(IEnumerable<GlyphEntry> entries) {
            for (int pass = 0; pass < 2; pass++) {
                cache.Clear();
                if (upright != null) {
                    upright.cache.Clear();
                }
                foreach (GlyphEntry entry in entries) {
                    Render(entry.CodePoint);
                }
                SymmetryOptimizer.Wait();
            }
        }

        // Tries the sources one after the other; the order depends on the chosen font
        private byte[,] Draw(int codePoint) {
            if (style != BlockFont.FontStyle.Regular && face == Typeface.HandForm && codePoint < 0x10000 && (BlockRenderer.IsSign(FindModel(codePoint)) || codePoint == 0x2211 || codePoint == 0x220f)) {
                // Signs look the same in every style, also the sum and the product, which share the form of a Greek letter
                if (upright == null) {
                    upright = new GlyphPainter(Kind, Kind == ViewKind.Sixel ? Columns : CellsWide, Kind == ViewKind.Sixel ? Rows : CellsHigh, BlockFont.FontStyle.Regular, face);
                }
                return upright.Render(codePoint);
            }
            if (codePoint == ' ' || codePoint == 0xa0) {
                return new byte[Rows, Columns];
            }
            // Both replacement characters always have their own form, so that they are easy to see
            if (codePoint == MixModel.UnprintableCode || codePoint == MixModel.SubstituteCode) {
                return Spread(codePoint == MixModel.SubstituteCode ? SymbolForms.RenderSubstitute(cell) : SymbolForms.Render((char)codePoint, cell), 1);
            }
            byte[,] box = null;
            if (face != Typeface.Unifont) {
                char model = FindModel(codePoint);
                bool drawn = codePoint < 0x10000 && BlockRenderer.HasCharacter(model);
                if (face == Typeface.HandForm && drawn) {
                    return RenderHandForm(model);
                }
                box = RenderGeometry(codePoint);
                if (box == null && face == Typeface.HandForm) {
                    box = ConvertInk(SignForms.Render(codePoint, cell));
                }
                if (box == null && face == Typeface.Helvetica) {
                    box = ConvertInk(HerosForms.Render(codePoint, style, cell));
                }
                if (box == null && drawn) {
                    box = RenderHandForm(model);
                }
                if (box == null && codePoint < 0x10000) {
                    bool[,] symbol = SymbolForms.Render((char)codePoint, cell);
                    box = symbol == null ? null : Spread(symbol, 1);
                }
                // In block graphics the bitmap font is easier to read than a scaled outline
                if (box == null && Kind == ViewKind.Sixel) {
                    box = ConvertInk(HerosForms.Render(codePoint, style, cell));
                }
            }
            if (box == null && face == Typeface.Unifont && Kind != ViewKind.Sixel) {
                // The thin lines of the bitmap get lost in small boxes
                box = RenderGeometry(codePoint);
            }
            if (box == null) {
                box = ConvertInk(UnifontForms.Render(codePoint, cell));
            }
            if (box == null) {
                box = RenderGeometry(codePoint);
            }
            return box == null ? new byte[Rows, Columns] : box;
        }

        // Converts shares of ink to the levels of the box
        private byte[,] ConvertInk(double[,] ink) {
            if (ink == null) {
                return null;
            }
            double most = 0.0;
            foreach (double value in ink) {
                most = Math.Max(most, value);
            }
            if (most <= 0.0) {
                return null;
            }
            // Very thin strokes in small boxes get a lower limit, so that no character is empty
            double limit = Math.Min(InkLimit, most * 0.7);
            byte[,] box = new byte[Rows, Columns];
            for (int r = 0; r < Rows; r++) {
                for (int c = 0; c < Columns; c++) {
                    double share = ink[r, c * cell.Width / Columns];
                    box[r, c] = Levels == 1 ? (byte)(share > 0.0 && share >= limit ? 1 : 0) : (byte)Math.Round(share * Levels);
                }
            }
            return box;
        }

        // Renders one of the characters of the hand-made fonts
        private byte[,] RenderHandForm(char character) {
            if (sixel != null) {
                return sixel.RenderBox(character);
            }
            return Spread(terminal != null ? terminal.RenderBox(character) : computed.Render(character), 1);
        }

        // Renders frames and blocks; with Sixel the lines are drawn four times finer
        private byte[,] RenderGeometry(int codePoint) {
            if (Kind != ViewKind.Sixel) {
                bool[,] small = GeometryForms.Render(codePoint, cell.Width, Rows, cell.Stem, cell.Bar);
                return small == null ? null : Spread(small, 1);
            }
            int fine = GeometryForms.IsLine(codePoint) ? 4 : 1;
            // The box has an even size, so an even stroke stands exactly in the middle
            int stroke = (cell.Stem + 1) / 2 * 2 * fine;
            bool[,] source = GeometryForms.Render(codePoint, Columns * fine, Rows * fine, stroke, stroke);
            return source == null ? null : Spread(source, fine);
        }

        // Converts a picture to the levels of the box; a half block has two pixel columns for each cell
        private byte[,] Spread(bool[,] source, int fine) {
            byte[,] box = new byte[Rows, Columns];
            int repeat = Columns * fine / source.GetLength(1);
            int weight = Levels / (fine * fine);
            for (int r = 0; r < Rows * fine; r++) {
                for (int c = 0; c < Columns * fine; c++) {
                    if (source[r, c / repeat]) {
                        box[r / fine, c / fine] += (byte)weight;
                    }
                }
            }
            return box;
        }
    }
}
