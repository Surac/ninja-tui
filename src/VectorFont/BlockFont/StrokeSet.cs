using System;
using System.Collections.Generic;
using System.Globalization;

namespace BlockFont {
    // A vertical or horizontal run of a stroke with its hard ends
    internal sealed class StrokeRun {
        internal double Position;
        internal double Start;
        internal double End;
        internal List<double> HardEnds = new List<double>();
    }

    // Strokes of one character for one field size, in the grid of the line font
    internal sealed class StrokeSet {
        internal double[][] X;
        internal double[][] Y;
        internal bool IsForm;
        internal int Parts;
        internal bool Symmetric;
        internal bool LongBowSmall;
        internal bool IsSmall;
        internal bool IsLetter;

        // Symmetries of the drawing: 1 left-right, 2 top-bottom, 4 half turn; 0 for the first line font
        internal int Axes;

        // Enclosed areas of the drawing
        internal int Holes;

        // True if the middle bar was moved up on purpose
        internal bool Raised;
        internal List<StrokeRun> Stems = new List<StrokeRun>();
        internal List<StrokeRun> Bars = new List<StrokeRun>();

        // Finds the index of a character of the first line font or returns -1
        internal static int IndexOf(char character) {
            return FontData.Characters.IndexOf(character);
        }

        // Loads the first form whose size range contains the field
        internal StrokeSet(char character, int columns, int rows) {
            int extra = ExtraVectors.Characters.IndexOf(character);
            if (extra >= 0) {
                ReadExtra(ExtraVectors.Strokes[extra]);
                return;
            }
            int index = IndexOf(character);
            if (index < 0) {
                throw new ArgumentException("Unknown character U+" + ((int)character).ToString("X4"));
            }
            int form = FontData.FirstForm[index];
            while (columns < FontData.Forms[form * 7] || columns > FontData.Forms[form * 7 + 1] || rows < FontData.Forms[form * 7 + 2] || rows > FontData.Forms[form * 7 + 3]) {
                form++;
            }
            IsForm = FontData.Forms[form * 7 + 4] == 1;
            int first = FontData.Forms[form * 7 + 5];
            int count = FontData.Forms[form * 7 + 6];
            X = new double[count][];
            Y = new double[count][];
            for (int s = 0; s < count; s++) {
                int p0 = FontData.FirstPoint[first + s];
                int n = FontData.FirstPoint[first + s + 1] - p0;
                X[s] = new double[n];
                Y[s] = new double[n];
                for (int i = 0; i < n; i++) {
                    X[s][i] = FontData.Points[(p0 + i) * 2];
                    Y[s][i] = FontData.Points[(p0 + i) * 2 + 1];
                }
            }
            Parts = FontData.Traits[index * 5];
            Symmetric = FontData.Traits[index * 5 + 1] == 1;
            LongBowSmall = FontData.Traits[index * 5 + 2] == 1;
            IsSmall = FontData.Traits[index * 5 + 3] == 1;
            IsLetter = FontData.Traits[index * 5 + 4] == 1;
        }

        // Reads the traits and strokes of a character that was added later
        private void ReadExtra(string text) {
            string[] halves = text.Split('|');
            string[] traits = halves[0].Split(' ');
            Parts = int.Parse(traits[0], CultureInfo.InvariantCulture);
            Symmetric = traits[1] == "1";
            IsSmall = traits[2] == "1";
            IsLetter = traits[3] == "1";
            Axes = int.Parse(traits[4], CultureInfo.InvariantCulture);
            Holes = int.Parse(traits[5], CultureInfo.InvariantCulture);
            string[] strokes = halves[1].Split(';');
            X = new double[strokes.Length][];
            Y = new double[strokes.Length][];
            for (int s = 0; s < strokes.Length; s++) {
                string[] points = strokes[s].Split(' ');
                X[s] = new double[points.Length];
                Y[s] = new double[points.Length];
                for (int i = 0; i < points.Length; i++) {
                    int comma = points[i].IndexOf(',');
                    X[s][i] = double.Parse(points[i].Substring(0, comma), CultureInfo.InvariantCulture);
                    Y[s][i] = double.Parse(points[i].Substring(comma + 1), CultureInfo.InvariantCulture);
                }
            }
        }

        // Finds stems and bars; an end is hard at the end of a stroke or at a sharp corner
        internal void FindRuns() {
            Stems.Clear();
            Bars.Clear();
            for (int s = 0; s < X.Length; s++) {
                int n = X[s].Length - 1;
                if (n < 1) {
                    continue;
                }
                int[] kind = new int[n];
                for (int i = 0; i < n; i++) {
                    double dx = Math.Abs(X[s][i] - X[s][i + 1]);
                    double dy = Math.Abs(Y[s][i] - Y[s][i + 1]);
                    kind[i] = dx < 0.05 && dy >= 1.0 ? 1 : dy < 0.05 && dx >= 1.0 ? 2 : 0;
                }
                for (int i = 0; i < n; i++) {
                    if (kind[i] == 0) {
                        continue;
                    }
                    bool hardStart = i == 0 || kind[i - 1] != 0;
                    bool hardEnd = i == n - 1 || kind[i + 1] != 0;
                    double a = kind[i] == 1 ? Y[s][i] : X[s][i];
                    double b = kind[i] == 1 ? Y[s][i + 1] : X[s][i + 1];
                    StrokeRun run = new StrokeRun();
                    run.Position = kind[i] == 1 ? X[s][i] : Y[s][i];
                    run.Start = Math.Min(a, b);
                    run.End = Math.Max(a, b);
                    if (hardStart) {
                        run.HardEnds.Add(a);
                    }
                    if (hardEnd) {
                        run.HardEnds.Add(b);
                    }
                    if (kind[i] == 1) {
                        Stems.Add(run);
                    } else {
                        Bars.Add(run);
                    }
                }
            }
        }

