using System.Collections.Generic;

namespace BlockFont {
    // Pixel field of one character; row CapRow is the cap line
    internal sealed class GlyphBitmap {
        public readonly bool[,] Pixels;
        public readonly int Rows;
        public readonly int Columns;
        public readonly int CapRow;

        // Column of the origin; an italic letter reaches further to the left below the baseline
        public int OriginColumn;

        // Fine rows and columns per pixel; more than one gives smooth edges
        public int Samples = 1;

        // True if the empty columns on the left belong to the character
        public bool KeepsPosition;

        // Creates an empty field
        public GlyphBitmap(int rows, int columns, int capRow) {
            Pixels = new bool[rows, columns];
            Rows = rows;
            Columns = columns;
            CapRow = capRow;
        }

        // Copies a field into a new one with the given width
        public GlyphBitmap(GlyphBitmap source, int columns) : this(source.Rows, columns, source.CapRow) {
            for (int r = 0; r < Rows; r++) {
                for (int c = 0; c < columns && c < source.Columns; c++) {
                    Pixels[r, c] = source.Pixels[r, c];
                }
            }
        }

        // Sets or clears a rectangle, both corners included; parts outside the field are left out
        internal void Fill(int row0, int row1, int column0, int column1, bool value) {
            for (int r = System.Math.Max(0, row0); r <= row1 && r < Rows; r++) {
                for (int c = System.Math.Max(0, column0); c <= column1 && c < Columns; c++) {
                    Pixels[r, c] = value;
                }
            }
        }

        // Finds the box of the set pixels; returns false for an empty field
        public bool FindBox(out int top, out int bottom, out int left, out int right) {
            top = Rows;
            bottom = -1;
            left = Columns;
            right = -1;
            for (int r = 0; r < Rows; r++) {
                for (int c = 0; c < Columns; c++) {
                    if (Pixels[r, c]) {
                        if (r < top) {
                            top = r;
                        }
                        if (r > bottom) {
                            bottom = r;
                        }
                        if (c < left) {
                            left = c;
                        }
                        if (c > right) {
                            right = c;
                        }
                    }
                }
            }
            return bottom >= 0;
        }

        // Counts the separate parts; diagonal neighbours are connected
        internal int CountParts() {
            bool[,] seen = new bool[Rows, Columns];
            Stack<int> stack = new Stack<int>();
            int count = 0;
            for (int r0 = 0; r0 < Rows; r0++) {
                for (int c0 = 0; c0 < Columns; c0++) {
                    if (!Pixels[r0, c0] || seen[r0, c0]) {
                        continue;
                    }
                    count++;
                    seen[r0, c0] = true;
                    stack.Push(r0 * Columns + c0);
                    while (stack.Count > 0) {
                        int cell = stack.Pop();
                        for (int r = cell / Columns - 1; r <= cell / Columns + 1; r++) {
                            for (int c = cell % Columns - 1; c <= cell % Columns + 1; c++) {
                                if (r >= 0 && r < Rows && c >= 0 && c < Columns && Pixels[r, c] && !seen[r, c]) {
                                    seen[r, c] = true;
                                    stack.Push(r * Columns + c);
                                }
                            }
                        }
                    }
                }
            }
            return count;
        }

        // Counts the enclosed white areas; only direct neighbours are connected
        internal int CountHoles() {
            int rows = Rows + 2;
            int columns = Columns + 2;
            bool[,] seen = new bool[rows, columns];
            Stack<int> stack = new Stack<int>();
            int count = -1;
            for (int r0 = 0; r0 < rows; r0++) {
                for (int c0 = 0; c0 < columns; c0++) {
                    if (seen[r0, c0] || IsSet(r0 - 1, c0 - 1)) {
                        continue;
                    }
                    count++;
                    seen[r0, c0] = true;
                    stack.Push(r0 * columns + c0);
                    while (stack.Count > 0) {
                        int cell = stack.Pop();
                        for (int k = 0; k < 4; k++) {
                            int r = cell / columns + (k == 0 ? 1 : k == 1 ? -1 : 0);
                            int c = cell % columns + (k == 2 ? 1 : k == 3 ? -1 : 0);
                            if (r >= 0 && r < rows && c >= 0 && c < columns && !seen[r, c] && !IsSet(r - 1, c - 1)) {
                                seen[r, c] = true;
                                stack.Push(r * columns + c);
                            }
                        }
                    }
                }
            }
            return count;
        }

        // Counts the blocks of two by two set pixels
        internal int CountLumps() {
            int count = 0;
            for (int r = 0; r + 1 < Rows; r++) {
                for (int c = 0; c + 1 < Columns; c++) {
                    if (Pixels[r, c] && Pixels[r + 1, c] && Pixels[r, c + 1] && Pixels[r + 1, c + 1]) {
                        count++;
                    }
                }
            }
            return count;
        }

        // True if the pixel exists and is set
        public bool IsSet(int row, int column) {
            return row >= 0 && row < Rows && column >= 0 && column < Columns && Pixels[row, column];
        }
    }
}
