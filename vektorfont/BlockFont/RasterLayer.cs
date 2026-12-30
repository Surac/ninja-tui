using System;
using System.Collections.Generic;

namespace BlockFont {
    // General layer for small fields: snaps stems and bars to pixels and draws slopes as clean stairs
    internal static class RasterLayer {
        internal const int Top = 2;
        private const double Reach = 0.6;

        // Renders one character of the line font into the field
        internal static GlyphBitmap Render(char character, FieldSpec field, int width, double tolerance) {
            int height = field.CapRows;
            StrokeSet set = new StrokeSet(character, width, height);
            StretchToFullWidth(character, set);
            if (field.CapRows - field.XRow == 4 && LowLetters.IndexOf(character) >= 0) {
                RaiseMiddle(set, field);
            }
            set.FindRuns();
            if (field.EvenMarks && field.PixelWidth < 1.0 && set.HasCentre(true, 4.0)) {
                // Half cells have no middle for a stem, so the hand-made rule counts: it stands left of the axis
                set.Axes = 0;
            }
            AnchorMap mapX = BuildColumns(character, field, width, set);
            AnchorMap mapY = BuildRows(character, field, set);
            // First the stored form, then the form of the rules, which the optimizer may replace
            string key = set.Axes == 0 || !set.HasSlopes() ? null : SymmetricForms.BuildKey(character, field, width);
            bool stored = key != null && SymmetricForms.Contains(key);
            GlyphBitmap form = stored ? SymmetricForms.Find(key, field, width) : null;
            if (form != null) {
                return form;
            }
            GlyphBitmap bitmap = new GlyphBitmap(height + 5, width, Top);
            bool[,] drawn = new bool[bitmap.Rows, bitmap.Columns];
            List<double[]> segments = new List<double[]>();
            CollectSegments(character, field, set, mapX, mapY, bitmap, drawn, segments);
            double[,] distance = DrawSegments(bitmap, segments, tolerance);
            RoundCorners(set, mapX, mapY, bitmap, drawn, segments);
            if (character == 'K' && width >= 4) {
                DrawArms(bitmap, height, width, Top, true, 0);
                return bitmap;
            }
            if (character == 'k' && width >= 4) {
                int joint = field.XRow + (height - 1 - field.XRow) / 2;
                int lower = height - 1 - joint;
                int length = Math.Max(1, Math.Min(lower, Math.Min(width, field.SmallColumns) - 2 - lower));
                DrawArms(bitmap, height, width, Top + field.XRow, false, length);
                return bitmap;
            }
            RemoveLumps(bitmap, drawn, distance);
            SymmetryLayer.Fold(bitmap, set.Axes, set.Parts, set.Holes, true);
            if (tolerance < 0.74 && bitmap.CountParts() > set.Parts) {
                return Render(character, field, width, tolerance + 0.1);
            }
            form = key == null || stored ? null : SymmetryOptimizer.Find(key, set, mapX, mapY, bitmap);
            return form ?? bitmap;
        }

        // Small letters with three bars: with four rows the middle bar goes up to the second row, so the lower bow stays open
        private const string LowLetters = "\u0432\u0437\u044a\u044b\u044c\u044d\u0454\u0459\u045a\u03b5";

        // Moves the middle bar and the bows next to it
        private static void RaiseMiddle(StrokeSet set, FieldSpec field) {
            set.Raised = true;
            double middle = (field.XRow + 1) * 16.0 / (field.CapRows - 1);
            for (int s = 0; s < set.Y.Length; s++) {
                for (int i = 0; i < set.Y[s].Length; i++) {
                    double y = set.Y[s][i];
                    set.Y[s][i] = y <= 6.0 || y >= 16.0 ? y : y <= 11.0 ? 6.0 + (y - 6.0) * (middle - 6.0) / 5.0 : middle + (y - 11.0) * (16.0 - middle) / 5.0;
                }
            }
        }

