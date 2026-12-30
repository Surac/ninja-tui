using System;
using System.Collections.Generic;

namespace BlockFont {
    // Layer for large fields: strokes with a real width and natural slopes
    internal static class LargeLayer {
        // Tangent of the slope of an italic letter
        internal const double Slope = 0.2126;

        internal const int SmallestRows = 14;

        // Characters with many strokes: they stay thinner, and these signs of the size of a small digit thinner still
        private const string DenseCharacters = "&%$\u20ac\u00a7#@\u00c6\u0152\u00e6\u0153\u00d8\u00f8\u00a5\u00a4\u201c\u201d\u201e\"";
        private const string FineCharacters = "\u00a9\u00ae\u2122\u00bc\u00bd\u00be\u2030\u00aa\u00ba\u00b9\u00b2\u00b3\u00ab\u00bb\u2116\u2318\u2328\u263c\u2699\u2070\u2074\u2075\u2076\u2077\u2078\u2079\u207f\u2080\u2081\u2082\u2083\u2084\u2085\u2086\u2087\u2088\u2089\u2153\u2154\u215b\u215c\u215d\u215e\u2400\u2401\u2402\u2403\u2404\u2405\u2406\u2407\u2408\u2409\u240a\u240b\u240c\u240d\u240e\u240f\u2410\u2411\u2412\u2413\u2414\u2415\u2416\u2417\u2418\u2419\u241a\u241b\u241c\u241d\u241e\u241f\u2420\u2421\u2424";

