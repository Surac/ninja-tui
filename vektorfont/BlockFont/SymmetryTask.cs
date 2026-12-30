using System;
using System.Collections.Generic;

namespace BlockFont {
    // One character in one field: its strokes in pixels and the measure that tells how well a form fits them
    internal sealed class SymmetryTask {
        internal readonly GlyphBitmap Start;
        internal readonly int Axes;
        internal readonly bool IsLetter;
        internal readonly int FirstRow;
        internal readonly int LastRow;
        internal readonly int FirstColumn;
        internal readonly int LastColumn;
        private readonly int parts;
        private readonly int holes;

        // Sum of a row or a column and its mirror image
        private readonly int rowSum;
        private readonly int columnSum;

        // Cost of every set pixel; it is negative on a stroke
        private readonly double[,] cost;

        // Points on the strokes that must have a pixel near them
        private readonly List<double> pointX = new List<double>();
        private readonly List<double> pointY = new List<double>();

        // Maps the strokes to pixels and prepares the costs
        internal SymmetryTask(StrokeSet set, AnchorMap mapX, AnchorMap mapY, GlyphBitmap start) {
            Start = start;
            Axes = set.Axes;
            IsLetter = set.IsLetter;
            parts = set.Parts;
            holes = set.Holes;
            List<double[]> segments = new List<double[]>();
            double left = double.MaxValue;
            double right = double.MinValue;
            double top = double.MaxValue;
            double bottom = double.MinValue;
            for (int s = 0; s < set.X.Length; s++) {
                int n = set.X[s].Length;
                for (int i = 0; i < Math.Max(1, n - 1); i++) {
                    int next = Math.Min(i + 1, n - 1);
                    double[] segment = { mapX.Map(set.X[s][i]), mapY.Map(set.Y[s][i]) + start.CapRow, mapX.Map(set.X[s][next]), mapY.Map(set.Y[s][next]) + start.CapRow };
                    segments.Add(segment);
                    left = Math.Min(left, Math.Min(segment[0], segment[2]));
                    right = Math.Max(right, Math.Max(segment[0], segment[2]));
                    top = Math.Min(top, Math.Min(segment[1], segment[3]));
                    bottom = Math.Max(bottom, Math.Max(segment[1], segment[3]));
                    double length = Math.Sqrt((segment[2] - segment[0]) * (segment[2] - segment[0]) + (segment[3] - segment[1]) * (segment[3] - segment[1]));
                    int steps = Math.Max(1, (int)Math.Ceiling(length * 2.0));
                    for (int k = 0; k <= steps; k++) {
                        pointX.Add(segment[0] + (segment[2] - segment[0]) * k / steps);
                        pointY.Add(segment[1] + (segment[3] - segment[1]) * k / steps);
                    }
                }
            }
            columnSum = (int)Math.Round(left + right);
            rowSum = (int)Math.Round(top + bottom);
            FirstRow = Math.Max(0, (int)Math.Floor(top + 0.01));
            LastRow = Math.Max(FirstRow, Math.Min(start.Rows - 1, (int)Math.Ceiling(bottom - 0.01)));
            FirstColumn = Math.Max(0, (int)Math.Floor(left + 0.01));
            LastColumn = Math.Max(FirstColumn, Math.Min(start.Columns - 1, (int)Math.Ceiling(right - 0.01)));
            cost = new double[start.Rows, start.Columns];
            for (int r = 0; r < start.Rows; r++) {
                for (int c = 0; c < start.Columns; c++) {
                    double distance = 9.0;
                    for (int i = 0; i < segments.Count; i++) {
                        distance = Math.Min(distance, RasterLayer.DistanceTo(segments[i], c, r));
                    }
                    cost[r, c] = (distance - 0.5) * (distance <= 0.5 ? 2.0 : 3.0);
                }
            }
        }

