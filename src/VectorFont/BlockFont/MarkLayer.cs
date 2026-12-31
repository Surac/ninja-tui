using System;

namespace BlockFont {
    // Accented letters, cedilla and punctuation for small fields, built from rules
    internal static class MarkLayer {
        private const int Top = RasterLayer.Top;

        // Base letters, each followed by its forms with grave, acute, circumflex, tilde, two dots, ring, caron, breve, macron, dot, double acute and dots with acute; '.' means none
        // The small g with a comma above uses the acute
        private static readonly string[] Accented = {
            "A\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5.\u0102\u0100...",
            "a\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5.\u0103\u0101...",
            "E\u00c8\u00c9\u00ca.\u00cb.\u011a.\u0112\u0116..",
            "e\u00e8\u00e9\u00ea.\u00eb.\u011b.\u0113\u0117..",
            "I\u00cc\u00cd\u00ce.\u00cf...\u012a\u0130..",
            "i\u00ec\u00ed\u00ee.\u00ef...\u012b...",
            "O\u00d2\u00d3\u00d4\u00d5\u00d6.....\u0150.",
            "o\u00f2\u00f3\u00f4\u00f5\u00f6.....\u0151.",
            "U\u00d9\u00da\u00db.\u00dc\u016e..\u016a.\u0170.",
            "u\u00f9\u00fa\u00fb.\u00fc\u016f..\u016b.\u0171.",
            "N.\u0143.\u00d1..\u0147.....",
            "n.\u0144.\u00f1..\u0148.....",
            "Y.\u00dd..\u0178.......",
            "y.\u00fd..\u00ff..\u045e....",
            "S.\u015a....\u0160.....",
            "s.\u015b....\u0161.....",
            "Z.\u0179....\u017d..\u017b..",
            "z.\u017a....\u017e..\u017c..",
            "C.\u0106....\u010c.....",
            "c.\u0107....\u010d.....",
            "D......\u010e.....",
            "G.......\u011e....",
            "g.\u0123.....\u011f....",
            "L.\u0139..........",
            "l.\u013a..........",
            "R.\u0154....\u0158.....",
            "r.\u0155....\u0159.....",
            "T......\u0164.....",
            "\u0413.\u0403..........",
            "\u0433.\u0453..........",
            "K.\u040c..........",
            "\u043a.\u045c..........",
            "\u0423.......\u040e....",
            "\u0418.......\u0419....",
            "\u0438.......\u0439....",
            "H.\u0389..........",
            "\u03a9.\u038f..........",
            "\u03b1.\u03ac..........",
            "\u03b5.\u03ad..........",
            "\u03b7.\u03ae..........",
            "\u03b9.\u03af..\u03ca......\u0390",
            "\u03c5.\u03cd..\u03cb......\u03b0",
            "\u03c9.\u03ce.........."
        };

        // Marks: first index is the class (widths 3, 4, 5, 6 with one row, then widths 3, 4, 5 with two rows), second index is the kind of accent
        private static readonly string[,] Marks = {
            { "#..", "..#", ".#.", "###", "#.#", "##.", "#.#", ".##", "###", ".#.", ".##", "###" },
            { "#...", "...#", ".##.", "##.#", "#..#", ".##.|.##.", "#..#", "#.##", "####", ".#..", ".#.#", "#.##" },
            { ".#...", "...#.", ".###.", "##.##", ".#.#.", "..#..", ".#.#.", "#...#", "#####", "..#..", "..#.#", "#.#.#" },
            { ".#....", "....#.", ".####.", "##.##.", ".#..#.", "..##..", ".#..#.", "#....#", "######", "..##..", "..#.##", "#.##.#" },
            { "#..|.#.", "..#|.#.", ".#.|#.#", ".##|##.", "#.#", "##.|##.", "#.#|.#.", "#.#|###", "###", ".#.", ".##|.##", "###|#.#" },
            { ".#..|..#.", "..#.|.#..", ".##.|#..#", ".#.#|#.#.", "#..#", ".##.|#..#|.##.", "#..#|.##.", "#..#|####", "####", ".#..", ".#.#|.#.#", ".##.|#.##" },
            { ".#...|..#..", "...#.|..#..", "..#..|.#.#.", ".##.#|#.##.", ".#.#.", "..#..|.#.#.|..#..", ".#.#.|..#..", "#...#|.###.", "#####", "..#..", "..#.#|.#.#.", "..#..|#.#.#" }
        };

