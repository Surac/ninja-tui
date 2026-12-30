using System;

namespace BlockFont {
    // Makes the pixels of a symmetric drawing symmetric
    internal static class SymmetryLayer {
        internal const int LeftRight = 1;
        internal const int TopBottom = 2;
        internal const int HalfTurn = 4;

        // Folds the ink along every axis of the drawing; parts, enclosed areas and thin strokes stay as good as before
        internal static void Fold(GlyphBitmap bitmap, int axes, int parts, int holes, bool thin) {
            int[] order = { LeftRight, TopBottom, HalfTurn };
            for (int i = 0; i < order.Length; i++) {
                if ((axes & order[i]) != 0) {
                    FoldAxis(bitmap, order[i], parts, holes, thin);
                }
            }
        }

        // Tries four ways to fold: first half, second half, both together, only common pixels; the best one stays
        private static void FoldAxis(GlyphBitmap bitmap, int axis, int parts, int holes, bool thin) {
            int top;
            int bottom;
            int left;
            int right;
            if (!bitmap.FindBox(out top, out bottom, out left, out right)) {
                return;
            }
            bool[,] source = (bool[,])bitmap.Pixels.Clone();
            bool[,] best = null;
            int limit = CountFaults(bitmap, parts, holes, thin);
            int bestCost = int.MaxValue;
            int partsBefore = bitmap.CountParts();
            int holesBefore = bitmap.CountHoles();
            for (int way = 0; way < 4; way++) {
                int changed = 0;
                for (int r = top; r <= bottom; r++) {
                    for (int c = left; c <= right; c++) {
                        int row = axis == LeftRight ? r : top + bottom - r;
                        int column = axis == TopBottom ? c : left + right - c;
                        bool own = source[r, c];
                        bool twin = source[row, column];
                        bool first = axis == LeftRight ? c <= column : r < row || (r == row && c <= column);
                        bool value = way == 0 ? (first ? own : twin) : way == 1 ? (first ? twin : own) : way == 2 ? own || twin : own && twin;
                        bitmap.Pixels[r, c] = value;
                        changed += value != own ? 1 : 0;
                    }
                }
                if (changed == 0) {
                    return;
                }
                int faults = CountFaults(bitmap, parts, holes, thin);
                // The form must keep its topology or get the one of the drawing
                bool sound = (bitmap.CountParts() == partsBefore && bitmap.CountHoles() == holesBefore) || (bitmap.CountParts() == parts && bitmap.CountHoles() == holes);
                if (sound && faults <= limit && faults * 10000 + changed < bestCost) {
                    bestCost = faults * 10000 + changed;
                    best = (bool[,])bitmap.Pixels.Clone();
                }
            }
            Array.Copy(best ?? source, bitmap.Pixels, source.Length);
        }

        // Counts what is wrong with a form: parts, enclosed areas and, for thin strokes, solid blocks
        private static int CountFaults(GlyphBitmap bitmap, int parts, int holes, bool thin) {
            return Math.Abs(bitmap.CountParts() - parts) * 4 + Math.Abs(bitmap.CountHoles() - holes) * 4 + (thin ? bitmap.CountLumps() : 0);
        }
    }
}