        // Hyphen, plus and equals sign take the full width
        private static void StretchToFullWidth(char character, StrokeSet set) {
            if (character != '-' && character != '+' && character != '=') {
                return;
            }
            double low = double.MaxValue;
            double high = double.MinValue;
            for (int s = 0; s < set.X.Length; s++) {
                for (int i = 0; i < set.X[s].Length; i++) {
                    low = Math.Min(low, set.X[s][i]);
                    high = Math.Max(high, set.X[s][i]);
                }
            }
            for (int s = 0; s < set.X.Length; s++) {
                for (int i = 0; i < set.X[s].Length; i++) {
                    set.X[s][i] = high > low ? (set.X[s][i] - low) / (high - low) * 8.0 : 4.0;
                }
            }
        }

        // Builds the column map: stems and hard bar ends stand on whole pixels
        private static AnchorMap BuildColumns(char character, FieldSpec field, int width, StrokeSet set) {
            double low = double.MaxValue;
            double high = double.MinValue;
            for (int s = 0; s < set.X.Length; s++) {
                for (int i = 0; i < set.X[s].Length; i++) {
                    low = Math.Min(low, set.X[s][i]);
                    high = Math.Max(high, set.X[s][i]);
                }
            }
            bool centreStem = false;
            for (int i = 0; i < set.Stems.Count; i++) {
                if (Math.Abs(set.Stems[i].Position - 4.0) < 0.3) {
                    centreStem = true;
                }
            }
            bool fullWidth = low < 0.5 && high > 7.5;
            int columns = width;
            // A glyph with a centre needs an odd number of columns
            if (width % 2 == 0 && width > 2 && (((set.Symmetric || set.IsForm) && centreStem && fullWidth) || set.CrossesInCentre())) {
                columns = width - 1;
            }
            if (width % 2 == 0 && width > 2 && (set.Axes & (SymmetryLayer.LeftRight | SymmetryLayer.HalfTurn)) != 0 && (set.HasCentre(true, 4.0) || (set.HasRoof() && !(field.EvenMarks && field.PixelWidth < 1.0)))) {
                columns = width - 1;
            }
            if (columns == width && set.LongBowSmall && fullWidth) {
                columns = Math.Min(width, field.SmallColumns);
            }
            AnchorMap map = new AnchorMap();
            map.Add(0.0, 0.0);
            map.Add(8.0, columns - 1);
            for (int i = 0; i < set.Stems.Count; i++) {
                map.Add(set.Stems[i].Position, SnapColumn(set, set.Stems[i].Position, columns));
            }
            for (int i = 0; i < set.Bars.Count; i++) {
                for (int k = 0; k < set.Bars[i].HardEnds.Count; k++) {
                    map.Add(set.Bars[i].HardEnds[k], SnapColumn(set, set.Bars[i].HardEnds[k], columns));
                }
            }
            map.Build();
            return map;
        }

        // Rounds a position to a column; in a symmetric character the right half is the mirror of the left half
        private static double SnapColumn(StrokeSet set, double x, int columns) {
            if (x > 4.0 && (set.Axes & (SymmetryLayer.LeftRight | SymmetryLayer.HalfTurn)) != 0) {
                return columns - 1 - AnchorMap.Snap((8.0 - x) / 8.0 * (columns - 1));
            }
            return AnchorMap.Snap(x / 8.0 * (columns - 1));
        }