        // Renders the character or returns null if the line font has to draw it
        internal static GlyphBitmap Render(char character, FieldSpec field) {
            if (character > 127 && character != '\u00d7') {
                for (int i = 0; i < Accented.Length; i++) {
                    int kind = Accented[i].IndexOf(character, 1) - 1;
                    if (kind >= 0) {
                        return DrawAccented(Accented[i][0], kind, field);
                    }
                }
            }
            if (character == '\u00c7' || character == '\u00e7') {
                return DrawCedilla(character == '\u00c7' ? 'C' : 'c', field);
            }
            return DrawPunctuation(character, field);
        }

        // Writes a pattern with rows separated by '|' into the bitmap; pixels outside are dropped
        private static void Put(GlyphBitmap bitmap, string pattern, int row, int column) {
            string[] lines = pattern.Split('|');
            for (int r = 0; r < lines.Length; r++) {
                for (int c = 0; c < lines[r].Length; c++) {
                    if (lines[r][c] == '#' && row + r >= 0 && row + r < bitmap.Rows && column + c >= 0 && column + c < bitmap.Columns) {
                        bitmap.Pixels[row + r, column + c] = true;
                    }
                }
            }
        }

        // Base letter with its mark; a capital gives up rows for the mark
        private static GlyphBitmap DrawAccented(char letter, int kind, FieldSpec field) {
            int height = field.CapRows;
            int above = field.RowsAbove;
            int rows = height >= 9 ? 2 : 1;
            int xRow = field.XRow;
            int first;
            int gap;
            int stem = 0;
            GlyphBitmap bitmap = new GlyphBitmap(height + 5, field.Columns + 1, Top);
            FieldSpec part = new FieldSpec(field);
            if (IsTall(letter)) {
                int cut = CountCutRows(letter, kind, rows, field, out gap);
                part.CapRows = height - cut;
                GlyphBitmap body = RenderBody(letter, part);
                first = Top + cut;
                for (int r = 0; r < height - cut; r++) {
                    for (int c = 0; c < body.Columns && c < bitmap.Columns; c++) {
                        bitmap.Pixels[first + r, c] = body.Pixels[Top + r, c];
                    }
                }
            } else {
                bool tight = above + xRow <= rows;
                if (tight && CanLower(letter, field)) {
                    // The small letter gives up one row, so the mark stays apart
                    xRow++;
                    part.XRow = xRow;
                }
                if (!field.Bold && above + xRow <= rows && (field.Columns == 4 || field.Columns == 5) && (letter == 'o' || letter == 's' || letter == 'z')) {
                    part.Columns = field.Columns - 1;
                }
                part.SmallColumns = Math.Min(part.Columns, field.SmallColumns);
                bitmap = new GlyphBitmap(RenderBody(letter, part), field.Columns + 1);
                first = Top + xRow;
                if (letter == 'i') {
                    stem = PrepareI(bitmap, field, first);
                } else {
                    LowerBody(bitmap, first, Top + height - 1);
                }
                gap = above + xRow > rows ? 1 : 0;
            }
            int left = bitmap.Columns;
            int right = -1;
            for (int r = first; r < Top + height; r++) {
                for (int c = 0; c < bitmap.Columns; c++) {
                    if (bitmap.Pixels[r, c]) {
                        left = Math.Min(left, c);
                        right = Math.Max(right, c);
                    }
                }
            }
            int span = letter == 'i' ? (field.Bold ? 4 : 3) : right - left + 1;
            string mark = SelectMark(kind, span, rows);
            if (field.Bold && field.Columns >= 6) {
                mark = SelectBoldMark(kind, letter == 'i' ? 6 : span, mark);
            }
            if (letter == 'i' && kind == 2 && rows == 1) {
                // One pixel would be the dot of the i
                mark = field.Bold ? "####" : "###";
            }
            if (letter == 'U' && kind == 4 && field.Columns == 5) {
                // The dots of the capital stand further out than those of the small letter
                mark = "#...#";
            }
            int markColumns = mark.IndexOf('|') < 0 ? mark.Length : mark.IndexOf('|');
            int column = letter == 'i' ? stem - (markColumns == 6 ? 2 : 1) : left + (int)Math.Floor((right - left + 1 - markColumns) / 2.0);
            if (letter == 'U' && kind == 2 && gap == 0) {
                // A full mark would close the U to an O
                mark = new string('.', (markColumns - 1) / 2) + "#" + new string('.', markColumns / 2);
            }
            int room = first - (Top - above);
            if (kind == 5 && room < 2 && markColumns == 4) {
                // One row is not enough for the ring; one pixel keeps it apart from the circumflex
                mark = ".#..";
            }
            if (letter == 'a' && kind == 1 && field.Columns == 4 && room < 2) {
                // On the stem of the a the mark would make a d
                mark = "..#.";
            }
            string[] lines = mark.Split('|');
            int used = Math.Min(lines.Length, room);
            int row = Math.Max(first - used - (used + gap <= room ? gap : 0), Top - above);
            Put(bitmap, string.Join("|", lines, 0, used), row, Math.Max(column, 0));
            return bitmap;
        }

