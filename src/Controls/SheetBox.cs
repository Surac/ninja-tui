// A grid of cells for a spreadsheet or any table that is edited in place, as a control: column letters and row numbers
// that stay, a cursor and a rectangular selection by keys and mouse, editing in the cell and columns sized by dragging.
// The box knows nothing about what a cell means: an ISheetModel gives the cells in view and takes what was typed.
// SheetWindow (SheetWindow.cs) is a window around it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>Where the text of a cell stands.</summary>
    public enum SheetAlign {
        /// <summary>At the left edge.</summary>
        Left,
        /// <summary>In the middle.</summary>
        Center,
        /// <summary>At the right edge (numbers).</summary>
        Right,
        /// <summary>In the middle of this cell and the empty cells with the same setting that follow it, on one line.</summary>
        Across
    }

    /// <summary>Where the text of a cell stands in a row that is higher than it.</summary>
    public enum SheetVAlign {
        /// <summary>On the row's first lines.</summary>
        Top,
        /// <summary>In the middle.</summary>
        Middle,
        /// <summary>On its last lines.</summary>
        Bottom
    }

    /// <summary>The kind of line on one side of a cell.</summary>
    public enum SheetLine {
        /// <summary>No line.</summary>
        None,
        /// <summary>A thin line.</summary>
        Single,
        /// <summary>Two lines.</summary>
        Double,
        /// <summary>A line of full blocks.</summary>
        Thick,
        /// <summary>A broken line.</summary>
        Dashed
    }

    /// <summary>The line on one side of a cell.</summary>
    public struct SheetBorder {
        /// <summary>Its kind.</summary>
        public SheetLine Line;
        /// <summary>Its RGB color, 0xRRGGBB (null: the theme's).</summary>
        public int? Color;
    }

    /// <summary>What a cell shows; the default value is an empty cell.</summary>
    public struct SheetCell {
        /// <summary>Draws an object in place of the text (a formula, a picture): the screen, the cell's whole rectangle (the
        /// screen is clipped to what shows of it) and the cell's attribute, whose background shows the selection. The text
        /// stays for copying, searching and the column width.</summary>
        public Action<Screen, Rect, byte> Paint;
        /// <summary>The screen rows the object of Paint needs; the row grows to them unless the user set its height.</summary>
        public int PaintRows;
        /// <summary>The shown text (null: empty).</summary>
        public string Text;
        /// <summary>Where the text stands.</summary>
        public SheetAlign Align;
        /// <summary>Drawn bold.</summary>
        public bool Bold;
        /// <summary>Drawn italic.</summary>
        public bool Italic;
        /// <summary>The colors are Attr, not the theme's.</summary>
        public bool Colored;
        /// <summary>Color attribute (Color.Attr) used when Colored is set and the cell is not selected.</summary>
        public byte Attr;
        /// <summary>A character that fills the cell behind the text ('\0': none), in the cell's text color.</summary>
        public char Pattern;
        /// <summary>The characters stand one under the other; the row grows with them.</summary>
        public bool Stacked;
        /// <summary>The text stands underlined.</summary>
        public bool Underline;
        /// <summary>The text is struck through.</summary>
        public bool Strike;
        /// <summary>Where the text stands in a higher row.</summary>
        public SheetVAlign VAlign;
        /// <summary>RGB text color, 0xRRGGBB (null: from Attr or the theme); 16-color terminals take the nearest one. A
        /// selected cell shows the selection's colors.</summary>
        public int? Foreground;
        /// <summary>RGB color behind the text, like Foreground.</summary>
        public int? Background;
        /// <summary>The lines on the four sides. Vertical ones lie in the column between two cells, horizontal ones on a
        /// screen row of their own between two rows. The sheet looks for them up to UsedColumns.</summary>
        public SheetBorder LeftLine, TopLine, RightLine, BottomLine;
        /// <summary>The text stays on one line and is cut at the column's edge (else it wraps and the row grows).</summary>
        public bool NoWrap;
        /// <summary>The seal in the cell's top right corner; it keeps its colors when the cell is selected.</summary>
        public Seal Seal;
        /// <summary>
        /// Screen rows of a line of text: 2 to 5 draw it in the big font (BigFont), with Bold in its bold face; anything
        /// else is the terminal's font. A word wider than the column takes the next smaller size.
        /// </summary>
        public int Rows;
        /// <summary>Big text with grey steps (256-color terminals; Sixel on every terminal), else black and white.</summary>
        public bool Smooth {
            get { return !_sharp; }
            set { _sharp = !value; }
        }
        bool _sharp;                                // black and white: a new cell has grey steps
        /// <summary>What the big font is drawn with (Default: the screen's choice).</summary>
        public PixelRaster? Pixels;
    }

    /// <summary>
    /// What Copy took from a sheet. Boxes that hold the same object paste from each other as from themselves, so that
    /// formulas move with their cells (the sheets of one workbook, in one box or several).
    /// </summary>
    public sealed class SheetClipboard {
        internal string Copied;         // the last text Copy put on the clipboard, and the cell it starts at
        internal string Taken;          // what Copy or Cut took: its last row may be empty
        internal int Row, Column;
        internal string Cells;          // the cells of Copied with tabs, when Copied is an exchange text (null: it is these)

        /// <summary>The model the last Copy or Cut took its cells from (null: none yet).</summary>
        public ISheetModel Source { get; internal set; }
    }

    /// <summary>Where one sheet stands in a box: cursor, selection, scrolling, column widths and frozen panes.</summary>
    public sealed class SheetViewState {
        internal int Row, Column, AnchorRow, AnchorColumn, Top, Left, FrozenRows, FrozenColumns;
        internal Dictionary<int, int> Widths = new Dictionary<int, int>();
        internal Dictionary<int, int> Heights = new Dictionary<int, int>();
    }

    /// <summary>The data behind a SheetWindow. Rows and columns are counted from 0 and have no upper limit of their own.</summary>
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

        /// <summary>True for a row the sheet does not show (a filter): the cursor, the wheel, Copy and filling pass it over,
        /// the row numbers have a gap. Clear gets whole rectangles: a model that filters leaves its hidden rows alone there.
        /// Rows past UsedRows are never hidden.</summary>
        bool Hidden(int row) {
            return false;
        }

        /// <summary>The screen lines a row is given (0: as many as its tallest cell needs); borders come on top.</summary>
        int RowLines(int row) {
            return 0;
        }

        /// <summary>True for a column the sheet does not show: the cursor, Copy and filling pass it over, the column letters
        /// have a gap. Clear gets whole rectangles, as with hidden rows.</summary>
        bool HiddenColumn(int column) {
            return false;
        }
    }

    /// <summary>
    /// A sheet of cells under fixed column letters and row numbers. A row is as high as its tallest cell: text
    /// wraps at the column's width and at line breaks, in the big font a cell asks for too (editing shows the terminal's
    /// font). Keys: arrows, PgUp/PgDn, Home (first
    /// column), End (last used column), Ctrl+Home, Ctrl+End, Tab/Shift+Tab, Ctrl with an arrow to the edge of the block of
    /// filled cells; Shift with them selects. Ctrl+Space selects the column, Shift+Space the row (where the terminal tells
    /// it from a blank). Typing replaces a cell, Backspace empties it and starts typing, F2 edits it, Enter moves down
    /// (Shift+Enter up). While editing, Enter/Tab take the text and move on, Esc drops it; after typing, Up/Down take it
    /// too (else they move between its lines); F4 switches the reference at the caret between A1, $A$1, A$1 and $A1.
    /// Alt+Enter or Ctrl+J start a new line in the cell; Ctrl+Enter writes the text into every selected cell, also into
    /// a single one (terminals without enhanced keys send Ctrl+J and Ctrl+Enter alike: in one cell that starts a new line). Del empties the selection; Ctrl+C, Ctrl+X and Ctrl+V copy, cut and paste cells. Enter after a row typed with Tab
    /// goes back to the column the row began in. Mouse: click and drag select, Shift+click extends, a double click edits, the heads
    /// select a column or row, the line after a row's number drags its height (a double click: automatic), the line after a column head drags its width
    /// (a double click fits it to the texts), the mark at the selection's lower right corner drags to fill the cells
    /// beside it, the wheel scrolls.
    /// </summary>
    public sealed class SheetBox : Control, ISplittable {
        const int MinColumnWidth = 3;

        /// <summary>The data; without it the sheet is empty and cannot be edited.</summary>
        public ISheetModel Model { get; set; }
        /// <summary>The width of a column that has none of its own, in cells with the line after it.</summary>
        public int DefaultColumnWidth { get; set; } = 10;
        /// <summary>The cells can be read and selected, not changed.</summary>
        public bool ReadOnly { get; set; }
        /// <summary>The cursor or the selection changed.</summary>
        public event Action CursorChanged;
        /// <summary>Editing started or ended, or the keys changed the edited text (see Editing and EditBuffer).</summary>
        public event Action EditChanged;
        /// <summary>Cells were changed here: first row, first column, last row, last column.</summary>
        public event Action<int, int, int, int> CellsChanged;
        /// <summary>A row's height was dragged: row, screen lines (0: automatic again). With a handler the program keeps the
        /// height (ISheetModel.RowLines); without one the sheet keeps it itself.</summary>
        public event Action<int, int> RowResized;
        /// <summary>The width of a column was changed by dragging: column, width.</summary>
        public event Action<int, int> ColumnResized;
        /// <summary>The right-click menu of a cell: row, column (null: none).</summary>
        public Func<int, int, Menu> CellMenu { get; set; }
        /// <summary>What a pasted cell gets: asked with the target row and column, the source row and column (-1: the text
        /// is not a copy of cells of this sheet) and the text; the result is given to the model. A model with formulas
        /// moves their references here. null: the text as it is.</summary>
        public Func<int, int, int, int, string, string> PasteText { get; set; }

        /// <summary>What the cells are on the clipboard, as "njcalc" or "njdata". Set, Copy gives a Markdown table of what
        /// the cells show (ArtText), Paste reads such tables, and the menu has "Copy for Other Programs". Null: tabs.</summary>
        public string ExchangeKind { get; set; }

        /// <summary>The full part of the cells from (row, column) to (last row, last column), as the program's own file has
        /// them; null: the table says it all.</summary>
        public Func<int, int, int, int, string> CopyFull { get; set; }

        /// <summary>Puts the full part of a pasted object in from (row, column). The part says what it is (Kind, the source
        /// range in Attributes) and whether its table was edited since (Changed). False: the table is pasted instead.</summary>
        public Func<ArtPart, int, int, bool> PasteFull { get; set; }
        /// <summary>
        /// The text that stands for the cells first row, first column, last row, last column in a formula ("A1:B3"). With it,
        /// while a text that starts with "=" is edited, a click or a drag on cells writes their reference at the caret, and
        /// the arrows do after an operator when the edit was started by typing; pointing again replaces the reference just
        /// written. null: clicks and arrows work as for any text.
        /// </summary>
        public Func<int, int, int, int, string> ReferenceText { get; set; }

        /// <summary>Asked when editing ends while another sheet is shown: the program shows the sheet of EditModel again (its
        /// tab, Model and RestoreView). Without it, only the model is put back.</summary>
        public Action ReturnToEdit { get; set; }
        /// <summary>The sheet of the edited cell (null when not editing); Model differs from it while a formula points at
        /// another sheet, and ReferenceText then writes that sheet's name too.</summary>
        public ISheetModel EditModel {
            get { return _input != Input.None ? _editModel : null; }
        }

        /// <summary>The longest text a cell takes from typing or pasting (the limit Excel documents for a cell).</summary>
        public const int MaxCellText = 32767;

        // by the arms of a junction: 1 up, 2 down, 4 left, 8 right
        const string SingleLines = " │││─┘┐┤─└┌├─┴┬┼";
        const string BlockLines = " ███████████████";
        const string DoubleLines = " ║║║═╝╗╣═╚╔╠═╩╦╬";

        /// <summary>A cell of the row being drawn.</summary>
        sealed class ShownCell {
            internal int Column, X, Width, Fill;
            internal SheetCell Cell;
            internal byte Attr;
            internal bool Own;              // shows its own colors: not selected, not marked
        }

        const string RefFollows = "=+-*/^&(,;:<>";     // after these the arrows point at cells

        int _refStart = -1;             // where the reference just written begins in the edited text (-1: none)
        int _refLength;
        int _refRow;                    // the cells it stands for: the corner that stays ...
        int _refCol;
        int _refToRow;                  // ... and the one that moves
        int _refToCol;
        int _handleX = -1;              // the fill mark as drawn (-1: none)
        int _handleY = -1;
        int _fillTop;                   // the cells a release would fill, the selection included
        int _fillLeft;
        int _fillBottom;
        int _fillRight;

        Dictionary<int, int> _widths = new Dictionary<int, int>();
        Dictionary<int, int> _heights = new Dictionary<int, int>();    // rows with a height of their own
        int _sizeRow;                   // Gesture.SizingRow: the row ...
        int _sizeTop;                   // ... and the screen line it starts on
        int _top;                       // first row in view
        int _left;                      // first scrolling column in view
        int _frozenRows;                // the rows and columns that stay in view
        int _frozenColumns;
        int _row;                       // cursor
        int _col;
        int _anchorRow;                 // other corner of the selection
        int _anchorCol;
        /// <summary>Whether a cell is edited and what the arrow keys do then.</summary>
        enum Input {
            None,
            Entering,                   // started by typing (F2 switches): the arrows take the entry and move on
            Editing                     // the arrows move the caret
        }

        /// <summary>What a mouse drag does.</summary>
        enum Gesture {
            None,
            Selecting,
            SelectingRows,              // whole rows, from their numbers
            SelectingColumns,           // whole columns, from their letters
            Pointing,                   // at the cells of a reference in a formula
            Filling,                    // the fill mark
            Sizing,                     // a column's width
            SizingRow                   // a row's height
        }

        Input _input;
        Gesture _drag;
        string _edit = "";
        int _caret;
        ISheetModel _editModel;         // the sheet and cell the editing belongs to: another sheet may be shown
        int _editRow;
        int _editCol;
        ISheetModel _refModel;          // the sheet the reference just written points at
        int _editWidth = 1;             // the width the edited text wraps at, as drawn
        int _sizeColumn;                // Gesture.Sizing: the column
        int _tabStart = -1;             // the column a row of entries moved on with Tab began in: Enter returns there

        /// <summary>What Copy took; give several boxes the same one to copy between their sheets.</summary>
        public SheetClipboard Clipboard { get; set; } = new SheetClipboard();
        /// <summary>The row of sheet names that Ctrl+PgUp and Ctrl+PgDn move (null: these keys pass).</summary>
        public SheetTabs Tabs { get; set; }

        /// <summary>Where the sheet stands now, to be given back to RestoreView when it is shown again.</summary>
        public SheetViewState SaveView() {
            SheetViewState v = new SheetViewState();
            v.Row = _row;
            v.Column = _col;
            v.AnchorRow = _anchorRow;
            v.AnchorColumn = _anchorCol;
            v.Top = _top;
            v.Left = _left;
            v.FrozenRows = _frozenRows;
            v.FrozenColumns = _frozenColumns;
            foreach (KeyValuePair<int, int> w in _widths) {
                v.Widths[w.Key] = w.Value;
            }
            foreach (KeyValuePair<int, int> h in _heights) {
                v.Heights[h.Key] = h.Value;
            }
            return v;
        }

        /// <summary>Puts a sheet's view back after its model was set; null: a sheet that was never shown.</summary>
        public void RestoreView(SheetViewState v) {
            v = v ?? new SheetViewState();
            _row = v.Row;
            _col = v.Column;
            _anchorRow = v.AnchorRow;
            _anchorCol = v.AnchorColumn;
            _top = v.Top;
            _left = v.Left;
            _frozenRows = v.FrozenRows;
            _frozenColumns = v.FrozenColumns;
            _widths.Clear();
            foreach (KeyValuePair<int, int> w in v.Widths) {
                _widths[w.Key] = w.Value;
            }
            _heights.Clear();
            foreach (KeyValuePair<int, int> h in v.Heights) {
                _heights[h.Key] = h.Value;
            }
            if (_input != Input.None && !Away) {        // back on the sheet of the edited cell: the editing goes on there
                _row = _anchorRow = _editRow;
                _col = _anchorCol = _editCol;
            }
        }

        /// <summary>A sheet at a position with a size in cells; set Model before it is drawn.</summary>
        public SheetBox(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <inheritdoc/>
        public Control NewView() {
            SheetBox second = new SheetBox(0, 0, 1, 1);
            second.App = App;
            second.Host = Host;
            second._widths = _widths;
            second._heights = _heights;
            second.Model = Model;
            second.CursorChanged += delegate() {
                if (CursorChanged != null) {
                    CursorChanged();
                }
            };
            second.EditChanged += delegate() {
                if (EditChanged != null) {
                    EditChanged();
                }
            };
            second.CellsChanged += delegate(int r0, int c0, int r1, int c1) {
                if (CellsChanged != null) {
                    CellsChanged(r0, c0, r1, c1);
                }
            };
            if (RowResized != null) {
                second.RowResized += delegate(int row, int lines) {
                    RowResized(row, lines);
                };
            }
            second.ColumnResized += delegate(int column, int width) {
                if (ColumnResized != null) {
                    ColumnResized(column, width);
                }
            };
            second.FreezeChanged += delegate() {
                if (FreezeChanged != null) {
                    FreezeChanged();
                }
            };
            second.SyncView(this);
            second._row = second._anchorRow = _row;
            second._col = second._anchorCol = _col;
            second._top = _top;
            second._left = _left;
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            SheetBox f = (SheetBox)first;
            Model = f.Model;
            DefaultColumnWidth = f.DefaultColumnWidth;
            ReadOnly = f.ReadOnly;
            CellMenu = f.CellMenu;
            PasteText = f.PasteText;
            ReferenceText = f.ReferenceText;
            ReturnToEdit = f.ReturnToEdit;
            Clipboard = f.Clipboard;
            Tabs = f.Tabs;
        }

        /// <summary>The view that loses the keys takes its edited cell over.</summary>
        public void LeaveView() {
            if (_input != Input.None) {
                CommitEdit();
            }
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect Rectangle {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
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
            get { return _input != Input.None; }
        }

        /// <summary>
        /// The text in the edited cell so far ("" when not editing). Setting it (from a formula bar, say) starts editing
        /// when needed and puts the caret at the end; it does not raise EditChanged for the text.
        /// </summary>
        public string EditBuffer {
            get { return _input != Input.None ? _edit : ""; }
            set {
                BeginEdit();
                if (_input == Input.None) {
                    return;
                }
                _edit = value ?? "";
                _caret = _edit.Length;
                _input = Input.Editing;
                _refStart = -1;
            }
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

        /// <summary>The screen lines a row was given here or by the model (0: automatic).</summary>
        public int RowLines(int row) {
            int lines;
            return _heights.TryGetValue(row, out lines) ? lines : Model != null ? Model.RowLines(row) : 0;
        }

        /// <summary>Gives a row a height of its own in screen lines (0: automatic again).</summary>
        public void SetRowLines(int row, int lines) {
            if (lines > 0) {
                _heights[row] = lines;
            } else {
                _heights.Remove(row);
            }
        }

        /// <summary>Takes a dragged height: to the program when it keeps heights, else kept here.</summary>
        void ResizeRow(int row, int lines) {
            if (RowResized != null) {
                RowResized(row, lines);
            } else {
                SetRowLines(row, lines);
            }
        }

        /// <summary>Selects from the anchor cell to the cursor cell and scrolls the cursor into view.</summary>
        public void Select(int anchorRow, int anchorColumn, int row, int column) {
            if (_input != Input.None && !CommitEdit()) {
                return;
            }
            Move(anchorRow, anchorColumn, row, column);
            ShowCursor();
        }

        /// <summary>Puts the cursor on a cell and scrolls it into view.</summary>
        public void GoTo(int row, int column) {
            Select(row, column, row, column);
        }

        string _find = "";              // the text asked for last

        /// <summary>Asks for a text and moves to the next cell that has it.</summary>
        public void AskFind() {
            string x = App.InputBox("Find", "~T~ext", _find);
            if (x == null || x.Length == 0) {
                return;
            }
            _find = x;
            FindNext(false);
        }

        /// <summary>Moves to the next (or previous) cell with the text asked for, row by row, around the end; without one
        /// it asks.</summary>
        public void FindNext(bool back) {
            if (_find.Length == 0) {
                AskFind();
                return;
            }
            int rows = Model != null ? Model.UsedRows : 0;
            int cols = Model != null ? Model.UsedColumns : 0;
            long cells = (long)rows * cols;
            long at = (long)Math.Min(CursorRow, Math.Max(0, rows - 1)) * cols + Math.Min(CursorColumn, Math.Max(0, cols - 1));
            for (long i = 1; i <= cells; i++) {
                long k = ((at + (back ? -i : i)) % cells + cells) % cells;
                int r = (int)(k / cols);
                int c = (int)(k % cols);
                string text = Model.EditText(r, c);
                if (text != null && text.IndexOf(_find, StringComparison.OrdinalIgnoreCase) >= 0) {
                    GoTo(r, c);
                    return;
                }
            }
            App.Message = "Not found: " + _find;
        }

        /// <summary>Starts editing the cursor cell with its text.</summary>
        public void BeginEdit() {
            if (Model == null || ReadOnly || _input != Input.None) {
                return;
            }
            Start(Model.EditText(_row, _col) ?? "", false);
        }

        /// <summary>Whether another sheet than the edited cell's is shown.</summary>
        bool Away {
            get { return _input != Input.None && Model != _editModel; }
        }

        /// <summary>Called before another sheet is shown: true when the editing stays open to point at its cells (a formula
        /// at a place where a reference fits), otherwise the cell is committed; false when it was refused.</summary>
        public bool LeaveSheet() {
            if (Away || Formula && (_refStart >= 0 || RefFollows.IndexOf(_edit[_caret - 1]) >= 0)) {
                return true;
            }
            return CommitEdit();
        }

        /// <summary>Shows the edited cell's sheet again, with the cursor on the cell.</summary>
        void Return() {
            if (!Away) {
                return;
            }
            ISheetModel home = _editModel;
            if (ReturnToEdit != null) {
                ReturnToEdit();
            }
            Model = home;
            _row = _anchorRow = _editRow;
            _col = _anchorCol = _editCol;
            ShowCursor();
        }

        /// <summary>Gives the edited text to the model; false when it refused and the cell stays in editing.</summary>
        public bool CommitEdit() {
            if (_input == Input.None) {
                return true;
            }
            Return();
            if (!Model.SetText(_row, _col, _edit)) {
                return false;
            }
            _input = Input.None;
            Edited();
            if (CellsChanged != null) {
                CellsChanged(_row, _col, _row, _col);
            }
            return true;
        }

        /// <summary>A formula is being edited and references can be pointed at.</summary>
        bool Formula {
            get { return _input != Input.None && ReferenceText != null && _edit.StartsWith("=", StringComparison.Ordinal) && _caret > 0; }
        }

        /// <summary>Writes the reference of a cell (extend: from the corner that stays to it) at the caret, over the one just written.</summary>
        void Point(int row, int column, bool extend) {
            if (_refStart >= 0) {
                _edit = _edit.Remove(_refStart, _refLength);
                _caret = _refStart;
            } else {
                _refStart = _caret;
                extend = false;
            }
            if (!extend || _refModel != Model) {
                _refModel = Model;
                _refRow = row;
                _refCol = column;
            }
            _refToRow = row;
            _refToCol = column;
            string text = ReferenceText(Math.Min(_refRow, row), Math.Min(_refCol, column), Math.Max(_refRow, row), Math.Max(_refCol, column));
            _refLength = text.Length;
            _edit = _edit.Insert(_caret, text);
            _caret += _refLength;
            Edited();
        }

        /// <summary>F4: the reference at the caret becomes $A$1, A$1, $A1 and A1 again.</summary>
        void CycleReference() {
            foreach (Match m in Reference.Matches(_edit)) {
                if (_caret < m.Index || _caret > m.Index + m.Length) {
                    continue;
                }
                bool column = m.Groups[1].Length > 0;
                bool row = m.Groups[3].Length > 0;
                string first = column && row ? "" : row ? "$" : column ? "" : "$";      // before the letters ...
                string second = column && row ? "$" : row ? "" : column ? "" : "$";     // ... and before the number
                string next = Reference.Replace(m.Value, delegate(Match one) {
                    string[] parts = one.Value.Split(':');
                    for (int i = 0; i < parts.Length; i++) {
                        Match cell = CellName.Match(parts[i]);
                        parts[i] = first + cell.Groups[1].Value + second + cell.Groups[2].Value;
                    }
                    return string.Join(":", parts);
                });
                if (_refStart == m.Index) {
                    _refLength = next.Length;
                }
                _edit = _edit.Remove(m.Index, m.Length).Insert(m.Index, next);
                _caret = m.Index + next.Length;
                Edited();
                return;
            }
        }

        static readonly Regex Reference = new Regex(@"(\$?)([A-Z]+)(\$?)[0-9]+(?::\$?[A-Z]+\$?[0-9]+)?");
        static readonly Regex CellName = new Regex(@"^\$?([A-Z]+)\$?([0-9]+)$");

        /// <summary>Writes the edited text into every selected cell, references moved as a paste would.</summary>
        void FillSelection() {
            Return();
            if (!Model.SetText(_row, _col, _edit)) {
                return;
            }
            for (int r = FirstRow; r <= LastRow; r++) {
                for (int c = FirstColumn; c <= LastColumn; c++) {
                    if (r != _row || c != _col) {
                        Model.SetText(r, c, PasteText != null ? PasteText(r, c, _row, _col, _edit) : _edit);
                    }
                }
            }
            _input = Input.None;
            Edited();
            if (CellsChanged != null) {
                CellsChanged(FirstRow, FirstColumn, LastRow, LastColumn);
            }
        }

        /// <summary>The fill mark was let go: the selection's texts repeat into the cells it was dragged over.</summary>
        void Fill() {
            int top = FirstRow;
            int left = FirstColumn;
            int high = LastRow - top + 1;
            int wide = LastColumn - left + 1;
            bool any = false;
            for (int r = _fillTop; r <= _fillBottom; r++) {
                for (int c = _fillLeft; c <= _fillRight && !Model.Hidden(r); c++) {
                    if (r >= top && r <= LastRow && c >= left && c <= LastColumn || Model.HiddenColumn(c)) {
                        continue;
                    }
                    int fromRow = top + ((r - top) % high + high) % high;
                    int fromColumn = left + ((c - left) % wide + wide) % wide;
                    string text = Model.EditText(fromRow, fromColumn) ?? "";
                    Model.SetText(r, c, PasteText != null ? PasteText(r, c, fromRow, fromColumn, text) : text);
                    any = true;
                }
            }
            if (any) {
                Move(_fillTop, _fillLeft, _fillBottom, _fillRight);
                if (CellsChanged != null) {
                    CellsChanged(_fillTop, _fillLeft, _fillBottom, _fillRight);
                }
            }
        }

        /// <summary>True when a cell holds a text.</summary>
        bool Has(int row, int column) {
            return Model != null && !string.IsNullOrEmpty(Model.EditText(row, column));
        }

        /// <summary>Ctrl with an arrow: to the end of the block of filled cells, else to the next filled cell or the used edge.</summary>
        void ToEdge(int down, int right, bool extend) {
            int lastRow = Math.Max(0, (Model != null ? Model.UsedRows : 0) - 1);
            int lastCol = Math.Max(0, (Model != null ? Model.UsedColumns : 0) - 1);
            int r = _row;
            int c = _col;
            bool block = Has(r, c) && r + down >= 0 && c + right >= 0 && Has(r + down, c + right);
            while (r + down >= 0 && c + right >= 0 && (down <= 0 || r < lastRow) && (right <= 0 || c < lastCol)) {
                if (block && !Has(r + down, c + right)) {
                    break;
                }
                r += down;
                c += right;
                if (!block && Has(r, c)) {
                    break;
                }
            }
            Step(r, c, extend);
        }

        /// <summary>A column as wide as its longest text.</summary>
        void FitColumn(int column) {
            int longest = ColumnName(column).Length;
            int rows = Model != null ? Model.UsedRows : 0;
            for (int r = 0; r < rows; r++) {
                SheetCell cell = Model.Cell(r, column);
                string[] lines = (cell.Text ?? "").Split('\n');
                BigFont big = cell.Rows >= 2 ? BigFont.Get(cell.Rows, cell.Bold, cell.Italic) : null;
                for (int i = 0; i < lines.Length; i++) {
                    int w = big != null ? big.Measure(lines[i]) : lines[i].Length;
                    longest = Math.Max(longest, cell.Seal.Mark == '\0' ? w : w + 1);
                }
            }
            SetColumnWidth(column, Math.Min(Area, longest + 1));
            if (ColumnResized != null) {
                ColumnResized(column, ColumnWidth(column));
            }
        }

        /// <summary>The frozen rows or columns changed.</summary>
        public event Action FreezeChanged;

        /// <summary>How many rows at the top stay in view while the others scroll (0: none).</summary>
        public int FrozenRows {
            get { return _frozenRows; }
            set { Freeze(value, _frozenColumns); }
        }

        /// <summary>How many columns at the left stay in view while the others scroll (0: none).</summary>
        public int FrozenColumns {
            get { return _frozenColumns; }
            set { Freeze(_frozenRows, value); }
        }

        /// <summary>Keeps the first rows and columns in view; the rest scrolls behind them.</summary>
        public void Freeze(int rows, int columns) {
            rows = Math.Max(0, rows);
            columns = Math.Max(0, columns);
            if (rows == _frozenRows && columns == _frozenColumns) {
                return;
            }
            _frozenRows = rows;
            _frozenColumns = columns;
            _top = Math.Max(_top, rows);
            _left = Math.Max(_left, columns);
            if (FreezeChanged != null) {
                FreezeChanged();
            }
        }

        /// <summary>The screen columns a column takes: none when it is hidden.</summary>
        int Wide(int column) {
            return Model != null && Model.HiddenColumn(column) ? 0 : ColumnWidth(column);
        }

        /// <summary>Whether a horizontal line lies under a row: a cell of it has one below or a cell of the next row one above.</summary>
        bool LineUnder(int row) {
            int used = Model != null ? Model.UsedColumns : 0;
            for (int c = 0; c < used; c++) {
                if (!Model.HiddenColumn(c) && (Model.Cell(row, c).BottomLine.Line != SheetLine.None || Model.Cell(row + 1, c).TopLine.Line != SheetLine.None)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Whether the first row needs a line above it.</summary>
        bool LineOver(int row) {
            int used = Model != null && row == 0 ? Model.UsedColumns : 0;
            for (int c = 0; c < used; c++) {
                if (!Model.HiddenColumn(c) && Model.Cell(0, c).TopLine.Line != SheetLine.None) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The frozen rows the view has room for: a few lines always stay for the rows that scroll.</summary>
        int PinnedRows {
            get {
                int n = 0, lines = 0, room = Body - Math.Min(3, Body);
                while (n < _frozenRows && lines + RowHeight(n) <= room) {
                    lines += RowHeight(n);
                    n++;
                }
                return n;
            }
        }

        /// <summary>The frozen columns the view has room for: a column's width always stays for the ones that scroll.</summary>
        int PinnedColumns {
            get {
                int n = 0, cells = 0, room = Area - Math.Min(Math.Max(MinColumnWidth, DefaultColumnWidth), Area / 2);
                while (n < _frozenColumns && cells + Wide(n) <= room) {
                    cells += Wide(n);
                    n++;
                }
                return n;
            }
        }

        /// <summary>The first row drawn.</summary>
        int FirstShownRow {
            get { return PinnedRows > 0 ? 0 : _top; }
        }

        /// <summary>The row drawn under a row.</summary>
        int NextRow(int row) {
            return row == PinnedRows - 1 ? Math.Max(_top, PinnedRows) : row + 1;
        }

        /// <summary>The first column drawn.</summary>
        int FirstShownColumn {
            get { return PinnedColumns > 0 ? 0 : _left; }
        }

        /// <summary>The column drawn right of a column.</summary>
        int NextColumn(int column) {
            return column == PinnedColumns - 1 ? Math.Max(_left, PinnedColumns) : column + 1;
        }

        /// <summary>The screen lines the frozen rows take.</summary>
        int FrozenHeight() {
            int lines = 0;
            for (int i = 0; i < PinnedRows && lines < Body; i++) {
                lines += RowHeight(i);
            }
            return Math.Min(lines, Body - 1);
        }

        /// <summary>The screen columns the frozen columns take.</summary>
        int FrozenWidth() {
            int cells = 0;
            for (int i = 0; i < PinnedColumns && cells < Area; i++) {
                cells += Wide(i);
            }
            return Math.Min(cells, Area - 1);
        }

        /// <summary>Ends editing and keeps the cell as it was.</summary>
        public void CancelEdit() {
            if (_input != Input.None) {
                Return();
                _input = Input.None;
                Edited();
            }
        }

        /// <summary>Empties the selected cells.</summary>
        public void ClearSelection() {
            if (Model == null || ReadOnly || _input != Input.None) {
                return;
            }
            Model.Clear(FirstRow, FirstColumn, LastRow, LastColumn);
            if (CellsChanged != null) {
                CellsChanged(FirstRow, FirstColumn, LastRow, LastColumn);
            }
        }

        /// <summary>Puts the selected cells on the clipboard: as an exchange text where ExchangeKind is set, else as
        /// CopyPlain does.</summary>
        public void Copy() {
            Copy(ExchangeKind != null);
        }

        /// <summary>Puts the selected cells on the clipboard for any program: what editing them would show, a tab between
        /// cells, a line per row; a text with a tab, a line break or a quote at its start stands in quotes.</summary>
        public void CopyPlain() {
            Copy(false);
        }

        /// <summary>Copies the selected cells, with tabs or as an exchange text.</summary>
        void Copy(bool exchange) {
            if (Model == null || !CommitEdit()) {
                return;
            }
            // whole columns or rows are selected to their far ends: only the used part is taken then
            int lastRow = LastRow < int.MaxValue - 1 ? LastRow : Math.Max(FirstRow, Model.UsedRows - 1);
            int lastColumn = LastColumn < int.MaxValue - 1 ? LastColumn : Math.Max(FirstColumn, Model.UsedColumns - 1);
            StringBuilder sb = new StringBuilder();
            bool passed = false, begun = false;
            for (int r = FirstRow; r <= lastRow; r++) {
                if (Model.Hidden(r)) {
                    passed = true;
                    continue;
                }
                if (begun) {
                    sb.Append('\n');
                }
                begun = true;
                bool wrote = false;
                for (int c = FirstColumn; c <= lastColumn; c++) {
                    if (Model.HiddenColumn(c)) {
                        passed = true;
                        continue;
                    }
                    string text = Model.EditText(r, c) ?? "";
                    if (wrote) {
                        sb.Append('\t');
                    }
                    wrote = true;
                    if (text.IndexOf('\t') >= 0 || text.IndexOf('\n') >= 0 || text.StartsWith("\"", StringComparison.Ordinal)) {
                        sb.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
                    } else {
                        sb.Append(text);
                    }
                }
            }
            Clipboard.Copied = sb.ToString();
            Clipboard.Cells = null;
            if (exchange) {
                Clipboard.Cells = Clipboard.Copied;
                Clipboard.Copied = Exchange(Clipboard.Cells, FirstRow, FirstColumn, lastRow, lastColumn);
            }
            Clipboard.Row = FirstRow;
            Clipboard.Column = FirstColumn;
            Clipboard.Taken = Clipboard.Copied;
            Clipboard.Source = Model;
            TextClipboard.Set(Clipboard.Copied);
            if (passed) {
                Clipboard.Copied = null;             // rows left out: a paste cannot tell where each line came from
            }
        }

        /// <summary>The exchange text of a range: a table of what its cells show, with the full part below it.</summary>
        string Exchange(string cells, int firstRow, int firstColumn, int lastRow, int lastColumn) {
            string full = CopyFull != null ? CopyFull(firstRow, firstColumn, lastRow, lastColumn) : null;
            if (full == null && firstRow == lastRow && firstColumn == lastColumn) {
                return cells;                   // one plain value is only its text
            }
            List<List<string>> shown = new List<List<string>>();
            for (int r = firstRow; r <= lastRow; r++) {
                if (Model.Hidden(r)) {
                    continue;
                }
                List<string> row = new List<string>();
                for (int c = firstColumn; c <= lastColumn; c++) {
                    if (!Model.HiddenColumn(c)) {
                        row.Add(Model.Cell(r, c).Text ?? "");
                    }
                }
                shown.Add(row);
            }
            string range = "src=" + ColumnName(firstColumn) + (firstRow + 1) + ":" + ColumnName(lastColumn) + (lastRow + 1);
            return ArtText.Compose(ArtText.Table(shown), ExchangeKind, full, range);
        }

        /// <summary>Copy and then empty the selected cells.</summary>
        public void Cut() {
            if (ReadOnly) {
                return;
            }
            Copy();
            ClearSelection();
            Clipboard.Copied = null;             // moved cells keep their references
        }

        /// <summary>Puts the clipboard's cells in from the first selected one; a single value fills the whole selection.</summary>
        public void Paste() {
            Paste(TextClipboard.Get());
        }

        /// <summary>Puts a text of cells (see Copy) in from the first selected one.</summary>
        void Paste(string text) {
            // an empty text pastes only when it is what Copy took from an empty cell
            if (Model == null || ReadOnly || _input != Input.None || text == null || text.Length == 0 && Clipboard.Taken != "") {
                return;
            }
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            bool ours = text == Clipboard.Copied, mine = text == Clipboard.Taken;
            List<List<string>> cells = null;
            if (mine && Clipboard.Cells != null) {
                text = Clipboard.Cells;         // this program's own cells: formulas move as between its sheets
            } else if (ExchangeKind != null) {
                List<ArtPart> parts = ArtText.Read(text);
                if (parts.Count > 0) {
                    if (PasteFull != null && PasteFull(parts[0], FirstRow, FirstColumn)) {
                        return;
                    }
                    text = parts[0].Visible;
                }
                cells = ArtText.Cells(text);
            }
            if (cells == null) {
                cells = Cells(text);
            }
            if (mine && text.EndsWith("\n", StringComparison.Ordinal)) {
                cells.Add(new List<string> { "" });     // Copy ends no line: an empty last row, not a terminator
            }
            int top = FirstRow, left = FirstColumn, rows = cells.Count, columns = 0;
            for (int r = 0; r < cells.Count; r++) {
                columns = Math.Max(columns, cells[r].Count);
            }
            bool fill = rows == 1 && columns == 1;
            if (fill) {
                rows = LastRow - top + 1;
                columns = LastColumn - left + 1;
                // whole columns or rows selected: up to the used part
                rows = Math.Min(rows, Math.Max(1, Model.UsedRows - top));
                columns = Math.Min(columns, Math.Max(1, Model.UsedColumns - left));
            }
            for (int r = 0; r < rows; r++) {
                for (int c = 0; c < columns; c++) {
                    string value = fill ? cells[0][0] : c < cells[r].Count ? cells[r][c] : "";
                    if (value.Length > MaxCellText) {
                        value = value.Substring(0, MaxCellText);
                    }
                    if (PasteText != null) {
                        value = PasteText(top + r, left + c, ours ? Clipboard.Row + (fill ? 0 : r) : -1, ours ? Clipboard.Column + (fill ? 0 : c) : -1, value);
                    }
                    Model.SetText(top + r, left + c, value);
                }
            }
            Move(top, left, top + rows - 1, left + columns - 1);
            if (CellsChanged != null) {
                CellsChanged(top, left, top + rows - 1, left + columns - 1);
            }
        }

        /// <summary>The cells of a text: rows of tab separated values, quoted ones may hold tabs and line breaks.</summary>
        static List<List<string>> Cells(string text) {
            List<List<string>> rows = new List<List<string>>();
            List<string> row = new List<string>();
            StringBuilder cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++) {
                char ch = text[i];
                if (quoted) {
                    if (ch != '"') {
                        cell.Append(ch);
                    } else if (i + 1 < text.Length && text[i + 1] == '"') {
                        cell.Append('"');
                        i++;
                    } else {
                        quoted = false;
                    }
                } else if (ch == '"' && cell.Length == 0) {
                    quoted = true;
                } else if (ch == '\t' || ch == '\n') {
                    row.Add(cell.ToString());
                    cell.Clear();
                    if (ch == '\n') {
                        rows.Add(row);
                        row = new List<string>();
                    }
                } else {
                    cell.Append(ch);
                }
            }
            if (cell.Length > 0 || row.Count > 0 || rows.Count == 0) {
                row.Add(cell.ToString());
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>Opens the editor in the cursor cell.</summary>
        void Start(string text, bool typed) {
            // the selection stays: Ctrl+Enter writes the text into all of it
            _input = typed ? Input.Entering : Input.Editing;
            _editModel = Model;
            _editRow = _row;
            _editCol = _col;
            _refStart = -1;
            _edit = text;
            _caret = text.Length;
            ShowCursor();
            Edited();
        }

        /// <summary>Tells about a change of the editing.</summary>
        void Edited() {
            if (EditChanged != null) {
                EditChanged();
            }
        }

        /// <summary>Where the lines of a text start when it wraps at blanks and line breaks to a width.</summary>
        static List<int> LineStarts(string text, int width) {
            List<int> starts = new List<int>();
            starts.Add(0);
            int start = 0;
            width = Math.Max(1, width);
            while (true) {
                int end = text.IndexOf('\n', start);
                if (end >= 0 && end - start <= width) {
                    start = end + 1;
                } else if (text.Length - start <= width) {
                    return starts;
                } else {
                    int blank = text.LastIndexOf(' ', start + width, width + 1);
                    start = blank >= start ? blank + 1 : start + width;
                }
                starts.Add(start);
            }
        }

        /// <summary>Screen lines of a row: as many as its tallest cell needs, at most the rows in view.</summary>
        int RowHeight(int row) {
            if (Model != null && Model.Hidden(row)) {
                return 0;
            }
            int height = 1;
            int given = RowLines(row);
            int used = Model != null ? given > 0 ? 0 : Model.UsedColumns : 0;
            height = Math.Max(height, given);
            for (int c = 0; c < used && height < Body; c++) {
                SheetCell cell = Model.Cell(row, c);
                string text = cell.Text;
                int w = Wide(c) - (cell.Seal.Mark == '\0' ? 1 : 2);     // a seal keeps its column free
                if (cell.Paint != null && !Model.HiddenColumn(c)) {
                    height = Math.Max(height, cell.PaintRows);
                    continue;
                }
                if (string.IsNullOrEmpty(text) || Model.HiddenColumn(c)) {
                    continue;
                }
                if (cell.Stacked) {
                    BigFont stacked = BigFont.Get(cell.Rows, cell.Bold, cell.Italic);
                    height = Math.Max(height, text.Length * (stacked != null ? stacked.Rows : 1));
                    continue;
                }
                if (cell.Align == SheetAlign.Across) {
                    BigFont across = BigFont.Fit(text, cell.Rows, cell.Bold, int.MaxValue, cell.Italic);
                    height = Math.Max(height, across != null ? across.Rows : 1);
                    continue;
                }
                BigFont big = BigFont.Fit(text, cell.Rows, cell.Bold, w, cell.Italic);
                if (big != null) {
                    height = Math.Max(height, (cell.NoWrap ? 1 : big.Wrap(text, w).Count) * big.Rows);
                    continue;
                }
                if (cell.NoWrap || (text.Length <= w && text.IndexOf('\n') < 0)) {
                    continue;
                }
                List<int> starts = LineStarts(text, w);
                int n = starts.Count;
                if (starts[n - 1] == text.Length && text[text.Length - 1] != '\n') {
                    n--;                // only the blank at the end did not fit
                }
                height = Math.Max(height, n);
            }
            height += (LineUnder(row) ? 1 : 0) + (LineOver(row) ? 1 : 0);
            return Math.Min(height, Body);
        }

        /// <summary>The row at a screen line below the column heads; one above and below the view count too.</summary>
        int RowAt(int y) {
            int line = y - Rectangle.Y - 1;
            if (line < 0) {
                return _top - 1;
            }
            int row = FirstShownRow;
            for (int done = 0; done < Body; row = NextRow(row)) {
                done += RowHeight(row);
                if (line < done) {
                    break;
                }
            }
            return row;
        }

        /// <summary>Sets cursor and anchor, keeping both on the sheet, and tells about a change.</summary>
        void Move(int anchorRow, int anchorColumn, int row, int column) {
            _tabStart = -1;                     // Tab and Enter set it again after their own move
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
            for (int way = r < _row ? -1 : 1; Model != null && Model.Hidden(r); r += way) {
                if (r + way < 0) {
                    r = _row;               // nothing shown above: stay
                    break;
                }
            }
            for (int way = c < _col ? -1 : 1; Model != null && Model.HiddenColumn(c); c += way) {
                if (c + way < 0) {
                    way = 1;                // nothing shown left of it: the first column that is
                }
            }
            Move(extend ? _anchorRow : r, extend ? _anchorCol : c, r, c);
            ShowCursor();
        }

        /// <summary>Screen lines below the column heads.</summary>
        int Body {
            get { return Math.Max(1, Rectangle.H - 1); }
        }

        /// <summary>The width of the row numbers with the line after them.</summary>
        int HeadWidth {
            get { return Math.Max(5, ((long)_top + Body).ToString(CultureInfo.InvariantCulture).Length + 2); }
        }

        /// <summary>The room for cells right of the row numbers.</summary>
        int Area {
            get { return Math.Max(1, Rectangle.W - HeadWidth); }
        }

        /// <summary>Scrolls as little as needed to have the cursor in view.</summary>
        void ShowCursor() {
            Show(_row, _col);
        }

        /// <summary>Scrolls a cell into view.</summary>
        void Show(int row, int column) {
            if (row >= PinnedRows) {
                if (row < _top) {
                    _top = row;
                } else {
                    int high = row;        // the topmost row that still leaves the cursor's row whole
                    int lines = RowHeight(row);
                    int room = Body - FrozenHeight();
                    while (high > _top && lines + RowHeight(high - 1) <= room) {
                        high--;
                        lines += RowHeight(high);
                    }
                    _top = high;
                }
            }
            if (column < PinnedColumns) {
                return;
            }
            if (column < _left) {
                _left = column;
                return;
            }
            int first = column;           // the leftmost column that still leaves the cursor's column whole
            int sum = Wide(column);
            int wide = Area - FrozenWidth();
            while (first > PinnedColumns && sum + Wide(first - 1) <= wide) {
                first--;
                sum += Wide(first);
            }
            _left = Math.Max(_left, first);
        }

        /// <summary>The columns that are at least partly in view.</summary>
        int VisibleColumns() {
            int n = 0;
            for (int x = FrozenWidth(); x < Area; x += Wide(_left + n), n++) {
            }
            return n;
        }

        /// <summary>The column at a screen column, or -1 on the row numbers.</summary>
        int ColumnAt(int x) {
            int cx = Rectangle.X + HeadWidth;
            if (x < cx) {
                return -1;
            }
            int c = FirstShownColumn;
            while (x >= cx + Wide(c)) {
                cx += Wide(c);
                c = NextColumn(c);
            }
            return c;
        }

        /// <summary>The column whose line (the last cell of its head) is at a screen column, or -1.</summary>
        int EdgeAt(int x) {
            int cx = Rectangle.X + HeadWidth;
            for (int c = FirstShownColumn; cx <= x; c = NextColumn(c)) {
                cx += Wide(c);
                if (x == cx - 1 && Wide(c) > 0) {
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
        public override void Draw(Screen s) {
            Rect r = Rectangle;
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
            for (int c = FirstShownColumn; x < r.X + r.W; c = NextColumn(c)) {
                int w = Wide(c);
                if (w == 0) {
                    continue;
                }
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
                    s.Put(x + w - 1, r.Y, c == PinnedColumns - 1 ? (s.Ascii ? '#' : '║') : line, t.ToolHot);
                }
                x += w;
            }
            _handleX = -1;
            _handleY = -1;
            int row = FirstShownRow;
            for (int y = 0; y < rows; row = NextRow(row)) {
                int sy = r.Y + 1 + y;
                int high = Math.Min(RowHeight(row), rows - y);
                y += high;
                if (high == 0) {
                    continue;                   // a hidden row
                }
                DrawRow(s, row, sy, high);
                if (row == PinnedRows - 1) {
                    for (int k = r.X; k < r.X + r.W; k++) {
                        s.SetStyle(k, sy + high - 1, Screen.StyleUnderline);             // and the frozen rows
                    }
                }
            }
            if (_input != Input.None) {
                DrawEditor(s);
            }
        }

        /// <summary>Draws a row: the backgrounds, then the texts, the cells' own colors and the lines.</summary>
        void DrawRow(Screen s, int row, int sy, int high) {
            Rect r = Rectangle;
            Theme t = App.Theme;
            char line = s.Ascii ? '|' : '│';
            bool over = LineOver(row);
            bool under = high > 1 && LineUnder(row);
            int top = sy + (over ? 1 : 0);
            int lines = Math.Max(0, high - (over ? 1 : 0) - (under ? 1 : 0));
            bool rowPicked = row >= FirstRow && row <= LastRow;
            byte h = rowPicked ? t.ListSel : t.ToolHot;
            s.Fill(new Rect(r.X, sy, HeadWidth - 1, high), ' ', h);
            string number = ((long)row + 1).ToString(CultureInfo.InvariantCulture);
            s.Text(r.X + HeadWidth - 2 - number.Length, top, number, h);
            for (int k = 0; k < high; k++) {
                s.Put(r.X + HeadWidth - 1, sy + k, line, t.ToolHot);
            }
            List<ShownCell> shownCells = new List<ShownCell>();
            int x = r.X + HeadWidth;
            for (int c = FirstShownColumn; x < r.X + r.W; c = NextColumn(c)) {
                int w = Wide(c);
                if (w == 0) {
                    continue;
                }
                ShownCell v = new ShownCell();
                v.Column = c;
                v.X = x;
                v.Width = w;
                v.Cell = Model != null ? Model.Cell(row, c) : new SheetCell();
                bool cursor = row == _row && c == _col;
                bool picked = rowPicked && c >= FirstColumn && c <= LastColumn;
                v.Attr = v.Cell.Colored ? v.Cell.Attr : t.Tool;
                if (cursor) {
                    v.Attr = Focused ? t.ListFocusSel : t.ListIdleSel;
                } else if (picked) {
                    v.Attr = t.ListSel;
                }
                v.Own = !cursor && !picked;
                if (_input != Input.None && _refStart >= 0 && _refModel == Model && row >= Math.Min(_refRow, _refToRow) && row <= Math.Max(_refRow, _refToRow)
                    && c >= Math.Min(_refCol, _refToCol) && c <= Math.Max(_refCol, _refToCol)) {
                    v.Attr = t.ListSel;             // the cells the reference in the formula stands for
                    v.Own = false;
                }
                if (_drag == Gesture.Filling && !picked && row >= _fillTop && row <= _fillBottom && c >= _fillLeft && c <= _fillRight) {
                    v.Attr = t.ListIdleSel;         // the cells the fill mark is dragged over
                    v.Own = false;
                }
                if (v.Own && !s.Color256 && (v.Cell.Foreground != null || v.Cell.Background != null)) {
                    int fore = v.Cell.Foreground != null ? Nearest(s, v.Cell.Foreground.Value) : v.Attr & 15;
                    int back = v.Cell.Background != null ? Nearest(s, v.Cell.Background.Value) : v.Attr >> 4;
                    v.Attr = (byte)(back << 4 | fore);
                }
                v.Fill = picked && c < LastColumn || v.Own && v.Cell.Background != null ? Math.Min(w, r.X + r.W - x) : Math.Min(w - 1, r.X + r.W - x);
                s.Fill(new Rect(x, sy, v.Fill, high), v.Cell.Pattern == '\0' ? ' ' : s.Ascii && v.Cell.Pattern > '~' ? '.' : v.Cell.Pattern, v.Attr);
                shownCells.Add(v);
                x += w;
            }
            // the colors behind come first: big text blends its grey steps with them
            for (int i = 0; i < shownCells.Count; i++) {
                ShownCell v = shownCells[i];
                for (int k = 0; k < v.Fill * high; k++) {
                    if (v.Own && v.Cell.Background != null) {
                        s.SetBgRgb(v.X + k % v.Fill, sy + k / v.Fill, v.Cell.Background.Value);
                    }
                }
            }
            for (int i = 0; i < shownCells.Count; i++) {
                if (shownCells[i].Cell.Paint != null) {
                    PaintCell(s, shownCells[i], row, top, lines);
                } else {
                    DrawText(s, shownCells, i, top, lines);
                }
            }
            for (int i = 0; i < shownCells.Count; i++) {
                ShownCell v = shownCells[i];
                for (int k = 0; k < v.Fill * high; k++) {
                    int cx = v.X + k % v.Fill;
                    int cy = sy + k / v.Fill;
                    if (v.Own && v.Cell.Background != null) {
                        s.SetBgRgb(cx, cy, v.Cell.Background.Value);
                    }
                    if (v.Own && v.Cell.Foreground != null && v.Cell.Paint == null) {
                        s.SetFgRgb(cx, cy, v.Cell.Foreground.Value);
                    }
                }
                int gap = v.X + v.Width - 1;
                if (v.Column == PinnedColumns - 1 && gap < r.X + r.W) {
                    for (int k = 0; k < high; k++) {
                        s.Put(gap, sy + k, s.Ascii ? '#' : '║', t.ToolHot);     // where the frozen columns end
                    }
                }
                if (v.Cell.Seal.Mark != '\0' && v.X + v.Width - 2 < r.X + r.W) {
                    s.PutSeal(v.X + v.Width - 2, top, v.Cell.Seal);
                }
                if (row == LastRow && v.Column == LastColumn && Focused && _input == Input.None && !ReadOnly && Model != null && gap < r.X + r.W) {
                    _handleX = gap;             // the fill mark, on the line after the selection
                    _handleY = sy + high - 1;
                    s.Put(_handleX, _handleY, s.Ascii ? '+' : '▪', t.Tool);
                }
            }
            DrawLines(s, row, shownCells, sy, high, over, under);
        }

        /// <summary>Lets the object of a cell draw itself, clipped to what shows of the cell.</summary>
        void PaintCell(Screen s, ShownCell v, int row, int top, int lines) {
            Rect r = Rectangle;
            int right = Math.Min(v.X + v.Width - 1, r.X + r.W);
            Rect clip = s.Clip;
            int x = Math.Max(clip.X, v.X), y = Math.Max(clip.Y, top);
            int w = Math.Min(clip.X + clip.W, right) - x, h = Math.Min(clip.Y + clip.H, top + lines) - y;
            if (w > 0 && h > 0) {
                s.Clip = new Rect(x, y, w, h);
                int whole = Math.Max(lines, RowHeight(row));
                v.Cell.Paint(s, new Rect(v.X, top, v.Width - 1, whole), v.Attr);
                s.Clip = clip;
            }
        }

        /// <summary>Draws the text of one cell of a row; a text across cells reaches over the empty ones after it.</summary>
        void DrawText(Screen s, List<ShownCell> row, int at, int top, int lines) {
            ShownCell v = row[at];
            SheetCell cell = v.Cell;
            string all = cell.Text ?? "";
            int width = v.Width;
            if (cell.Align == SheetAlign.Across) {
                if (all.Length == 0) {
                    return;
                }
                for (int i = at + 1; i < row.Count && row[i].Cell.Align == SheetAlign.Across && string.IsNullOrEmpty(row[i].Cell.Text); i++) {
                    width += row[i].Width;
                }
            }
            width = Math.Min(width, Rectangle.X + Rectangle.W - v.X + 1);
            int room = width - (cell.Seal.Mark == '\0' ? 1 : 2);
            int wrap = cell.Align == SheetAlign.Across ? Math.Max(1, room) : v.Width - (cell.Seal.Mark == '\0' ? 1 : 2);
            bool noWrap = cell.NoWrap || cell.Align == SheetAlign.Across;
            BigFont big = BigFont.Fit(all, cell.Rows, cell.Bold, noWrap && cell.Align == SheetAlign.Across ? int.MaxValue : wrap, cell.Italic);
            bool sealed_ = s.NeedsSeal(big, all.Length > 0 ? all[0] : ' ', cell.Pixels);
            if (sealed_ && s.SealOnly(big)) {
                big = BigFont.Fit(all, cell.Rows, false, wrap);
            }
            if (cell.Stacked) {
                big = BigFont.Fit(all.Length > 0 ? all.Substring(0, 1) : "", cell.Rows, cell.Bold, wrap, cell.Italic);
                noWrap = false;
            }
            List<int> starts = noWrap ? null : cell.Stacked ? Each(all) : big != null ? big.Wrap(all, wrap) : LineStarts(all, wrap);
            int count = starts == null ? 1 : starts.Count;
            int high = big != null ? big.Rows : 1;
            count = Math.Min(count, Math.Max(1, lines / high));
            int free = Math.Max(0, lines - count * high);
            int y = top + (cell.VAlign == SheetVAlign.Bottom ? free : cell.VAlign == SheetVAlign.Middle ? free / 2 : 0);
            for (int k = 0; k < count && lines > 0; k++) {
                string part = all;
                if (starts != null) {
                    int end = k + 1 < starts.Count ? starts[k + 1] : all.Length;
                    part = all.Substring(starts[k], end - starts[k]).TrimEnd(' ', '\n');
                }
                if (big != null) {
                    while (part.Length > 0 && big.Measure(part) > room) {
                        part = part.Substring(0, part.Length - 1);
                    }
                } else {
                    part = Fit(part, room, s.Ascii);
                }
                int length = big != null ? big.Measure(part) : part.Length;
                int tx = v.X;
                if (cell.Align == SheetAlign.Right) {
                    tx = v.X + room - length;
                } else if (cell.Align == SheetAlign.Center || cell.Align == SheetAlign.Across) {
                    tx = v.X + (room - length) / 2;
                }
                if (big != null) {
                    for (int y2 = 0; y2 < big.Rows && k * big.Rows + y2 < lines; y2++) {
                        s.BigRow(tx, y + k * big.Rows + y2, part, big, y2, v.Attr, cell.Smooth, v.Own && cell.Foreground != null ? cell.Foreground.Value : -1, cell.Pixels);
                    }
                    if (sealed_ && v.Own && k == count - 1 && k * big.Rows < lines && part.Length > 0) {
                        s.StyleSeal(tx + length - 1, y + k * big.Rows, cell.Bold, cell.Italic, v.Attr);
                    }
                    continue;
                }
                s.Text(tx, y + k, part, v.Attr);
                int style = (cell.Bold ? Screen.StyleBold : 0) | (cell.Italic ? Screen.StyleItalic : 0)
                    | (cell.Underline ? Screen.StyleUnderline : 0) | (cell.Strike ? Screen.StyleStrike : 0);
                for (int i = 0; style != 0 && i < part.Length; i++) {
                    s.SetStyle(tx + i, y + k, style);
                }
            }
        }

        /// <summary>The starts of a stacked text: every character its own line.</summary>
        static List<int> Each(string text) {
            List<int> starts = new List<int>();
            for (int i = 0; i < Math.Max(1, text.Length); i++) {
                starts.Add(i);
            }
            return starts;
        }

        /// <summary>Draws the lines around the cells of a row: upright ones between the columns, level ones above or below.</summary>
        void DrawLines(Screen s, int row, List<ShownCell> cells, int sy, int high, bool over, bool under) {
            if (Model == null || cells.Count == 0) {
                return;
            }
            // edge 0 lies left of the first shown cell, edge i + 1 right of cell i
            for (int i = -1; i < cells.Count; i++) {
                int x = i < 0 ? cells[0].X - 1 : cells[i].X + cells[i].Width - 1;
                if (x >= Rectangle.X + Rectangle.W) {
                    break;
                }
                SheetBorder upright = Upright(cells, i, row);
                for (int k = over ? 1 : 0; upright.Line != SheetLine.None && k < high - (under ? 1 : 0); k++) {
                    PutLine(s, x, sy + k, 3, upright);
                }
                for (int side = 0; side < 2; side++) {
                    if (side == 0 ? !over : !under) {
                        continue;
                    }
                    int y = side == 0 ? sy : sy + high - 1;
                    SheetBorder left = i >= 0 ? Level(cells[i].Column, row, side) : new SheetBorder();
                    SheetBorder right = i + 1 < cells.Count ? Level(cells[i + 1].Column, row, side) : new SheetBorder();
                    SheetBorder below = side == 1 ? Upright(cells, i, row + 1) : new SheetBorder();
                    int arms = (side == 1 && upright.Line != SheetLine.None ? 1 : 0) | (side == 0 && upright.Line != SheetLine.None || below.Line != SheetLine.None ? 2 : 0)
                        | (left.Line != SheetLine.None ? 4 : 0) | (right.Line != SheetLine.None ? 8 : 0);
                    if ((arms & 12) != 0 || arms == 3) {
                        PutLine(s, x, y, arms, right.Line != SheetLine.None ? right : left.Line != SheetLine.None ? left : upright.Line != SheetLine.None ? upright : below);
                    }
                    if (i + 1 < cells.Count && right.Line != SheetLine.None) {
                        for (int k = cells[i + 1].X; k < cells[i + 1].X + cells[i + 1].Width - 1 && k < Rectangle.X + Rectangle.W; k++) {
                            PutLine(s, k, y, 12, right);
                        }
                    }
                }
            }
        }

        /// <summary>The upright line at an edge of a row: the left cell's right side, else the right cell's left side.</summary>
        SheetBorder Upright(List<ShownCell> cells, int edge, int row) {
            SheetBorder line = edge >= 0 ? Model.Cell(row, cells[edge].Column).RightLine : new SheetBorder();
            if (line.Line == SheetLine.None && edge + 1 < cells.Count) {
                line = Model.Cell(row, cells[edge + 1].Column).LeftLine;
            }
            return line;
        }

        /// <summary>The level line above (side 0) or below (side 1) a cell.</summary>
        SheetBorder Level(int column, int row, int side) {
            if (side == 0) {
                return Model.Cell(row, column).TopLine;
            }
            SheetBorder line = Model.Cell(row, column).BottomLine;
            return line.Line != SheetLine.None ? line : Model.Cell(row + 1, column).TopLine;
        }

        /// <summary>One character of a line; arms: 1 up, 2 down, 4 left, 8 right.</summary>
        void PutLine(Screen s, int x, int y, int arms, SheetBorder border) {
            char c;
            if (s.Ascii) {
                c = (arms & 12) == 0 ? '|' : (arms & 3) != 0 ? '+' : border.Line == SheetLine.Single || border.Line == SheetLine.Dashed ? '-' : '=';
            } else if (border.Line == SheetLine.Double) {
                c = DoubleLines[arms];
            } else if (border.Line == SheetLine.Thick) {
                c = BlockLines[arms];
            } else {
                c = SingleLines[arms];
                if (border.Line == SheetLine.Dashed) {
                    c = (arms & 12) == 0 ? '┊' : (arms & 3) == 0 ? '┄' : c;
                }
            }
            s.Put(x, y, c, App.Theme.Tool);
            if (border.Color != null) {
                if (s.Color256) {
                    s.SetFgRgb(x, y, border.Color.Value);
                } else {
                    s.Put(x, y, c, (byte)(App.Theme.Tool & 0xF0 | Nearest(s, border.Color.Value)));
                }
            }
        }

        /// <summary>The one of the 16 colors closest to an RGB color.</summary>
        static int Nearest(Screen s, int rgb) {
            int[] palette = s.Rgb != null && s.Rgb.Length >= 16 ? s.Rgb : ColorModels.Basic;
            int best = 0;
            long least = long.MaxValue;
            for (int i = 0; i < 16; i++) {
                long red = (rgb >> 16 & 255) - (palette[i] >> 16 & 255);
                long green = (rgb >> 8 & 255) - (palette[i] >> 8 & 255);
                long blue = (rgb & 255) - (palette[i] & 255);
                long far = red * red + green * green + blue * blue;
                if (far < least) {
                    least = far;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Draws the edited text over the neighbours, as wide and high as it needs, with the caret.</summary>
        void DrawEditor(Screen s) {
            Rect r = Rectangle;
            bool away = Away;                   // the text of a cell of another sheet lies on the bottom line
            if (!away && (_row >= PinnedRows && _row < _top || _col >= PinnedColumns && _col < _left)) {
                return;
            }
            int y = r.Y + 1;
            for (int row = FirstShownRow; row < _row && y < r.Y + r.H; row = NextRow(row)) {
                y += RowHeight(row);
            }
            y += LineOver(_row) ? 1 : 0;
            int x = r.X + HeadWidth;
            for (int c = FirstShownColumn; c < _col && x < r.X + r.W; c = NextColumn(c)) {
                x += Wide(c);
            }
            if (away) {
                x = r.X;
                y = r.Y + r.H - 1;
            }
            int room = r.X + r.W - x;
            if (room <= 0 || y >= r.Y + r.H) {
                return;
            }
            int longest = 0;
            string[] paragraphs = _edit.Split('\n');
            for (int i = 0; i < paragraphs.Length; i++) {
                longest = Math.Max(longest, paragraphs[i].Length);
            }
            int w = away ? room : Math.Min(room, Math.Max(ColumnWidth(_col) - 1, longest + 1));
            _editWidth = Math.Max(1, w - 1);                    // the last cell is the caret's
            List<int> starts = LineStarts(_edit, _editWidth);
            int high = Math.Min(Body, starts.Count);
            y = Math.Min(y, r.Y + r.H - high);
            int at = LineOf(starts);
            int first = Math.Max(0, at - high + 1);
            byte field = App.Theme.Input;
            s.Fill(new Rect(x, y, w, high), ' ', field);
            for (int k = 0; k < high; k++) {
                int from = starts[first + k];
                int end = first + k + 1 < starts.Count ? starts[first + k + 1] : _edit.Length;
                for (int i = 0; i < w && from + i < end; i++) {
                    char ch = _edit[from + i];
                    s.Put(x + i, y + k, ch < ' ' || ch == '\x7f' ? ' ' : ch, field);
                }
            }
            if (Focused) {
                s.CursorX = x + Math.Min(w - 1, _caret - starts[at]);
                s.CursorY = y + at - first;
                s.CursorBlock = false;
            }
        }

        /// <summary>The line of the edited text that holds the caret.</summary>
        int LineOf(List<int> starts) {
            int at = starts.Count - 1;
            while (starts[at] > _caret) {
                at--;
            }
            return at;
        }

        /// <summary>Rows at least partly in view.</summary>
        int VisibleRows() {
            int n = 0;
            for (int lines = FrozenHeight(); lines < Body; n++) {
                lines += RowHeight(_top + n);
            }
            return n;
        }

        /// <summary>Vertical scroll state: the used rows and at least one row past the view and the cursor.</summary>
        public void VScroll(out int total, out int top, out int visible) {
            top = _top;
            visible = VisibleRows();
            int used = Model != null ? Model.UsedRows : 0;
            total = (int)Math.Min(int.MaxValue, Math.Max(Math.Max(used, _row + 1L), (long)_top + visible) + 1);
        }

        /// <summary>Scrolls by a bar.</summary>
        public void SetVTop(int top) {
            _top = Math.Max(PinnedRows, top);
        }

        /// <summary>Horizontal scroll state, counted in columns.</summary>
        public void HScroll(out int total, out int left, out int visible) {
            left = _left;
            visible = Math.Max(1, VisibleColumns() - 1);
            int used = Model != null ? Model.UsedColumns : 0;
            total = (int)Math.Min(int.MaxValue, Math.Max(Math.Max(used, _col + 1L), (long)_left + visible) + 1);
        }

        /// <summary>Scrolls by a bar.</summary>
        public void SetHLeft(int left) {
            _left = Math.Max(PinnedColumns, left);
        }

        /// <summary>While a cell is edited it takes every key before the program's bindings.</summary>
        public bool OnKeyFirst(KeyEvent e) {
            if (_input == Input.None) {
                return false;
            }
            EditKey(e);
            return true;
        }

        /// <summary>The keys of the cell editor.</summary>
        void EditKey(KeyEvent e) {
            if (Tabs != null && Tabs.SwitchKey(e)) {
                return;
            }
            bool ctrlV = e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'v' || e.Ch == 'V' || e.Ch == '\x16');
            bool ctrlEnter = (e.Code == KeyCode.Enter && !e.Alt && (e.Ctrl || e.LineFeed))
                || (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'j' || e.Ch == 'J'));
            bool several = _row != _anchorRow || _col != _anchorCol;
            bool fill = ctrlEnter && (several || (e.Code == KeyCode.Enter && !e.LineFeed));     // a LineFeed may be Ctrl+J
            bool newLine = (e.Code == KeyCode.Enter && e.Alt) || (ctrlEnter && !fill);
            if (e.Code == KeyCode.F4 && !e.Ctrl && !e.Alt) {
                CycleReference();
                return;
            }
            if (e.Code == KeyCode.F2 && !e.Ctrl && !e.Alt) {
                switch (_input) {               // the arrows then move the caret, or take the entry over again
                    case Input.Entering:
                        _input = Input.Editing;
                        break;
                    case Input.Editing:
                        _input = Input.Entering;
                        break;
                    case Input.None:
                        break;
                }
                return;
            }
            List<int> starts = LineStarts(_edit, _editWidth);
            int at = LineOf(starts);
            string before = _edit;
            bool arrow = !e.Ctrl && !e.Alt && (e.Code == KeyCode.Up || e.Code == KeyCode.Down || e.Code == KeyCode.Left || e.Code == KeyCode.Right);
            if (arrow && _input == Input.Entering && Formula && (_refStart >= 0 || RefFollows.IndexOf(_edit[_caret - 1]) >= 0)) {
                int row = _refStart >= 0 ? _refToRow : _row;
                int column = _refStart >= 0 ? _refToCol : _col;
                row = Math.Max(0, row + (e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : 0));
                column = Math.Max(0, column + (e.Code == KeyCode.Left ? -1 : e.Code == KeyCode.Right ? 1 : 0));
                Point(row, column, e.Shift);
                Show(row, column);
                return;
            }
            _refStart = -1;
            if (e.Code == KeyCode.Esc) {
                CancelEdit();
            } else if (fill) {
                FillSelection();
            } else if (newLine) {
                _edit = _edit.Insert(_caret, "\n");
                _caret++;
            } else if (e.Code == KeyCode.Enter) {
                if (CommitEdit()) {
                    EnterKey(e.Shift);
                }
            } else if (e.Code == KeyCode.Tab) {
                if (CommitEdit()) {
                    Tab(e.Shift);
                }
            } else if (_input == Input.Entering && arrow) {              // entered by typing: an arrow takes it and moves on
                if (CommitEdit()) {
                    Step(_row + (e.Code == KeyCode.Up ? -1L : e.Code == KeyCode.Down ? 1L : 0L), _col + (e.Code == KeyCode.Left ? -1L : e.Code == KeyCode.Right ? 1L : 0L), false);
                }
            } else if (e.Code == KeyCode.Up || e.Code == KeyCode.Down) {
                int to = at + (e.Code == KeyCode.Up ? -1 : 1);
                if (to >= 0 && to < starts.Count) {
                    int end = to + 1 < starts.Count ? starts[to + 1] - 1 : _edit.Length;
                    _caret = CharPairs.Snap(_edit, Math.Min(end, starts[to] + _caret - starts[at]));
                }
            } else if (e.Code == KeyCode.Left) {
                _caret = _caret > 0 ? CharPairs.Step(_edit, _caret, -1) : 0;
            } else if (e.Code == KeyCode.Right) {
                _caret = _caret < _edit.Length ? CharPairs.Step(_edit, _caret, 1) : _edit.Length;
            } else if (e.Code == KeyCode.Home) {
                _caret = starts[at];
            } else if (e.Code == KeyCode.End) {
                _caret = at + 1 < starts.Count ? starts[at + 1] - 1 : _edit.Length;
            } else if (e.Code == KeyCode.Backspace) {
                if (_caret > 0) {
                    int from = CharPairs.Step(_edit, _caret, -1);
                    _edit = _edit.Remove(from, _caret - from);
                    _caret = from;
                }
            } else if (e.Code == KeyCode.Del) {
                if (_caret < _edit.Length) {
                    _edit = _edit.Remove(_caret, CharPairs.Step(_edit, _caret, 1) - _caret);
                }
            } else if (e.Code == KeyCode.Paste || ctrlV) {
                string raw = (ctrlV ? TextClipboard.Get() : e.Text) ?? "";
                StringBuilder add = new StringBuilder();
                for (int i = 0; i < raw.Length && _edit.Length + add.Length < MaxCellText; i++) {
                    char c = raw[i] == '\t' ? ' ' : raw[i];
                    if (c == '\n' || (c >= ' ' && c != '\x7f')) {
                        add.Append(c);
                    }
                }
                _edit = _edit.Insert(_caret, add.ToString());
                _caret += add.Length;
            } else if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt && e.Ch >= ' ' && e.Ch != '\x7f' && _edit.Length < MaxCellText) {
                _edit = _edit.Insert(_caret, e.Ch.ToString());
                _caret++;
            }
            if (_input != Input.None && _edit != before) {
                Edited();
            }
        }

        /// <summary>One cell along; the column the first Tab of a row left is remembered for Enter.</summary>
        void Tab(bool back) {
            int start = _tabStart >= 0 ? _tabStart : _col;
            Step(_row, back ? _col - 1L : _col + 1L, false);
            _tabStart = start;
        }

        /// <summary>One row on (back: up), to the column a row of Tab entries began in.</summary>
        void EnterKey(bool back) {
            Step(back ? _row - 1L : _row + 1L, _tabStart >= 0 ? _tabStart : _col, false);
        }

        /// <summary>Moving, selecting, emptying and the start of editing.</summary>
        public override bool OnKey(KeyEvent e) {
            if (_input != Input.None) {
                EditKey(e);
                return true;
            }
            if (e.Alt) {
                return false;
            }
            if (Tabs != null && Tabs.SwitchKey(e)) {
                return true;
            }
            if (e.Code == KeyCode.F3 && !e.Ctrl) {
                FindNext(e.Shift);
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && char.ToUpperInvariant(e.Ch) == 'F') {
                AskFind();
                return true;
            }
            if (e.Code == KeyCode.Paste) {
                Paste(e.Text);
                return true;
            }
            if (e.Ctrl && e.Code == KeyCode.Char) {
                char letter = char.ToLowerInvariant(e.Ch);
                if (letter == 'c' || e.Ch == '\x03') {
                    Copy();
                    return true;
                }
                if (letter == 'x' || e.Ch == '\x18') {
                    Cut();
                    return true;
                }
                if (letter == 'v' || e.Ch == '\x16') {
                    Paste();
                    return true;
                }
            }
            // as in Excel a selection has its active cell where it was started: moving and typing go on from there
            bool typing = e.Code == KeyCode.Char && !e.Ctrl;
            if (e.Code != KeyCode.Del && e.Code != KeyCode.Esc && (e.Code != KeyCode.Char || typing) && (!e.Shift || typing || e.Code == KeyCode.Tab || e.Code == KeyCode.Enter)
                && (_row != _anchorRow || _col != _anchorCol)) {
                Move(_row, _col, _anchorRow, _anchorCol);
            }
            int page = Math.Max(1, VisibleRows() - 1);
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
                switch (e.Code) {
                    case KeyCode.Up: ToEdge(-1, 0, e.Shift); return true;
                    case KeyCode.Down: ToEdge(1, 0, e.Shift); return true;
                    case KeyCode.Left: ToEdge(0, -1, e.Shift); return true;
                    case KeyCode.Right: ToEdge(0, 1, e.Shift); return true;
                }
                if (e.Code == KeyCode.Char && e.Ch == ' ') {
                    Move(lastRow, _col, 0, _col);       // the column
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
                case KeyCode.Tab: Tab(e.Shift); return true;
                case KeyCode.Enter: EnterKey(e.Shift); return true;
                case KeyCode.F2: BeginEdit(); return true;
                case KeyCode.Backspace:
                    if (Model != null && !ReadOnly) {
                        Start("", true);
                    }
                    return true;
                case KeyCode.Del: ClearSelection(); return true;
                case KeyCode.Char:
                    if (e.Shift && e.Ch == ' ') {
                        Move(_row, lastCol, _row, 0);   // the row
                        return true;
                    }
                    if (Model != null && !ReadOnly && e.Ch >= ' ' && e.Ch != '\x7f') {
                        Start(e.Ch.ToString(), true);
                        return true;
                    }
                    return false;
            }
            return false;
        }

        /// <summary>The mouse moved with the button down in a gesture begun by a press.</summary>
        void Drag(KeyEvent e, Rect r) {
            switch (_drag) {
                case Gesture.Filling: {
                    int column = ColumnAt(Math.Min(e.X, r.X + r.W - 1));
                    int row = e.Y <= r.Y ? _top : RowAt(Math.Min(e.Y, r.Y + r.H - 1));
                    if (column < 0) {
                        column = _left;
                    }
                    int down = row > LastRow ? row - LastRow : row < FirstRow ? FirstRow - row : 0;
                    int across = column > LastColumn ? column - LastColumn : column < FirstColumn ? FirstColumn - column : 0;
                    _fillTop = down >= across ? Math.Min(FirstRow, row) : FirstRow;     // one direction only
                    _fillBottom = down >= across ? Math.Max(LastRow, row) : LastRow;
                    _fillLeft = down < across ? Math.Min(FirstColumn, column) : FirstColumn;
                    _fillRight = down < across ? Math.Max(LastColumn, column) : LastColumn;
                    break;
                }
                case Gesture.Pointing: {
                    int column = ColumnAt(Math.Min(e.X, r.X + r.W - 1));
                    int row = e.Y <= r.Y ? _top : RowAt(Math.Min(e.Y, r.Y + r.H - 1));
                    if (column >= 0 && (row != _refToRow || column != _refToCol)) {
                        Point(row, column, true);
                    }
                    break;
                }
                case Gesture.SizingRow: {
                    int lines = e.Y - _sizeTop + 1 - (LineOver(_sizeRow) ? 1 : 0) - (LineUnder(_sizeRow) ? 1 : 0);
                    ResizeRow(_sizeRow, Math.Max(1, lines));
                    break;
                }
                case Gesture.Sizing: {
                    int x = r.X + HeadWidth;
                    for (int c = FirstShownColumn; c < _sizeColumn; c = NextColumn(c)) {
                        x += Wide(c);
                    }
                    SetColumnWidth(_sizeColumn, e.X - x + 1);
                    break;
                }
                case Gesture.SelectingRows: {
                    int row = RowAt(Math.Min(e.Y, r.Y + r.H));           // one past the edge scrolls
                    Move(_anchorRow, _anchorCol, Math.Max(0, row), _col);
                    Show(_row, _left);
                    break;
                }
                case Gesture.SelectingColumns: {
                    int column = ColumnAt(Math.Min(e.X, r.X + r.W));
                    Move(_anchorRow, _anchorCol, _row, column < 0 ? Math.Max(0, _left - 1) : column);
                    Show(_top, _col);
                    break;
                }
                case Gesture.Selecting: {
                    int column = ColumnAt(Math.Min(e.X, r.X + r.W));     // one past the edge scrolls
                    int row = RowAt(Math.Min(e.Y, r.Y + r.H));
                    Move(_anchorRow, _anchorCol, row, column < 0 ? _left - 1 : column);
                    ShowCursor();
                    break;
                }
                case Gesture.None:
                    break;
            }
        }

        /// <summary>The button came up: the gesture ends.</summary>
        void Release() {
            Gesture done = _drag;
            _drag = Gesture.None;
            switch (done) {
                case Gesture.Sizing:
                    if (ColumnResized != null) {
                        ColumnResized(_sizeColumn, ColumnWidth(_sizeColumn));
                    }
                    break;
                case Gesture.SizingRow:
                    break;
                case Gesture.Filling:
                    Fill();
                    break;
                case Gesture.Selecting:
                case Gesture.SelectingRows:
                case Gesture.SelectingColumns:
                case Gesture.Pointing:
                case Gesture.None:
                    break;
            }
            if (App.Capture == this) {
                App.Capture = null;
            }
        }

        /// <summary>Selecting, editing, sizing columns and the wheel.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Rectangle;
            if (_drag != Gesture.None) {
                if (e.Mouse == MouseKind.Drag) {
                    Drag(e, r);
                } else if (e.Mouse == MouseKind.Release) {
                    Release();
                }
                return true;
            }
            if (r.Contains(e.X, e.Y) && (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown)) {
                int way = e.Mouse == MouseKind.WheelUp ? -1 : 1;
                for (int shown = 0; shown < 3 && _top + way >= PinnedRows; ) {      // three rows that are shown
                    _top += way;
                    shown += Model != null && Model.Hidden(_top) ? 0 : 1;
                }
                return true;
            }
            if (r.Contains(e.X, e.Y) && (e.Mouse == MouseKind.WheelLeft || e.Mouse == MouseKind.WheelRight)) {
                _left = Math.Max(PinnedColumns, _left + (e.Mouse == MouseKind.WheelLeft ? -1 : 1));
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y)) {
                int c = ColumnAt(e.X);
                int row = e.Y == r.Y ? -1 : RowAt(e.Y);
                if (_input == Input.None && e.X == _handleX && e.Y == _handleY) {
                    _drag = Gesture.Filling;
                    _fillTop = FirstRow;
                    _fillBottom = LastRow;
                    _fillLeft = FirstColumn;
                    _fillRight = LastColumn;
                    App.Capture = this;
                    return true;
                }
                if (_input != Input.None && !Away && row == _row && c == _col) {
                    return true;
                }
                if (row >= 0 && c >= 0 && Formula) {
                    Point(row, c, e.Shift);
                    _drag = Gesture.Pointing;
                    App.Capture = this;
                    return true;
                }
                if (row < 0) {
                    int edge = EdgeAt(e.X);
                    if (edge >= 0 && e.Clicks >= 2) {
                        FitColumn(edge);
                        return true;
                    }
                    if (edge >= 0) {
                        _drag = Gesture.Sizing;
                        _sizeColumn = edge;
                        App.Capture = this;
                        return true;
                    }
                }
                if (c < 0 && row >= 0 && e.X == r.X + HeadWidth - 1) {     // the line after a row's number
                    if (e.Clicks >= 2) {
                        ResizeRow(row, 0);
                        return true;
                    }
                    int top = r.Y + 1;
                    for (int above = FirstShownRow; above != row && top < r.Y + r.H; above = NextRow(above)) {
                        top += RowHeight(above);
                    }
                    _drag = Gesture.SizingRow;
                    _sizeRow = row;
                    _sizeTop = top;
                    App.Capture = this;
                    return true;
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
                    _drag = Gesture.SelectingColumns;
                    App.Capture = this;
                } else if (c < 0) {
                    Move(e.Shift ? _anchorRow : row, wide, row, 0);
                    _drag = Gesture.SelectingRows;
                    App.Capture = this;
                } else {
                    bool again = row == _row && c == _col && e.Clicks >= 2;
                    Move(e.Shift ? _anchorRow : row, e.Shift ? _anchorCol : c, row, c);
                    if (again) {
                        BeginEdit();
                    } else {
                        _drag = Gesture.Selecting;
                        App.Capture = this;
                    }
                }
                return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            Rect r = Rectangle;
            int c = r.Contains(x, y) && y > r.Y ? ColumnAt(x) : -1;
            if (c < 0 || !CommitEdit()) {
                return null;
            }
            int row = RowAt(y);
            if (row < FirstRow || row > LastRow || c < FirstColumn || c > LastColumn) {
                Move(row, c, row, c);
            }
            if (CellMenu != null) {
                return CellMenu(row, c);
            }
            Menu m = new Menu("Cells");
            Entry(m, "Cu~t~", "Ctrl+X", Cut);
            Entry(m, "~C~opy", "Ctrl+C", Copy);
            if (ExchangeKind != null) {
                m.Add("Copy for ~O~ther Programs", "", null, "columns with tabs, for spreadsheets outside").Do(CopyPlain);
            }
            Entry(m, "~P~aste", "Ctrl+V", Paste);
            m.Separator();
            m.Add("~F~ind...", "Ctrl+F", null, "search for text").Do(AskFind);
            m.Separator();
            m.Add("Free~z~e Panes", "", null, "keep the rows above and the columns left of this cell in view").Do(delegate() {
                Freeze(_row, _col);
                _top = PinnedRows;
                _left = PinnedColumns;
            });
            m.Add("U~n~freeze", "", null, "every row and column scrolls again").Do(delegate() { Freeze(0, 0); }).When(delegate() { return _frozenRows > 0 || _frozenColumns > 0; });
            return m;
        }

        /// <summary>Adds an entry with its key to a menu.</summary>
        static void Entry(Menu m, string text, string key, Action run) {
            m.Add(text, key, null, "");
            m.All[m.All.Count - 1].Run = run;
        }

        /// <summary>The cursor cell, or the corners of the selection.</summary>
        public string StatusText() {
            string first = ColumnName(FirstColumn) + ((long)FirstRow + 1).ToString(CultureInfo.InvariantCulture);
            if (FirstRow == LastRow && FirstColumn == LastColumn) {
                return first;
            }
            return first + ":" + ColumnName(LastColumn) + ((long)LastRow + 1).ToString(CultureInfo.InvariantCulture);
        }
    }
}
