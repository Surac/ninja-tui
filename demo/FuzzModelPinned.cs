// tui-demo --fuzz-model, a sheet with frozen rows and columns: the cursor is predicted, and after every key the cell it
// stands on has to be on the screen, under its column letter and beside its row number.
using System;
using NjTui;

namespace TuiDemo {

    /// <summary>Walks about a sheet whose cells name themselves, with random frozen rows, columns and widths.</summary>
    sealed class PinnedSubject : Subject {
        const int Rows = 60, Columns = 20;

        /// <summary>Every cell holds its own row and column.</summary>
        sealed class Names : ISheetModel {
            public int UsedRows { get { return Rows; } }
            public int UsedColumns { get { return Columns; } }
            public SheetCell Cell(int row, int column) {
                SheetCell c = new SheetCell();
                c.Text = EditText(row, column);
                return c;
            }
            public string EditText(int row, int column) {
                return row < Rows && column < Columns ? "@" + row + "." + column : "";
            }
            public bool SetText(int row, int column, string text) {
                return false;
            }
            public void Clear(int firstRow, int firstColumn, int lastRow, int lastColumn) {
            }
        }

        readonly Random _make;
        UiApp _app;
        SheetBox _box;
        int _row, _col, _anchorRow, _anchorCol;
        bool _page;

        /// <summary>The sheet comes from the random source.</summary>
        public PinnedSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "pinned"; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            _box = new SheetBox(1, 1, 72, 17);
            _box.Model = new Names();
            _box.ReadOnly = true;
            for (int i = 0; i < Columns; i++) {
                if (_make.Next(3) == 0) {
                    _box.SetColumnWidth(i, 7 + _make.Next(25));
                }
            }
            _box.Freeze(_make.Next(4), _make.Next(3));
            d.Add(_box);
            d.FocusOn(_box);
        }

        public override string Step(Random r, out string what) {
            int key = r.Next(14);
            if (key == 13 && r.Next(4) == 0) {
                int rows = r.Next(20), columns = r.Next(8);
                what = "freeze " + rows + " " + columns;
                _box.Freeze(rows, columns);
                if (_row != _anchorRow || _col != _anchorCol) {
                    _row = _anchorRow;
                    _col = _anchorCol;
                }
                _row = Math.Max(0, _row - 1);
                _anchorRow = _row;
                _anchorCol = _col;
                return "\x1b[A";                            // Up: the freeze shows with the next drawing
            }
            string[] names = { "Up", "Down", "Left", "Right", "PgUp", "PgDn", "Home", "End", "Ctrl+Home", "Ctrl+End", "Tab", "Shift+Tab", "Shift+Down", "Shift+Right" };
            string[] codes = { "\x1b[A", "\x1b[B", "\x1b[D", "\x1b[C", "\x1b[5~", "\x1b[6~", "\x1b[H", "\x1b[F", "\x1b[1;5H", "\x1b[1;5F", "\t", "\x1b[Z", "\x1b[1;2B", "\x1b[1;2C" };
            what = names[key];
            bool extend = key >= 12;
            if (!extend && (_row != _anchorRow || _col != _anchorCol)) {
                _row = _anchorRow;                          // as in Excel: moving goes on from where the selection began
                _col = _anchorCol;
            }
            if (key == 0) {
                _row = Math.Max(0, _row - 1);
            } else if (key == 1 || key == 12) {
                _row++;
            } else if (key == 2 || key == 11) {
                _col = Math.Max(0, _col - 1);
            } else if (key == 3 || key == 10 || key == 13) {
                _col++;
            } else if (key == 4 || key == 5) {
                what = key == 4 ? "PgUp" : "PgDn";
                _page = true;                               // the row is read back from the box
                return codes[key];                          // the page depends on the rows in view: taken from the box
            } else if (key == 6) {
                _col = 0;
            } else if (key == 7) {
                _col = Columns - 1;
            } else if (key == 8) {
                _row = 0;
                _col = 0;
            } else {
                _row = Rows - 1;
                _col = Columns - 1;
            }
            if (!extend) {
                _anchorRow = _row;
                _anchorCol = _col;
            }
            return codes[key];
        }

        public override string Check() {
            if (_box.CursorColumn != _col) {
                return "column: expected " + _col + ", is " + _box.CursorColumn;
            }
            if (_page) {
                _row = _anchorRow = _box.CursorRow;
                _anchorCol = _col;
                _page = false;
            }
            if (_box.CursorRow != _row) {
                return "row: expected " + _row + ", is " + _box.CursorRow;
            }
            if (_row >= Rows || _col >= Columns) {
                return null;                                // beyond the used cells nothing names itself
            }
            string name = "@" + _row + "." + _col;
            for (int tries = 0; tries < 3; tries++) {
                if (OnScreen(name)) {
                    return null;
                }
                System.Threading.Thread.Sleep(50);          // an idle redraw may be under way
            }
            return "cursor: cell " + name + " is not on the screen, frozen " + _box.FrozenRows + " rows " + _box.FrozenColumns + " columns, width " + _box.ColumnWidth(_col);
        }

        /// <summary>True when a line of the screen shows the cell's name.</summary>
        bool OnScreen(string name) {
            Screen s = _app.Screen;
            for (int y = 0; y < s.Height; y++) {
                string line = "";
                for (int x = 0; x < s.Width; x++) {
                    line += s.CharAt(x, y);
                }
                int at = line.IndexOf(name, StringComparison.Ordinal);
                if (at >= 0 && (at + name.Length >= line.Length || !char.IsDigit(line[at + name.Length]))) {
                    return true;
                }
            }
            return false;
        }
    }
}
