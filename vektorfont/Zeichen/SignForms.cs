using System;
using System.Collections.Generic;
using System.Globalization;

namespace FontMischer {
    // Draws signs with filled areas, such as stars, cards and solid squares
    internal static class SignForms {
        // Fine rows and columns for each pixel
        private const int Samples = 6;

        // Share of ink for every pixel of the box from 0 to 1, or null for all other characters
        internal static double[,] Render(int codePoint, CellSpec cell) {
            int index = codePoint < 0x10000 ? SignData.Characters.IndexOf((char)codePoint) : -1;
            if (index < 0) {
                return null;
            }
            bool[,] fine = new bool[cell.Height * Samples, cell.Width * Samples];
            // The same place as the letters: free columns are shared, the rest goes to the right
            int left = Math.Max(0, (cell.Width - cell.Columns) / 2);
            foreach (string part in SignData.Parts[index].Split('|')) {
                string[] points = part.Substring(1).Split(' ');
                double[] x = new double[points.Length];
                double[] y = new double[points.Length];
                for (int i = 0; i < points.Length; i++) {
                    int comma = points[i].IndexOf(',');
                    x[i] = double.Parse(points[i].Substring(0, comma), CultureInfo.InvariantCulture);
                    y[i] = double.Parse(points[i].Substring(comma + 1), CultureInfo.InvariantCulture);
                }
                bool stroke = part[0] == '~';
                for (int i = 0; i < points.Length; i++) {
                    if (stroke) {
                        // The middle of a stroke stays half a stroke inside the box, on whole pixels if the strokes are thin
                        x[i] = left + cell.Stem / 2.0 + x[i] / 8.0 * (cell.Columns - cell.Stem);
                        y[i] = cell.CapTop + cell.Bar / 2.0 + y[i] / 16.0 * (cell.CapRows - cell.Bar);
                        if (cell.Stem == 1) {
                            // The second half is the mirror of the first one, so a symmetric sign stays symmetric
                            x[i] = Mirror(x[i], 2 * left + cell.Columns);
                            y[i] = Mirror(y[i], 2 * cell.CapTop + cell.CapRows);
                        }
                    } else {
                        x[i] = left + x[i] / 8.0 * cell.Columns;
                        y[i] = cell.CapTop + y[i] / 16.0 * cell.CapRows;
                    }
                }
                if (!stroke && points.Length == 4) {
                    SnapRectangle(x, 2 * left + cell.Columns, y, 2 * cell.CapTop + cell.CapRows);
                }
                if (stroke) {
                    DrawStroke(fine, x, y, cell);
                } else {
                    FillArea(fine, x, y, part[0] == '+');
                }
            }
            double[,] result = new double[cell.Height, cell.Width];
            int axes = SignData.Axes[index];
            for (int r = 0; r < fine.GetLength(0); r++) {
                for (int c = 0; c < fine.GetLength(1); c++) {
                    if (fine[r, c]) {
                        result[r / Samples, c / Samples] += 1.0 / (Samples * Samples);
                    }
                }
            }
            for (int axis = 1; axis <= 2; axis *= 2) {
                if ((axes & axis) != 0) {
                    Average(result, axis, axis == 1 ? 2 * left + cell.Columns - 1 : 2 * cell.CapTop + cell.CapRows - 1);
                }
            }
            return result;
        }

        // Puts the edges of an upright rectangle on whole pixels, so its corners stay sharp; other areas do not change
        private static void SnapRectangle(double[] x, double sumX, double[] y, double sumY) {
            for (int i = 0; i < 4; i++) {
                int next = (i + 1) % 4;
                if (Math.Abs(x[i] - x[next]) > 0.001 && Math.Abs(y[i] - y[next]) > 0.001) {
                    return;
                }
            }
            if (Math.Abs(x[0] - x[2]) < 1.0 || Math.Abs(y[0] - y[2]) < 1.0) {
                return;
            }
            for (int i = 0; i < 4; i++) {
                x[i] = x[i] * 2.0 > sumX ? sumX - Math.Round(sumX - x[i]) : Math.Round(x[i]);
                y[i] = y[i] * 2.0 > sumY ? sumY - Math.Round(sumY - y[i]) : Math.Round(y[i]);
            }
        }

        // Puts a coordinate on the middle of a pixel, in the same way on both sides of the axis
        private static double Mirror(double value, double sum) {
            return value * 2.0 > sum ? sum - Math.Floor(sum - value) - 0.5 : Math.Floor(value) + 0.5;
        }

        // Gives both sides of an axis the same ink; a pixel that is half full stays empty, so an edge gets no bumps
        private static void Average(double[,] ink, int axis, int sum) {
            for (int r = 0; r < ink.GetLength(0); r++) {
                for (int c = 0; c < ink.GetLength(1); c++) {
                    int row = axis == 1 ? r : sum - r;
                    int column = axis == 1 ? sum - c : c;
                    if (row >= r && column >= c && row < ink.GetLength(0) && column < ink.GetLength(1)) {
                        double mean = (ink[r, c] + ink[row, column]) * 0.499;
                        ink[r, c] = mean;
                        ink[row, column] = mean;
                    }
                }
            }
        }

        // Fills or clears the inside of a closed line
        private static void FillArea(bool[,] fine, double[] x, double[] y, bool value) {
            for (int r = 0; r < fine.GetLength(0); r++) {
                double row = (r + 0.5) / Samples;
                List<double> crossings = new List<double>();
                for (int i = 0; i < x.Length; i++) {
                    int n = (i + 1) % x.Length;
                    if (y[i] <= row != y[n] <= row) {
                        crossings.Add(x[i] + (row - y[i]) * (x[n] - x[i]) / (y[n] - y[i]));
                    }
                }
                crossings.Sort();
                for (int k = 0; k + 1 < crossings.Count; k += 2) {
                    for (int c = Math.Max(0, (int)Math.Ceiling(crossings[k] * Samples - 0.5)); c < fine.GetLength(1) && (c + 0.5) / Samples < crossings[k + 1]; c++) {
                        fine[r, c] = value;
                    }
                }
            }
        }

        // Draws a line with the thickness of the letters
        private static void DrawStroke(bool[,] fine, double[] x, double[] y, CellSpec cell) {
            for (int i = 0; i + 1 < x.Length; i++) {
                // Distances are measured in stroke widths, so stems and bars can have different numbers of pixels
                double x0 = x[i] / cell.Stem;
                double y0 = y[i] / cell.Bar;
                double dx = x[i + 1] / cell.Stem - x0;
                double dy = y[i + 1] / cell.Bar - y0;
                double square = dx * dx + dy * dy;
                for (int r = 0; r < fine.GetLength(0); r++) {
                    for (int c = 0; c < fine.GetLength(1); c++) {
                        double px = (c + 0.5) / Samples / cell.Stem - x0;
                        double py = (r + 0.5) / Samples / cell.Bar - y0;
                        double along = square < 1e-9 ? 0.0 : Math.Max(0.0, Math.Min(1.0, (px * dx + py * dy) / square));
                        double ex = Math.Abs(px - along * dx);
                        double ey = Math.Abs(py - along * dy);
                        if (Math.Max(ex, ey) <= 0.5) {
                            fine[r, c] = true;
                        }
                    }
                }
            }
        }
    }
}
