// A window around a SheetBox (SheetBox.cs): title, scroll bars, status line and the right-click menu.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window with a sheet of cells: a shell around a SheetBox.</summary>
    public class SheetView : Window, ISplitView {
        /// <summary>The sheet that fills the window.</summary>
        public readonly SheetBox Box = new SheetBox(0, 0, 1, 1);

        /// <summary>A sheet with a title; set Model before it is drawn.</summary>
        public SheetView(UiApp app, string title) {
            App = app;
            Box.App = app;
            Box.Host = this;
            Title = title;
            ColorRole = "tool";
            UseTheme(app.Theme);
            VBar = true;
            HBar = true;
            BarsAlways = true;
        }

        /// <summary>The box that holds the view or views, laid into the window as it is now.</summary>
        public SplitBox Splitter {
            get {
                if (_split == null) {
                    _split = new SplitBox(Box);
                }
                _split.App = App;
                _split.Host = this;
                Box.App = App;
                _split.Bounds = Inner;
                _split.Arrange();
                return _split;
            }
        }
        SplitBox _split;

        /// <summary>The view with the keys, laid into the window as it is now.</summary>
        SheetBox Fit() {
            return (SheetBox)Splitter.Current;
        }

        /// <summary>The data; without it the sheet is empty.</summary>
        public ISheetModel Model {
            get { return Box.Model; }
            set { Box.Model = value; }
        }

        /// <summary>The width of a column that has none of its own.</summary>
        public int DefaultColumnWidth {
            get { return Box.DefaultColumnWidth; }
            set { Box.DefaultColumnWidth = value; }
        }

        /// <summary>The cells can be read and selected, not changed.</summary>
        public bool ReadOnly {
            get { return Box.ReadOnly; }
            set { Box.ReadOnly = value; }
        }

        /// <summary>The cursor or the selection changed.</summary>
        public event Action CursorChanged {
            add { Box.CursorChanged += value; }
            remove { Box.CursorChanged -= value; }
        }

        /// <summary>Editing started or ended, or the edited text changed.</summary>
        public event Action EditChanged {
            add { Box.EditChanged += value; }
            remove { Box.EditChanged -= value; }
        }

        /// <summary>Cells were changed here: first row, first column, last row, last column.</summary>
        public event Action<int, int, int, int> CellsChanged {
            add { Box.CellsChanged += value; }
            remove { Box.CellsChanged -= value; }
        }

        /// <summary>The width of a column was changed by dragging: column, width.</summary>
        public event Action<int, int> ColumnResized {
            add { Box.ColumnResized += value; }
            remove { Box.ColumnResized -= value; }
        }

        /// <inheritdoc cref="SheetBox.FrozenRows"/>
        public int FrozenRows {
            get { return Fit().FrozenRows; }
            set { Fit().FrozenRows = value; }
        }

        /// <inheritdoc cref="SheetBox.FrozenColumns"/>
        public int FrozenColumns {
            get { return Fit().FrozenColumns; }
            set { Fit().FrozenColumns = value; }
        }

        /// <inheritdoc cref="SheetBox.FreezeChanged"/>
        public event Action FreezeChanged {
            add { Box.FreezeChanged += value; }
            remove { Box.FreezeChanged -= value; }
        }

        /// <inheritdoc cref="SheetBox.ReferenceText"/>
        public Func<int, int, int, int, string> ReferenceText {
            get { return Box.ReferenceText; }
            set { Box.ReferenceText = value; }
        }

        /// <summary>The right-click menu of a cell: row, column (null: none).</summary>
        public Func<int, int, Menu> CellMenu {
            get { return Box.CellMenu; }
            set { Box.CellMenu = value; }
        }

        /// <summary>Row of the cursor.</summary>
        public int CursorRow {
            get { return Fit().CursorRow; }
        }

        /// <summary>Column of the cursor.</summary>
        public int CursorColumn {
            get { return Fit().CursorColumn; }
        }

        /// <summary>First row of the selection.</summary>
        public int FirstRow {
            get { return Fit().FirstRow; }
        }

        /// <summary>Last row of the selection.</summary>
        public int LastRow {
            get { return Fit().LastRow; }
        }

        /// <summary>First column of the selection.</summary>
        public int FirstColumn {
            get { return Fit().FirstColumn; }
        }

        /// <summary>Last column of the selection.</summary>
        public int LastColumn {
            get { return Fit().LastColumn; }
        }

        /// <summary>A cell is being edited.</summary>
        public bool Editing {
            get { return Fit().Editing; }
        }

        /// <summary>The text in the edited cell; setting it starts editing when needed.</summary>
        public string EditBuffer {
            get { return Fit().EditBuffer; }
            set { Fit().EditBuffer = value; }
        }

        /// <summary>The letters of a column: A to Z, then AA, AB and so on.</summary>
        public static string ColumnName(int column) {
            return SheetBox.ColumnName(column);
        }

        /// <summary>The width of a column in cells, with the line after it.</summary>
        public int ColumnWidth(int column) {
            return Box.ColumnWidth(column);
        }

        /// <summary>Gives a column a width of its own (at least 3).</summary>
        public void SetColumnWidth(int column, int width) {
            Box.SetColumnWidth(column, width);
        }

        /// <summary>Selects from the anchor cell to the cursor cell and scrolls the cursor into view.</summary>
        public void Select(int anchorRow, int anchorColumn, int row, int column) {
            Fit().Select(anchorRow, anchorColumn, row, column);
        }

        /// <summary>Puts the cursor on a cell and scrolls it into view.</summary>
        public void GoTo(int row, int column) {
            Fit().GoTo(row, column);
        }

        /// <summary>Starts editing the cursor cell with its text.</summary>
        public void BeginEdit() {
            Fit().BeginEdit();
        }

        /// <summary>Gives the edited text to the model; false when it refused.</summary>
        public bool CommitEdit() {
            return Fit().CommitEdit();
        }

        /// <summary>Ends editing and keeps the cell as it was.</summary>
        public void CancelEdit() {
            Fit().CancelEdit();
        }

        /// <summary>Empties the selected cells.</summary>
        public void ClearSelection() {
            Fit().ClearSelection();
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Fit().VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Fit().SetVTop(top);
        }

        /// <inheritdoc/>
        public override void HScroll(out int total, out int left, out int visible) {
            Fit().HScroll(out total, out left, out visible);
        }

        /// <inheritdoc/>
        public override void SetHLeft(int left) {
            Fit().SetHLeft(left);
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Fit().OnKeyFirst(e);
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>(App.Status);     // the program's keys, then the window's
            k.Add(new StatusItem("~Ctrl+F~ Find", "key:Ctrl+F"));
            k.Add(new StatusItem("~F3~ Next", "key:F3"));
            return k;
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return Fit().MenuAt(x, y);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Box.StatusText();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Splitter.OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Splitter.OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
