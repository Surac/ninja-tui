namespace BlockFont {
    // Selects the way a character of a small field is drawn: table form, plan, accent and punctuation, or line font
    internal static class FormLayer {
        private const double Tolerance = 0.46;

        // The digit 7, O with stroke, currency sign and euro sign: their table forms come before the plan
        private const string OwnForms = "7\u00d8\u00f8\u00a4\u20ac";

        // Renders one character; letters and digits come from a construction plan
        internal static GlyphBitmap Render(char character, FieldSpec field) {
            GlyphBitmap bitmap = OwnForms.IndexOf(character) >= 0 ? ElasticForms.Find(character, field, field.Columns) : null;
            if (bitmap == null) {
                bitmap = PlanLayer.Render(character, field);
            }
            if (bitmap == null) {
                bitmap = ElasticForms.Find(character, field, field.Columns);
            }
            if (bitmap == null) {
                bitmap = MarkLayer.Render(character, field);
            }
            if (bitmap == null) {
                bitmap = RasterLayer.Render(character, field, field.Columns, Tolerance);
            }
            return bitmap;
        }
    }
}