        // Draws the letter below a mark; the letters that were added later get their bold form from StyleLayer
        private static GlyphBitmap RenderBody(char letter, FieldSpec part) {
            return part.Bold && ExtraVectors.Characters.IndexOf(letter) >= 0 ? StyleLayer.Render(letter, part, FontStyle.Bold) : FormLayer.Render(letter, part);
        }

        // Capitals and the small l reach the cap line and give up rows for a mark
        private static bool IsTall(char letter) {
            return char.IsUpper(letter) || letter == 'l';
        }

        // First row of a letter below its mark, counted from the cap line; -1 for a character without a mark
        internal static int FindBodyRow(char character, FieldSpec field) {
            for (int i = 0; i < Accented.Length; i++) {
                int kind = Accented[i].IndexOf(character, 1) - 1;
                if (kind < 0 || character == '.') {
                    continue;
                }
                char letter = Accented[i][0];
                int rows = field.CapRows >= 9 ? 2 : 1;
                if (IsTall(letter)) {
                    int gap;
                    return CountCutRows(letter, kind, rows, field, out gap);
                }
                bool lowered = field.RowsAbove + field.XRow <= rows && CanLower(letter, field);
                return lowered ? field.XRow + 1 : field.XRow;
            }
            return -1;
        }

        // True if a small letter can give up its top row; an e, s or z with three rows would not be legible
        private static bool CanLower(char letter, FieldSpec field) {
            int rows = field.CapRows - field.XRow;
            if (field.Bold || field.Columns == 5) {
                return rows >= 5 || (rows == 4 && letter != 'e' && letter != 's' && (letter != 'z' || field.Bold));
            }
            return field.Columns == 3 && rows >= 4 && letter != 'e' && letter != 'i';
        }

        // Rows that a capital gives up for its mark, and the free rows between both
        private static int CountCutRows(char letter, int kind, int rows, FieldSpec field, out int gap) {
            if (field.EvenMarks) {
                gap = 1;
                return Math.Max(0, 2 - field.RowsAbove);
            }
            // The capital stays taller than the small letters
            gap = field.CapRows >= 6 && field.CapRows - (rows + 1 - field.RowsAbove) > field.CapRows - field.XRow ? 1 : 0;
            if ((letter == 'U' && field.Columns == 5) || (letter == '\u0418' && kind == 7)) {
                // Without a gap the mark closes the U to an O, and the breve looks like the stems of the Cyrillic i
                gap = 1;
            }
            if (gap == 0 && (letter == 'U' || letter == 'Y') && kind >= 4 && kind != 5 && (field.Columns <= 4 || field.Bold)) {
                gap = 1;
            }
            return Math.Max(0, rows + gap - field.RowsAbove);
        }

        // Selects the mark for the width of the letter
        private static string SelectMark(int kind, int width, int rows) {
            if (width <= 5) {
                return Marks[(rows == 1 ? 0 : 4) + Math.Max(width, 3) - 3, kind];
            }
            if (kind == 4 && width % 2 == 1) {
                // Wide letters need more room between the two dots
                return ".#...#.";
            }
            if (rows == 1) {
                return Marks[width % 2 == 0 ? 3 : 2, kind];
            }
            return Marks[width % 2 == 0 ? 5 : 6, kind];
        }

        // Marks of bold letters: the dots are as thick as the dot of the i; the other marks stay as they are
        private static string SelectBoldMark(int kind, int width, string mark) {
            bool low = mark.IndexOf('|') >= 0;
            if (kind == 4) {
                return width % 2 == 0 ? "##..##" : "##...##";
            }
            if (kind == 0) {
                return low ? "##..|.##." : ".##...";
            }
            if (kind == 1) {
                return low ? "..##|.##." : "...##.";
            }
            if (kind == 3 && !low) {
                return "###.##";
            }
            return mark;
        }

