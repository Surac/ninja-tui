// A list view (Windows WC_LISTVIEW): one list of items shown as icons (a grid of one-character icons with their
// names below), as a list (names in columns, top to bottom) or as details (a table with column heads; a click on a
// head sorts by that column, again the other way; dragging the line after a head sizes the column). Keys: arrows
// move in the view, PgUp/PgDn, Home/End, Enter activates, letters type ahead; with Multi Space marks, Ctrl+A marks
// all (again: none), Ctrl+click marks one more. Mouse: click selects, double click activates, wheel scrolls.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>How a ListView shows its items.</summary>
    public enum ListViewMode {
        /// <summary>Icons with their text below, in rows.</summary>
        Icons,
        /// <summary>Icon and text, in columns.</summary>
        List,
        /// <summary>One row per item with the cells in columns under heads.</summary>
        Details
    }

    /// <summary>One item: its text (first column), icon and further cells (details columns).</summary>
    public sealed class ListViewItem {
        /// <summary>The item's text (the first column).</summary>
        public string Text { get; set; }
        /// <summary>The one-cell icon of the list and details views (and of the icon view for items without TextIcon).</summary>
        public char Icon { get; set; } = IconPicture.FileSymbol;
        /// <summary>Name of a text icon (TextIcons.Names) for the icon view, drawn 11 x 5 cells large; null: the one-cell Icon.</summary>
        public string TextIcon { get; set; }
        /// <summary>The further cells of the details view.</summary>
        public List<string> Cells { get; } = new List<string>();
        /// <summary>Marked for a multiple selection.</summary>
        public bool Marked { get; set; }
        /// <summary>A value that changed, marked with "•" and colour: 100 just now, falling to 0 as the mark fades</summary>
        public int Heat { get; set; }
        /// <summary>The program's own data.</summary>
        public object Tag { get; set; }

        /// <summary>Item with a text and further cells.</summary>
        public ListViewItem(string text, params string[] cells) {
            Text = text ?? "";
            Cells.AddRange(cells);
        }

        /// <summary>The text of column c (0: the item's text).</summary>
        public string Cell(int c) {
            if (c == 0) {
                return Text;
            }
            return c - 1 < Cells.Count ? Cells[c - 1] : "";
        }
    }

    /// <summary>A list of items with icons: icon, list or details view with sortable columns, single or multiple selection.</summary>
    public sealed class ListView : Control, IChoiceControl {
        /// <summary>The items.</summary>
        public List<ListViewItem> Items { get; set; } = new List<ListViewItem>();
        /// <summary>Heads of the details view (the first is the text)</summary>
        public List<string> Columns { get; } = new List<string>();
        /// <summary>Their widths (missing: 12)</summary>
        public List<int> Widths { get; } = new List<int>();
        /// <summary>How the items are shown.</summary>
        public ListViewMode Mode { get; set; } = ListViewMode.Details;
        /// <summary>Several items can be marked.</summary>
        public bool Multi { get; set; }
        /// <summary>Enter or a double click on an item (SelectedItem).</summary>
        public event EventHandler ItemActivate;
        /// <summary>Gives the items; called by Refresh (null: Items are set directly).</summary>
        public Func<List<ListViewItem>> Source { get; set; }
        /// <summary>Del on an item (null: Del is not the list's).</summary>
        public Action<ListViewItem> DeleteItem { get; set; }
        /// <summary>Ins, or Enter while there are no items (null: none).</summary>
        public Action AddItem { get; set; }
        /// <summary>Right click (the item under the pointer selected first; null: no item)</summary>
        public Func<ListViewItem, Menu> ItemMenu { get; set; }
        /// <summary>Lines shown while there are no items</summary>
        public List<string> EmptyText { get; set; } = new List<string>();
        /// <summary>Sees a key before the list does; true when it took it.</summary>
        public Func<KeyEvent, bool> KeyHook { get; set; }
        /// <summary>-1: in the order of Items</summary>
        public int SortColumn { get; set; } = -1;
        /// <summary>Sort descending.</summary>
        public bool SortDown { get; set; }
        /// <summary>Index in the shown order</summary>
        public int SelectedIndex { get; set; }
        int _top;                       // first shown row (details, icons) or column (list)
        readonly LaneGrip _lane = new LaneGrip();   // mouse on the scroll lane
        int _drag = -1;                 // details: the column whose right edge is dragged
        List<ListViewItem> _shown = new List<ListViewItem>();
        string _typed = "";
        DateTime _typedAt;
        int _lastItem = -1;

        /// <summary>True in the icon view when an item has a text icon: the cells grow to the size of the text icons.</summary>
        bool BigIcons {
            get {
                if (Mode != ListViewMode.Icons) {
                    return false;
                }
                Stats();
                return _bigIcons;
            }
        }

        int _pass;                      // counts the Order calls: the numbers below are made once for each
        int _statsPass = -1;
        bool _bigIcons;                 // some item has a text icon
        int _longest;                   // the longest item text

        /// <summary>Looks at all items once for each Order call (the icon view and the list view ask for these on every cell).</summary>
        void Stats() {
            if (_statsPass == _pass) {
                return;
            }
            _statsPass = _pass;
            _bigIcons = false;
            _longest = 0;
            for (int i = 0; i < Items.Count; i++) {
                ListViewItem it = Items[i];
                if (it.Text.Length > _longest) {
                    _longest = it.Text.Length;
                }
                if (!_bigIcons && it.TextIcon != null && TextIcons.IndexOf(it.TextIcon) >= 0) {
                    _bigIcons = true;
                }
            }
        }

        /// <summary>Width of an icon cell: 12, or the text icon's width and a gap on each side.</summary>
        int IconCell {
            get { return BigIcons ? TextIcons.Width + 2 : 12; }
        }

        /// <summary>List view at a position with a size.</summary>
        public ListView(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>Fetches the items again from Source; the selection keeps its row.</summary>
        public void Refresh() {
            if (Source != null) {
                Items = Source();
            }
            if (SelectedIndex >= Items.Count) {
                SelectedIndex = Math.Max(0, Items.Count - 1);
            }
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            if (ItemMenu == null || !Bounds.Contains(x, y)) {
                return null;
            }
            ListViewItem item = null;
            int k = IndexAt(x, y);
            if (k >= 0) {
                SelectedIndex = k;
                item = SelectedItem;
            }
            return ItemMenu(item);
        }

        /// <summary>The selected item, or null.</summary>
        public ListViewItem SelectedItem {
            get {
                Order();
                return SelectedIndex >= 0 && SelectedIndex < _shown.Count ? _shown[SelectedIndex] : null;
            }
        }

        /// <summary>The items in the order shown (sorted by SortColumn).</summary>
        public List<ListViewItem> Shown {
            get {
                Order();
                return _shown;
            }
        }

        /// <summary>Sorts the shown order.</summary>
        void Order() {
            _pass++;
            if (!OrderCurrent()) {
                int n = Items.Count;
                int c = SortColumn;
                _srcItems = Items.ToArray();
                _srcKeys = new string[n];
                for (int i = 0; c >= 0 && i < n; i++) {
                    _srcKeys[i] = _srcItems[i].Cell(c);
                }
                _srcCol = c;
                _srcDown = SortDown;
                _shown = new List<ListViewItem>(_srcItems);
                if (c >= 0) {
                    SortShown(c);
                }
            }
            if (SelectedIndex >= _shown.Count) {
                SelectedIndex = _shown.Count - 1;
            }
            if (SelectedIndex < 0 && _shown.Count > 0) {
                SelectedIndex = 0;
            }
        }

        ListViewItem[] _srcItems = new ListViewItem[0];     // the items, the sort column's cells and the sort that _shown was made from
        string[] _srcKeys = new string[0];
        int _srcCol = -2;
        bool _srcDown;

        /// <summary>True while _shown still is the order of the items, their cells in the sort column and the sort (a sort of many items takes long).</summary>
        bool OrderCurrent() {
            int n = Items.Count;
            if (_srcCol != SortColumn || _srcDown != SortDown || _srcItems.Length != n) {
                return false;
            }
            int c = SortColumn;
            for (int i = 0; i < n; i++) {
                ListViewItem it = Items[i];
                if (it != _srcItems[i] || (c >= 0 && (object)it.Cell(c) != (object)_srcKeys[i])) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Sorts _shown by column c; each cell is read as a number once, equal cells keep the order of the items.</summary>
        void SortShown(int c) {
            int n = _srcItems.Length;
            int[] idx = new int[n];
            long[] num = new long[n];
            bool[] isNum = new bool[n];
            for (int i = 0; i < n; i++) {
                idx[i] = i;
                isNum[i] = long.TryParse(_srcKeys[i], out num[i]);
            }
            string[] keys = _srcKeys;
            bool down = _srcDown;
            Array.Sort(idx, delegate(int a, int b) {
                int r = isNum[a] && isNum[b] ? num[a].CompareTo(num[b]) : string.Compare(keys[a], keys[b], StringComparison.OrdinalIgnoreCase);
                if (r == 0) {
                    return a.CompareTo(b);
                }
                return down ? -r : r;
            });
            for (int i = 0; i < n; i++) {
                _shown[i] = _srcItems[idx[i]];
            }
        }

        /// <summary>Width of column c.</summary>
        int ColumnWidth(int c) {
            return c < Widths.Count ? Widths[c] : 12;
        }

        /// <summary>Items per column in the list view, per row in the icon view.</summary>
        int PerColumn {
            get { return Math.Max(1, ListLane ? Height - 1 : Height); }
        }

        /// <summary>List mode: the columns do not fit, a horizontal scroll lane takes the last row.</summary>
        bool ListLane {
            get {
                if (Mode != ListViewMode.List || Height < 3) {
                    return false;
                }
                int cols = Math.Max(1, Width / ListColWidth());
                return (_shown.Count + Height - 1) / Math.Max(1, Height) > cols;
            }
        }

        /// <summary>Details and icons: the rows do not fit, a vertical scroll lane takes the last column.</summary>
        bool RowLane {
            get {
                if (Mode == ListViewMode.Details) {
                    return Height >= 4 && _shown.Count > Height - 1;
                }
                if (Mode == ListViewMode.Icons) {
                    int per = Math.Max(1, Width / IconCell);
                    return Height >= 3 && (_shown.Count + per - 1) / per > Math.Max(1, Height / CellRows);
                }
                return false;
            }
        }

        /// <summary>The scroll lane of the current mode: cells, total and visible units, first visible unit; false when none.</summary>
        bool Lane(out int x, out int y, out int len, out int total, out int visible) {
            x = y = len = total = visible = 0;
            if (RowLane) {
                x = Bounds.X + Width - 1;
                if (Mode == ListViewMode.Details) {
                    y = Bounds.Y + 1;
                    len = Height - 1;
                    total = _shown.Count;
                    visible = Height - 1;
                } else {
                    y = Bounds.Y;
                    len = Height;
                    total = (_shown.Count + PerRow - 1) / PerRow;
                    visible = Math.Max(1, Height / CellRows);
                }
                return true;
            }
            if (ListLane) {
                x = Bounds.X;
                y = Bounds.Y + Height - 1;
                len = Width;
                total = (_shown.Count + PerColumn - 1) / PerColumn;
                visible = Math.Max(1, Width / ListColWidth());
                return true;
            }
            return false;
        }

        /// <summary>Width for the items: without the column of a vertical scroll lane.</summary>
        int ItemW {
            get { return RowLane ? Width - 1 : Width; }
        }

        /// <summary>Width of a list-view column: the longest name plus room for the icon and a gap.</summary>
        int ListColWidth() {
            Stats();
            int m = Math.Max(4, _longest + 4 + (Multi ? 4 : 0));     // a Multi view: room for "[X] "
            return Math.Min(m, Math.Max(4, Width - 1));
        }

        /// <summary>Rows of one cell of the icon view: the icon (one row, or the text icon's height) and the name below it.</summary>
        int CellRows {
            get { return BigIcons ? TextIcons.Height + 1 : 2; }
        }

        /// <summary>Icons per row.</summary>
        int PerRow {
            get { return Math.Max(1, ItemW / IconCell); }
        }

        /// <summary>Keeps the selection in view.</summary>
        void Fit() {
            if (Mode == ListViewMode.Details) {
                int rows = Math.Max(1, Height - 1);
                if (SelectedIndex < _top) {
                    _top = SelectedIndex;
                }
                if (SelectedIndex >= _top + rows) {
                    _top = SelectedIndex - rows + 1;
                }
                _top = Math.Max(0, Math.Min(_top, Math.Max(0, _shown.Count - rows)));
            } else if (Mode == ListViewMode.List) {
                int cols = Math.Max(1, Width / ListColWidth());
                int col = Math.Max(0, SelectedIndex) / PerColumn;
                if (col < _top) {
                    _top = col;
                }
                if (col >= _top + cols) {
                    _top = col - cols + 1;
                }
            } else {
                int rows = Math.Max(1, Height / CellRows);
                int row = Math.Max(0, SelectedIndex) / PerRow;
                if (row < _top) {
                    _top = row;
                }
                if (row >= _top + rows) {
                    _top = row - rows + 1;
                }
            }
            _top = Math.Max(0, _top);
        }

        int _seenSelected = -2, _seenItems, _seenWidth, _seenHeight;
        ListViewMode _seenMode;

        /// <summary>For drawing: the selection is scrolled into view when it, the items or the size changed; else the view
        /// stays where the wheel or the scroll lane put it.</summary>
        void Follow() {
            if (SelectedIndex != _seenSelected || _shown.Count != _seenItems || Width != _seenWidth || Height != _seenHeight || Mode != _seenMode) {
                Fit();
                _seenSelected = SelectedIndex;
                _seenItems = _shown.Count;
                _seenWidth = Width;
                _seenHeight = Height;
                _seenMode = Mode;
            }
        }

        /// <summary>Draws the view of the current mode.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Order();
            Follow();
            s.Fill(new Rect(Bounds.X, Bounds.Y, Width, Height), ' ', t.List);
            if (Mode == ListViewMode.Details) {
                DrawDetails(s, t);
            } else if (Mode == ListViewMode.List) {
                DrawList(s, t);
            } else {
                DrawIcons(s, t);
            }
            int lx, ly, ll, lt, lv;
            if (Lane(out lx, out ly, out ll, out lt, out lv)) {
                if (Mode == ListViewMode.List) {
                    s.Fill(new Rect(lx, ly, ll, 1), ' ', t.List);
                    ScrollLane.DrawH(s, t, lx, ly, ll, (t.List >> 4) & 15, lt, _top, lv);
                } else {
                    ScrollLane.DrawV(s, t, lx, ly, ll, (t.List >> 4) & 15, lt, _top, lv);
                }
            }
            if (Focused) {
                s.CursorX = -1;
            }
            if (Items.Count == 0) {
                for (int n = 0; n < EmptyText.Count && n + 1 < Bounds.H; n++) {
                    string line = EmptyText[n];
                    s.Text(Bounds.X + 1, Bounds.Y + 1 + n, line.Length > Bounds.W - 1 ? line.Substring(0, Math.Max(0, Bounds.W - 1)) : line, App.Theme.List);
                }
            }
        }

        /// <summary>
        /// The colour of an item's cells.
        /// Details and list views show the marks of a Multi view in a check column ("[X]"), so only the cursor item gets
        /// the selection colour there; the icon view has no room for it and colours marked items as well.
        /// </summary>
        byte ItemAttr(Theme t, int k) {
            bool marked = Multi && _shown[k].Marked && Mode == ListViewMode.Icons;
            return ListNav.RowAttr(t, k == SelectedIndex || marked, Focused && k == SelectedIndex, t.List);
        }

        /// <summary>The check column of a Multi view ("[X] " or "[ ] "), else "".</summary>
        string Box(int k) {
            if (!Multi) {
                return "";
            }
            return _shown[k].Marked ? "[X] " : "[ ] ";
        }

        /// <summary>A text cut to a width.</summary>
        static string Cut(string s, int w) {
            if (w <= 0) {
                return "";
            }
            return s.Length > w ? s.Substring(0, Math.Max(0, w - 1)) + "…" : s;
        }

        /// <summary>Details: the heads (with ▴/▾ on the sort column), then one row per item.</summary>
        void DrawDetails(Screen s, Theme t) {
            int ncol = Math.Max(1, Columns.Count);
            int x = Bounds.X;
            for (int c = 0; c < ncol && x < Bounds.X + Width; c++) {
                int w = c == ncol - 1 ? Bounds.X + Width - x : ColumnWidth(c);
                string head = c < Columns.Count ? Columns[c] : "";
                if (c == SortColumn) {
                    head += SortDown ? (s.Ascii ? " v" : " ▾") : (s.Ascii ? " ^" : " ▴");
                }
                s.Fill(new Rect(x, Bounds.Y, Math.Min(w, Bounds.X + Width - x), 1), ' ', t.Tab);
                s.Text(x + 1, Bounds.Y, Cut(head, w - 2), t.Tab);
                if (c < ncol - 1 && x + w - 1 < Bounds.X + Width) {
                    s.Put(x + w - 1, Bounds.Y, s.Ascii ? '|' : '│', t.Tab);
                }
                x += w;
            }
            int iw = ItemW;
            int rows = Height - 1;
            for (int i = 0; i < rows; i++) {
                int k = _top + i;
                if (k >= _shown.Count) {
                    break;
                }
                byte a = ItemAttr(t, k);
                s.Fill(new Rect(Bounds.X, Bounds.Y + 1 + i, iw, 1), ' ', a);
                x = Bounds.X;
                for (int c = 0; c < ncol && x < Bounds.X + iw; c++) {
                    int w = c == ncol - 1 ? Bounds.X + iw - x : ColumnWidth(c);
                    string cell = _shown[k].Cell(c);
                    if (c == 0) {
                        cell = Multi ? " " + Box(k) + cell : (_shown[k].Heat > 0 ? (s.Ascii ? '*' : '•') : ' ') + cell;
                    }
                    s.Text(x + (c == 0 ? 0 : 1), Bounds.Y + 1 + i, Cut(cell, w - 1), a);
                    x += w;
                }
                if (_shown[k].Heat > 0 && !(Focused && k == SelectedIndex)) {
                    NjTui.Heat.Paint(s, Bounds.X, Bounds.Y + 1 + i, iw, _shown[k].Heat);
                } else if (_shown[k].Heat >= 75) {
                    for (int j = 0; j < iw; j++) {
                        s.SetStyle(Bounds.X + j, Bounds.Y + 1 + i, Screen.StyleBold);
                    }
                }
            }
        }

        /// <summary>List: names with their icon in columns from top to bottom.</summary>
        void DrawList(Screen s, Theme t) {
            int cw = ListColWidth();
            int per = PerColumn;
            for (int k = _top * per; k < _shown.Count; k++) {
                int col = k / per - _top;
                int x = Bounds.X + col * cw;
                if (x + cw > Bounds.X + Width + 1) {
                    break;
                }
                int y = Bounds.Y + k % per;
                byte a = ItemAttr(t, k);
                string text = Box(k) + _shown[k].Icon + " " + _shown[k].Text;
                s.Fill(new Rect(x, y, Math.Min(cw - 1, Bounds.X + Width - x), 1), ' ', a);
                s.Text(x + 1, y, Cut(text, Math.Min(cw - 2, Bounds.X + Width - x - 1)), a);
                int at = x + 1 + Box(k).Length;
                if (at + 1 < Bounds.X + Width && Box(k).Length + 2 < cw) {
                    s.Picture(at, y, 1, IconPicture.Of(_shown[k].Icon));
                }
            }
        }

        /// <summary>Icons: a grid of cells, the icon in the first row, the name below.</summary>
        void DrawIcons(Screen s, Theme t) {
            int per = PerRow;
            int cr = CellRows;
            int cell = IconCell;
            int rows = Math.Max(1, Height / cr);
            for (int k = _top * per; k < _shown.Count; k++) {
                int row = k / per - _top;
                if (row >= rows) {
                    break;
                }
                int x = Bounds.X + (k % per) * cell;
                int y = Bounds.Y + row * cr;
                byte a = ItemAttr(t, k);
                string name = Cut(_shown[k].Text, cell - 2);
                int ty = y + cr - 1;
                int icon = _shown[k].TextIcon != null ? TextIcons.IndexOf(_shown[k].TextIcon) : -1;
                if (icon >= 0) {
                    byte back = k == SelectedIndex ? a : t.List;
                    s.Fill(new Rect(x + 1, y, cell - 2, cr - 1), ' ', back);
                    TextIcons.Draw(s, x + 1, y, icon, back);
                } else {
                    s.Put(x + cell / 2 - 1, y + (cr - 2) / 2, _shown[k].Icon, k == SelectedIndex ? a : t.List);
                    s.Picture(x + cell / 2 - 1, y + (cr - 2) / 2, 1, IconPicture.Of(_shown[k].Icon));
                }
                s.Fill(new Rect(x + 1, ty, cell - 2, 1), ' ', a);
                s.Text(x + 1 + (cell - 2 - name.Length) / 2, ty, name, a);
            }
        }

        int IChoiceControl.Count {
            get { return _shown.Count; }
        }

        void IChoiceControl.Choose(int index) {
            Move(index);
        }

        /// <summary>The chosen item is another one.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises SelectedIndexChanged.</summary>
        void OnSelectedIndexChanged() {
            if (SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Moves the selection and reports it.</summary>
        void Move(int k) {
            if (_shown.Count == 0) {
                return;
            }
            int old = SelectedIndex;
            SelectedIndex = Math.Max(0, Math.Min(_shown.Count - 1, k));
            Fit();
            if (old != SelectedIndex) {
                OnSelectedIndexChanged();
            }
        }

        /// <summary>Sorts by a column; the same column again turns the order around.</summary>
        public void SortBy(int c) {
            ListViewItem keep = SelectedItem;
            if (SortColumn == c) {
                SortDown = !SortDown;
            } else {
                SortColumn = c;
                SortDown = false;
            }
            Order();
            if (keep != null) {
                SelectedIndex = _shown.IndexOf(keep);
            }
        }

        /// <summary>Keys of the view.</summary>
        public override bool OnKey(KeyEvent e) {
            if (KeyHook != null && KeyHook(e)) {
                return true;
            }
            if (e.Code == KeyCode.Del && !e.Ctrl && !e.Alt && DeleteItem != null && SelectedItem != null) {
                DeleteItem(SelectedItem);
                Refresh();
                return true;
            }
            if (AddItem != null && !e.Ctrl && !e.Alt && (e.Code == KeyCode.Ins || (e.Code == KeyCode.Enter && Items.Count == 0))) {
                AddItem();
                Refresh();
                return true;
            }
            Order();
            int side = Mode == ListViewMode.Details ? 0 : (Mode == ListViewMode.List ? PerColumn : 1);
            int page = Mode == ListViewMode.Details ? Math.Max(1, Height - 2) : Mode == ListViewMode.List ? PerColumn * Math.Max(1, Width / ListColWidth()) : PerRow * Math.Max(1, Height / CellRows);
            if (Multi && e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'A' || e.Ch == 'a')) {
                bool all = true;
                for (int i = 0; i < Items.Count; i++) {
                    all = all && Items[i].Marked;
                }
                for (int i = 0; i < Items.Count; i++) {
                    Items[i].Marked = !all;
                }
                return true;
            }
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Up: Move(SelectedIndex - (Mode == ListViewMode.Icons ? PerRow : 1)); return true;
                case KeyCode.Down: Move(SelectedIndex + (Mode == ListViewMode.Icons ? PerRow : 1)); return true;
                case KeyCode.Left:
                    if (side == 0) {
                        return false;
                    }
                    Move(SelectedIndex - side);
                    return true;
                case KeyCode.Right:
                    if (side == 0) {
                        return false;
                    }
                    Move(SelectedIndex + side);
                    return true;
                case KeyCode.PgUp: Move(SelectedIndex - page); return true;
                case KeyCode.PgDn: Move(SelectedIndex + page); return true;
                case KeyCode.Home: Move(0); return true;
                case KeyCode.End: Move(_shown.Count - 1); return true;
                case KeyCode.Enter:
                    if (ItemActivate != null && SelectedItem != null) {
                        ItemActivate(this, EventArgs.Empty);
                        return true;
                    }
                    return false;
            }
            if (e.Code == KeyCode.Char && e.Ch == ' ' && Multi && SelectedItem != null) {
                SelectedItem.Marked = !SelectedItem.Marked;
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ch > ' ') {
                TypeAhead(e.Ch);
                return true;
            }
            return false;
        }

        /// <summary>Type-ahead over the item texts.</summary>
        void TypeAhead(char c) {
            if ((DateTime.Now - _typedAt).TotalMilliseconds > 1000) {
                _typed = "";
            }
            _typedAt = DateTime.Now;
            bool repeat = _typed.Length == 1 && char.ToUpperInvariant(_typed[0]) == char.ToUpperInvariant(c);
            if (!repeat) {
                _typed += c;
            }
            int first = _typed.Length > 1 ? 0 : 1;
            for (int n = first; n < _shown.Count + first; n++) {
                int k = (SelectedIndex + n) % Math.Max(1, _shown.Count);
                if (_shown[k].Text.StartsWith(_typed, StringComparison.OrdinalIgnoreCase)) {
                    Move(k);
                    return;
                }
            }
        }

        /// <summary>The shown item (index in the shown order) at a screen cell, or -1.</summary>
        public int IndexAt(int x, int y) {
            Order();
            return ItemAt(x, y);
        }

        /// <summary>The item at a screen cell, or -1.</summary>
        int ItemAt(int x, int y) {
            int cx = x - Bounds.X;
            int cy = y - Bounds.Y;
            int k;
            if (cx < 0 || cy < 0 || cx >= Width || cy >= Height) {
                return -1;                      // outside the view (a captured drag)
            }
            if (Mode == ListViewMode.Details) {
                k = _top + cy - 1;
                return cy >= 1 && k < _shown.Count ? k : -1;
            }
            if (Mode == ListViewMode.List) {
                k = (_top + cx / ListColWidth()) * PerColumn + cy;
                return cy < PerColumn && k < _shown.Count ? k : -1;
            }
            if (cx / IconCell >= PerRow) {
                return -1;
            }
            k = (_top + cy / CellRows) * PerRow + cx / IconCell;
            return k < _shown.Count ? k : -1;
        }

        /// <summary>The details column whose head contains a column x (relative), and whether x is on its right edge.</summary>
        int HeadAt(int cx, out bool edge) {
            edge = false;
            int x = 0;
            int ncol = Math.Max(1, Columns.Count);
            for (int c = 0; c < ncol; c++) {
                int w = c == ncol - 1 ? Width - x : ColumnWidth(c);
                if (cx >= x && cx < x + w) {
                    edge = c < ncol - 1 && cx == x + w - 1;
                    return c;
                }
                x += w;
            }
            return -1;
        }

        /// <summary>Clicks, double clicks, heads (sort, size) and the wheel.</summary>
        public override bool OnMouse(KeyEvent e) {
            Order();
            int lx, ly, ll, lt, lv;
            bool lane = Lane(out lx, out ly, out ll, out lt, out lv);
            bool horiz = Mode == ListViewMode.List;
            bool onLane = lane && (horiz ? e.Y == ly && e.X >= lx && e.X < lx + ll : e.X == lx && e.Y >= ly && e.Y < ly + ll);
            int top = _top;
            if (_drag < 0 && (onLane || _lane.Dragging) && _lane.Mouse(e, this, onLane, horiz ? e.X - lx : e.Y - ly, ll, lt, lv, ref top)) {
                _top = top;
                return true;
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                _top = Math.Max(0, _top + (e.Mouse == MouseKind.WheelDown ? 3 : -3));
                int max = Mode == ListViewMode.Details ? Math.Max(0, _shown.Count - (Height - 1)) : _shown.Count;
                _top = Math.Min(_top, max);
                return true;
            }
            if (e.Mouse == MouseKind.Release) {
                if (_drag >= 0) {
                    _drag = -1;
                    if (App.Capture == this) {
                        App.Capture = null;
                    }
                }
                return true;
            }
            if (e.Mouse == MouseKind.Drag && _drag >= 0) {
                int x0 = Bounds.X;
                for (int c = 0; c < _drag; c++) {
                    x0 += ColumnWidth(c);
                }
                while (Widths.Count <= _drag) {
                    Widths.Add(12);
                }
                Widths[_drag] = Math.Max(3, e.X - x0 + 1);
                return true;
            }
            if (e.Mouse != MouseKind.Press) {
                return true;
            }
            if (Mode == ListViewMode.Details && e.Y == Bounds.Y) {
                bool edge;
                int c = HeadAt(e.X - Bounds.X, out edge);
                if (edge) {
                    _drag = c;
                    App.Capture = this;
                } else if (c >= 0) {
                    SortBy(c);
                }
                return true;
            }
            int k = ItemAt(e.X, e.Y);
            if (k < 0) {
                return true;
            }
            if (Multi && e.Ctrl) {
                _shown[k].Marked = !_shown[k].Marked;
                Move(k);
                return true;
            }
            Move(k);
            if (k == _lastItem && e.Clicks >= 2 && ItemActivate != null) {
                ItemActivate(this, EventArgs.Empty);
            }
            _lastItem = k;
            return true;
        }
    }
}
