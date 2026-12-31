using System;

namespace BlockFont {
    // Weight and slope of a letter; the values can be combined
    [Flags]
    internal enum FontStyle {
        Regular = 0,
        Bold = 1,
        Italic = 2
    }

    // Bold letters for small fields, built from the regular letters; ItalicLayer slants the result
    internal static class StyleLayer {
        private const int Top = RasterLayer.Top;

        // Horizontal lines keep their regular form: they cannot get wider and need no shift
        private const string Lines = "-\u00ad\u2013\u2014_=\u00af\u2026";

        // Letters with two stems: with five columns only the left stem is bold
        private const string LeftBold = "ABCDEFHKLMNOPQRUVYabcdeghknopquvy689\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5\u00c7\u00c8\u00c9\u00ca\u00cb\u00d0\u00d1\u00d2\u00d3\u00d4\u00d5\u00d6\u00d8\u00d9\u00da\u00db\u00dc\u00dd\u00de\u0178\u00df\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u00e7\u00e8\u00e9\u00ea\u00eb\u00f0\u00f1\u00f2\u00f3\u00f4\u00f5\u00f6\u00f8\u00f9\u00fa\u00fb\u00fc\u00fd\u00fe\u00ff\u00b5\u00a2\u0102\u0100\u0106\u010c\u010e\u011a\u0112\u0116\u011e\u0143\u0147\u0150\u0154\u0158\u016e\u016a\u0170\u0103\u0101\u0107\u010d\u011b\u0113\u0117\u011f\u0123\u0144\u0148\u0151\u016f\u016b\u0171\u0411\u0414\u0418\u0419\u041b\u041f\u0423\u040e\u0424\u0426\u0427\u0428\u0429\u042a\u042b\u042c\u042e\u042f\u0409\u040a\u040b\u0402\u040f\u0394\u0398\u039b\u03a8\u03a9\u038f\u0389\u0431\u0432\u0434\u0438\u0439\u043b\u043c\u043d\u043f\u0444\u0446\u0447\u0448\u0449\u044a\u044b\u044c\u044d\u044e\u044f\u0459\u045a\u045b\u0452\u045f\u03b1\u03ac\u03b2\u03b4\u03b7\u03ae\u03b8\u03c0\u03c1\u03c3\u03c5\u03cd\u03cb\u03b0\u03c6\u03c8\u03c9\u03ce";

        // Dense signs stay regular, otherwise they become lumps; some of them have room for bold in the large sizes
        private const string ThinSigns = "*\u00a9\u00ae\u0152\u0153\u00c6\u00e6\u00bc\u00bd\u00be\u2030\u2122\u00b6\u00aa\u00ba\u00a4";
        private const string ThinSmallSigns = "%&#@$\u00b9\u00b2\u00b3\u00d8\u00f8";

        // Signs that become a lump with four columns stay regular there
        private const string ThinNarrowSigns = "\u00d1\u00dd\u0178\u00a5\u0160\u00d0\u00d8\u00ab\u00bb";

        // Renders a character in a style
        internal static GlyphBitmap Render(char character, FieldSpec field, FontStyle style) {
            if (character == '\u0110') {
                return Render('\u00d0', field, style);
            }
            GlyphBitmap extra = ExtraMarks.Render(character, field, style);
            if (extra != null) {
                return extra;
            }
            if (character == '\u00bf') {
                return Turn(Render('?', field, style), field);
            }
            if ((style & FontStyle.Italic) != 0) {
                GlyphBitmap upright = Render(character, field, style & ~FontStyle.Italic);
                return ItalicLayer.IsUpright(character) ? upright : ItalicLayer.Shear(character, upright, field, ItalicLayer.CountSteps(field));
            }
            if (style == FontStyle.Regular || Lines.IndexOf(character) >= 0 || (field.Columns == 4 && ThinNarrowSigns.IndexOf(character) >= 0)) {
                return FormLayer.Render(character, field);
            }
            GlyphBitmap sign = ElasticForms.FindBold(character, field);
            if (sign != null) {
                return sign;
            }
            GlyphBitmap bitmap = RenderBold(character, field);
            int top;
            int bottom;
            int left;
            int right;
            // A sign that has no room in the style stays regular
            if (bitmap.FindBox(out top, out bottom, out left, out right) && right > field.Columns && !IsLetterOrDigit(character)) {
                return FormLayer.Render(character, field);
            }
            return bitmap;
        }

        // Turns a sign by 180 degrees around the middle of its cap height and moves it down a little
        private static GlyphBitmap Turn(GlyphBitmap source, FieldSpec field) {
            GlyphBitmap bitmap = new GlyphBitmap(source.Rows, source.Columns, Top);
            int top;
            int bottom;
            int left;
            int right;
            source.FindBox(out top, out bottom, out left, out right);
            int down = field.CapRows / 4;
            for (int r = top; r <= bottom; r++) {
                for (int c = left; c <= right; c++) {
                    bitmap.Pixels[top + bottom - r + down, c] = source.Pixels[r, left + right - c];
                }
            }
            return bitmap;
        }

