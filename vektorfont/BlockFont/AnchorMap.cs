using System;
using System.Collections.Generic;

namespace BlockFont {
    // Piecewise linear map from the grid of the line font to pixels
    internal sealed class AnchorMap {
        private readonly List<double[]> anchors = new List<double[]>();
        private readonly List<double[]> points = new List<double[]>();

        // Rounds to the nearest integer; a tie goes to the smaller value
        internal static int Snap(double value) {
            return (int)Math.Floor(value + 0.5 - 1e-9);
        }

        // Adds one anchor
        internal void Add(double source, double target) {
            anchors.Add(new double[] { source, target });
        }

        // Orders two anchors by source, then by target
        private static int Compare(double[] a, double[] b) {
            int order = a[0].CompareTo(b[0]);
            return order != 0 ? order : a[1].CompareTo(b[1]);
        }

        // Sorts the anchors and keeps the first of equal sources
        internal void Build() {
            anchors.Sort(Compare);
            points.Clear();
            points.Add(anchors[0]);
            for (int i = 1; i < anchors.Count; i++) {
                if (anchors[i][0] - points[points.Count - 1][0] > 1e-6) {
                    points.Add(anchors[i]);
                }
            }
        }

        // Maps one value; outside the anchors the nearest piece goes on
        internal double Map(double value) {
            if (value <= points[0][0]) {
                double slope = points.Count > 1 ? (points[1][1] - points[0][1]) / (points[1][0] - points[0][0]) : 1.0;
                return points[0][1] + (value - points[0][0]) * slope;
            }
            for (int i = 0; i + 1 < points.Count; i++) {
                if (value <= points[i + 1][0]) {
                    return points[i][1] + (value - points[i][0]) * (points[i + 1][1] - points[i][1]) / (points[i + 1][0] - points[i][0]);
                }
            }
            double[] a = points[points.Count - 2];
            double[] b = points[points.Count - 1];
            return b[1] + (value - b[0]) * (b[1] - a[1]) / (b[0] - a[0]);
        }
    }
}