        // Renders one character; the bitmap has room above the cap line and below the baseline
        internal static GlyphBitmap Render(char character, FieldSpec field, FontStyle style) {
            char mark;
            character = LargeMarks.FindBase(character, out mark);
            // The a has one storey: a d without the upper part of its stem
            bool cut = character == 'a' || (character == 'i' && mark != ' ' && mark != 'q');
            if (character == 'a') {
                character = 'd';
            }
            int height = field.CapRows;
            int width = field.Columns;
            int room = width;
            if (mark == 't' && character == 'd') {
                // The tick stands beside the letter, so the letter gets narrower
                width = Math.Max(3, (int)Math.Round(width * 0.78, MidpointRounding.AwayFromZero));
            }
            int stroke = field.StrokeWidth > 0 ? field.StrokeWidth : Math.Max(1, (height + 2) / 10);
            if ((style & FontStyle.Bold) != 0) {
                stroke = field.BoldStrokeWidth > 0 ? field.BoldStrokeWidth : Math.Max(stroke + 1, (int)Math.Floor(stroke * 1.6 + 0.5));
            }
            int regular = field.StrokeWidth > 0 ? field.StrokeWidth : Math.Max(1, (height + 2) / 10);
            int markStroke = Math.Max(1, stroke - 1);
            if (DenseCharacters.IndexOf(character) >= 0) {
                stroke = Math.Min(stroke, regular);
            } else if (FineCharacters.IndexOf(character) >= 0) {
                // A stroke thinner than one pixel row would get lost
                stroke = Math.Max(field.RowUnit, (int)Math.Round(stroke * 0.7 / field.RowUnit, MidpointRounding.AwayFromZero) * field.RowUnit);
            }
            double slope = (style & FontStyle.Italic) != 0 ? Slope : 0.0;
            StrokeSet set = new StrokeSet(character, width, height);
            if (character == '\u2022') {
                stroke = Math.Max(stroke * 2, (int)Math.Round(height / 4.0, MidpointRounding.ToEven));
            }
            if (character >= '0' && character <= '9' && character != '1') {
                width = Math.Max(3, (int)Math.Round(width * 0.8, MidpointRounding.ToEven));
            }
            int above = (int)Math.Ceiling(height * 0.35);
            int below = (int)Math.Ceiling(height * 0.45);
            double half = (stroke - 1) / 2.0;
            set.FindRuns();
            // A stem on the axis stands on whole pixels only if the free columns can be shared equally
            bool mirrorX = (set.Axes & (SymmetryLayer.LeftRight | SymmetryLayer.HalfTurn)) != 0;
            bool mirrorY = (set.Axes & (SymmetryLayer.TopBottom | SymmetryLayer.HalfTurn)) != 0;
            int across = width - (mirrorX && set.HasCentre(true, 4.0) ? (width - stroke) % 2 : 0);
            AnchorMap mapX = new AnchorMap();
            mapX.Add(0.0, half);
            mapX.Add(8.0, across - 1 - half);
            for (int i = 0; i < set.Stems.Count; i++) {
                mapX.Add(set.Stems[i].Position, SnapMirrored(set.Stems[i].Position, 8.0, across, stroke, mirrorX));
            }
            for (int s = 0; s < set.X.Length && mirrorX; s++) {
                if (set.X[s].Length == 1) {
                    mapX.Add(set.X[s][0], SnapMirrored(set.X[s][0], 8.0, across, stroke, true));
                }
            }
            mapX.Build();
            AnchorMap mapY = new AnchorMap();
            mapY.Add(0.0, half);
            mapY.Add(16.0, height - 1 - half);
            mapY.Add(6.0, field.XRow + half);
            mapY.Add(21.0, SnapCentre(21.0 / 16.0 * (height - stroke), half));
            for (int i = 0; i < set.Bars.Count; i++) {
                double y = set.Bars[i].Position;
                if (Math.Abs(y - 6.0) > 0.05 && y > 0.0 && y < 16.0) {
                    mapY.Add(y, SnapCentre(y / 16.0 * (height - stroke), half));
                }
            }
            mapY.Build();
            if (mirrorY) {
                mapY = MirrorRows(set, mapY, field.RowUnit, half);
            }
            List<double> hardX = new List<double>();
            List<double> hardY = new List<double>();
            set.FindHardPoints(hardX, hardY);
            for (int i = 0; i < hardX.Count; i++) {
                hardX[i] = mapX.Map(hardX[i]);
                hardY[i] = mapY.Map(hardY[i]);
            }
            // An italic letter leans over its field on both sides
            int origin = (int)Math.Ceiling(below * slope);
            int samples = Math.Max(1, field.Samples);
            GlyphBitmap bitmap = new GlyphBitmap((above + height + below) * samples, (origin + Math.Max(width, room) + stroke + (int)Math.Ceiling((above + height) * slope)) * samples, above * samples);
            bitmap.Samples = samples;
            bitmap.OriginColumn = origin * samples;
            for (int s = 0; s < set.X.Length; s++) {
                int n = set.X[s].Length;
                // The i has no foot bar, as in the small fields
                if (character == 'i' && n == 2 && set.Y[s][0] == 16.0 && set.Y[s][1] == 16.0) {
                    continue;
                }
                if (n == 1) {
                    // The dot of the j stands as high as the dot of the i
                    DrawDot(bitmap, mapX.Map(set.X[s][0]), mapY.Map(character == 'j' ? 1.0 : set.Y[s][0]), set.Y[s][0] == 16.0, height, stroke, character == '\u2022', set.Axes != 0, slope);
                    continue;
                }
                for (int i = 0; i + 1 < n; i++) {
                    DrawPiece(bitmap, mapX.Map(set.X[s][i]), mapY.Map(set.Y[s][i]), mapX.Map(set.X[s][i + 1]), mapY.Map(set.Y[s][i + 1]), stroke, hardX, hardY, height, slope);
                }
            }
            if (slope == 0.0) {
                SymmetryLayer.Fold(bitmap, set.Axes, set.Parts, set.Holes, false);
            }
            if (character == '\u00a6') {
                int gapRows = Math.Max(2, stroke);
                int gapTop = 0;
                int inkTop;
                int inkBottom;
                int inkLeft;
                int inkRight;
                if (bitmap.FindBox(out inkTop, out inkBottom, out inkLeft, out inkRight)) {
                    gapTop = ((inkTop + inkBottom + 1) / samples - gapRows) / 2;
                }
                bitmap.Fill(gapTop * samples, (gapTop + gapRows) * samples - 1, 0, bitmap.Columns - 1, false);
            }
            // The dot of ! and ? stands free below the stroke
            if ((character == '!' || character == '?') && stroke > 2) {
                int dotTop = height - stroke - 1;
                bitmap.Fill(bitmap.CapRow + (dotTop - Math.Max(2, stroke / 2)) * samples, bitmap.CapRow + dotTop * samples - 1, 0, bitmap.Columns - 1, false);
            }
            if (cut) {
                bitmap.Fill(0, bitmap.CapRow + field.XRow * samples - 1, 0, bitmap.Columns - 1, false);
            }
            if (mark != ' ') {
                LargeMarks.Draw(bitmap, character, mark, width, height, field.XRow, markStroke, stroke > 2 ? stroke + 1 : stroke, slope);
            }
            return bitmap;
        }

        // Builds the row map of a character with a horizontal axis: the rows below the axis are the mirror of the rows above it
        private static AnchorMap MirrorRows(StrokeSet set, AnchorMap plain, int unit, double half) {
            double low;
            double high;
            StrokeSet.FindRange(set.Y, out low, out high);
            double middle = (low + high) / 2.0;
            double first = SnapUnit(plain.Map(low), unit, half);
            double last = SnapUnit(plain.Map(high), unit, half);
            bool centred = true;
            bool odd = (int)Math.Round((last - first) / unit) % 2 != 0;
            if (odd && set.HasCentre(false, middle)) {
                if (set.IsLetter) {
                    // A letter keeps its height, so its middle bar cannot stand on the axis
                    centred = false;
                } else {
                    last -= unit;
                }
            }
            AnchorMap map = new AnchorMap();
            map.Add(low, first);
            map.Add(high, last);
            for (int i = 0; i < set.Bars.Count; i++) {
                double y = set.Bars[i].Position;
                double row = SnapUnit(first + (Math.Min(y, low + high - y) - low) / (high - low) * (last - first), unit, half);
                if (high - low < 0.1) {
                    continue;
                }
                if (Math.Abs(y - middle) < 0.3) {
                    map.Add(y, centred ? (first + last) / 2.0 : (first + last - unit) / 2.0);
                } else {
                    map.Add(y, y < middle ? row : first + last - row);
                }
            }
            map.Build();
            return map;
        }

