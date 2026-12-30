using System;
using System.Globalization;

namespace BlockFont {
    // Draws letters and digits from their construction plans.
    // Width rules: full, odd (largest odd width), less (one column less), small (round small letters), digit, narrow (I i j l 1), three to seven (at most, five always), wide (seven), star,
    //   arms1, arms2, armsk (K and k with arms at 45 degrees), cross (x with arms at 45 degrees).
    // Commands: V:column,row,row  H:row,column,column  P:row,column  L:row,column,row,column (even line)
    //   A:row,column,rowStep,columnStep,lastRow,lastColumn (45 degree arm that goes on as a stem at the last column)
    // Bold: every command except H draws two pixels side by side; a small command letter always stays thin.
    // A plan that starts with '=' describes the left half and is mirrored, so the letter is always symmetric.
    // Column anchors: l left, r right, c centre, h first column of the right half, e end of a short bar, f foot of a W, w end of the foot of a t, zc centre of a Z, a start of a lower bow, k1 stem of the #, ab and al row and left end of the bar of the round A.
    // Row anchors: t cap line, b baseline, x x line, u and p upper and lower middle row, y and o the same for small letters, k bar of 5 and 6, m bar of 4,
    //   g lower end of a ring with a stem below, d last descender row, v head of i, j and f, i dot, q top of t, c1 middle point of the M, n0 and n1 slope of N and 0, w1 and s waist and lower end of the bows of the sharp s.
    internal static class PlanLayer {
        private const int Top = RasterLayer.Top;
        private const string SmallLetters = "acegkmnopqrsuvwxyz\u00b5\u00a2\u00a4\u00f8";

        // Renders a character from its plan; returns null if there is no plan for it
        internal static GlyphBitmap Render(char character, FieldSpec field) {
            string[,] table = LetterPlans.Table;
            int rows = SmallLetters.IndexOf(character) >= 0 ? field.CapRows - field.XRow : field.CapRows;
            string shape = field.PixelHeight / field.PixelWidth > 1.5 ? "T" : "W";
            for (int i = 0; i < table.GetLength(0); i++) {
                if (table[i, 0][0] != character || (table[i, 5] != "A" && table[i, 5] != shape && (table[i, 5] != "F" || field.FixedWidth) && (table[i, 5] != "B" || !field.Bold) && (table[i, 5] != "D" || !field.Bold || !field.Round) && (table[i, 5] != "R" || !field.Round || (field.Bold && field.Columns < 7)))) {
                    continue;
                }
                if (field.Columns >= ReadNumber(table[i, 1]) && field.Columns <= ReadNumber(table[i, 2]) && rows >= ReadNumber(table[i, 3]) && rows <= ReadNumber(table[i, 4])) {
                    return Draw(table[i, 7], field, FindWidth(table[i, 6], field));
                }
            }
            return null;
        }

        // Reads a number of the table
        private static int ReadNumber(string text) {
            return int.Parse(text, CultureInfo.InvariantCulture);
        }

        // Applies the width rule of a plan
        private static int FindWidth(string rule, FieldSpec field) {
            int columns = field.Columns;
            int rows = field.CapRows;
            int small = rows - field.XRow;
            switch (rule) {
                case "full":
                    return columns;
                case "odd":
                    // A bold letter with a double stem in the middle needs an even width
                    return columns % 2 == 1 || field.Bold ? columns : columns - 1;
                case "less":
                    return columns - 1;
                case "small":
                    return Math.Min(columns, field.SmallColumns);
                case "digit":
                    return columns >= 9 ? columns - 2 : columns;
                case "narrow":
                    return ((rows >= 9 && columns >= 5) || columns >= 6 ? 5 : 3) + (field.Bold ? 1 : 0);
                case "three":
                    return Math.Min(columns, columns == 3 ? 3 : 4);
                case "four":
                    return Math.Min(columns, 4);
                case "five":
                    return 5;
                case "star":
                    return Math.Min(columns, 5);
                case "wide":
                    return 7;
                case "six":
                    return Math.Min(columns, 6);
                case "seven":
                    return Math.Min(columns, 7);
                case "arms1":
                    return Math.Min(columns, 2 + rows / 2);
                case "arms2":
                    return Math.Min(columns, 3 + rows / 2);
                case "armsk":
                    return Math.Min(columns, (small >= 7 ? 3 : 2) + small / 2);
                case "cross":
                    return 2 * Math.Min((small - 1) / 2, (columns - 1) / 2) + 1;
                default:
                    throw new InvalidOperationException("Unknown width rule " + rule);
            }
        }