        // Removes the dot of the i and starts its body at the given row; returns the column of the stem
        private static int PrepareI(GlyphBitmap bitmap, FieldSpec field, int first) {
            bitmap.Fill(0, first - 1, 0, bitmap.Columns - 1, false);
            int stem = 0;
            int best = -1;
            for (int c = 0; c < bitmap.Columns; c++) {
                int count = 0;
                for (int r = 0; r < bitmap.Rows; r++) {
                    count += bitmap.Pixels[r, c] ? 1 : 0;
                }
                if (count > best) {
                    best = count;
                    stem = c;
                }
            }
            int last = Top + field.CapRows - 1;
            int arm = (field.CapRows >= 9 && field.Columns >= 5) || field.Columns >= 6 ? 2 : 1;
            bitmap.Fill(first, last, 0, bitmap.Columns - 1, false);
            bitmap.Fill(first, last, stem, field.Bold ? stem + 1 : stem, true);
            bitmap.Fill(first, first, Math.Max(0, stem - arm), stem, true);
            return stem;
        }

        // Moves a body down that starts too high: one of two equal rows goes
        private static void LowerBody(GlyphBitmap bitmap, int first, int last) {
            while (true) {
                bool high = false;
                for (int r = 0; r < first; r++) {
                    for (int c = 0; c < bitmap.Columns; c++) {
                        high = high || bitmap.Pixels[r, c];
                    }
                }
                if (!high) {
                    return;
                }
                int equal = -1;
                for (int r = first; r < last && equal < 0; r++) {
                    bool same = true;
                    for (int c = 0; c < bitmap.Columns; c++) {
                        same = same && bitmap.Pixels[r, c] == bitmap.Pixels[r + 1, c];
                    }
                    equal = same ? r : -1;
                }
                if (equal < 0) {
                    return;
                }
                for (int r = equal; r > 0; r--) {
                    for (int c = 0; c < bitmap.Columns; c++) {
                        bitmap.Pixels[r, c] = bitmap.Pixels[r - 1, c];
                    }
                }
                bitmap.Fill(0, 0, 0, bitmap.Columns - 1, false);
            }
        }

        // C or c with a cedilla below the baseline
        private static GlyphBitmap DrawCedilla(char letter, FieldSpec field) {
            GlyphBitmap bitmap = FormLayer.Render(letter, field);
            int top;
            int bottom;
            int left;
            int right;
            bitmap.FindBox(out top, out bottom, out left, out right);
            int middle = (left + right) / 2;
            bitmap.Pixels[Top + field.CapRows, middle] = true;
            if (field.DescenderRows >= 2 && field.CapRows >= 7) {
                bitmap.Pixels[Top + field.CapRows + 1, Math.Max(0, middle - 1)] = true;
            }
            return bitmap;
        }

        // Dot as wide as a stem; tall fields give it two rows
        private static void DrawDot(GlyphBitmap bitmap, int row, int column, int size) {
            bitmap.Fill(row - size + 1, row, column, column, true);
        }

        // Dot with a tail to the lower left
        private static void DrawComma(GlyphBitmap bitmap, int row, int column, int size) {
            DrawDot(bitmap, row, column, size);
            bitmap.Pixels[row + 1, Math.Max(column - 1, 0)] = true;
        }