        // True for letters and digits, also for raised ones
        private static bool IsLetterOrDigit(char character) {
            return (character >= '0' && character <= '9') || ExtraMarks.Contains(character) || new StrokeSet(character, 5, 7).IsLetter || "\u00b2\u00b3\u00b9\u00bc\u00bd\u00be".IndexOf(character) >= 0;
        }

        // Builds the bold character, whether it fits or not
        private static GlyphBitmap RenderBold(char character, FieldSpec field) {
            int columns = field.Columns;
            // The e with four rows has its own bold plan
            if ((columns == 4 || columns == 5) && LeftBold.IndexOf(character) >= 0 && (field.CapRows >= 7 || "e\u00e8\u00e9\u00ea\u00eb".IndexOf(character) < 0)) {
                return DrawLeftBold(character, field);
            }
            GlyphBitmap planned = RenderPlan(character, field);
            if (planned != null) {
                return planned;
            }
            return DrawBold(character, field, Math.Max(3, columns - 1), columns >= 5 ? columns : columns + 1);
        }

        // Five columns have no room for two thick stems: only the left stem gets a second pixel, the right one stays thin
        private static GlyphBitmap DrawLeftBold(char character, FieldSpec field) {
            GlyphBitmap bitmap = new GlyphBitmap(FormLayer.Render(character, field), field.Columns + 1);
            int first = Top + Math.Max(0, MarkLayer.FindBodyRow(character, field));
            for (int r = first; r < bitmap.Rows; r++) {
                int column = 0;
                int count = 0;
                for (int c = field.Columns - 1; c >= 0; c--) {
                    if (bitmap.Pixels[r, c]) {
                        column = c;
                        count++;
                    }
                }
                if (count == 0 || column > 2 || bitmap.Pixels[r, column + 1]) {
                    continue;
                }
                // The point of a slope grows to the left, so the thick stroke does not jump
                bool toLeft = column == 2 || (column == 1 && count > 1);
                bitmap.Pixels[r, toLeft ? column - 1 : column + 1] = true;
            }
            return bitmap;
        }

        // Renders letters, digits and accented letters from their plans with double stems; returns null for other signs
        private static GlyphBitmap RenderPlan(char character, FieldSpec field) {
            FieldSpec bold = new FieldSpec(field);
            bold.Bold = true;
            bold.Columns = field.BoldColumns;
            bold.SmallColumns = field.BoldSmallColumns;
            if (ThinSigns.IndexOf(character) >= 0 || (field.Columns < 7 && ThinSmallSigns.IndexOf(character) >= 0)) {
                return FormLayer.Render(character, field);
            }
            if (PlanLayer.Render(character, bold) == null && MarkLayer.FindBodyRow(character, bold) < 0) {
                return null;
            }
            return FormLayer.Render(character, bold);
        }

        // Renders the regular letter in another width
        private static GlyphBitmap RenderRegular(char character, FieldSpec field, int width) {
            FieldSpec part = new FieldSpec(field);
            part.Columns = width;
            part.SmallColumns = Math.Min(width, Math.Max(3, field.SmallColumns - (field.Columns - width)));
            return FormLayer.Render(character, part);
        }

        // Doubles the stems; no gap and no enclosed area closes, and nothing goes beyond the limit
        private static GlyphBitmap DrawBold(char character, FieldSpec field, int width, int limit) {
            int columns = width;
            if ("mwMW".IndexOf(character) >= 0 && width < 5 && limit >= 5) {
                columns = 5;
            }
            GlyphBitmap thin = RenderRegular(character, field, columns);
            GlyphBitmap source = new GlyphBitmap(thin, thin.Columns + 2);
            GlyphBitmap bitmap = new GlyphBitmap(source, source.Columns);
            FieldSpec part = new FieldSpec(field);
            part.Columns = columns;
            // A mark above a letter stays thin, otherwise tilde, ring and dots look the same
            int first = MarkLayer.FindBodyRow(character, part);
            int holes = source.CountHoles();
            for (int r = first < 0 ? 0 : Top + first; r < source.Rows && character != '"'; r++) {
                for (int c = 0; c + 2 < source.Columns; c++) {
                    if (source.Pixels[r, c] && !source.Pixels[r, c + 1] && !source.Pixels[r, c + 2]) {
                        bitmap.Pixels[r, c + 1] = true;
                        if (bitmap.CountHoles() != holes) {
                            bitmap.Pixels[r, c + 1] = false;
                        }
                    }
                }
            }
            if (limit < bitmap.Columns) {
                bitmap.Fill(0, bitmap.Rows - 1, limit, bitmap.Columns - 1, false);
            }
            if ((character == 'm' || character == 'w') && columns >= 5) {
                // The middle stem stays thin, so the letter does not get too dark
                int top;
                int bottom;
                int left;
                int right;
                thin.FindBox(out top, out bottom, out left, out right);
                int middle = (left + right) / 2;
                for (int r = 0; r < bitmap.Rows; r++) {
                    bitmap.Pixels[r, middle + 1] = source.Pixels[r, middle + 1];
                }
            }
            return bitmap;
        }
    }
}
