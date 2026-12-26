// A multi-column text viewer for long tables that live elsewhere (a trace, a log, a list of symbols), as a control: it
// asks a function for the rows it shows, so it holds millions of rows without copying them. ColumnWindow (ColumnWindow.cs)
// is a window around it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>A column of a ColumnWindow.</summary>
    public sealed class TextColumn {
        /// <summary>The head text</summary>
        public string Title { get; set; } = "";
        /// <summary>The width in cells, without the gap after it (the last shown column takes the rest)</summary>
        public int Width { get; set; } = 8;
        /// <summary>The cells are aligned to the right (numbers)</summary>
        public bool Right { get; set; }
        /// <summary>Not shown (the head's right-click menu shows and hides columns)</summary>
        public bool Hidden { get; set; }

        /// <summary>A column with a title and a width, aligned right when right is set.</summary>
        public TextColumn(string title, int width, bool right) {
            Title = title;
            Width = width;
            Right = right;
        }
    }

    /// <summary>One row of a ColumnWindow.</summary>
    public sealed class ColumnRow {
        /// <summary>The texts of the cells, one per column (missing ones are blank)</summary>
        public string[] Cells { get; set; }
        /// <summary>Marked as new or changed: • in the margin and bold</summary>
        public bool Marked { get; set; }
        /// <summary>Drawn in the accent colour (events, headings)</summary>
        public bool Accent { get; set; }
        /// <summary>The program's own data</summary>
        public object Tag { get; set; }

        /// <summary>A row of cell texts.</summary>
        public ColumnRow(params string[] cells) {
            Cells = cells;
        }
    }

    /// <summary>
    /// A table of text: a head row with the column titles, then the rows that Rows gives for the
    /// place in view (Count tells how many there are). Columns can be sized by dragging the line after a head and
    /// shown or hidden from the head's right-click menu; Left/Right scroll by columns (the first FrozenColumns stay).
    /// Keys: arrows, PgUp/PgDn, Home, End (with Follow: keeps the newest row in view), Ctrl+G go to a row, Ctrl+F find
    /// in all cells (around the end), F3/Shift+F3 again, Ctrl+C copies the row (cells with tabs), Enter Activate.
    /// </summary>
    public sealed class ColumnBox : Control {
        /// <summary>The columns</summary>
        public readonly List<TextColumn> Columns = new List<TextColumn>();
        /// <summary>The number of rows (below 0: no data, EmptyText says why)</summary>
        public Func<long> Count { get; set; }
        /// <summary>Count rows from place first on (fewer at the end)</summary>
        public Func<long, int, List<ColumnRow>> Rows { get; set; }
        /// <summary>Enter or a double click on a row</summary>
        public Action<ColumnRow> Activate { get; set; }
        /// <summary>The right-click menu of a row (null: none)</summary>
        public Func<ColumnRow, Menu> RowMenu { get; set; }
        /// <summary>The lines shown while there are no rows (null: "(empty)")</summary>
        public Func<List<string>> EmptyText { get; set; }
        /// <summary>The status line text for the selected row (null: "row n of m")</summary>
        public Func<ColumnRow, string> RowInfo { get; set; }
        /// <summary>Ctrl+G: the place of a typed number (null: the number is the row, counted from 1)</summary>
        public Func<long, long> PlaceOf { get; set; }
        /// <summary>Ctrl+G: the label of the input box</summary>
        public string GoToLabel { get; set; } = "~R~ow number";
        /// <summary>The number Ctrl+G suggests for the selected row (null: its row number)</summary>
        public Func<ColumnRow, long> NumberOf { get; set; }
        /// <summary>The newest (last) row stays in view; End turns it on, moving up turns it off</summary>
        public bool Follow { get; set; }
        /// <summary>Columns at the left that stay when Left/Right scroll</summary>
        public int FrozenColumns { get; set; } = 1;
        /// <summary>A margin column at the left for the • of marked rows</summary>
        public bool MarkMargin { get; set; } = true;
        long _top;                      // the place of the first row in view
        long _sel;                      // the place of the selected row
        long _count;
        int _left;                      // the first scrolled column (after the frozen ones)
        int _drag = -1;                 // the column whose width is dragged
        string _find = "";
        readonly List<ColumnRow> _rows = new List<ColumnRow>();
        readonly LaneGrip _lane = new LaneGrip();

        /// <summary>A viewer at a position with a size in cells and its columns; set Count and Rows before it is drawn.</summary>
        public ColumnBox(int x, int y, int w, int h, params TextColumn[] columns) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            for (int i = 0; i < columns.Length; i++) {
                Columns.Add(columns[i]);
            }
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect Rectangle {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>The selected row (null: none in view).</summary>
        public ColumnRow Selected {
            get {
                long k = _sel - _top;
                return k >= 0 && k < _rows.Count ? _rows[(int)k] : null;
            }
        }

        /// <summary>The place of the selected row.</summary>
        public long SelectedPlace {
            get { return _sel; }
        }

        /// <summary>Rows in view (below the head row).</summary>
        int Body {
            get { return Math.Max(1, Rectangle.H - 1); }
        }

        /// <summary>Asks for the count and the rows in view.</summary>
        public void Fetch() {
            _rows.Clear();
            _count = Count != null ? Count() : -1;
            if (_count <= 0 || Rows == null) {
                _top = 0;
                _sel = 0;
                return;
            }
            int h = Body;
            if (Follow) {
                _sel = _count - 1;
            }
            _sel = Math.Max(0, Math.Min(_sel, _count - 1));
            if (_sel < _top) {
                _top = _sel;
            } else if (_sel >= _top + h) {
                _top = _sel - h + 1;
            }
            _top = Math.Max(0, Math.Min(_top, Math.Max(0, _count - h)));
            List<ColumnRow> l = Rows(_top, h);
            for (int i = 0; l != null && i < l.Count && i < h; i++) {
                _rows.Add(l[i]);
            }
        }

        /// <summary>Selects the row at a place (Follow stays on only for the last row).</summary>
        public void SelectPlace(long place) {
            if (_count <= 0) {
                Fetch();
            }
            if (_count <= 0) {
                return;
            }
            _sel = Math.Max(0, Math.Min(place, _count - 1));
            Follow = _sel == _count - 1 && Follow;
            Fetch();
        }

        /// <summary>Keeps the newest row in view again.</summary>
        public void FollowEnd() {
            Follow = true;
            Fetch();
        }

        /// <summary>Asks for a row number and goes there.</summary>
        public void AskGoTo() {
            Fetch();
            ColumnRow r = Selected;
            long now = r != null && NumberOf != null ? NumberOf(r) : _sel + 1;
            string x = App.InputBox("Go to", GoToLabel, now.ToString(CultureInfo.InvariantCulture));
            long n;
            if (x == null) {
                return;
            }
            if (!long.TryParse(x.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                App.Message = "Not a number: " + x;
                return;
            }
            Follow = false;
            SelectPlace(PlaceOf != null ? PlaceOf(n) : n - 1);
        }

        /// <summary>Asks for a text and finds it after the selection.</summary>
        public void AskFind() {
            string x = App.InputBox("Find", "~T~ext", _find);
            if (x == null || x.Trim().Length == 0) {
                return;
            }
            _find = x.Trim();
            FindNext(false);
        }

        /// <summary>Finds the last searched text again after the selection (back: before it), around the end.</summary>
        public void FindNext(bool back) {
            Fetch();
            if (_count <= 0 || Rows == null) {
                return;
            }
            if (_find.Length == 0) {
                AskFind();
                return;
            }
            const int Chunk = 1024;
            long p = back ? _sel - 1 : _sel + 1;
            long left = _count;                 // rows still to look at: all of them once
            while (left > 0) {
                if (p < 0 || p >= _count) {
                    p = back ? _count - 1 : 0;
                }
                int n = (int)Math.Min(Math.Min(Chunk, left), back ? p + 1 : _count - p);
                long first = back ? p - n + 1 : p;
                List<ColumnRow> l = Rows(first, n);
                if (l == null || l.Count == 0) {
                    break;
                }
                for (int i = 0; i < l.Count; i++) {
                    int k = back ? l.Count - 1 - i : i;
                    if (Line(l[k], "  ").IndexOf(_find, StringComparison.OrdinalIgnoreCase) >= 0) {
                        Follow = false;
                        SelectPlace(first + k);
                        return;
                    }
                }
                left -= l.Count;
                p = back ? first - 1 : first + l.Count;
            }
            App.Message = "Not found: " + _find;
        }

        /// <summary>The shown cells of a row joined with a separator.</summary>
        public string Line(ColumnRow r, string gap) {
            StringBuilder b = new StringBuilder();
            for (int c = 0; c < Columns.Count; c++) {
                if (Columns[c].Hidden) {
                    continue;
                }
                if (b.Length > 0) {
                    b.Append(gap);
                }
                b.Append(Cell(r, c));
            }
            return b.ToString();
        }

        /// <summary>Copies the selected row (cells with tabs) to the clipboard.</summary>
        public void CopyRow() {
            ColumnRow r = Selected;
            if (r != null) {
                TextClipboard.Set(Line(r, "\t"));
                App.Message = "Row copied";
            }
        }

        /// <summary>The text of a cell (blank when the row has fewer).</summary>
        static string Cell(ColumnRow r, int c) {
            return r.Cells != null && c < r.Cells.Length && r.Cells[c] != null ? r.Cells[c] : "";
        }

        /// <summary>The shown columns in drawing order: the frozen ones, then those from the scroll position.</summary>
        List<int> Shown() {
            List<int> l = new List<int>();
            int frozen = 0;
            for (int c = 0; c < Columns.Count; c++) {
                if (Columns[c].Hidden) {
                    continue;
                }
                if (frozen < FrozenColumns) {
                    l.Add(c);
                    frozen++;
                }
            }
            int skip = _left;
            for (int c = 0; c < Columns.Count; c++) {
                if (Columns[c].Hidden || l.Contains(c)) {
                    continue;
                }
                if (skip > 0) {
                    skip--;
                    continue;
                }
                l.Add(c);
            }
            return l;
        }

        /// <summary>Columns that Left/Right can scroll past.</summary>
        int Scrollable() {
            int n = 0;
            for (int c = 0; c < Columns.Count; c++) {
                if (!Columns[c].Hidden) {
                    n++;
                }
            }
            return Math.Max(0, n - FrozenColumns - 1);
        }

        /// <summary>True when the shown columns are wider than the window (Right can scroll on).</summary>
        bool More() {
            List<int> shown = Shown();
            int need = MarkMargin ? 1 : 0;
            for (int i = 0; i < shown.Count; i++) {
                need += Columns[shown[i]].Width + (i < shown.Count - 1 ? 1 : 0);
            }
            return need > Rectangle.W - 1 && _left < Scrollable();
        }

        /// <summary>The scale of the scroll lane: rows per lane unit, so a long table fits the lane's int range.</summary>
        long LaneScale() {
            return Math.Max(1, (_count + 999999) / 1000000);
        }

        /// <summary>Draws the head row, the rows and the scroll lane.</summary>
        public override void Draw(Screen s) {
            Fetch();
            Rect r = Rectangle;
            Theme t = App.Theme;
            s.Fill(r, ' ', t.Tool);
            if (r.H < 1 || r.W < 2) {
                return;
            }
            int w = r.W - 1;                    // the last column holds the scroll lane
            int m = MarkMargin ? 1 : 0;
            List<int> shown = Shown();
            byte head = t.ToolHot;
            s.Fill(new Rect(r.X, r.Y, w, 1), ' ', head);
            int x = r.X + m;
            for (int i = 0; i < shown.Count && x < r.X + w; i++) {
                TextColumn col = Columns[shown[i]];
                int cw = i == shown.Count - 1 ? r.X + w - x : Math.Min(col.Width, r.X + w - x);
                string title = col.Title.Length > cw ? col.Title.Substring(0, Math.Max(0, cw)) : col.Title;
                s.Text(col.Right ? x + cw - title.Length : x, r.Y, title, head);
                s.SetStyle(x, r.Y, Screen.StyleBold);
                for (int k = 0; k < title.Length; k++) {
                    s.SetStyle((col.Right ? x + cw - title.Length : x) + k, r.Y, Screen.StyleBold);
                }
                x += cw + 1;
                if (i < shown.Count - 1 && x - 1 < r.X + w) {
                    s.Put(x - 1, r.Y, s.Ascii ? '|' : '│', head);
                }
            }
            if (_left > 0) {
                s.Put(r.X, r.Y, s.Ascii ? '<' : '◄', head);
                s.Picture(r.X, r.Y, 1, IconPicture.Of('◄'));
            }
            if (More()) {
                s.Put(r.X + w - 1, r.Y, s.Ascii ? '>' : '►', head);
                s.Picture(r.X + w - 1, r.Y, 1, IconPicture.Of('►'));
            }
            if (_rows.Count == 0) {
                List<string> why = EmptyText != null ? EmptyText() : null;
                if (why == null || why.Count == 0) {
                    why = new List<string>();
                    why.Add("(empty)");
                }
                for (int i = 0; i < why.Count && i + 1 < r.H; i++) {
                    s.Text(r.X + 1, r.Y + 1 + i, why[i].Length > w - 1 ? why[i].Substring(0, Math.Max(0, w - 1)) : why[i], t.Tool);
                }
                return;
            }
            for (int y = 0; y < _rows.Count && y + 1 < r.H; y++) {
                ColumnRow row = _rows[y];
                int ry = r.Y + 1 + y;
                byte a = ListNav.RowAttr(t, _top + y == _sel, Focused, row.Accent ? t.ToolHot : t.Tool);
                s.Fill(new Rect(r.X, ry, w, 1), ' ', a);
                if (row.Marked && m > 0) {
                    s.Put(r.X, ry, s.Ascii ? '*' : '•', a);
                }
                x = r.X + m;
                for (int i = 0; i < shown.Count && x < r.X + w; i++) {
                    TextColumn col = Columns[shown[i]];
                    int cw = i == shown.Count - 1 ? r.X + w - x : Math.Min(col.Width, r.X + w - x);
                    string c = Cell(row, shown[i]);
                    if (c.Length > cw) {
                        c = cw > 1 ? c.Substring(0, cw - 1) + (s.Ascii ? "~" : "…") : c.Substring(0, Math.Max(0, cw));
                    }
                    s.Text(col.Right ? x + cw - c.Length : x, ry, c, a);
                    x += cw + 1;
                }
                for (int j = 0; row.Marked && j < w; j++) {
                    s.SetStyle(r.X + j, ry, Screen.StyleBold);
                }
            }
            long sc = LaneScale();
            ScrollLane.DrawV(s, t, r.X + w, r.Y + 1, r.H - 1, t.Tool >> 4, (int)(_count / sc) + 1, (int)(_top / sc), Math.Max(1, (int)(Body / sc)), true);
        }

        /// <summary>The keys a viewer takes before the program's bindings: Ctrl+F, Ctrl+G, Ctrl+C, F3, Shift+F3.</summary>
        public bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && !e.Shift) {
                char c = char.ToLowerInvariant(e.Ch);
                if (c == 'f' || e.Ch == '\x06') {
                    AskFind();
                    return true;
                }
                if (c == 'g' || e.Ch == '\x07') {
                    AskGoTo();
                    return true;
                }
                if (c == 'c' || e.Ch == '\x03') {
                    CopyRow();
                    return true;
                }
            }
            if (e.Code == KeyCode.F3 && !e.Ctrl && !e.Alt) {
                FindNext(e.Shift);
                return true;
            }
            return false;
        }

        /// <summary>Arrows, PgUp/PgDn, Home, End, Left/Right by columns, Enter.</summary>
        public override bool OnKey(KeyEvent e) {
            if (OnKeyFirst(e)) {
                return true;
            }
            if (e.Ctrl || e.Alt) {
                return false;
            }
            Fetch();
            int h = Body;
            switch (e.Code) {
                case KeyCode.Up: Follow = false; SelectPlace(_sel - 1); return true;
                case KeyCode.Down: SelectPlace(_sel + 1); return true;
                case KeyCode.PgUp: Follow = false; SelectPlace(_sel - (h - 1)); return true;
                case KeyCode.PgDn: SelectPlace(_sel + (h - 1)); return true;
                case KeyCode.Home: Follow = false; SelectPlace(0); return true;
                case KeyCode.End: FollowEnd(); return true;
                case KeyCode.Left: _left = Math.Max(0, _left - 1); return true;
                case KeyCode.Right:
                    if (More()) {
                        _left++;
                    }
                    return true;
                case KeyCode.Enter:
                    if (Selected != null && Activate != null) {
                        Activate(Selected);
                    }
                    return true;
            }
            return false;
        }

        /// <summary>The column whose right edge (the gap after it) is at x on the head row, or -1.</summary>
        int EdgeAt(int x) {
            int m = MarkMargin ? 1 : 0;
            List<int> shown = Shown();
            int cx = Rectangle.X + m;
            for (int i = 0; i < shown.Count - 1; i++) {
                cx += Columns[shown[i]].Width;
                if (x == cx) {
                    return shown[i];
                }
                cx++;
            }
            return -1;
        }

        /// <summary>Wheel and lane scroll, a click selects, a double click activates, the head's edges size columns.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Rectangle;
            if (_drag >= 0) {
                if (e.Mouse == MouseKind.Drag) {
                    int m = MarkMargin ? 1 : 0;
                    List<int> shown = Shown();
                    int x0 = r.X + m;
                    for (int i = 0; i < shown.Count && shown[i] != _drag; i++) {
                        x0 += Columns[shown[i]].Width + 1;
                    }
                    Columns[_drag].Width = Math.Max(2, e.X - x0);
                } else if (e.Mouse == MouseKind.Release) {
                    _drag = -1;
                    if (App.Capture == this) {
                        App.Capture = null;
                    }
                }
                return true;
            }
            Fetch();
            long sc = LaneScale();
            int lx = r.X + r.W - 1;
            bool onLane = e.X == lx && e.Y > r.Y && e.Y < r.Y + r.H;
            int top = (int)(_top / sc);
            if ((onLane || _lane.Dragging) && _lane.Mouse(e, this, onLane, e.Y - r.Y - 1, r.H - 1, (int)(_count / sc) + 1, Math.Max(1, (int)(Body / sc)), ref top)) {
                Follow = false;
                _top = top * sc;
                _sel = Math.Max(_top, Math.Min(_sel, _top + Body - 1));
                Fetch();
                return true;
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Follow = false;
                long off = _sel - _top;
                _top = Math.Max(0, Math.Min(_top + (e.Mouse == MouseKind.WheelUp ? -3 : 3), Math.Max(0, _count - Body)));
                _sel = Math.Max(0, Math.Min(_count - 1, _top + off));     // a short table: the selection stays on a row
                Fetch();
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y)) {
                if (e.Y == r.Y) {
                    int c = EdgeAt(e.X);
                    if (c >= 0) {
                        _drag = c;
                        App.Capture = this;
                    }
                    return true;
                }
                long p = _top + e.Y - r.Y - 1;
                if (p < _count) {
                    bool again = p == _sel && e.Clicks >= 2;
                    Follow = false;
                    SelectPlace(p);
                    if (again && Selected != null && Activate != null) {
                        Activate(Selected);
                    }
                }
                return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            Rect r = Rectangle;
            if (!r.Contains(x, y)) {
                return null;
            }
            if (y == r.Y) {
                Menu m = new Menu("");
                for (int c = 0; c < Columns.Count; c++) {
                    TextColumn col = Columns[c];
                    MenuItem it = new MenuItem(col.Title.Length > 0 ? col.Title : "(column " + (c + 1) + ")", "", null, "Show or hide the column");
                    it.Checked = delegate() { return !col.Hidden; };
                    it.Run = delegate() {
                        int shown = 0;
                        for (int k = 0; k < Columns.Count; k++) {
                            if (!Columns[k].Hidden) {
                                shown++;
                            }
                        }
                        if (!col.Hidden && shown <= 1) {
                            return;             // the last shown column stays
                        }
                        col.Hidden = !col.Hidden;
                        _left = Math.Min(_left, Scrollable());
                    };
                    m.Add(it);
                }
                return m;
            }
            Fetch();
            long p = _top + y - r.Y - 1;
            if (p >= 0 && p < _count) {
                Follow = false;
                SelectPlace(p);
            }
            return RowMenu != null && Selected != null ? RowMenu(Selected) : null;
        }

        /// <summary>RowInfo of the selected row, else "row n of m".</summary>
        public string StatusText() {
            ColumnRow r = Selected;
            if (r == null) {
                return "";
            }
            if (RowInfo != null) {
                return RowInfo(r);
            }
            return "row " + (_sel + 1).ToString(CultureInfo.InvariantCulture) + " of " + _count.ToString(CultureInfo.InvariantCulture);
        }
    }
}