        // Punctuation; returns null for a character that is not built here
        private static GlyphBitmap DrawPunctuation(char character, FieldSpec field) {
            int width = field.Columns;
            int height = field.CapRows;
            GlyphBitmap bitmap = new GlyphBitmap(height + 5, width + 1, Top);
            int centre = (width - 1) / 2;
            int last = Top + height - 1;
            int middle = Top + (height - 1) / 2;
            int size = height >= 9 ? 2 : 1;
            int arm = height < 9 ? 1 : 2;
            int bow = height < 9 || width < 5 ? 1 : 2;
            int near = Math.Max(0, centre - 1);
            int slim = width > 3 ? centre : 1;
            switch (character) {
                case '.':
                    DrawDot(bitmap, last, centre, size);
                    break;
                case ',':
                case '\u201a':
                    DrawComma(bitmap, last, centre, size);
                    break;
                case ':':
                case ';':
                    DrawDot(bitmap, height >= 9 ? Math.Max(Top + field.XRow + size, last - 5) : Top + field.XRow, centre, size);
                    if (character == ';') {
                        DrawComma(bitmap, last, centre, size);
                    } else {
                        DrawDot(bitmap, last, centre, size);
                    }
                    break;
                case '\u00b7':
                    DrawDot(bitmap, middle + size - 1, centre, size);
                    break;
                case '\u2022':
                    DrawBullet(bitmap, width, height, middle);
                    break;
                case '\u2026':
                    if (width == 3) {
                        Put(bitmap, "#.#", last, 0);
                    } else {
                        Put(bitmap, width >= 7 ? "#..#..#" : "#.#.#", last, Math.Max(0, (int)Math.Floor((width - (width >= 7 ? 7 : 5)) / 2.0)));
                    }
                    break;
                case '!':
                    bitmap.Fill(Top, last - 2, centre, centre, true);
                    bitmap.Pixels[last, centre] = true;
                    break;
                case '\u00a1':
                    bitmap.Pixels[Top, centre] = true;
                    bitmap.Fill(Top + 2, last, centre, centre, true);
                    break;
                case '|':
                case '\u00a6':
                    bitmap.Fill(Top, last + 1, centre, centre, true);
                    if (character == '\u00a6') {
                        bitmap.Pixels[Top + height / 2, centre] = false;
                        if (height % 2 == 0 && height >= 8) {
                            bitmap.Pixels[Top + height / 2 - 1, centre] = false;
                        }
                    }
                    break;
                case '[':
                case ']':
                    bitmap.Fill(Top, last, centre, centre, true);
                    bitmap.Fill(Top, Top, character == '[' ? centre : Math.Max(0, centre - arm), character == '[' ? centre + arm : centre, true);
                    bitmap.Fill(last, last, character == '[' ? centre : Math.Max(0, centre - arm), character == '[' ? centre + arm : centre, true);
                    break;
                case '(':
                case ')':
                    bitmap.Fill(Top + bow, last - bow, slim, slim, true);
                    for (int t = 0; t < bow; t++) {
                        int column = slim + (character == '(' ? bow - t : t - bow);
                        bitmap.Pixels[Top + t, column] = true;
                        bitmap.Pixels[last - t, column] = true;
                    }
                    break;
                case '{':
                case '}':
                    int side = character == '{' ? 1 : -1;
                    bitmap.Fill(Top, last, slim, slim, true);
                    bitmap.Pixels[Top, slim + side] = true;
                    bitmap.Pixels[last, slim + side] = true;
                    for (int r = middle; r <= Top + height / 2; r++) {
                        bitmap.Pixels[r, slim] = false;
                        bitmap.Pixels[r, slim - side] = true;
                    }
                    break;
                case '_':
                    bitmap.Fill(last + 1, last + 1, 0, width - 1, true);
                    break;
                case '-':
                case '\u00ad':
                case '\u2013':
                case '\u2014':
                    int length = character == '\u2013' ? width : character == '\u2014' ? width + 1 : Math.Max(2, (width + 2) / 2);
                    int dash = Math.Max(middle, Top + field.XRow);
                    int start = Math.Max(0, (int)Math.Floor((width - length) / 2.0));
                    bitmap.Fill(dash, dash, start, start + length - 1, true);
                    break;
                case '\u00af':
                    bitmap.Fill(Top, Top, 0, width - 1, true);
                    break;
                case '~':
                case '\u02dc':
                    DrawWave(bitmap, width, character == '~' ? middle : Top, character == '\u02dc');
                    break;
                case '^':
                case '\u02c6':
                    if (character == '\u02c6' && width >= 5) {
                        Put(bitmap, ".#.|#.#", Top, centre - 1);
                    } else {
                        Put(bitmap, width == 3 ? ".#.|#.#" : width == 4 ? ".##.|#..#" : "..#..|.#.#.|#...#", Top, width <= 5 ? 0 : centre - 2);
                    }
                    break;
                case '`':
                    Put(bitmap, "#.|.#", Top, width % 2 != 0 ? near : centre);
                    break;
                case '\u00b4':
                    Put(bitmap, ".#|#.", Top, centre);
                    break;
                case '\u00a8':
                    Put(bitmap, "#.#", Top, near);
                    break;
                case '\u00b0':
                    Put(bitmap, ".#.|#.#|.#.", Top, near);
                    break;
                case '\u00b8':
                    Put(bitmap, field.DescenderRows < 2 ? "##" : ".#|##", last + 1, near);
                    break;
                case '\'':
                    bitmap.Fill(Top, Top + (height < 8 ? 1 : 2), centre, centre, true);
                    break;
                case '"':
                    bitmap.Fill(Top, Top + (height < 8 ? 1 : 2), near, near, true);
                    bitmap.Fill(Top, Top + (height < 8 ? 1 : 2), near + 2, near + 2, true);
                    break;
                case '\u2018':
                case '\u2019':
                    Put(bitmap, character == '\u2018' ? ".#|#.|#." : ".#|.#|#.", Top, near);
                    break;
                case '\u201c':
                case '\u201d':
                case '\u201e':
                    int step = width < 6 ? 2 : 3;
                    int first = Math.Max(0, (int)Math.Floor((width - 2 - step) / 2.0));
                    string quote = character == '\u201c' ? ".#|#.|#." : ".#|.#|#.";
                    Put(bitmap, quote, character == '\u201e' ? last - 1 : Top, first);
                    Put(bitmap, quote, character == '\u201e' ? last - 1 : Top, first + step);
                    break;
                case '<':
                case '>':
                case '\u2039':
                case '\u203a':
                case '\u00ab':
                case '\u00bb':
                    DrawAngles(bitmap, character, field, middle);
                    break;
                default:
                    return null;
            }
            return bitmap;
        }

