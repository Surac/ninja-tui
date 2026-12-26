// A window around a ColumnBox (ColumnBox.cs): title, status line and the right-click menu. The trace window builds on it.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window with a table of text: a shell around a ColumnBox.</summary>
    public class ColumnView : Window {
        /// <summary>The table that fills the window.</summary>
        public readonly ColumnBox Box;

        /// <summary>A viewer under a title with columns; set Count and Rows before it is drawn.</summary>
        public ColumnView(UiApp app, string title, params TextColumn[] columns) {
            App = app;
            Box = new ColumnBox(0, 0, 1, 1, columns);
            Box.App = app;
            Box.Host = this;
            Title = title;
            ColorRole = "tool";
            UseTheme(app.Theme);
        }

        /// <summary>the columns</summary>
        public List<TextColumn> Columns {
            get { return Box.Columns; }
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        ColumnBox Fit() {
            Box.App = App;
            Box.Bounds = Inner;
            return Box;
        }

        /// <summary>the number of rows (below 0: no data, EmptyText says why)</summary>
        public Func<long> Count {
            get { return Box.Count; }
            set { Box.Count = value; }
        }

        /// <summary>count rows from place first on</summary>
        public Func<long, int, List<ColumnRow>> Rows {
            get { return Box.Rows; }
            set { Box.Rows = value; }
        }

        /// <summary>Enter or a double click on a row</summary>
        public Action<ColumnRow> Activate {
            get { return Box.Activate; }
            set { Box.Activate = value; }
        }

        /// <summary>the right-click menu of a row (null: none)</summary>
        public Func<ColumnRow, Menu> RowMenu {
            get { return Box.RowMenu; }
            set { Box.RowMenu = value; }
        }

        /// <summary>the lines shown while there are no rows</summary>
        public Func<List<string>> EmptyText {
            get { return Box.EmptyText; }
            set { Box.EmptyText = value; }
        }

        /// <summary>the status line text for the selected row</summary>
        public Func<ColumnRow, string> RowInfo {
            get { return Box.RowInfo; }
            set { Box.RowInfo = value; }
        }

        /// <summary>Ctrl+G: the place of a typed number</summary>
        public Func<long, long> PlaceOf {
            get { return Box.PlaceOf; }
            set { Box.PlaceOf = value; }
        }

        /// <summary>Ctrl+G: the label of the input box</summary>
        public string GoToLabel {
            get { return Box.GoToLabel; }
            set { Box.GoToLabel = value; }
        }

        /// <summary>the number Ctrl+G suggests for the selected row</summary>
        public Func<ColumnRow, long> NumberOf {
            get { return Box.NumberOf; }
            set { Box.NumberOf = value; }
        }

        /// <summary>the newest row stays in view</summary>
        public bool Follow {
            get { return Box.Follow; }
            set { Box.Follow = value; }
        }

        /// <summary>columns at the left that stay when Left/Right scroll</summary>
        public int FrozenColumns {
            get { return Box.FrozenColumns; }
            set { Box.FrozenColumns = value; }
        }

        /// <summary>a margin column at the left for the marks of rows</summary>
        public bool MarkMargin {
            get { return Box.MarkMargin; }
            set { Box.MarkMargin = value; }
        }

        /// <summary>The selected row (null: none in view).</summary>
        public ColumnRow Selected {
            get { return Box.Selected; }
        }

        /// <summary>The place of the selected row.</summary>
        public long SelectedPlace {
            get { return Box.SelectedPlace; }
        }

        /// <summary>Asks for the count and the rows in view.</summary>
        public void Fetch() {
            Fit().Fetch();
        }

        /// <summary>Selects the row at a place.</summary>
        public void SelectPlace(long place) {
            Fit().SelectPlace(place);
        }

        /// <summary>Keeps the newest row in view again.</summary>
        public void FollowEnd() {
            Fit().FollowEnd();
        }

        /// <summary>Asks for a row number and goes there.</summary>
        public void AskGoTo() {
            Fit().AskGoTo();
        }

        /// <summary>Asks for a text and finds it after the selection.</summary>
        public void AskFind() {
            Fit().AskFind();
        }

        /// <summary>Finds the last searched text again (back: before the selection).</summary>
        public void FindNext(bool back) {
            Fit().FindNext(back);
        }

        /// <summary>The shown cells of a row joined with a separator.</summary>
        public string Line(ColumnRow r, string gap) {
            return Fit().Line(r, gap);
        }

        /// <summary>Copies the selected row to the clipboard.</summary>
        public void CopyRow() {
            Fit().CopyRow();
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Fit().OnKeyFirst(e);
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
            Fit().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Fit().OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Fit().OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