        // Builds the row map of a sign with a horizontal axis: the rows below the axis are the mirror of the rows above it
        private static AnchorMap BuildMirroredRows(FieldSpec field, StrokeSet set, double low, double high) {
            double scale = (field.CapRows - 1) / 16.0;
            double middle = (low + high) / 2.0;
            int first = AnchorMap.Snap(low * scale);
            int span = AnchorMap.Snap((high - low) * scale);
            for (int i = 0; i < set.Bars.Count; i++) {
                double y = set.Bars[i].Position;
                if (span < 4 && field.CapRows > 4 && y - low >= 2.0 && middle - y >= 1.0) {
                    // Two inner bars, as in a double arrow, need five rows: the tips, the bars and the gap
                    span = 4;
                    first = Math.Min(first, field.CapRows - 5);
                }
            }
            if (set.HasCentre(false, middle) && span % 2 != 0) {
                // The axis needs a row of its own
                span += first + span + 1 < field.CapRows ? 1 : -1;
            }
            AnchorMap map = new AnchorMap();
            map.Add(low, first);
            map.Add(high, first + span);
            for (int i = 0; i < set.Bars.Count; i++) {
                double y = set.Bars[i].Position;
                double row = AnchorMap.Snap((Math.Min(y, low + high - y) - low) / (high - low) * span);
                if (Math.Abs(2.0 * y - low - high) >= 2.0 && span >= 2) {
                    // Two mirrored bars keep a free row between them
                    row = Math.Min(row, (span - 2) / 2);
                }
                map.Add(y, Math.Abs(y - middle) < 0.05 ? first + span / 2.0 : y < middle ? first + row : first + span - row);
            }
            map.Build();
            return map;
        }

        // Builds the row map: zones and bars stand on whole pixels
        private static AnchorMap BuildRows(char character, FieldSpec field, StrokeSet set) {
            int height = field.CapRows;
            double low;
            double high;
            StrokeSet.FindRange(set.Y, out low, out high);
            if (!set.IsLetter && (set.Axes & (SymmetryLayer.TopBottom | SymmetryLayer.HalfTurn)) != 0 && low >= 0.0 && high <= 16.0 && high - low > 3.0) {
                return BuildMirroredRows(field, set, low, high);
            }
            List<double> bars = new List<double>();
            for (int i = 0; i < set.Bars.Count; i++) {
                double y = Math.Round(set.Bars[i].Position, 2);
                if (!bars.Contains(y)) {
                    bars.Add(y);
                }
            }
            bars.Sort();
            List<double> rows = new List<double>();
            double highestRow = double.MinValue;
            for (int i = 0; i < bars.Count; i++) {
                double y = bars[i];
                double row = AnchorMap.Snap(y / 16.0 * (height - 1));
                if (set.IsSmall && Math.Abs(y - 6.0) < 0.1) {
                    row = field.XRow;
                }
                if (character == 'f' && Math.Abs(y - 6.0) < 0.1) {
                    row = Math.Max(field.XRow, 2);
                }
                // The bar of the 4 goes to the lower row if the pixels are twice as high as wide
                if (character == '4' && field.PixelHeight / field.PixelWidth > 1.5) {
                    double exact = y / 16.0 * (height - 1);
                    if (exact - Math.Floor(exact) >= 0.35) {
                        row = Math.Ceiling(exact);
                    }
                }
                if (i > 0 && row - highestRow == 1.0 && y - bars[i - 1] >= 2.0 && !set.Raised) {
                    row += 1.0;
                }
                rows.Add(row);
                highestRow = Math.Max(highestRow, row);
            }
            double lowest = double.MinValue;
            for (int s = 0; s < set.Y.Length; s++) {
                for (int i = 0; i < set.Y[s].Length; i++) {
                    lowest = Math.Max(lowest, set.Y[s][i]);
                }
            }
            double descender = height - 1 + field.DescenderRows;
            double baseline = height - 1;
            // A descender needs two rows; the body gives one up if the field has only one
            if (field.DescenderRows < 2 && lowest > 17.5 && set.IsLetter) {
                baseline = descender - 2.0;
            }
            AnchorMap map = new AnchorMap();
            map.Add(0.0, 0.0);
            map.Add(16.0, baseline);
            map.Add(6.0, character == 'f' ? Math.Max(field.XRow, 2) : field.XRow);
            map.Add(21.0, descender);
            for (int i = 0; i < bars.Count; i++) {
                map.Add(bars[i], rows[i]);
            }
            for (int i = 0; i < set.Stems.Count; i++) {
                for (int k = 0; k < set.Stems[i].HardEnds.Count; k++) {
                    double y = set.Stems[i].HardEnds[k];
                    if (!bars.Contains(Math.Round(y, 2))) {
                        map.Add(y, AnchorMap.Snap(y / 16.0 * (height - 1)));
                    }
                }
            }
            map.Build();
            return map;
        }