        // Puts the upper edge of a horizontal stroke on a multiple of the unit
        private static double SnapUnit(double centre, int unit, double half) {
            return AnchorMap.Snap((centre - half) / unit) * unit + half;
        }

        // Puts the centre of a stroke on whole pixels; behind the axis of a symmetric character it is the mirror of the first half
        private static double SnapMirrored(double value, double range, int length, int stroke, bool mirror) {
            double half = (stroke - 1) / 2.0;
            if (mirror && value > range / 2.0) {
                return length - 1 - SnapCentre((range - value) / range * (length - stroke), half);
            }
            return SnapCentre(value / range * (length - stroke), half);
        }

        // Puts the centre of a stroke on a pixel centre or between two pixels
        private static double SnapCentre(double value, double half) {
            return AnchorMap.Snap(value) + half;
        }

        // Draws a square dot, a little larger than the stroke
        private static void DrawDot(GlyphBitmap bitmap, double x, double y, bool onBaseline, int height, int stroke, bool bullet, bool even, double slope) {
            // A dot on an axis grows by two pixels, one on each side
            int size = stroke > 2 && !bullet ? stroke + (even ? 2 : 1) : stroke;
            int samples = bitmap.Samples;
            int row = onBaseline ? height - size : (int)Math.Round(y - (size - 1) / 2.0, MidpointRounding.ToEven);
            int column = bitmap.OriginColumn + samples * (int)Math.Round(x - (size - 1) / 2.0 + (height - 1 - row - (size - 1) / 2.0) * slope, MidpointRounding.ToEven);
            for (int r = row * samples + bitmap.CapRow; r < (row + size) * samples + bitmap.CapRow; r++) {
                for (int c = column; c < column + size * samples; c++) {
                    if (r >= 0 && r < bitmap.Rows && c >= 0 && c < bitmap.Columns) {
                        bitmap.Pixels[r, c] = true;
                    }
                }
            }
        }

        // Draws one piece of a stroke; a straight piece gets a square end at a hard point, all other ends are round
        internal static void DrawPiece(GlyphBitmap bitmap, double x0, double y0, double x1, double y1, int stroke, List<double> hardX, List<double> hardY, int height, double slope) {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double square = dx * dx + dy * dy;
            if (square < 1e-12) {
                return;
            }
            double length = Math.Sqrt(square);
            double radius = stroke / 2.0;
            double limit = radius - 1e-9 + (stroke == 1 ? 0.05 : 0.0);
            double startCap = 0.0;
            double endCap = 0.0;
            if (Math.Abs(dx) < 1e-6 || Math.Abs(dy) < 1e-6) {
                for (int i = 0; i < hardX.Count; i++) {
                    if (Math.Sqrt((x0 - hardX[i]) * (x0 - hardX[i]) + (y0 - hardY[i]) * (y0 - hardY[i])) < 1e-6) {
                        startCap = radius;
                    }
                    if (Math.Sqrt((x1 - hardX[i]) * (x1 - hardX[i]) + (y1 - hardY[i]) * (y1 - hardY[i])) < 1e-6) {
                        endCap = radius;
                    }
                }
            }
            int samples = bitmap.Samples;
            double middle = (samples - 1) / 2.0;
            int row0 = (int)Math.Floor(Math.Min(y0, y1) - radius) * samples;
            int row1 = (int)Math.Ceiling(Math.Max(y0, y1) + radius) * samples + samples - 1;
            for (int r = row0; r <= row1; r++) {
                double y = (r - middle) / samples;
                double shift = bitmap.OriginColumn / samples + (height - 1 - y) * slope;
                int column0 = (int)Math.Floor(Math.Min(x0, x1) - radius + shift) * samples;
                int column1 = (int)Math.Ceiling(Math.Max(x0, x1) + radius + shift) * samples + samples - 1;
                for (int c = column0; c <= column1; c++) {
                    if (r + bitmap.CapRow < 0 || r + bitmap.CapRow >= bitmap.Rows || c < 0 || c >= bitmap.Columns) {
                        continue;
                    }
                    // The pixel is moved back and tested against the upright letter, so tops and feet stay horizontal
                    double x = (c - middle) / samples - shift;
                    double along = ((x - x0) * dx + (y - y0) * dy) / length;
                    double across = Math.Abs((x - x0) * dy - (y - y0) * dx) / length;
                    double nearest = Math.Max(0.0, Math.Min(length, along));
                    double ex = x - x0 - dx * nearest / length;
                    double ey = y - y0 - dy * nearest / length;
                    if ((-startCap - 1e-9 < along && along < length + endCap + 1e-9 && across < limit) || Math.Sqrt(ex * ex + ey * ey) < limit) {
                        bitmap.Pixels[r + bitmap.CapRow, c] = true;
                    }
                }
            }
        }
    }
}