        // Draws all commands of a plan
        private static GlyphBitmap Draw(string plan, FieldSpec field, int width) {
            GlyphBitmap bitmap = new GlyphBitmap(field.CapRows + 5, width, Top);
            bool mirrored = plan[0] == '=';
            string[] commands = plan.TrimStart('=').Split(' ');
            for (int i = 0; i < commands.Length; i++) {
                string[] names = commands[i].Substring(2).Split(',');
                int[] v = new int[names.Length];
                for (int k = 0; k < names.Length; k++) {
                    v[k] = FindValue(names[k], field, width);
                }
                char command = commands[i][0];
                bool thick = field.Bold && char.IsUpper(command);
                switch (char.ToUpperInvariant(command)) {
                    case 'V':
                        for (int r = v[1]; r <= v[2]; r++) {
                            SetPixel(bitmap, r, v[0], thick, false, mirrored);
                        }
                        break;
                    case 'H':
                        bitmap.Fill(Top + v[0], Top + v[0], v[1], v[2], true);
                        break;
                    case 'P':
                        SetPixel(bitmap, v[0], v[1], thick, false, mirrored);
                        break;
                    case 'L':
                        for (int r = v[0]; r <= v[2]; r++) {
                            SetPixel(bitmap, r, (int)Math.Floor(v[1] + (v[3] - v[1]) * (r - v[0]) / (double)Math.Max(1, v[2] - v[0]) + 0.5), thick, true, mirrored);
                        }
                        break;
                    case 'A':
                        DrawArm(bitmap, v, thick, mirrored);
                        break;
                    default:
                        throw new InvalidOperationException("Unknown command " + commands[i]);
                }
            }
            if (mirrored) {
                for (int r = 0; r < bitmap.Rows; r++) {
                    for (int c = 0; c < width; c++) {
                        if (bitmap.Pixels[r, c]) {
                            bitmap.Pixels[r, width - 1 - c] = true;
                        }
                    }
                }
            }
            return bitmap;
        }

        // Sets a pixel; a bold one gets its second pixel towards the inside, so the outline of the letter stays the same
        private static void SetPixel(GlyphBitmap bitmap, int row, int column, bool thick, bool slanted, bool mirrored) {
            bitmap.Pixels[Top + row, column] = true;
            int last = bitmap.Columns - 1;
            bool left = 2 * column <= last;
            if (!thick || (mirrored && 2 * column == last)) {
                return;
            }
            if (left || (slanted && column < last)) {
                bitmap.Pixels[Top + row, column + 1] = true;
            } else {
                bitmap.Pixels[Top + row, column - 1] = true;
            }
        }

        // Draws an arm: one column per row, then straight on at the last column
        private static void DrawArm(GlyphBitmap bitmap, int[] v, bool thick, bool mirrored) {
            int row = v[0];
            int column = v[1];
            while ((v[4] - row) * v[2] >= 0) {
                SetPixel(bitmap, row, column, thick, true, mirrored);
                row += v[2];
                if (column != v[5]) {
                    column += v[3];
                }
            }
        }

        // Value of an anchor with its offsets, for example b-1 or b-k-1
        private static int FindValue(string text, FieldSpec field, int width) {
            int value = 0;
            int sign = 1;
            int start = 0;
            for (int i = 1; i <= text.Length; i++) {
                if (i < text.Length && text[i] != '+' && text[i] != '-') {
                    continue;
                }
                string part = text.Substring(start, i - start);
                if (part[0] == '-' || part[0] == '+') {
                    sign = part[0] == '-' ? -1 : 1;
                    part = part.Substring(1);
                }
                value += sign * (char.IsDigit(part[0]) ? ReadNumber(part) : FindAnchor(part, field, width));
                start = i;
            }
            return value;
        }

        // Position of an anchor in this field
        private static int FindAnchor(string name, FieldSpec field, int width) {
            int rows = field.CapRows;
            int last = rows - 1;
            int x = field.XRow;
            int small = rows - x;
            int slope = Math.Min(width - 2, rows - 2);
            switch (name) {
                case "l":
                case "t":
                    return 0;
                case "r":
                    return width - 1;
                case "c":
                    return (width - 1) / 2;
                case "h":
                    return width / 2;
                case "e":
                    return (width * 2 + 1) / 3 - 1;
                case "f":
                    return (width - 1) / 4;
                case "w":
                    return Math.Min(width - 1, 3);
                case "b":
                    return last;
                case "x":
                    return x;
                case "u":
                    return last / 2;
                case "p":
                    return rows / 2;
                case "y":
                    return x + (small - 1) / 2;
                case "o":
                    return x + small / 2;
                case "k":
                    return Math.Max(2, rows / 3);
                case "m":
                    return last - last / 3;
                case "n":
                    return last / 3;
                case "g":
                    return field.DescenderRows >= 2 ? last : last - 1;
                case "d":
                    return last + Math.Min(2, field.DescenderRows);
                case "v":
                    return Math.Max(x, 2);
                case "i":
                    return Math.Max(x, 2) - 2;
                case "q":
                    return x / 2;
                case "c1":
                    return Math.Min((width - 1) / 2, last - 1);
                case "n0":
                    return (rows - slope) / 2;
                case "n1":
                    return (rows - slope) / 2 + slope - 1;
                case "s":
                    return rows >= 6 ? last - 1 : last;
                case "w1":
                    return (rows >= 6 ? last - 1 : last) / 2;
                case "ab":
                    return (last - 1) * 2 / 3;
                case "al":
                    int middle = (width - 1) / 2;
                    return (int)Math.Floor(middle - middle * ((last - 1) * 2 / 3) / (double)(last - 2) + 0.5);
                case "k1":
                    return (width - 1) / 3;
                case "zc":
                    return rows % 2 == 1 ? (width - 1) / 2 : width / 2;
                case "a":
                    return width == 3 ? 0 : 1;
                default:
                    throw new InvalidOperationException("Unknown anchor " + name);
            }
        }
    }
}