        // Maps the strokes to pixels; slopes are drawn at once, all other pieces are collected
        private static void CollectSegments(char character, FieldSpec field, StrokeSet set, AnchorMap mapX, AnchorMap mapY, GlyphBitmap bitmap, bool[,] drawn, List<double[]> segments) {
            bool tall = field.PixelHeight / field.PixelWidth > 1.2;
            for (int s = 0; s < set.X.Length; s++) {
                int n = set.X[s].Length;
                double[] px = new double[n];
                double[] py = new double[n];
                for (int i = 0; i < n; i++) {
                    px[i] = mapX.Map(set.X[s][i]);
                    py[i] = mapY.Map(set.Y[s][i]) + Top;
                }
                if (n == 1) {
                    int row = AnchorMap.Snap(py[0]);
                    int column = AnchorMap.Snap(px[0]);
                    if ((character == 'i' || character == 'j') && set.Y[s][0] < 5.0) {
                        row = Math.Max(0, field.XRow - 2) + Top;
                    }
                    if (row >= 0 && row < bitmap.Rows && column >= 0 && column < bitmap.Columns) {
                        bitmap.Pixels[row, column] = true;
                    }
                    continue;
                }
                for (int i = 0; i + 1 < n; i++) {
                    double dx = px[i + 1] - px[i];
                    double dy = py[i + 1] - py[i];
                    if (Math.Abs(dx) < 0.8 || Math.Abs(dy) < 0.8 || Math.Sqrt(dx * dx + dy * dy) < 1.5 || n > 8 || !DrawStair(set, s, i, px, py, tall, bitmap, drawn)) {
                        segments.Add(new double[] { px[i], py[i], px[i + 1], py[i + 1] });
                    }
                }
            }
        }

        // True if the point is the end of its stroke and touches no other stroke
        private static bool IsFree(StrokeSet set, int stroke, int point) {
            if (point != 0 && point != set.X[stroke].Length - 1) {
                return false;
            }
            for (int s = 0; s < set.X.Length; s++) {
                if (s == stroke) {
                    continue;
                }
                for (int i = 0; i < set.X[s].Length; i++) {
                    double dx = set.X[s][i] - set.X[stroke][point];
                    double dy = set.Y[s][i] - set.Y[stroke][point];
                    if (Math.Sqrt(dx * dx + dy * dy) < 0.4) {
                        return false;
                    }
                }
            }
            return true;
        }

        // True if the piece exists, is not the slope itself and is horizontal
        private static bool IsFlat(StrokeSet set, int stroke, int piece, int slope) {
            return piece >= 0 && piece < set.Y[stroke].Length - 1 && piece != slope && Math.Abs(set.Y[stroke][piece] - set.Y[stroke][piece + 1]) < 0.3;
        }