        // Adds the mirror pixels of the first pixel to the lists; returns 0 if one of them lies outside the field
        internal int FindTwins(int axes, int[] rows, int[] columns) {
            int count = 1;
            for (int axis = 1; axis <= 4; axis *= 2) {
                if ((axes & axis) == 0) {
                    continue;
                }
                int known = count;
                for (int i = 0; i < known; i++) {
                    int row = axis == SymmetryLayer.LeftRight ? rows[i] : rowSum - rows[i];
                    int column = axis == SymmetryLayer.TopBottom ? columns[i] : columnSum - columns[i];
                    if (row < 0 || row >= Start.Rows || column < 0 || column >= Start.Columns) {
                        return 0;
                    }
                    bool listed = false;
                    for (int k = 0; k < count; k++) {
                        listed |= rows[k] == row && columns[k] == column;
                    }
                    if (!listed) {
                        rows[count] = row;
                        columns[count] = column;
                        count++;
                    }
                }
            }
            return count;
        }

        // Copies a form and adds all missing mirror pixels
        internal GlyphBitmap Mirror(GlyphBitmap source, int axes) {
            GlyphBitmap result = new GlyphBitmap(source.Rows, source.Columns, source.CapRow);
            int[] rows = new int[8];
            int[] columns = new int[8];
            for (int r = 0; r < source.Rows; r++) {
                for (int c = 0; c < source.Columns; c++) {
                    if (!source.Pixels[r, c]) {
                        continue;
                    }
                    rows[0] = r;
                    columns[0] = c;
                    int count = FindTwins(axes, rows, columns);
                    for (int i = 0; i < count; i++) {
                        result.Pixels[rows[i], columns[i]] = true;
                    }
                }
            }
            return result;
        }

        // Measures a form: ink beside the strokes, strokes without ink, wrong parts and areas, solid blocks, broken axes, changes
        internal double Measure(GlyphBitmap form) {
            double sum = 0.0;
            for (int r = 0; r < form.Rows; r++) {
                for (int c = 0; c < form.Columns; c++) {
                    if (form.Pixels[r, c]) {
                        sum += cost[r, c];
                    }
                    if (form.Pixels[r, c] != Start.Pixels[r, c]) {
                        sum += 0.35;
                    }
                }
            }
            for (int i = 0; i < pointX.Count; i++) {
                double nearest = 9.0;
                int row = (int)Math.Round(pointY[i]);
                int column = (int)Math.Round(pointX[i]);
                for (int r = row - 1; r <= row + 1; r++) {
                    for (int c = column - 1; c <= column + 1; c++) {
                        if (form.IsSet(r, c)) {
                            nearest = Math.Min(nearest, (r - pointY[i]) * (r - pointY[i]) + (c - pointX[i]) * (c - pointX[i]));
                        }
                    }
                }
                nearest = Math.Sqrt(nearest);
                if (nearest > 0.55) {
                    sum += Math.Min(nearest - 0.55, 1.0) * 3.0;
                }
            }
            // A broken stroke is worse than two strokes that touch; a filled area is worse than a new one
            int surplus = form.CountParts() - parts;
            sum += surplus > 0 ? surplus * 5.0 : -surplus;
            surplus = form.CountHoles() - holes;
            sum += surplus > 0 ? surplus * 2.5 : -surplus * 4.0;
            sum += form.CountLumps() * 1.5;
            for (int axis = 1; axis <= 4; axis *= 2) {
                if ((Axes & axis) != 0) {
                    sum += CountBroken(form, axis) * (axis == SymmetryLayer.LeftRight || !IsLetter ? 0.8 : 0.3);
                }
            }
            return sum;
        }

        // Counts the pixels without a mirror image
        private int CountBroken(GlyphBitmap form, int axis) {
            int count = 0;
            for (int r = 0; r < form.Rows; r++) {
                for (int c = 0; c < form.Columns; c++) {
                    if (form.Pixels[r, c] && !form.IsSet(axis == SymmetryLayer.LeftRight ? r : rowSum - r, axis == SymmetryLayer.TopBottom ? c : columnSum - c)) {
                        count++;
                    }
                }
            }
            return count;
        }
    }
}
