// Vector objects of an ASCII art picture: boxes, lines and texts that stay objects in the file and are turned into
// characters only when the picture is shown (AsciiArt.Render). Lines can be glued to the sides of boxes: a glued end
// follows its box when the box moves or changes size.
//
// Text form (after the cells, in the "::shapes" section of a picture, one object per line):
//   box id=1 at=2,1 size=14x5 style=round fg=9 bg=. text="Assembler"
//   line id=2 from=#1.r.2 to=#3.l.1 style=single fg=f heads=none,arrow
//   line id=4 from=20,9 to=34,12 style=double fg=. heads=dot,open route=hv text="calls"
//   text id=5 at=3,9 fg=e bg=. text="hello\nworld"
// Glued ends are "#<box id>.<side>.<offset>" (side t, r, b, l; offset counted from the box's top or left edge);
// free ends are "x,y". Styles: single, double, round, heavy, dashed, ascii, none (a box without a visible frame).
// A box's text is wrapped to its width ("align=left|center|right"); a box with style none is a text block that
// wraps. A box's title sits in its top edge ("title=") or, with "header=1", in a header row under a dividing line. Heads: none, arrow, open, dot, diamond.
// "font=bold+italic+underline+strike" gives the texts of a shape a text style (any of the four).
// Routes: auto (out of a glued side, at most two bends), hv (horizontal, then vertical), vh (vertical, then
// horizontal), zh (horizontal, vertical in the middle, horizontal), zv (vertical, horizontal, vertical), direct
// (straight, diagonal steps as ╱ ╲). A line's text sits in the middle of its longest piece.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>What a shape is.</summary>
    public enum ShapeKind {
        /// <summary>A rectangle with a frame and an optional label.</summary>
        Box,
        /// <summary>A connector line between two ends (free or attached to a box).</summary>
        Line,
        /// <summary>Free text without a frame.</summary>
        Text,
        /// <summary>A box divided into rows and columns.</summary>
        Table,
        /// <summary>A picture inside a box.</summary>
        Image
    }

    /// <summary>One end of a line: glued to a side of a box (Box &gt;= 0) or free at X, Y.</summary>
    public sealed class ArtEnd {
        /// <summary>id of the box the end is glued to, -1 when free</summary>
        public int Box = -1;
        /// <summary>0 top, 1 right, 2 bottom, 3 left</summary>
        public int Side;
        /// <summary>cell along the side, from its top or left edge</summary>
        public int Offset;
        /// <summary>position of a free end</summary>
        public int X;
        /// <summary>Row of a free end.</summary>
        public int Y;

        /// <summary>Copy of the end.</summary>
        public ArtEnd Clone() {
            ArtEnd e = new ArtEnd();
            e.Box = Box;
            e.Side = Side;
            e.Offset = Offset;
            e.X = X;
            e.Y = Y;
            return e;
        }
    }

    /// <summary>A box, line or text of a picture.</summary>
    public sealed class ArtShape {
        /// <summary>Number that identifies the shape in its picture (line ends refer to boxes by it).</summary>
        public int Id;
        /// <summary>What the shape is.</summary>
        public ShapeKind Kind;
        /// <summary>box and text: top left cell</summary>
        public int X;
        /// <summary>Top row of a box or text.</summary>
        public int Y;
        /// <summary>box: size including the frame</summary>
        public int W = 1;
        /// <summary>Box height including the frame.</summary>
        public int H = 1;
        /// <summary>index into ArtShapes.StyleNames</summary>
        public int Style;
        /// <summary>colors (-1: page color); a box with Bg &gt;= 0 is filled</summary>
        public int Fg = -1;
        /// <summary>Background color (-1: page color); a box with Bg &gt;= 0 is filled.</summary>
        public int Bg = -1;
        /// <summary>box label (centered) or the text of a text shape; '\n' separates rows</summary>
        public string Text = "";
        /// <summary>box: title in the top edge, or in a header row</summary>
        public string Title = "";
        /// <summary>box: the title gets a row of its own under a dividing line</summary>
        public bool Header;
        /// <summary>box and text: rows left, centered or right; index into AlignNames</summary>
        public int Align = 1;
        /// <summary>text style bits of the shape's texts (Screen.StyleBold ...)</summary>
        public int Font;
        /// <summary>box: text at the top, middle or bottom (VAlignNames); -1: top when left, else middle</summary>
        public int VAlign = -1;
        /// <summary>Start of a line.</summary>
        public ArtEnd From = new ArtEnd();
        /// <summary>End of a line.</summary>
        public ArtEnd To = new ArtEnd();
        /// <summary>index into ArtShapes.HeadNames</summary>
        public int StartHead;
        /// <summary>Arrow head at the end of a line: index into ArtShapes.HeadNames.</summary>
        public int EndHead;
        /// <summary>index into ArtShapes.RouteNames</summary>
        public int Route;
        /// <summary>line: corners set by hand (x, y), in order</summary>
        public List<int[]> Via = new List<int[]>();
        /// <summary>shapes with the same group number (&gt; 0) move together</summary>
        public int Group;
        /// <summary>box: moving it moves the shapes lying inside it</summary>
        public bool Container;
        /// <summary>table: rules between all rows</summary>
        public bool Grid;
        /// <summary>table: width of each column's text (a blank on each side and the rules come on top)</summary>
        public List<int> Cols = new List<int>();
        /// <summary>table: number of rows</summary>
        public int Rows = 1;
        /// <summary>table: cell texts row by row</summary>
        public List<string> Cells = new List<string>();
        /// <summary>image: the cells (blank cells without background are transparent)</summary>
        public AsciiArt Pic;

        /// <summary>Copy of the shape.</summary>
        public ArtShape Clone() {
            ArtShape s = (ArtShape)MemberwiseClone();
            s.From = From.Clone();
            s.To = To.Clone();
            s.Via = new List<int[]>();
            for (int i = 0; i < Via.Count; i++) {
                s.Via.Add(new int[] { Via[i][0], Via[i][1] });
            }
            s.Cols = new List<int>(Cols);
            s.Cells = new List<string>(Cells);
            if (Pic != null) {
                s.Pic = Pic.Clone();
            }
            return s;
        }
    }

    /// <summary>Geometry, drawing and text form of shapes.</summary>
    public static class ArtShapes {
        /// <summary>Names of the frame and line styles, in the order of ArtShape.Style.</summary>
        public static readonly string[] StyleNames = { "single", "double", "round", "heavy", "dashed", "ascii", "none" };
        /// <summary>Names of the line heads, in the order of ArtShape.StartHead and EndHead.</summary>
        public static readonly string[] HeadNames = { "none", "arrow", "open", "dot", "diamond" };
        /// <summary>Names of the line routes, in the order of ArtShape.Route.</summary>
        public static readonly string[] RouteNames = { "auto", "hv", "vh", "zh", "zv", "direct" };
        /// <summary>Letters of the box sides (top, right, bottom, left) in the text form of a line end.</summary>
        public const string SideNames = "trbl";
        /// <summary>box drawing characters by direction bits (1 up, 2 right, 4 down, 8 left), one row per style</summary>
        static readonly string[] Sets = {
            " │─└││┌├─┘─┴┐┤┬┼",
            " ║═╚║║╔╠═╝═╩╗╣╦╬",
            " │─╰││╭├─╯─┴╮┤┬┼",
            " ┃━┗┃┃┏┣━┛━┻┓┫┳╋",
            " ╎╌└╎╎┌├╌┘╌┴┐┤┬┼",
            " |-+||++-+-+++++",
            "                "
        };
        const int AsciiStyle = 5;
        /// <summary>The style without a frame ("none").</summary>
        public const int NoFrame = 6;
        /// <summary>Names of the horizontal text alignments, in the order of ArtShape.Align.</summary>
        public static readonly string[] AlignNames = { "left", "center", "right" };
        /// <summary>Names of the vertical text alignments, in the order of ArtShape.VAlign.</summary>
        public static readonly string[] VAlignNames = { "top", "middle", "bottom" };
        /// <summary>bit 0, 1, 2, 3 of ArtShape.Font</summary>
        public static readonly string[] FontNames = { "bold", "italic", "underline", "strike" };

        /// <summary>Box drawing character of a style for direction bits.</summary>
        public static char LineChar(int style, int bits) {
            string set = Sets[Math.Max(0, Math.Min(Sets.Length - 1, style))];
            return set[bits & 15];
        }

        /// <summary>Direction bits of a box drawing character in any style (-1: no line character).</summary>
        public static int BitsOf(char c) {
            if (c == ' ') {
                return 0;
            }
            for (int s = 0; s < AsciiStyle; s++) {
                int i = Sets[s].IndexOf(c);
                if (i > 0) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The shape with an id, or null.</summary>
        public static ArtShape Find(List<ArtShape> shapes, int id) {
            for (int i = 0; i < shapes.Count; i++) {
                if (shapes[i].Id == id) {
                    return shapes[i];
                }
            }
            return null;
        }

        /// <summary>A free id for a new shape.</summary>
        public static int NewId(List<ArtShape> shapes) {
            int id = 1;
            for (int i = 0; i < shapes.Count; i++) {
                id = Math.Max(id, shapes[i].Id + 1);
            }
            return id;
        }

        /// <summary>True for shapes that are rectangles lines can glue to (boxes, tables, images).</summary>
        public static bool IsRect(ShapeKind k) {
            return k == ShapeKind.Box || k == ShapeKind.Table || k == ShapeKind.Image;
        }

        /// <summary>Text of a table cell ("" outside the table).</summary>
        public static string Cell(ArtShape t, int row, int col) {
            int i = row * t.Cols.Count + col;
            return col >= 0 && col < t.Cols.Count && row >= 0 && i < t.Cells.Count ? t.Cells[i] : "";
        }

        /// <summary>Sets the text of a table cell (the cell list grows as needed).</summary>
        public static void SetCell(ArtShape t, int row, int col, string text) {
            int i = row * t.Cols.Count + col;
            while (t.Cells.Count <= i) {
                t.Cells.Add("");
            }
            t.Cells[i] = text;
        }

        /// <summary>Inserts a column before index col (width w), keeping the cell texts in their columns.</summary>
        public static void InsertColumn(ArtShape t, int col, int w) {
            List<string> cells = new List<string>();
            int n = t.Cols.Count;
            for (int r = 0; r < t.Rows; r++) {
                for (int c = 0; c <= n; c++) {
                    cells.Add(c == col ? "" : Cell(t, r, c < col ? c : c - 1));
                }
            }
            t.Cols.Insert(col, w);
            t.Cells = cells;
            Fit(t);
        }

        /// <summary>Removes a column (a table keeps at least one).</summary>
        public static void RemoveColumn(ArtShape t, int col) {
            if (t.Cols.Count <= 1 || col < 0 || col >= t.Cols.Count) {
                return;
            }
            List<string> cells = new List<string>();
            for (int r = 0; r < t.Rows; r++) {
                for (int c = 0; c < t.Cols.Count; c++) {
                    if (c != col) {
                        cells.Add(Cell(t, r, c));
                    }
                }
            }
            t.Cols.RemoveAt(col);
            t.Cells = cells;
            Fit(t);
        }

        /// <summary>Inserts an empty row before index row.</summary>
        public static void InsertRow(ArtShape t, int row) {
            int n = t.Cols.Count;
            while (t.Cells.Count < t.Rows * n) {
                t.Cells.Add("");
            }
            for (int c = 0; c < n; c++) {
                t.Cells.Insert(Math.Min(t.Cells.Count, row * n), "");
            }
            t.Rows++;
            Fit(t);
        }

        /// <summary>Removes a row (a table keeps at least one).</summary>
        public static void RemoveRow(ArtShape t, int row) {
            int n = t.Cols.Count;
            if (t.Rows <= 1 || row < 0 || row >= t.Rows) {
                return;
            }
            for (int c = 0; c < n; c++) {
                if (row * n < t.Cells.Count) {
                    t.Cells.RemoveAt(row * n);
                }
            }
            t.Rows--;
            Fit(t);
        }

        /// <summary>
        /// Size of a table from its columns and rows: a rule between columns, rows separated by rules when the
        /// table has a header (after the first row) or a grid.
        /// </summary>
        public static void Fit(ArtShape t) {
            if (t.Kind != ShapeKind.Table) {
                return;
            }
            if (t.Cols.Count == 0) {
                t.Cols.Add(10);
            }
            t.Rows = Math.Max(1, t.Rows);
            int w = 1;
            for (int i = 0; i < t.Cols.Count; i++) {
                w += Math.Max(1, t.Cols[i]) + 3;
            }
            t.W = w;
            t.H = 2 + t.Rows + RuleCount(t);
        }

        /// <summary>Number of horizontal rules inside a table.</summary>
        static int RuleCount(ArtShape t) {
            if (t.Grid) {
                return Math.Max(0, t.Rows - 1);
            }
            return t.Header && t.Rows > 1 ? 1 : 0;
        }

        /// <summary>Screen row (relative to the table's top) of a table row.</summary>
        public static int RowY(ArtShape t, int row) {
            if (t.Grid) {
                return 1 + 2 * row;
            }
            return 1 + row + (t.Header && row > 0 ? 1 : 0);
        }

        /// <summary>
        /// Column (relative to the table's left) where a table column's cells begin (a blank on each side of the
        /// text belongs to the cell).
        /// </summary>
        public static int ColX(ArtShape t, int col) {
            int x = 1;
            for (int i = 0; i < col && i < t.Cols.Count; i++) {
                x += Math.Max(1, t.Cols[i]) + 3;
            }
            return x;
        }

        /// <summary>The table cell at a cell of the picture: row and column, or false on a rule or outside.</summary>
        public static bool CellAt(ArtShape t, int x, int y, out int row, out int col) {
            row = -1;
            col = -1;
            for (int r = 0; r < t.Rows; r++) {
                if (t.Y + RowY(t, r) == y) {
                    row = r;
                }
            }
            for (int c = 0; c < t.Cols.Count; c++) {
                int x0 = t.X + ColX(t, c);
                if (x >= x0 && x < x0 + Math.Max(1, t.Cols[c]) + 2) {
                    col = c;
                }
            }
            return row >= 0 && col >= 0;
        }

        /// <summary>Cell of a line end: on the side of its box when glued (the box still existing), else the free position.</summary>
        public static void EndCell(List<ArtShape> shapes, ArtEnd e, out int x, out int y) {
            ArtShape b = e.Box >= 0 ? Find(shapes, e.Box) : null;
            if (b == null || !IsRect(b.Kind)) {
                x = e.X;
                y = e.Y;
                return;
            }
            int ox = Math.Max(1, Math.Min(b.W - 2, e.Offset));
            int oy = Math.Max(1, Math.Min(b.H - 2, e.Offset));
            if (b.W < 3) {
                ox = 0;
            }
            if (b.H < 3) {
                oy = 0;
            }
            switch (e.Side) {
                case 0: x = b.X + ox; y = b.Y; break;
                case 1: x = b.X + b.W - 1; y = b.Y + oy; break;
                case 2: x = b.X + ox; y = b.Y + b.H - 1; break;
                default: x = b.X; y = b.Y + oy; break;
            }
        }

        /// <summary>True when the end is glued to a box that exists.</summary>
        public static bool Glued(List<ArtShape> shapes, ArtEnd e) {
            ArtShape b = e.Box >= 0 ? Find(shapes, e.Box) : null;
            return b != null && IsRect(b.Kind);
        }

        /// <summary>Direction a glued end leaves its box (dx, dy), outward from the side.</summary>
        static void Outward(int side, out int dx, out int dy) {
            dx = side == 1 ? 1 : side == 3 ? -1 : 0;
            dy = side == 2 ? 1 : side == 0 ? -1 : 0;
        }

        /// <summary>
        /// The corner points of a line from its start to its end: it leaves a glued end straight out of the box and
        /// bends at right angles (at most twice). A glued end stops at the box, in the cell next to its frame.
        /// </summary>
        public static List<int[]> Route(List<ArtShape> shapes, ArtShape l) {
            int x0;
            int y0;
            int x1;
            int y1;
            EndCell(shapes, l.From, out x0, out y0);
            EndCell(shapes, l.To, out x1, out y1);
            bool g0 = Glued(shapes, l.From);
            bool g1 = Glued(shapes, l.To);
            int dx;
            int dy;
            if (g0) {
                Outward(l.From.Side, out dx, out dy);
                x0 += dx;
                y0 += dy;
            }
            if (g1) {
                Outward(l.To.Side, out dx, out dy);
                x1 += dx;
                y1 += dy;
            }
            bool h0 = g0 ? l.From.Side == 1 || l.From.Side == 3 : Math.Abs(x1 - x0) >= Math.Abs(y1 - y0);
            bool h1 = g1 ? l.To.Side == 1 || l.To.Side == 3 : h0;
            switch (l.Route) {
                case 1: h0 = true; h1 = false; break;
                case 2: h0 = false; h1 = true; break;
                case 3: h0 = true; h1 = true; break;
                case 4: h0 = false; h1 = false; break;
            }
            // a glued end always leaves its box straight out of the side
            if (g0) {
                h0 = l.From.Side == 1 || l.From.Side == 3;
            }
            if (g1) {
                h1 = l.To.Side == 1 || l.To.Side == 3;
            }
            List<int[]> p = new List<int[]>();
            p.Add(new int[] { x0, y0 });
            if (l.Via.Count > 0) {
                // corners set by hand: each piece bends once; the first leaves a glued side straight, the last
                // enters one straight
                List<int[]> pts = new List<int[]>();
                pts.Add(new int[] { x0, y0 });
                for (int i = 0; i < l.Via.Count; i++) {
                    pts.Add(l.Via[i]);
                }
                pts.Add(new int[] { x1, y1 });
                for (int i = 0; i + 1 < pts.Count; i++) {
                    int[] a = pts[i];
                    int[] b = pts[i + 1];
                    if (l.Route != 5 && a[0] != b[0] && a[1] != b[1]) {
                        bool hFirst = i == 0 ? h0 : i == pts.Count - 2 ? !h1 : true;
                        p.Add(hFirst ? new int[] { b[0], a[1] } : new int[] { a[0], b[1] });
                    }
                    p.Add(new int[] { b[0], b[1] });
                }
                return p;
            }
            if (x0 == x1 || y0 == y1 || l.Route == 5) {
                // straight
            } else if (h0 && h1) {
                int mx = (x0 + x1) / 2;
                p.Add(new int[] { mx, y0 });
                p.Add(new int[] { mx, y1 });
            } else if (!h0 && !h1) {
                int my = (y0 + y1) / 2;
                p.Add(new int[] { x0, my });
                p.Add(new int[] { x1, my });
            } else if (h0) {
                p.Add(new int[] { x1, y0 });
            } else {
                p.Add(new int[] { x0, y1 });
            }
            p.Add(new int[] { x1, y1 });
            return p;
        }

        /// <summary>Head character for an arrival direction (dx, dy: the direction the line moves into its end).</summary>
        static char HeadChar(int head, int dx, int dy, bool ascii) {
            if (head == 3) {
                return ascii ? 'o' : '●';
            }
            if (head == 4) {
                return ascii ? '*' : '◆';
            }
            bool open = head == 2;
            if (dx > 0) {
                return ascii ? '>' : open ? '▷' : '►';
            }
            if (dx < 0) {
                return ascii ? '<' : open ? '◁' : '◄';
            }
            if (dy < 0) {
                return ascii ? '^' : open ? '△' : '▲';
            }
            return ascii ? 'v' : open ? '▽' : '▼';
        }

        /// <summary>Smallest rectangle (as x0, y0, x1, y1 exclusive) that holds every shape; all zero without shapes.</summary>
        public static void Extent(List<ArtShape> shapes, out int w, out int h) {
            w = 0;
            h = 0;
            for (int i = 0; i < shapes.Count; i++) {
                ArtShape s = shapes[i];
                if (s.Kind == ShapeKind.Line) {
                    List<int[]> p = Route(shapes, s);
                    for (int k = 0; k < p.Count; k++) {
                        w = Math.Max(w, p[k][0] + 1);
                        h = Math.Max(h, p[k][1] + 1);
                    }
                } else if (IsRect(s.Kind)) {
                    w = Math.Max(w, s.X + s.W);
                    h = Math.Max(h, s.Y + s.H);
                } else {
                    string[] rows = s.Text.Split('\n');
                    for (int k = 0; k < rows.Length; k++) {
                        w = Math.Max(w, s.X + rows[k].Length);
                    }
                    h = Math.Max(h, s.Y + rows.Length);
                }
            }
        }

        /// <summary>
        /// Draws the shapes onto a picture (which must already be large enough) in their order (z-order: later
        /// shapes lie on top). Lines collect direction bits so that crossings and ends glued to a frame join; a box,
        /// text or head covers the bits below it.
        /// </summary>
        public static void Draw(AsciiArt a, List<ArtShape> shapes) {
            int[] bits = new int[a.W * a.H];
            int[] style = new int[a.W * a.H];
            int[] color = new int[a.W * a.H];
            for (int i = 0; i < bits.Length; i++) {
                bits[i] = -1;
            }
            for (int i = 0; i < shapes.Count; i++) {
                ArtShape s = shapes[i];
                if (s.Kind == ShapeKind.Box) {
                    DrawBox(a, bits, style, color, s);
                } else if (s.Kind == ShapeKind.Table) {
                    DrawTable(a, bits, style, color, s);
                } else if (s.Kind == ShapeKind.Image) {
                    DrawImage(a, bits, s);
                } else if (s.Kind == ShapeKind.Line) {
                    DrawLine(a, bits, style, color, shapes, s);
                } else {
                    // a text block: its rows are aligned within the width of the longest row
                    string[] rows = s.Text.Split('\n');
                    int bw = 0;
                    for (int k = 0; k < rows.Length; k++) {
                        bw = Math.Max(bw, rows[k].Length);
                    }
                    for (int k = 0; k < rows.Length; k++) {
                        int free = bw - rows[k].Length;
                        int ax = s.Align == 2 ? free : s.Align == 1 ? free / 2 : 0;
                        PutText(a, bits, s.X + ax, s.Y + k, rows[k], s.Fg, s.Bg, s.Font);
                    }
                }
            }
            for (int i = 0; i < bits.Length; i++) {
                if (bits[i] >= 0) {
                    a.Set(i % a.W, i / a.W, LineChar(style[i], bits[i] == 0 ? 10 : bits[i]), color[i], a.Bg(i % a.W, i / a.W));
                }
            }
        }

        /// <summary>One box: covers what lies below, its frame (joining lines already there are covered), title and text.</summary>
        static void DrawBox(AsciiArt a, int[] bits, int[] style, int[] color, ArtShape s) {
            for (int y = s.Y; y < s.Y + s.H; y++) {
                for (int x = s.X; x < s.X + s.W; x++) {
                    if (a.Inside(x, y)) {
                        bits[y * a.W + x] = -1;
                        a.Set(x, y, ' ', s.Fg, s.Bg);
                    }
                }
            }
            int x1 = s.X + s.W - 1;
            int y1 = s.Y + s.H - 1;
            for (int x = s.X; x <= x1 && s.Style != NoFrame; x++) {
                bool corner = (x == s.X || x == x1) && s.H > 1;
                Mark(a, bits, style, color, x, s.Y, (x > s.X ? 8 : 0) | (x < x1 ? 2 : 0) | (corner ? 4 : 0), s);
                Mark(a, bits, style, color, x, y1, (x > s.X ? 8 : 0) | (x < x1 ? 2 : 0) | (corner ? 1 : 0), s);
            }
            for (int y = s.Y + 1; y < y1 && s.Style != NoFrame; y++) {
                Mark(a, bits, style, color, s.X, y, 5, s);
                Mark(a, bits, style, color, x1, y, 5, s);
            }
            bool header = s.Header && s.Title.Length > 0 && s.H > 4;
            if (header) {
                for (int x = s.X; x <= x1; x++) {
                    Mark(a, bits, style, color, x, s.Y + 2, (x > s.X ? 8 : 0) | (x < x1 ? 2 : 0), s);
                }
            }
            if (s.Title.Length > 0) {
                string t = header ? s.Title : " " + s.Title + " ";
                if (t.Length > s.W - 2) {
                    t = t.Substring(0, Math.Max(0, s.W - 2));
                }
                int tx = header ? s.X + 1 + Math.Max(0, (s.W - 2 - t.Length) / 2) : s.X + 2;
                if (!header && tx + t.Length > s.X + s.W - 1) {
                    tx = s.X + 1;
                }
                PutText(a, bits, tx, header ? s.Y + 1 : s.Y, t, s.Fg, s.Bg, s.Font);
            }
            if (s.Text.Length > 0) {
                int pad = s.Style == NoFrame ? 0 : 1;
                int skip = header ? 2 : 0;
                int iw = Math.Max(1, s.W - 2 * pad);
                List<string> rows = Wrap(s.Text, iw);
                int inner = Math.Max(0, s.H - 2 * pad - skip);
                int va = s.VAlign >= 0 ? s.VAlign : (s.Align == 0 ? 0 : 1);
                int spare = Math.Max(0, inner - rows.Count);
                int top = s.Y + pad + skip + (va == 0 ? 0 : va == 2 ? spare : spare / 2);
                for (int k = 0; k < rows.Count && k < inner; k++) {
                    string t = rows[k];
                    int free = iw - t.Length;
                    int x = s.X + pad + (s.Align == 0 ? 0 : s.Align == 2 ? free : free / 2);
                    PutText(a, bits, x, top + k, t, s.Fg, s.Bg, s.Font);
                }
            }
        }

        /// <summary>One table: a box with rules between the columns (and rows) and the cell texts.</summary>
        static void DrawTable(AsciiArt a, int[] bits, int[] style, int[] color, ArtShape s) {
            Fit(s);
            ArtShape frame = s.Clone();
            frame.Kind = ShapeKind.Box;
            frame.Text = "";
            frame.Title = "";
            frame.Header = false;
            DrawBox(a, bits, style, color, frame);
            int x1 = s.X + s.W - 1;
            int y1 = s.Y + s.H - 1;
            for (int c = 1; c < s.Cols.Count; c++) {
                int x = s.X + ColX(s, c) - 1;
                Mark(a, bits, style, color, x, s.Y, 4, s);
                for (int y = s.Y + 1; y < y1; y++) {
                    Mark(a, bits, style, color, x, y, 5, s);
                }
                Mark(a, bits, style, color, x, y1, 1, s);
            }
            for (int r = 1; r < s.Rows; r++) {
                int y = s.Y + RowY(s, r) - 1;
                if (y == s.Y + RowY(s, r - 1)) {
                    continue;       // no rule between these rows
                }
                Mark(a, bits, style, color, s.X, y, 2, s);
                for (int x = s.X + 1; x < x1; x++) {
                    Mark(a, bits, style, color, x, y, 10, s);
                }
                Mark(a, bits, style, color, x1, y, 8, s);
            }
            if (s.Title.Length > 0) {
                string tt = " " + s.Title + " ";
                if (tt.Length > s.W - 2) {
                    tt = tt.Substring(0, Math.Max(0, s.W - 2));
                }
                PutText(a, bits, s.X + Math.Min(2, Math.Max(1, s.W - 1 - tt.Length)), s.Y, tt, s.Fg, s.Bg, s.Font);
            }
            for (int r = 0; r < s.Rows; r++) {
                for (int c = 0; c < s.Cols.Count; c++) {
                    string t = Cell(s, r, c);
                    int cw = Math.Max(1, s.Cols[c]);
                    if (t.Length > cw) {
                        t = t.Substring(0, cw);
                    }
                    PutText(a, bits, s.X + ColX(s, c) + 1, s.Y + RowY(s, r), t, s.Fg, s.Bg, s.Font);
                }
            }
        }

        /// <summary>One image: its cells; blank cells without a background let what lies below show through.</summary>
        static void DrawImage(AsciiArt a, int[] bits, ArtShape s) {
            if (s.Pic == null) {
                return;
            }
            for (int y = 0; y < s.Pic.H; y++) {
                for (int x = 0; x < s.Pic.W; x++) {
                    char c = s.Pic.Char(x, y);
                    int bg = s.Pic.Bg(x, y);
                    if (c == ' ' && bg < 0) {
                        continue;
                    }
                    int px = s.X + x;
                    int py = s.Y + y;
                    if (a.Inside(px, py)) {
                        bits[py * a.W + px] = -1;
                        a.Set(px, py, c, s.Pic.Fg(x, y), bg >= 0 ? bg : a.Bg(px, py));
                    }
                }
            }
        }

        /// <summary>One line: its cells (box drawing bits, or ╱ ╲ for a direct line), heads and text.</summary>
        static void DrawLine(AsciiArt a, int[] bits, int[] style, int[] color, List<ArtShape> shapes, ArtShape s) {
            List<int[]> p = Route(shapes, s);
            bool ascii = s.Style == AsciiStyle;
            if (s.Route == 5) {
                DrawDirect(a, bits, shapes, s);
                p = DirectCells(p[0][0], p[0][1], p[p.Count - 1][0], p[p.Count - 1][1]);
            } else {
                for (int k = 0; k + 1 < p.Count; k++) {
                    int x = p[k][0];
                    int y = p[k][1];
                    int tx = p[k + 1][0];
                    int ty = p[k + 1][1];
                    int dx = Math.Sign(tx - x);
                    int dy = Math.Sign(ty - y);
                    int fwd = dx > 0 ? 2 : dx < 0 ? 8 : dy > 0 ? 4 : 1;
                    int back = dx > 0 ? 8 : dx < 0 ? 2 : dy > 0 ? 1 : 4;
                    while (x != tx || y != ty) {
                        Mark(a, bits, style, color, x, y, fwd, s);
                        x += dx;
                        y += dy;
                        Mark(a, bits, style, color, x, y, back, s);
                    }
                }
                if (p.Count == 2 && p[0][0] == p[1][0] && p[0][1] == p[1][1]) {
                    Mark(a, bits, style, color, p[0][0], p[0][1], 0, s);
                }
            }
            if (p.Count < 2) {
                p.Add(new int[] { p[0][0] + 1, p[0][1] });
            }
            if (s.EndHead != 0) {
                int[] e = p[p.Count - 1];
                int[] b = p[p.Count - 2];
                int dx = Math.Sign(e[0] - b[0]);
                int dy = Math.Sign(e[1] - b[1]);
                if (dx == 0 && dy == 0) {
                    dx = 1;
                }
                PutHead(a, bits, e[0], e[1], HeadChar(s.EndHead, dx, dy, ascii), s.Fg);
            }
            if (s.StartHead != 0) {
                int[] e = p[0];
                int[] b = p[1];
                int dx = Math.Sign(e[0] - b[0]);
                int dy = Math.Sign(e[1] - b[1]);
                if (dx == 0 && dy == 0) {
                    dx = -1;
                }
                PutHead(a, bits, e[0], e[1], HeadChar(s.StartHead, dx, dy, ascii), s.Fg);
            }
            if (s.Text.Length > 0) {
                DrawLineLabel(a, bits, shapes, s);
            }
        }

        /// <summary>Every cell a line passes through, from its start to its end.</summary>
        public static List<int[]> LineCells(List<ArtShape> shapes, ArtShape l) {
            List<int[]> p = Route(shapes, l);
            if (l.Route == 5) {
                return DirectCells(p[0][0], p[0][1], p[p.Count - 1][0], p[p.Count - 1][1]);
            }
            List<int[]> cells = new List<int[]>();
            cells.Add(new int[] { p[0][0], p[0][1] });
            for (int k = 0; k + 1 < p.Count; k++) {
                int x = p[k][0];
                int y = p[k][1];
                int dx = Math.Sign(p[k + 1][0] - x);
                int dy = Math.Sign(p[k + 1][1] - y);
                while (x != p[k + 1][0] || y != p[k + 1][1]) {
                    x += dx;
                    y += dy;
                    cells.Add(new int[] { x, y });
                }
            }
            return cells;
        }

        /// <summary>
        /// Attach points of a box as side (0 top, 1 right, 2 bottom, 3 left) and offset along it: the middle of each
        /// side, on long sides also the quarters.
        /// </summary>
        public static List<int[]> AttachPoints(ArtShape b) {
            List<int[]> p = new List<int[]>();
            for (int side = 0; side < 4; side++) {
                int len = side == 0 || side == 2 ? b.W : b.H;
                if (len < 3) {
                    p.Add(new int[] { side, 0 });
                    continue;
                }
                p.Add(new int[] { side, len / 2 });
                if (len >= 12) {
                    p.Add(new int[] { side, len / 4 });
                    p.Add(new int[] { side, len - 1 - len / 4 });
                }
            }
            return p;
        }

        /// <summary>Frame cell of an attach point.</summary>
        public static void AttachCell(ArtShape b, int side, int offset, out int x, out int y) {
            switch (side) {
                case 0: x = b.X + offset; y = b.Y; break;
                case 1: x = b.X + b.W - 1; y = b.Y + offset; break;
                case 2: x = b.X + offset; y = b.Y + b.H - 1; break;
                default: x = b.X; y = b.Y + offset; break;
            }
        }

        /// <summary>
        /// Glues a line end to the nearest attach point of the topmost box under or next to a cell (other than the
        /// shape skip); without a box the end is free at the cell. True when it was glued.
        /// </summary>
        public static bool Snap(List<ArtShape> shapes, int x, int y, int skip, ArtEnd e) {
            for (int i = shapes.Count - 1; i >= 0; i--) {
                ArtShape b = shapes[i];
                if (!IsRect(b.Kind) || b.Id == skip) {
                    continue;
                }
                if (x < b.X - 1 || x > b.X + b.W || y < b.Y - 1 || y > b.Y + b.H) {
                    continue;
                }
                List<int[]> pts = AttachPoints(b);
                int best = int.MaxValue;
                for (int k = 0; k < pts.Count; k++) {
                    int ax;
                    int ay;
                    AttachCell(b, pts[k][0], pts[k][1], out ax, out ay);
                    int d = Math.Abs(ax - x) + Math.Abs(ay - y);
                    if (d < best) {
                        best = d;
                        e.Side = pts[k][0];
                        e.Offset = pts[k][1];
                    }
                }
                e.Box = b.Id;
                return true;
            }
            e.Box = -1;
            e.X = x;
            e.Y = y;
            return false;
        }

        /// <summary>The topmost shape at a cell (texts and lines before boxes), or null.</summary>
        public static ArtShape HitTest(List<ArtShape> shapes, int x, int y) {
            for (int pass = 0; pass < 3; pass++) {
                for (int i = shapes.Count - 1; i >= 0; i--) {
                    ArtShape s = shapes[i];
                    if (pass == 0 && s.Kind == ShapeKind.Text) {
                        // the whole block of the text counts (its rows may be aligned within it)
                        string[] rows = s.Text.Split('\n');
                        int bw = 1;
                        for (int r = 0; r < rows.Length; r++) {
                            bw = Math.Max(bw, rows[r].Length);
                        }
                        int k = y - s.Y;
                        if (k >= 0 && k < rows.Length && x >= s.X && x < s.X + bw) {
                            return s;
                        }
                    } else if (pass == 1 && s.Kind == ShapeKind.Line) {
                        List<int[]> c = LineCells(shapes, s);
                        for (int j = 0; j < c.Count; j++) {
                            if (c[j][0] == x && c[j][1] == y) {
                                return s;
                            }
                        }
                    } else if (pass == 2 && IsRect(s.Kind) && x >= s.X && x < s.X + s.W && y >= s.Y && y < s.Y + s.H) {
                        return s;
                    }
                }
            }
            return null;
        }

        /// <summary>Frees the ends glued to a box (they stay where they are); used before the box is deleted.</summary>
        public static void Unglue(List<ArtShape> shapes, int boxId) {
            for (int i = 0; i < shapes.Count; i++) {
                ArtShape l = shapes[i];
                if (l.Kind != ShapeKind.Line) {
                    continue;
                }
                ArtEnd[] ends = new ArtEnd[] { l.From, l.To };
                for (int k = 0; k < 2; k++) {
                    if (ends[k].Box == boxId) {
                        int x;
                        int y;
                        EndCell(shapes, ends[k], out x, out y);
                        ends[k].Box = -1;
                        ends[k].X = x;
                        ends[k].Y = y;
                    }
                }
            }
        }

        /// <summary>Breaks a text into rows of at most width characters at blanks ('\n' always breaks); longer words are cut.</summary>
        public static List<string> Wrap(string text, int width) {
            List<string> rows = new List<string>();
            string[] paras = text.Split('\n');
            for (int p = 0; p < paras.Length; p++) {
                string rest = paras[p];
                if (rest.Length == 0) {
                    rows.Add("");
                    continue;
                }
                while (rest.Length > width) {
                    int cut = rest.LastIndexOf(' ', width);
                    if (cut <= 0) {
                        rows.Add(rest.Substring(0, width));
                        rest = rest.Substring(width);
                    } else {
                        rows.Add(rest.Substring(0, cut));
                        rest = rest.Substring(cut + 1);
                    }
                }
                rows.Add(rest);
            }
            return rows;
        }

        /// <summary>The cells of a straight line from (x0, y0) to (x1, y1) (Bresenham).</summary>
        public static List<int[]> DirectCells(int x0, int y0, int x1, int y1) {
            List<int[]> list = new List<int[]>();
            int dx = Math.Abs(x1 - x0);
            int dy = -Math.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            int x = x0;
            int y = y0;
            while (true) {
                list.Add(new int[] { x, y });
                if (x == x1 && y == y1) {
                    break;
                }
                int e2 = 2 * err;
                if (e2 >= dy) {
                    err += dy;
                    x += sx;
                }
                if (e2 <= dx) {
                    err += dx;
                    y += sy;
                }
            }
            return list;
        }

        /// <summary>Draws a direct line: ─ and │ for straight steps, ╱ and ╲ for diagonal ones.</summary>
        static void DrawDirect(AsciiArt a, int[] bits, List<ArtShape> shapes, ArtShape s) {
            List<int[]> r = Route(shapes, s);
            List<int[]> p = DirectCells(r[0][0], r[0][1], r[r.Count - 1][0], r[r.Count - 1][1]);
            bool ascii = s.Style == AsciiStyle;
            for (int k = 0; k < p.Count; k++) {
                int[] prev = p[Math.Max(0, k - 1)];
                int[] next = p[Math.Min(p.Count - 1, k + 1)];
                int dx = Math.Sign(next[0] - prev[0]);
                int dy = Math.Sign(next[1] - prev[1]);
                char c;
                if (dx != 0 && dy != 0) {
                    c = dx * dy < 0 ? (ascii ? '/' : '╱') : (ascii ? '\\' : '╲');
                } else if (dy != 0) {
                    c = LineChar(s.Style, 5);
                } else {
                    c = LineChar(s.Style, 10);
                }
                if (a.Inside(p[k][0], p[k][1])) {
                    bits[p[k][1] * a.W + p[k][0]] = -1;
                    a.Set(p[k][0], p[k][1], c, s.Fg, a.Bg(p[k][0], p[k][1]));
                }
            }
        }

        /// <summary>
        /// Puts the text of a line in the middle of its longest piece: on a horizontal piece over the line (with a
        /// blank on both sides), beside a vertical piece.
        /// </summary>
        static void DrawLineLabel(AsciiArt a, int[] bits, List<ArtShape> shapes, ArtShape s) {
            List<int[]> p = Route(shapes, s);
            int best = 0;
            int len = -1;
            for (int k = 0; k + 1 < p.Count; k++) {
                int l = Math.Abs(p[k + 1][0] - p[k][0]) + Math.Abs(p[k + 1][1] - p[k][1]);
                if (l > len) {
                    len = l;
                    best = k;
                }
            }
            int[] u = p[best];
            int[] v = p[Math.Min(p.Count - 1, best + 1)];
            int mx = (u[0] + v[0]) / 2;
            int my = (u[1] + v[1]) / 2;
            string[] rows = s.Text.Split('\n');
            bool horizontal = u[1] == v[1] && s.Route != 5;
            for (int k = 0; k < rows.Length; k++) {
                string t = rows[k];
                if (horizontal) {
                    string pad = " " + t + " ";
                    PutText(a, bits, mx - pad.Length / 2, my - (rows.Length - 1) / 2 + k, pad, s.Fg, -1, s.Font);
                } else if (s.Route == 5) {
                    PutText(a, bits, mx + 1, my - rows.Length + k, t, s.Fg, -1, s.Font);
                } else {
                    PutText(a, bits, mx + 2, my - (rows.Length - 1) / 2 + k, t, s.Fg, -1, s.Font);
                }
            }
        }

        /// <summary>Adds direction bits to a cell of the line layer (in the shape's style and color).</summary>
        static void Mark(AsciiArt a, int[] bits, int[] style, int[] color, int x, int y, int b, ArtShape s) {
            if (!a.Inside(x, y)) {
                return;
            }
            int i = y * a.W + x;
            if (bits[i] < 0) {
                int old = BitsOf(a.Char(x, y));
                bits[i] = old > 0 ? old : 0;
            }
            bits[i] |= b;
            style[i] = s.Style;
            color[i] = s.Fg;
        }

        /// <summary>Puts a line head, keeping the cell's background.</summary>
        static void PutHead(AsciiArt a, int[] bits, int x, int y, char c, int fg) {
            if (a.Inside(x, y)) {
                bits[y * a.W + x] = -1;
                a.Set(x, y, c, fg, a.Bg(x, y));
            }
        }

        /// <summary>Puts a row of text in a text style; a text without background keeps the cells' backgrounds.</summary>
        static void PutText(AsciiArt a, int[] bits, int x, int y, string t, int fg, int bg, int font) {
            // the style covers the words and the blanks between them, not the padding around them
            int first = 0;
            int last = t.Length - 1;
            while (first <= last && t[first] == ' ') {
                first++;
            }
            while (last >= first && t[last] == ' ') {
                last--;
            }
            for (int i = 0; i < t.Length; i++) {
                if (a.Inside(x + i, y)) {
                    bits[y * a.W + x + i] = -1;
                    a.Set(x + i, y, t[i], fg, bg >= 0 ? bg : a.Bg(x + i, y));
                    if (i >= first && i <= last) {
                        a.SetStyle(x + i, y, font);
                    }
                }
            }
        }

        /// <summary>Style bits of a "bold+italic" list (unknown names are skipped).</summary>
        static int FontBits(string val) {
            int bits = 0;
            string[] parts = val.Split('+');
            for (int i = 0; i < parts.Length; i++) {
                int k = Array.IndexOf(FontNames, parts[i].Trim());
                if (k >= 0) {
                    bits |= 1 << k;
                }
            }
            return bits;
        }

        /// <summary>The text form of one shape (one line, see the head of this file).</summary>
        public static string Format(ArtShape s) {
            StringBuilder sb = new StringBuilder();
            string kind = s.Kind == ShapeKind.Box ? "box" : s.Kind == ShapeKind.Line ? "line" : s.Kind == ShapeKind.Table ? "table" : s.Kind == ShapeKind.Image ? "image" : "text";
            sb.Append(kind).Append(" id=").Append(s.Id);
            if (s.Kind == ShapeKind.Line) {
                sb.Append(" from=").Append(FormatEnd(s.From)).Append(" to=").Append(FormatEnd(s.To));
            } else {
                sb.Append(" at=").Append(s.X).Append(',').Append(s.Y);
            }
            if (s.Kind == ShapeKind.Box) {
                sb.Append(" size=").Append(s.W).Append('x').Append(s.H);
            }
            if (s.Kind == ShapeKind.Box || s.Kind == ShapeKind.Line || s.Kind == ShapeKind.Table) {
                sb.Append(" style=").Append(StyleNames[s.Style]);
            }
            if (s.Kind != ShapeKind.Image) {
                sb.Append(" fg=").Append(AsciiArt.CodeOf(s.Fg));
            }
            if (s.Kind == ShapeKind.Line) {
                sb.Append(" heads=").Append(HeadNames[s.StartHead]).Append(',').Append(HeadNames[s.EndHead]);
                if (s.Route != 0) {
                    sb.Append(" route=").Append(RouteNames[s.Route]);
                }
                if (s.Via.Count > 0) {
                    sb.Append(" via=");
                    for (int i = 0; i < s.Via.Count; i++) {
                        sb.Append(i > 0 ? ";" : "").Append(s.Via[i][0]).Append(',').Append(s.Via[i][1]);
                    }
                }
            } else if (s.Kind != ShapeKind.Image) {
                sb.Append(" bg=").Append(AsciiArt.CodeOf(s.Bg));
            }
            if (s.Group > 0) {
                sb.Append(" group=").Append(s.Group);
            }
            if (s.Kind == ShapeKind.Box && s.Container) {
                sb.Append(" container=1");
            }
            if ((s.Kind == ShapeKind.Box || s.Kind == ShapeKind.Table) && s.Title.Length > 0) {
                Quoted(sb, "title", s.Title);
            }
            if ((s.Kind == ShapeKind.Box || s.Kind == ShapeKind.Table) && s.Header) {
                sb.Append(" header=1");
            }
            if ((s.Kind == ShapeKind.Box && s.Align != 1) || (s.Kind == ShapeKind.Text && s.Align != 0)) {
                sb.Append(" align=").Append(AlignNames[s.Align]);
            }
            if (s.Kind == ShapeKind.Box && s.VAlign >= 0) {
                sb.Append(" valign=").Append(VAlignNames[s.VAlign]);
            }
            if (s.Font != 0) {
                sb.Append(" font=");
                bool first = true;
                for (int i = 0; i < FontNames.Length; i++) {
                    if ((s.Font & (1 << i)) != 0) {
                        sb.Append(first ? "" : "+").Append(FontNames[i]);
                        first = false;
                    }
                }
            }
            if (s.Kind == ShapeKind.Table) {
                sb.Append(" cols=");
                for (int i = 0; i < s.Cols.Count; i++) {
                    sb.Append(i > 0 ? "," : "").Append(s.Cols[i]);
                }
                sb.Append(" rows=").Append(s.Rows);
                if (s.Grid) {
                    sb.Append(" grid=1");
                }
                StringBuilder cells = new StringBuilder();
                for (int i = 0; i < s.Rows * s.Cols.Count; i++) {
                    if (i > 0) {
                        cells.Append(i % s.Cols.Count == 0 ? '\n' : '|');
                    }
                    cells.Append(Cell(s, i / s.Cols.Count, i % s.Cols.Count).Replace("|", "/"));
                }
                Quoted(sb, "cells", cells.ToString());
            }
            if (s.Kind == ShapeKind.Image && s.Pic != null) {
                sb.Append(" size=").Append(s.Pic.W).Append('x').Append(s.Pic.H).Append(" data=").Append(s.Pic.PackCells());
            }
            if (s.Text.Length > 0 && s.Kind != ShapeKind.Table && s.Kind != ShapeKind.Image) {
                Quoted(sb, "text", s.Text);
            }
            return sb.ToString();
        }

        /// <summary>Text form of a line end.</summary>
        static string FormatEnd(ArtEnd e) {
            if (e.Box >= 0) {
                return "#" + e.Box + "." + SideNames[e.Side & 3] + "." + e.Offset;
            }
            return e.X + "," + e.Y;
        }

        /// <summary>Appends " key=\"value\"" with \n, \" and \\ escaped.</summary>
        static void Quoted(StringBuilder sb, string key, string v) {
            sb.Append(' ').Append(key).Append("=\"");
            for (int i = 0; i < v.Length; i++) {
                char c = v[i];
                if (c == '\n') {
                    sb.Append("\\n");
                } else if (c == '"' || c == '\\') {
                    sb.Append('\\').Append(c);
                } else {
                    sb.Append(c);
                }
            }
            sb.Append('"');
        }

        /// <summary>Reads one shape line; null when it is no shape.</summary>
        public static ArtShape Parse(string line) {
            string t = line.Trim();
            int sp = t.IndexOf(' ');
            if (sp < 0) {
                return null;
            }
            string kind = t.Substring(0, sp);
            ArtShape s = new ArtShape();
            if (kind == "box") {
                s.Kind = ShapeKind.Box;
            } else if (kind == "line") {
                s.Kind = ShapeKind.Line;
            } else if (kind == "text") {
                s.Kind = ShapeKind.Text;
                s.Align = 0;
            } else if (kind == "table") {
                s.Kind = ShapeKind.Table;
            } else if (kind == "image") {
                s.Kind = ShapeKind.Image;
            } else {
                return null;
            }
            int i = sp + 1;
            while (i < t.Length) {
                while (i < t.Length && t[i] == ' ') {
                    i++;
                }
                int eq = t.IndexOf('=', i);
                if (eq < 0) {
                    break;
                }
                string key = t.Substring(i, eq - i);
                i = eq + 1;
                string val;
                if (i < t.Length && t[i] == '"') {
                    StringBuilder sb = new StringBuilder();
                    i++;
                    while (i < t.Length && t[i] != '"') {
                        if (t[i] == '\\' && i + 1 < t.Length) {
                            i++;
                            sb.Append(t[i] == 'n' ? '\n' : t[i]);
                        } else {
                            sb.Append(t[i]);
                        }
                        i++;
                    }
                    i++;
                    val = sb.ToString();
                } else {
                    int end = t.IndexOf(' ', i);
                    if (end < 0) {
                        end = t.Length;
                    }
                    val = t.Substring(i, end - i);
                    i = end;
                }
                Apply(s, key, val);
            }
            if (s.Kind == ShapeKind.Image) {
                s.Pic = s.Pic ?? new AsciiArt(1, 1);
                s.W = s.Pic.W;
                s.H = s.Pic.H;
            }
            Fit(s);
            return s;
        }

        /// <summary>Sets one key of a shape from its text form.</summary>
        static void Apply(ArtShape s, string key, string val) {
            switch (key) {
                case "id": int.TryParse(val, out s.Id); break;
                case "at": Pair(val, ',', out s.X, out s.Y); break;
                case "size": Pair(val, 'x', out s.W, out s.H); s.W = Math.Max(1, s.W); s.H = Math.Max(1, s.H); break;
                case "style": s.Style = Math.Max(0, Array.IndexOf(StyleNames, val)); break;
                case "fg": s.Fg = AsciiArt.ColorOf(val.Length > 0 ? val[0] : '.'); break;
                case "bg": s.Bg = AsciiArt.ColorOf(val.Length > 0 ? val[0] : '.'); break;
                case "text": s.Text = val; break;
                case "title": s.Title = val; break;
                case "header": s.Header = val == "1"; break;
                case "align": s.Align = Math.Max(0, Array.IndexOf(AlignNames, val)); break;
                case "valign": s.VAlign = Array.IndexOf(VAlignNames, val); break;
                case "font": s.Font = FontBits(val); break;
                case "route": s.Route = Math.Max(0, Array.IndexOf(RouteNames, val)); break;
                case "group": int.TryParse(val, out s.Group); break;
                case "container": s.Container = val == "1"; break;
                case "grid": s.Grid = val == "1"; break;
                case "rows": int.TryParse(val, out s.Rows); break;
                case "cols":
                    s.Cols.Clear();
                    string[] cs = val.Split(',');
                    for (int i = 0; i < cs.Length; i++) {
                        int w;
                        if (int.TryParse(cs[i], out w)) {
                            s.Cols.Add(Math.Max(1, w));
                        }
                    }
                    break;
                case "cells":
                    s.Cells.Clear();
                    string[] rows = val.Split('\n');
                    for (int r = 0; r < rows.Length; r++) {
                        string[] cells = rows[r].Split('|');
                        for (int c = 0; c < cells.Length; c++) {
                            s.Cells.Add(cells[c]);
                        }
                    }
                    break;
                case "via":
                    s.Via.Clear();
                    string[] vs = val.Split(';');
                    for (int i = 0; i < vs.Length; i++) {
                        int vx;
                        int vy;
                        Pair(vs[i], ',', out vx, out vy);
                        s.Via.Add(new int[] { vx, vy });
                    }
                    break;
                case "data":
                    s.Pic = AsciiArt.FromPacked(s.W, s.H, val);
                    break;
                case "from": s.From = ParseEnd(val); break;
                case "to": s.To = ParseEnd(val); break;
                case "heads":
                    string[] h = val.Split(',');
                    s.StartHead = Math.Max(0, Array.IndexOf(HeadNames, h[0]));
                    s.EndHead = h.Length > 1 ? Math.Max(0, Array.IndexOf(HeadNames, h[1])) : 0;
                    break;
            }
        }

        /// <summary>Reads "#id.side.offset" or "x,y".</summary>
        static ArtEnd ParseEnd(string val) {
            ArtEnd e = new ArtEnd();
            if (val.StartsWith("#", StringComparison.Ordinal)) {
                string[] p = val.Substring(1).Split('.');
                if (p.Length == 3) {
                    int.TryParse(p[0], out e.Box);
                    e.Side = Math.Max(0, SideNames.IndexOf(p[1].Length > 0 ? p[1][0] : 't'));
                    int.TryParse(p[2], out e.Offset);
                }
                return e;
            }
            Pair(val, ',', out e.X, out e.Y);
            return e;
        }

        /// <summary>Reads "a&lt;sep&gt;b" as two numbers (0 where unreadable).</summary>
        static void Pair(string val, char sep, out int a, out int b) {
            string[] p = val.Split(sep);
            a = 0;
            b = 0;
            if (p.Length == 2) {
                int.TryParse(p[0], out a);
                int.TryParse(p[1], out b);
            }
        }
    }
}