        // Draws a slope as a stair with whole steps; returns false if it is horizontal or vertical in pixels
        private static bool DrawStair(StrokeSet set, int stroke, int piece, double[] px, double[] py, bool tall, GlyphBitmap bitmap, bool[,] drawn) {
            bool freeStart = IsFree(set, stroke, piece);
            bool freeEnd = IsFree(set, stroke, piece + 1);
            bool swap = freeEnd && !freeStart;
            int from = swap ? piece + 1 : piece;
            int to = swap ? piece : piece + 1;
            int c0 = AnchorMap.Snap(px[from]);
            int r0 = AnchorMap.Snap(py[from]);
            int c1 = AnchorMap.Snap(px[to]);
            int r1 = AnchorMap.Snap(py[to]);
            int rowSteps = Math.Abs(r1 - r0);
            int columnSteps = Math.Abs(c1 - c0);
            int rowSign = r1 >= r0 ? 1 : -1;
            int columnSign = c1 >= c0 ? 1 : -1;
            int big = Math.Max(rowSteps, columnSteps);
            int small = Math.Min(rowSteps, columnSteps);
            if (small == 0) {
                return false;
            }
            int next = swap ? piece - 1 : piece + 1;
            bool endsOnBar = next >= 0 && next < set.Y[stroke].Length - 1 && Math.Abs(set.Y[stroke][next] - set.Y[stroke][next + 1]) < 0.3;
            List<int> steps = new List<int>();
            if (freeStart != freeEnd && !endsOnBar) {
                if (tall && rowSteps >= columnSteps) {
                    // With tall pixels the stroke stays straight and only the last rows run at 45 degrees
                    for (int i = 0; i < big - small; i++) {
                        steps.Add(0);
                    }
                    for (int i = 0; i <= small; i++) {
                        steps.Add(i);
                    }
                } else {
                    // Equal steps, the rest at the free end, one pixel at the meeting point
                    int run = big / small;
                    for (int j = 0; j < small; j++) {
                        int length = j == 0 ? run + big - run * small : run;
                        for (int i = 0; i < length; i++) {
                            steps.Add(j);
                        }
                    }
                    steps.Add(small);
                }
            } else {
                int[] runs = SpreadRuns(set, stroke, piece, freeStart, freeEnd, big + 1, small + 1);
                for (int j = 0; j < runs.Length; j++) {
                    for (int i = 0; i < runs[j]; i++) {
                        steps.Add(j);
                    }
                }
            }
            for (int k = 0; k < steps.Count; k++) {
                int row = rowSteps >= columnSteps ? r0 + rowSign * k : r0 + rowSign * steps[k];
                int column = rowSteps >= columnSteps ? c0 + columnSign * steps[k] : c0 + columnSign * k;
                if (row >= 0 && row < bitmap.Rows && column >= 0 && column < bitmap.Columns) {
                    bitmap.Pixels[row, column] = true;
                    drawn[row, column] = true;
                }
            }
            return true;
        }

        // Spreads the pixels of a slope over its columns or rows; the rest goes to a crossing, to a bar or to both ends
        private static int[] SpreadRuns(StrokeSet set, int stroke, int piece, bool freeStart, bool freeEnd, int pixels, int count) {
            int[] runs = new int[count];
            int rest = pixels - pixels / count * count;
            for (int i = 0; i < count; i++) {
                runs[i] = pixels / count;
            }
            if (freeStart && freeEnd && !(count % 2 == 1 && rest % 2 == 0)) {
                int middle = count / 2;
                for (int t = 0; t < rest; t++) {
                    int index = middle + (t + 1) / 2 * (t % 2 != 0 ? 1 : -1);
                    runs[((index % count) + count) % count] += 1;
                }
                return runs;
            }
            bool swap = freeEnd && !freeStart;
            bool flatFrom = IsFlat(set, stroke, swap ? piece + 1 : piece - 1, piece);
            bool flatTo = IsFlat(set, stroke, swap ? piece - 1 : piece + 1, piece);
            for (int t = 0; t < rest; t++) {
                if (flatTo && !flatFrom) {
                    runs[count - 1] += 1;
                } else if (flatFrom && !flatTo) {
                    runs[0] += 1;
                } else {
                    runs[t % 2 == 0 ? 0 : count - 1] += 1;
                }
            }
            return runs;
        }

