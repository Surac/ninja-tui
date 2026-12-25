// A grid of cells for a spreadsheet or any table that is edited in place: column letters and row numbers that stay,
// a cursor and a rectangular selection by keys and mouse, editing in the cell and columns sized by dragging. The window
// knows nothing about what a cell means: an ISheetModel gives the cells in view and takes what was typed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>Where the text of a cell stands.</summary>
    public enum SheetAlign {
        /// <summary>At the left edge.</summary>
        Left,
        /// <summary>In the middle.</summary>
        Center,
        /// <summary>At the right edge (numbers).</summary>
        Right
    }

    /// <summary>What a cell shows; the default value is an empty cell.</summary>
    public struct SheetCell {
        /// <summary>The shown text (null: empty).</summary>
        public string Text;
        /// <summary>Where the text stands.</summary>
        public SheetAlign Align;
        /// <summary>Drawn bold.</summary>
        public bool Bold;
        /// <summary>The colors are Attr, not the theme's.</summary>
        public bool Colored;
        /// <summary>Color attribute (Color.Attr) used when Colored is set and the cell is not selected.</summary>
        public byte Attr;
    }

    /// <summary>The data behind a SheetView. Rows and columns are counted from 0 and have no upper limit of their own.</summary>
    public interface ISheetModel {
        /// <summary>One past the last row that holds something (0: the sheet is empty).</summary>
        int UsedRows { get; }

        /// <summary>One past the last column that holds something (0: the sheet is empty).</summary>
        int UsedColumns { get; }

        /// <summary>What a cell shows; asked for the cells in view only.</summary>
        SheetCell Cell(int row, int column);

        /// <summary>The text that editing a cell starts with (a formula, say); "" for an empty cell.</summary>
        string EditText(int row, int column);

        /// <summary>Takes what was typed into a cell; false refuses it and the cell stays in editing.</summary>
        bool SetText(int row, int column, string text);

        /// <summary>Empties all cells of a rectangle, both corners included.</summary>
        void Clear(int firstRow, int firstColumn, int lastRow, int lastColumn);
    }

    /// <summary>
    /// A window with a sheet of cells under fixed column letters and row numbers. Keys: arrows, PgUp/PgDn, Home (first
    /// column), End (last used column), Ctrl+Home, Ctrl+End, Tab/Shift+Tab; Shift with them selects. Typing replaces a
    /// cell, Enter or F2 edits it, Enter/Tab take the text and move on, Esc drops it; after typing, Up/Down take it too.
    /// Del empties the selection. Mouse: click and drag select, Shift+click extends, a double click edits, the heads
    /// select a column or row, the line after a column head drags its width, the wheel scrolls.
    /// </summary>
    public class SheetView : Window {
        const int MinColumnWidth = 3;

        /// <summary>The data; without it the sheet is empty and cannot be edited.</summary>
        public ISheetModel Model;
        /// <summary>The width of a column that has none of its own, in cells with the line after it.</summary>
        public int DefaultColumnWidth = 10;
        /// <summary>The cells can be read and selected, not changed.</summary>
        public bool ReadOnly;
        /// <summary>The cursor or the selection changed.</summary>
        public Action CursorChanged;
        /// <summary>Cells were changed here: first row, first column, last row, last column.</summary>
        public Action<int, int, int, int> CellsChanged;
        /// <summary>The width of a column was changed by dragging: column, width.</summary>
        public Action<int, int> ColumnResized;
        /// <summary>The right-click menu of a cell: row, column (null: none).</summary>
        public Func<int, int, Menu> CellMenu;

        readonly Dictionary<int, int> _widths = new Dictionary<int, int>();
        int _top;                       // first row in view
        int _left;                      // first column in view
        int _row;                       // cursor
        int _col;
        int _anchorRow;                 // other corner of the selection
        int _anchorCol;
        bool _editing;
        bool _typed;                    // editing was started by typing: Up and Down take the text
        string _edit = "";
        int _caret;
        int _sizing = -1;               // the column whose width is dragged
        bool _selecting;                // the mouse drags a selection
        DateTime _lastClick = DateTime.MinValue;

        /// <summary>A sheet with a title; set Model before it is drawn.</summary>
        public SheetView(UiApp app, string title) {
            App = app;
            Title = title;
            ColorRole = "tool";
            UseTheme(app.Theme);
            VBar = true;
            HBar = true;
            BarsAlways = true;
        }

        /// <summary>Row of the cursor.</summary>
        public int CursorRow {
            get { return _row; }
        }

        /// <summary>Column of the cursor.</summary>
        public int CursorColumn {
            get { return _col; }
        }

        /// <summary>First row of the selection.</summary>
        public int FirstRow {
            get { return Math.Min(_row, _anchorRow); }
        }

        /// <summary>Last row of the selection.</summary>
        public int LastRow {
            get { return Math.Max(_row, _anchorRow); }
        }

        /// <summary>First column of the selection.</summary>
        public int FirstColumn {
            get { return Math.Min(_col, _anchorCol); }
        }

        /// <summary>Last column of the selection.</summary>
        public int LastColumn {
            get { return Math.Max(_col, _anchorCol); }
        }

        /// <summary>A cell is being edited.</summary>
        public bool Editing {
            get { return _editing; }
        }

        /// <summary>The text in the edited cell so far.</summary>
        public string EditBuffer {
            get { return _editing ? _edit : ""; }
        }

        /// <summary>The letters of a column: A to Z, then AA, AB and so on.</summary>
        public static string ColumnName(int column) {
            StringBuilder b = new StringBuilder();
            long n = (long)column + 1;
            while (n > 0) {
                n--;
                b.Insert(0, (char)('A' + (int)(n % 26)));
                n /= 26;
            }
            return b.ToString();
        }

        /// <summary>The width of a column in cells, with the line after it.</summary>
        public int ColumnWidth(int column) {
            int w;
            return _widths.TryGetValue(column, out w) ? w : Math.Max(MinColumnWidth, DefaultColumnWidth);
        }

        /// <summary>Gives a column a width of its own (at least 3).</summary>
        public void SetColumnWidth(int column, int width) {
            _widths[column] = Math.Max(MinColumnWidth, width);
        }

        /// <summary>Selects from the anchor cell to the cursor cell and scrolls the cursor into view.</summary>
        public void Select(int anchorRow, int anchorColumn, int row, int column) {
            if (_editing && !CommitEdit()) {
                return;
            }
            Move(anchorRow, anchorColumn, row, column);
            ShowCursor();
        }

        /// <summary>Puts the cursor on a cell and scrolls it into view.</summary>
        public void GoTo(int row, int column) {
            Select(row, column, row, column);
        }

        /// <summary>Starts editing the cursor cell with its text.</summary>
        public void BeginEdit() {
            if (Model == null || ReadOnly || _editing) {
                return;
            }
            Start(Model.EditText(_row, _col) ?? "", false);
        }

        /// <summary>Gives the edited text to the model; false when it refused and the cell stays in editing.</summary>
        public bool CommitEdit() {
            if (!_editing) {
                return true;
            }
            if (!Model.SetText(_row, _col, _edit)) {
                return false;
            }
            _editing = false;
            if (CellsChanged != null) {
                CellsChanged(_row, _col, _row, _col);
            }
            return true;
        }

        /// <summary>Ends editing and keeps the cell as it was.</summary>
        public void CancelEdit() {
            _editing = false;
        }

        /// <summary>Empties the selected cells.</summary>
        public void ClearSelection() {
            if (Model == null || ReadOnly || _editing) {
                return;
            }
            Model.Clear(FirstRow, FirstColumn, LastRow, LastColumn);
            if (CellsChanged != null) {
                CellsChanged(FirstRow, FirstColumn, LastRow, LastColumn);
            }
        }

        /// <summary>Opens the editor in the cursor cell.</summary>
        void Start(string text, bool typed) {
            _anchorRow = _row;
            _anchorCol = _col;
            _editing = true;
            _typed = typed;
            _edit = text;
            _caret = text.Length;
            ShowCursor();
        }

        /// <summary>Sets cursor and anchor, keeping both on the sheet, and tells about a change.</summary>
        void Move(int anchorRow, int anchorColumn, int row, int column) {
            anchorRow = Math.Max(0, anchorRow);
            anchorColumn = Math.Max(0, anchorColumn);
            row = Math.Max(0, row);
            column = Math.Max(0, column);
            bool same = anchorRow == _anchorRow && anchorColumn == _anchorCol && row == _row && column == _col;
            _anchorRow = anchorRow;
            _anchorCol = anchorColumn;
            _row = row;
            _col = column;
            if (!same && CursorChanged != null) {
                CursorChanged();
            }
        }

        /// <summary>Moves the cursor by a key: extend keeps the anchor.</summary>
        void Step(long row, long column, bool extend) {
            int r = (int)Math.Max(0, Math.Min(int.MaxValue - 1, row));
            int c = (int)Math.Max(0, Math.Min(int.MaxValue - 1, column));
            Move(extend ? _anchorRow : r, extend ? _anchorCol : c, r, c);
            ShowCursor();
        }

        /// <summary>Rows in view below the column heads.</summary>
        int Body {
            get { return Math.Max(1, Inner.H - 1); }
        }

        /// <summary>The width of the row numbers with the line after them.</summary>
        int HeadWidth {
            get { return Math.Max(5, ((long)_top + Body).ToString(CultureInfo.InvariantCulture).Length + 2); }
        }

        /// <summary>The room for cells right of the row numbers.</summary>
        int Area {
            get { return Math.Max(1, Inner.W - HeadWidth); }
        }

        /// <summary>Scrolls as little as needed to have the cursor in view.</summary>
        void ShowCursor() {
            if (_row < _top) {
                _top = _row;
            } else if (_row >= _top + Body) {
                _top = _row - Body + 1;
            }
            if (_col < _left) {
                _left = _col;
                return;
            }
            int first = _col;           // the leftmost column that still leaves the cursor's column whole
            int sum = ColumnWidth(_col);
            while (first > 0 && sum + ColumnWidth(first - 1) <= Area) {
                first--;
                sum += ColumnWidth(first);
            }
            _left = Math.Max(_left, first);
        }

        /// <summary>The columns that are at least partly in view.</summary>
        int VisibleColumns() {
            int n = 0;
            for (int x = 0; x < Area; x += ColumnWidth(_left + n), n++) {
            }
            return n;
        }

        /// <summary>The column at a screen column, or -1 on the row numbers.</summary>
        int ColumnAt(int x) {
            int cx = Inner.X + HeadWidth;
            if (x < cx) {
                return -1;
            }
            int c = _left;
            while (x >= cx + ColumnWidth(c)) {
                cx += ColumnWidth(c);
                c++;
            }
            return c;
        }

        /// <summary>The column whose line (the last cell of its head) is at a screen column, or -1.</summary>
        int EdgeAt(int x) {
            int cx = Inner.X + HeadWidth;
            for (int c = _left; cx <= x; c++) {
                cx += ColumnWidth(c);
                if (x == cx - 1) {
                    return c;
                }
            }
            return -1;
        }

        /// <summary>A cell's text cut to a width, with line breaks and other control characters as blanks.</summary>
        static string Fit(string text, int width, bool ascii) {
            if (width <= 0) {
                return "";
            }
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < text.Length && b.Length <= width; i++) {
                b.Append(text[i] < ' ' || text[i] == '\x7f' ? ' ' : text[i]);
            }
            if (b.Length > width) {
                b.Length = width - 1;
                b.Append(ascii ? '~' : '…');
            }
            return b.ToString();
        }

        /// <summary>Draws the heads, the cells in view and the edited cell.</summary>
        public override void DrawContent(Screen s) {
            Rect r = Inner;
            Theme t = App.Theme;
            s.Fill(r, ' ', t.Tool);
            if (r.H < 2 || r.W < HeadWidth + 1) {
                return;
            }
            int head = HeadWidth;
            char line = s.Ascii ? '|' : '│';
            int rows = r.H - 1;
            s.Fill(new Rect(r.X, r.Y, r.W, 1), ' ', t.ToolHot);
            s.Put(r.X + head - 1, r.Y, line, t.ToolHot);
            int x = r.X + head;
            for (int c = _left; x < r.X + r.W; c++) {
                int w = ColumnWidth(c);
                int shown = Math.Min(w - 1, r.X + r.W - x);
                bool picked = c >= FirstColumn && c <= LastColumn;
                byte a = picked ? t.ListSel : t.ToolHot;
                string name = Fit(ColumnName(c), shown, s.Ascii);
                s.Fill(new Rect(x, r.Y, shown, 1), ' ', a);
                s.Text(x + (shown - name.Length) / 2, r.Y, name, a);
                for (int k = 0; k < shown; k++) {
                    s.SetStyle(x + k, r.Y, Screen.StyleBold);
                }
                if (x + w - 1 < r.X + r.W) {
                    s.Put(x + w - 1, r.Y, line, t.ToolHot);
                }
                x += w;
            }
            for (int y = 0; y < rows; y++) {
                int row = _top + y;
                int sy = r.Y + 1 + y;
                bool rowPicked = row >= FirstRow && row <= LastRow;
                byte h = rowPicked ? t.ListSel : t.ToolHot;
                s.Fill(new Rect(r.X, sy, head - 1, 1), ' ', h);
                string number = ((long)row + 1).ToString(CultureInfo.InvariantCulture);
                s.Text(r.X + head - 2 - number.Length, sy, number, h);
                s.Put(r.X + head - 1, sy, line, t.ToolHot);
                x = r.X + head;
                for (int c = _left; x < r.X + r.W; c++) {
                    int w = ColumnWidth(c);
                    int shown = Math.Min(w - 1, r.X + r.W - x);
                    SheetCell cell = Model != null ? Model.Cell(row, c) : new SheetCell();
                    bool cursor = row == _row && c == _col;
                    bool picked = rowPicked && c >= FirstColumn && c <= LastColumn;
                    byte a = cell.Colored ? cell.Attr : t.Tool;
                    if (cursor) {
                        a = Active ? t.ListFocusSel : t.ListIdleSel;
                    } else if (picked) {
                        a = t.ListSel;
                    }
                    int fill = picked && c < LastColumn ? Math.Min(w, r.X + r.W - x) : shown;
                    s.Fill(new Rect(x, sy, fill, 1), ' ', a);
                    string text = Fit(cell.Text ?? "", shown, s.Ascii);
                    int tx = x;
                    if (cell.Align == SheetAlign.Right) {
                        tx = x + shown - text.Length;
                    } else if (cell.Align == SheetAlign.Center) {
                        tx = x + (shown - text.Length) / 2;
                    }
                    s.Text(tx, sy, text, a);
                    if (cell.Bold) {
                        for (int k = 0; k < text.Length; k++) {
                            s.SetStyle(tx + k, sy, Screen.StyleBold);
                        }
                    }
                    x += w;
                }
            }
            if (_editing) {
                DrawEditor(s);
            }
        }

        /// <summary>Draws the edited cell over its neighbours as wide as the text needs, with the caret.</summary>
        void DrawEditor(Screen s) {
            Rect r = Inner;
            if (_row < _top || _row >= _top + r.H - 1 || _col < _left) {
                return;
            }
            int x = r.X + HeadWidth;
            for (int c = _left; c < _col && x < r.X + r.W; c++) {
                x += ColumnWidth(c);
            }
            int room = r.X + r.W - x;
            if (room <= 0) {
                return;
            }
            int w = Math.Min(room, Math.Max(ColumnWidth(_col) - 1, _edit.Length + 1));
            int scroll = Math.Max(0, _caret - w + 1);
            int y = r.Y + 1 + _row - _top;
            byte field = App.Theme.Input;
            s.Fill(new Rect(x, y, w, 1), ' ', field);
            for (int i = 0; i < w && scroll + i < _edit.Length; i++) {
                char ch = _edit[scroll + i];
                s.Put(x + i, y, ch < ' ' || ch == '\x7f' ? ' ' : ch, field);
            }
            if (Active) {
                s.CursorX = x + _caret - scroll;
                s.CursorY = y;
                s.CursorBlock = false;
            }
        }

        /// <summary>Vertical scroll state: the used rows and at least one row past the view and the cursor.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            top = _top;
            visible = Body;
            int used = Model != null ? Model.UsedRows : 0;
            total = (int)Math.Min(int.MaxValue, Math.Max(Math.Max(used, _row + 1L), (long)_top + visible) + 1);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            _top = Math.Max(0, top);
        }

        /// <summary>Horizontal scroll state, counted in columns.</summary>
        public override void HScroll(out int total, out int left, out int visible) {
            left = _left;
            visible = Math.Max(1, VisibleColumns() - 1);
            int used = Model != null ? Model.UsedColumns : 0;
            total = (int)Math.Min(int.MaxValue, Math.Max(Math.Max(used, _col + 1L), (long)_left + visible) + 1);
        }

        /// <inheritdoc/>
        public override void SetHLeft(int left) {
            _left = Math.Max(0, left);
        }

        /// <summary>While a cell is edited it takes every key before the program's bindings.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (!_editing) {
                return false;
            }
            EditKey(e);
            return true;
        }

        /// <summary>The keys of the cell editor.</summary>
        void EditKey(KeyEvent e) {
            bool ctrlV = e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'v' || e.Ch == 'V' || e.Ch == '\x16');
            if (e.Code == KeyCode.Esc) {
                CancelEdit();
            } else if (e.Code == KeyCode.Enter) {
                if (CommitEdit()) {
                    Step(e.Shift ? _row - 1L : _row + 1L, _col, false);
                }
            } else if (e.Code == KeyCode.Tab) {
                if (CommitEdit()) {
                    Step(_row, e.Shift ? _col - 1L : _col + 1L, false);
                }
            } else if (_typed && (e.Code == KeyCode.Up || e.Code == KeyCode.Down)) {
                if (CommitEdit()) {
                    Step(e.Code == KeyCode.Up ? _row - 1L : _row + 1L, _col, false);
                }
            } else if (e.Code == KeyCode.Left) {
                _caret = Math.Max(0, _caret - 1);
            } else if (e.Code == KeyCode.Right) {
                _caret = Math.Min(_edit.Length, _caret + 1);
            } else if (e.Code == KeyCode.Home) {
                _caret = 0;
            } else if (e.Code == KeyCode.End) {
                _caret = _edit.Length;
            } else if (e.Code == KeyCode.Backspace) {
                if (_caret > 0) {
                    _edit = _edit.Remove(_caret - 1, 1);
                    _caret--;
                }
            } else if (e.Code == KeyCode.Del) {
                if (_caret < _edit.Length) {
                    _edit = _edit.Remove(_caret, 1);
                }
            } else if (e.Code == KeyCode.Paste || ctrlV) {
                string raw = (ctrlV ? TextClipboard.Get() : e.Text) ?? "";
                for (int i = 0; i < raw.Length; i++) {
                    char c = raw[i] == '\n' || raw[i] == '\t' ? ' ' : raw[i];
                    if (c >= ' ' && c != '\x7f') {
                        _edit = _edit.Insert(_caret, c.ToString());
                        _caret++;
                    }
                }
            } else if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt && e.Ch >= ' ' && e.Ch != '\x7f') {
                _edit = _edit.Insert(_caret, e.Ch.ToString());
                _caret++;
            }
        }

        /// <summary>Moving, selecting, emptying and the start of editing.</summary>
        public override bool OnKey(KeyEvent e) {
            if (_editing) {
                EditKey(e);
                return true;
            }
            if (e.Alt) {
                return false;
            }
            int page = Math.Max(1, Body - 1);
            int lastRow = Math.Max(0, (Model != null ? Model.UsedRows : 0) - 1);
            int lastCol = Math.Max(0, (Model != null ? Model.UsedColumns : 0) - 1);
            if (e.Ctrl) {
                if (e.Code == KeyCode.Home) {
                    Step(0, 0, e.Shift);
                    return true;
                }
                if (e.Code == KeyCode.End) {
                    Step(lastRow, lastCol, e.Shift);
                    return true;
                }
                return false;
            }
            switch (e.Code) {
                case KeyCode.Up: Step(_row - 1L, _col, e.Shift); return true;
                case KeyCode.Down: Step(_row + 1L, _col, e.Shift); return true;
                case KeyCode.Left: Step(_row, _col - 1L, e.Shift); return true;
                case KeyCode.Right: Step(_row, _col + 1L, e.Shift); return true;
                case KeyCode.PgUp: Step((long)_row - page, _col, e.Shift); return true;
                case KeyCode.PgDn: Step((long)_row + page, _col, e.Shift); return true;
                case KeyCode.Home: Step(_row, 0, e.Shift); return true;
                case KeyCode.End: Step(_row, lastCol, e.Shift); return true;
                case KeyCode.Tab: Step(_row, e.Shift ? _col - 1L : _col + 1L, false); return true;
                case KeyCode.Enter:
                case KeyCode.F2: BeginEdit(); return true;
                case KeyCode.Del: ClearSelection(); return true;
                case KeyCode.Char:
                    if (Model != null && !ReadOnly && e.Ch >= ' ' && e.Ch != '\x7f') {
                        Start(e.Ch.ToString(), true);
                        return true;
                    }
                    return false;
            }
            return false;
        }

        /// <summary>Selecting, editing, sizing columns and the wheel; the frame and the scroll bars stay the window's.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            if (_sizing >= 0 || _selecting) {
                if (e.Mouse == MouseKind.Drag) {
                    if (_sizing >= 0) {
                        int x = r.X + HeadWidth;
                        for (int c = _left; c < _sizing; c++) {
                            x += ColumnWidth(c);
                        }
                        SetColumnWidth(_sizing, e.X - x + 1);
                    } else {
                        int column = ColumnAt(Math.Min(e.X, r.X + r.W));     // one past the edge scrolls
                        int row = _top + Math.Max(-1, Math.Min(Body, e.Y - r.Y - 1));
                        Move(_anchorRow, _anchorCol, row, column < 0 ? _left - 1 : column);
                        ShowCursor();
                    }
                } else if (e.Mouse == MouseKind.Release) {
                    if (_sizing >= 0 && ColumnResized != null) {
                        ColumnResized(_sizing, ColumnWidth(_sizing));
                    }
                    _sizing = -1;
                    _selecting = false;
                    if (App.Capture == this) {
                        App.Capture = null;
                    }
                }
                return true;
            }
            if (r.Contains(e.X, e.Y) && (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown)) {
                _top = Math.Max(0, _top + (e.Mouse == MouseKind.WheelUp ? -3 : 3));
                return true;
            }
            if (r.Contains(e.X, e.Y) && (e.Mouse == MouseKind.WheelLeft || e.Mouse == MouseKind.WheelRight)) {
                _left = Math.Max(0, _left + (e.Mouse == MouseKind.WheelLeft ? -1 : 1));
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y) && !Dragging) {
                int c = ColumnAt(e.X);
                int row = e.Y == r.Y ? -1 : _top + e.Y - r.Y - 1;
                if (_editing && row == _row && c == _col) {
                    return true;
                }
                if (row < 0) {
                    int edge = EdgeAt(e.X);
                    if (edge >= 0) {
                        _sizing = edge;
                        App.Capture = this;
                        return true;
                    }
                }
                if (!CommitEdit()) {
                    return true;
                }
                int used = Math.Max(0, (Model != null ? Model.UsedRows : 0) - 1);
                int wide = Math.Max(0, (Model != null ? Model.UsedColumns : 0) - 1);
                if (row < 0 && c < 0) {
                    Move(used, wide, 0, 0);
                } else if (row < 0) {
                    Move(used, e.Shift ? _anchorCol : c, 0, c);
                } else if (c < 0) {
                    Move(e.Shift ? _anchorRow : row, wide, row, 0);
                } else {
                    bool again = row == _row && c == _col && (DateTime.Now - _lastClick).TotalMilliseconds < 500;
                    _lastClick = DateTime.Now;
                    Move(e.Shift ? _anchorRow : row, e.Shift ? _anchorCol : c, row, c);
                    if (again) {
                        BeginEdit();
                    } else {
                        _selecting = true;
                        App.Capture = this;
                    }
                }
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>Right click on a cell: the program's CellMenu; a cell outside the selection gets the cursor first.</summary>
        public override Menu ContextMenu(int x, int y) {
            Rect r = Inner;
            int c = r.Contains(x, y) && y > r.Y ? ColumnAt(x) : -1;
            if (c < 0 || CellMenu == null || !CommitEdit()) {
                return null;
            }
            int row = _top + y - r.Y - 1;
            if (row < FirstRow || row > LastRow || c < FirstColumn || c > LastColumn) {
                Move(row, c, row, c);
            }
            return CellMenu(row, c);
        }

        /// <summary>The cursor cell, or the corners of the selection.</summary>
        public override string StatusInfo() {
            string first = ColumnName(FirstColumn) + ((long)FirstRow + 1).ToString(CultureInfo.InvariantCulture);
            if (FirstRow == LastRow && FirstColumn == LastColumn) {
                return first;
            }
            return first + ":" + ColumnName(LastColumn) + ((long)LastRow + 1).ToString(CultureInfo.InvariantCulture);
        }
    }
}