        // Finds the lowest and the highest coordinate
        internal static void FindRange(double[][] values, out double low, out double high) {
            low = double.MaxValue;
            high = double.MinValue;
            for (int s = 0; s < values.Length; s++) {
                for (int i = 0; i < values[s].Length; i++) {
                    low = Math.Min(low, values[s][i]);
                    high = Math.Max(high, values[s][i]);
                }
            }
        }

        // True if a stem, a bar or a dot lies on the given axis, so that the axis needs a pixel of its own
        internal bool HasCentre(bool stems, double axis) {
            List<StrokeRun> runs = stems ? Stems : Bars;
            for (int i = 0; i < runs.Count; i++) {
                if (Math.Abs(runs[i].Position - axis) < 0.3) {
                    return true;
                }
            }
            for (int s = 0; s < X.Length; s++) {
                if (X[s].Length == 1 && Math.Abs((stems ? X[s][0] : Y[s][0]) - axis) < 0.3) {
                    return true;
                }
            }
            return false;
        }

        // True if a piece is neither horizontal nor vertical; without slopes the rules already give the best form
        internal bool HasSlopes() {
            for (int s = 0; s < X.Length; s++) {
                for (int i = 0; i + 1 < X[s].Length; i++) {
                    if (Math.Abs(X[s][i] - X[s][i + 1]) > 0.05 && Math.Abs(Y[s][i] - Y[s][i + 1]) > 0.05) {
                        return true;
                    }
                }
            }
            return false;
        }

        // True if two slopes meet in a point on the vertical axis, as in a roof; the point needs a column of its own
        internal bool HasRoof() {
            bool left = false;
            bool right = false;
            for (int s = 0; s < X.Length; s++) {
                for (int i = 0; i + 1 < X[s].Length; i++) {
                    for (int k = 0; k < 2; k++) {
                        double dx = X[s][i + 1 - k] - X[s][i + k];
                        double dy = Y[s][i + 1 - k] - Y[s][i + k];
                        if (Math.Abs(X[s][i + k] - 4.0) < 0.1 && Math.Abs(dx) > 1.5 && Math.Abs(dy) > 0.8 * Math.Abs(dx)) {
                            left |= dx < 0.0;
                            right |= dx > 0.0;
                        }
                    }
                }
            }
            return left && right;
        }

        // Finds stroke ends and sharp corners between two straight pieces
        internal void FindHardPoints(List<double> xs, List<double> ys) {
            for (int s = 0; s < X.Length; s++) {
                int n = X[s].Length;
                if (n == 1) {
                    continue;
                }
                xs.Add(X[s][0]);
                ys.Add(Y[s][0]);
                xs.Add(X[s][n - 1]);
                ys.Add(Y[s][n - 1]);
                for (int i = 1; i + 1 < n; i++) {
                    double ax = X[s][i] - X[s][i - 1];
                    double ay = Y[s][i] - Y[s][i - 1];
                    double bx = X[s][i + 1] - X[s][i];
                    double by = Y[s][i + 1] - Y[s][i];
                    double la = Math.Sqrt(ax * ax + ay * ay);
                    double lb = Math.Sqrt(bx * bx + by * by);
                    if (la >= 1.5 && lb >= 1.5 && (ax * bx + ay * by) / (la * lb) < 0.87) {
                        xs.Add(X[s][i]);
                        ys.Add(Y[s][i]);
                    }
                }
            }
        }

        // True if two diagonals cross on the centre line of the grid
        internal bool CrossesInCentre() {
            List<double[]> segments = new List<double[]>();
            for (int s = 0; s < X.Length; s++) {
                for (int i = 0; i + 1 < X[s].Length; i++) {
                    if (Math.Abs(X[s][i] - X[s][i + 1]) > 0.5 && Math.Abs(Y[s][i] - Y[s][i + 1]) > 0.5) {
                        segments.Add(new double[] { X[s][i], Y[s][i], X[s][i + 1], Y[s][i + 1] });
                    }
                }
            }
            for (int i = 0; i < segments.Count; i++) {
                for (int j = i + 1; j < segments.Count; j++) {
                    double[] a = segments[i];
                    double[] c = segments[j];
                    double den = (a[2] - a[0]) * (c[3] - c[1]) - (a[3] - a[1]) * (c[2] - c[0]);
                    if (Math.Abs(den) < 1e-9) {
                        continue;
                    }
                    double t = ((c[0] - a[0]) * (c[3] - c[1]) - (c[1] - a[1]) * (c[2] - c[0])) / den;
                    double u = ((c[0] - a[0]) * (a[3] - a[1]) - (c[1] - a[1]) * (a[2] - a[0])) / den;
                    if (0.05 < t && t < 0.95 && 0.05 < u && u < 0.95 && Math.Abs(a[0] + t * (a[2] - a[0]) - 4.0) < 0.3) {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