        // Sets every pixel that lies near enough to a piece and returns all distances
        private static double[,] DrawSegments(GlyphBitmap bitmap, List<double[]> segments, double tolerance) {
            double[,] distance = new double[bitmap.Rows, bitmap.Columns];
            for (int r = 0; r < bitmap.Rows; r++) {
                for (int c = 0; c < bitmap.Columns; c++) {
                    distance[r, c] = 9.0;
                    for (int i = 0; i < segments.Count; i++) {
                        distance[r, c] = Math.Min(distance[r, c], DistanceTo(segments[i], c, r));
                    }
                    if (distance[r, c] <= tolerance - 1e-9) {
                        bitmap.Pixels[r, c] = true;
                    }
                }
            }
            return distance;
        }

        // Distance of a pixel centre to a piece
        internal static double DistanceTo(double[] segment, double x, double y) {
            double dx = segment[2] - segment[0];
            double dy = segment[3] - segment[1];
            double length = dx * dx + dy * dy;
            double t = length == 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((x - segment[0]) * dx + (y - segment[1]) * dy) / length));
            double ex = x - segment[0] - t * dx;
            double ey = y - segment[1] - t * dy;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        // Removes the outer corner pixel of a bow; it stays at a stroke end or at a sharp corner
        private static void RoundCorners(StrokeSet set, AnchorMap mapX, AnchorMap mapY, GlyphBitmap bitmap, bool[,] drawn, List<double[]> segments) {
            List<double> hardX = new List<double>();
            List<double> hardY = new List<double>();
            set.FindHardPoints(hardX, hardY);
            for (int i = 0; i < hardX.Count; i++) {
                hardX[i] = mapX.Map(hardX[i]);
                hardY[i] = mapY.Map(hardY[i]) + Top;
            }
            List<int> removal = new List<int>();
            for (int r = 0; r < bitmap.Rows; r++) {
                for (int c = 0; c < bitmap.Columns; c++) {
                    if (!bitmap.Pixels[r, c] || drawn[r, c]) {
                        continue;
                    }
                    bool keep = false;
                    for (int i = 0; i < hardX.Count && !keep; i++) {
                        keep = Math.Abs(hardX[i] - c) <= Reach && Math.Abs(hardY[i] - r) <= Reach;
                    }
                    for (int i = 0; i < segments.Count && !keep; i++) {
                        double dx = Math.Abs(segments[i][0] - segments[i][2]);
                        double dy = Math.Abs(segments[i][1] - segments[i][3]);
                        keep = dx > 0.3 && dy > 0.3 && Math.Sqrt(dx * dx + dy * dy) >= 1.2 && DistanceTo(segments[i], c, r) <= 0.36;
                    }
                    if (keep) {
                        continue;
                    }
                    bool onStem = false;
                    for (int i = 0; i < set.Stems.Count; i++) {
                        StrokeRun stem = set.Stems[i];
                        if (stem.End - stem.Start >= 4.0 && Math.Abs(mapX.Map(stem.Position) - c) < 0.5 && mapY.Map(stem.Start) + Top - 0.5 <= r && r <= mapY.Map(stem.End) + Top + 0.5) {
                            onStem = true;
                        }
                    }
                    bool onBar = false;
                    for (int i = 0; i < set.Bars.Count; i++) {
                        StrokeRun bar = set.Bars[i];
                        if (Math.Abs(mapY.Map(bar.Position) + Top - r) < 0.5 && mapX.Map(bar.Start) - 0.5 <= c && c <= mapX.Map(bar.End) + 0.5) {
                            onBar = true;
                        }
                    }
                    bool up = bitmap.IsSet(r - 1, c);
                    bool down = bitmap.IsSet(r + 1, c);
                    bool left = bitmap.IsSet(r, c - 1);
                    bool right = bitmap.IsSet(r, c + 1);
                    if ((up != down && left != right && !(onStem && onBar)) || (up && down && left != right && !onStem)) {
                        removal.Add(r * bitmap.Columns + c);
                    }
                }
            }
            for (int i = 0; i < removal.Count; i++) {
                int r = removal[i] / bitmap.Columns;
                int c = removal[i] % bitmap.Columns;
                int before = bitmap.CountParts();
                bitmap.Pixels[r, c] = false;
                if (bitmap.CountParts() > before) {
                    bitmap.Pixels[r, c] = true;
                }
            }
        }