        // Bullet: a filled block, with cut corners in larger fields
        private static void DrawBullet(GlyphBitmap bitmap, int width, int height, int middle) {
            int columns = height < 9 || width < 5 ? 3 : 5;
            int rows = height < 7 ? 2 : height < 9 ? 3 : 4;
            int column = Math.Max(0, (int)Math.Floor((width - columns) / 2.0));
            int row = middle - (rows - 1) / 2;
            bitmap.Fill(row, row + rows - 1, column, Math.Min(column + columns - 1, bitmap.Columns - 1), true);
            if (columns == 5) {
                bitmap.Pixels[row, column] = false;
                bitmap.Pixels[row + rows - 1, column] = false;
                if (column + 4 < bitmap.Columns) {
                    bitmap.Pixels[row, column + 4] = false;
                    bitmap.Pixels[row + rows - 1, column + 4] = false;
                }
            }
        }

        // Tilde: two or three rows, as wide as the field allows
        private static void DrawWave(GlyphBitmap bitmap, int width, int row, bool accent) {
            string pattern;
            if (width == 3) {
                pattern = ".##|##.";
            } else if (width == 4) {
                pattern = ".#.#|#.#.";
            } else if (width == 5) {
                pattern = accent ? ".##.#|#.##." : ".#...|#.#.#|...#.";
            } else {
                int columns = width % 2 == 1 ? width : width - 1;
                int half = columns / 2;
                pattern = "." + new string('#', half - 1) + new string('.', columns - half - 1) + "#|#" + new string('.', half - 1) + new string('#', columns - half - 1) + ".";
            }
            Put(bitmap, pattern, row, 0);
        }

        // Less, greater and the angle quotes: arms at 45 degrees
        private static void DrawAngles(GlyphBitmap bitmap, char character, FieldSpec field, int middle) {
            bool sign = character == '<' || character == '>';
            bool opensLeft = character == '<' || character == '\u2039' || character == '\u00ab';
            int small = (field.CapRows - field.XRow - 1) / 2;
            int arm = Math.Min(Math.Min((field.CapRows - 1) / 2, field.Columns - 1), 4);
            if (!sign) {
                arm = Math.Max(1, Math.Min(arm - 1, Math.Min(small, 3)));
            }
            int row = sign ? middle : Top + field.XRow + small;
            int count = character == '\u00ab' || character == '\u00bb' ? 2 : 1;
            int start = Math.Max(0, (int)Math.Floor((field.Columns - (arm + 1 + (count - 1) * 2)) / 2.0));
            for (int m = 0; m < count; m++) {
                for (int t = -arm; t <= arm; t++) {
                    int column = start + m * 2 + (opensLeft ? Math.Abs(t) : arm - Math.Abs(t));
                    if (column <= field.Columns) {
                        bitmap.Pixels[row + t, column] = true;
                    }
                }
            }
        }
    }
}