        // Draws K or k: a stem and two arms that leave a short joint at 45 degrees
        private static void DrawArms(GlyphBitmap bitmap, int height, int width, int armTop, bool capital, int jointLength) {
            bitmap.Fill(0, bitmap.Rows - 1, 0, width - 1, false);
            int baseRow = Top + height - 1;
            bitmap.Fill(Top, baseRow, 0, 0, true);
            int upper = capital ? Top + (height - 1) / 2 : armTop + (baseRow - armTop) / 2;
            int lower = capital ? Top + height / 2 : upper;
            int joint = capital ? (width >= 6 && upper == lower && width - 1 - (upper - Top) >= 2 ? 2 : 1) : jointLength;
            for (int c = 1; c <= joint; c++) {
                bitmap.Pixels[upper, c] = true;
                bitmap.Pixels[lower, c] = true;
            }
            for (int i = 1; upper - i >= armTop && joint + i < width; i++) {
                bitmap.Pixels[upper - i, joint + i] = true;
            }
            for (int i = 1; lower + i <= baseRow && joint + i < width; i++) {
                bitmap.Pixels[lower + i, joint + i] = true;
            }
            if (!capital) {
                return;
            }
            // An arm that reaches the right edge early goes on straight
            int first = -1;
            int last = -1;
            for (int r = 0; r < bitmap.Rows; r++) {
                if (bitmap.Pixels[r, width - 1]) {
                    first = first < 0 ? r : first;
                    last = r;
                }
            }
            if (first >= 0) {
                bitmap.Fill(Top, first, width - 1, width - 1, true);
                bitmap.Fill(last, baseRow, width - 1, width - 1, true);
            }
        }

        // Takes weakly supported pixels out of blocks of four if parts and enclosed areas stay the same
        private static void RemoveLumps(GlyphBitmap bitmap, bool[,] drawn, double[,] distance) {
            if (bitmap.CountLumps() == 0) {
                return;
            }
            int parts = bitmap.CountParts();
            int holes = bitmap.CountHoles();
            for (int round = 0; round < 8 && bitmap.CountLumps() > 0; round++) {
                int bestRow = -1;
                int bestColumn = -1;
                int bestLumps = 0;
                double bestDistance = 0.0;
                for (int r = 0; r + 1 < bitmap.Rows; r++) {
                    for (int c = 0; c + 1 < bitmap.Columns; c++) {
                        if (!bitmap.Pixels[r, c] || !bitmap.Pixels[r + 1, c] || !bitmap.Pixels[r, c + 1] || !bitmap.Pixels[r + 1, c + 1]) {
                            continue;
                        }
                        for (int k = 0; k < 4; k++) {
                            int row = r + (k == 1 || k == 3 ? 1 : 0);
                            int column = c + (k >= 2 ? 1 : 0);
                            if (distance[row, column] < 0.25 || drawn[row, column]) {
                                continue;
                            }
                            bitmap.Pixels[row, column] = false;
                            bool allowed = bitmap.CountParts() == parts && bitmap.CountHoles() == holes;
                            int lumps = bitmap.CountLumps();
                            bitmap.Pixels[row, column] = true;
                            if (allowed && (bestRow < 0 || lumps < bestLumps || (lumps == bestLumps && distance[row, column] > bestDistance))) {
                                bestRow = row;
                                bestColumn = column;
                                bestLumps = lumps;
                                bestDistance = distance[row, column];
                            }
                        }
                    }
                }
                if (bestRow < 0) {
                    return;
                }
                bitmap.Pixels[bestRow, bestColumn] = false;
            }
        }
    }
}
