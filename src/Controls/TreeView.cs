// A tree view (Windows WC_TREEVIEW): nodes with children that open and close. It is a list of the visible nodes
// (ListNav: the program's one list behaviour) drawn with indentation and ▸ / ▾ marks. Keys: Up/Down/PgUp/PgDn/
// Home/End, Right opens a node (again: to its first child), Left closes it (again: to its parent), + and - open and
// close, * opens all below, Enter activates, letters type ahead; mouse: a click on ▸/▾ opens or closes, a click
// selects, a double click activates (or opens and closes a node with children), the wheel scrolls.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The check box of a tree node.</summary>
    public enum TreeCheck {
        /// <summary>No box.</summary>
        None,
        /// <summary>An empty box.</summary>
        Unchecked,
        /// <summary>A checked box.</summary>
        Checked,
        /// <summary>Some of what is below is checked.</summary>
        Mixed
    }

    /// <summary>One node of a tree.</summary>
    public sealed class TreeNode {
        /// <summary>The text of the node.</summary>
        public string Text { get; set; }
        /// <summary>A character before the text ('\0': none)</summary>
        public char Icon { get; set; }
        /// <summary>A changed value: the row is marked with colour, 100 just now, falling to 0</summary>
        public int Heat { get; set; }
        /// <summary>The check box before the node (TreeView.CheckToggled).</summary>
        public TreeCheck Check { get; set; }
        /// <summary>The box cannot be switched; the row shows gray.</summary>
        public bool CheckDisabled { get; set; }
        /// <summary>A short text at the right edge of the row, as a size (null: none); left out where the row is narrow.</summary>
        public string Note { get; set; }
        /// <summary>The child nodes.</summary>
        public List<TreeNode> Children { get; } = new List<TreeNode>();
        /// <summary>The node is expanded.</summary>
        public bool Open {
            get { return _open; }
            set {
                if (_open != value) {
                    _open = value;
                    Version++;
                }
            }
        }
        bool _open;
        /// <summary>Counts changes of any tree (Open, Add); a TreeView builds its rows again when it moved.</summary>
        internal static int Version;
        /// <summary>Shows ▸ before its children exist (TreeView.Expanding fills them)</summary>
        public bool HasLazyChildren { get; set; }
        /// <summary>The parent node (null: a root).</summary>
        public TreeNode Parent { get; set; }
        /// <summary>The program's own data</summary>
        public object Tag { get; set; }
        /// <summary>A second value of the program (a FileTreeWindow keeps the file in Tag and FileLook.Data here).</summary>
        public object Data { get; set; }

        /// <summary>Node with a text.</summary>
        public TreeNode(string text) {
            Text = text ?? "";
        }

        /// <summary>Adds a child; returns it.</summary>
        public TreeNode Add(TreeNode child) {
            child.Parent = this;
            Children.Add(child);
            Version++;
            return child;
        }

        /// <summary>Adds a child with a text; returns it.</summary>
        public TreeNode Add(string text) {
            return Add(new TreeNode(text));
        }

        /// <summary>True when the node can open.</summary>
        public bool Branch {
            get { return Children.Count > 0 || HasLazyChildren; }
        }

        /// <summary>Depth below the root nodes (0 for a root node).</summary>
        public int Depth {
            get {
                int d = 0;
                for (TreeNode p = Parent; p != null; p = p.Parent) {
                    d++;
                }
                return d;
            }
        }
    }

    /// <summary>A tree of nodes that open and close, with keyboard and mouse navigation.</summary>
    public sealed class TreeView : Control {
        /// <summary>The top-level nodes.</summary>
        public List<TreeNode> Roots { get; set; } = new List<TreeNode>();
        /// <summary>Selection and scrolling of the visible rows.</summary>
        public readonly ListNav Nav = new ListNav();
        /// <summary>Enter or a double click on a node (SelectedNode).</summary>
        public event EventHandler ItemActivate;
        /// <summary>Another node is selected (SelectedNode).</summary>
        public event EventHandler AfterSelect;
        /// <summary>A node opens: a chance to fill its children</summary>
        public Action<TreeNode> Expanding { get; set; }
        /// <summary>The user switched the box of a node (Space or a click): the node already has its new state; the program
        /// sets what follows from it, as the boxes above and below.</summary>
        public Action<TreeNode> CheckToggled { get; set; }
        /// <summary>Enter on a branch activates it instead of opening it</summary>
        public bool ActivateBranches { get; set; }
        /// <summary>A branch is to open (true) or close: the program does it (and may build the tree again); null: the node's Open flips</summary>
        public Action<TreeNode, bool> Fold { get; set; }
        /// <summary>RGB text color of row k (-1: the list's), e.g. a file that is not in the project gray</summary>
        public Func<int, int> RowRgb { get; set; }
        /// <summary>The root nodes, built again by Refresh (null: Roots are set directly)</summary>
        public Func<List<TreeNode>> Build { get; set; }
        /// <summary>Enter or a double click on a line, for the program that sets Nav.Activate to it</summary>
        public Action<int> Activate { get; set; }
        /// <summary>Right click on a line (the line is selected first)</summary>
        public Func<int, Menu> LineMenu { get; set; }
        /// <summary>The menu of a right click below the last line (null: none)</summary>
        public Func<Menu> AreaMenu { get; set; }
        /// <summary>Sees a key before the tree does; true when it took it.</summary>
        public Func<KeyEvent, bool> KeyHook { get; set; }
        /// <summary>True when one click on line k activates it at once (a command line, a link); null: a double click does.</summary>
        public Func<int, bool> ClickActivates { get; set; }
        /// <summary>What dragging line k carries (null: the line cannot be dragged); null: no dragging in this tree.</summary>
        public Func<int, object> DragPayload { get; set; }
        /// <summary>A drag is over line k (-1: below the last line, -2: outside the tree) with or without Ctrl: the line to mark (-1: none).</summary>
        public Func<object, int, bool, int> DragOver { get; set; }
        /// <summary>The payload was let go over line k (as for DragOver) with or without Ctrl.</summary>
        public Action<object, int, bool> Drop { get; set; }

        /// <summary>What the left button is doing on a line.</summary>
        enum DragState { None, Pressed, Dragging }

        DragState _dragState = DragState.None;
        object _payload;
        int _pressX, _pressY, _dropRow = -1, _hoverRow = -1;
        UiTimer _hover;                 // opens a closed folder that the drag rests on

        /// <summary>Starts watching a left press on a line that can be dragged.</summary>
        void DragPress(KeyEvent e, int k) {
            if (DragPayload == null || e.Button != 0 || e.Clicks > 1 || k < 0 || k >= _rows.Count) {
                return;
            }
            _payload = DragPayload(k);
            if (_payload == null) {
                return;
            }
            _dragState = DragState.Pressed;
            _pressX = e.X;
            _pressY = e.Y;
            App.Capture = this;
        }

        /// <summary>Follows the mouse after a press: a move to another cell starts the drag, the release drops.</summary>
        bool DragMouse(KeyEvent e) {
            Rebuild();
            bool inside = e.X >= Bounds.X && e.X < Bounds.X + Width && e.Y >= Bounds.Y && e.Y < Bounds.Y + Height;
            int k = Nav.Top + e.Y - Bounds.Y;
            int at = !inside ? -2 : k < _rows.Count ? k : -1;
            if (e.Mouse == MouseKind.Release) {
                DragState was = _dragState;
                object payload = _payload;
                EndDrag();
                if (was == DragState.Dragging && Drop != null) {
                    Drop(payload, at, e.Ctrl);
                }
                return true;
            }
            if (e.Mouse != MouseKind.Drag) {
                if (e.Mouse == MouseKind.Press) {
                    EndDrag();              // the release got lost
                }
                return true;
            }
            switch (_dragState) {
                case DragState.Pressed:
                    if (e.X == _pressX && e.Y == _pressY) {
                        return true;
                    }
                    _dragState = DragState.Dragging;
                    break;
                case DragState.Dragging:
                    break;
                default:
                    return true;
            }
            if (e.Y <= Bounds.Y && Nav.Top > 0) {                           // at an edge the tree scrolls
                Nav.Top--;
                Nav.Fit(false);
            } else if (e.Y >= Bounds.Y + Height - 1 && Nav.Top + Height < _rows.Count) {
                Nav.Top++;
                Nav.Fit(false);
            }
            _dropRow = DragOver != null ? DragOver(_payload, at, e.Ctrl) : at;
            if (at != _hoverRow) {
                _hoverRow = at;
                StopHover();
                if (_dropRow >= 0 && at >= 0 && _rows[at].Branch && !_rows[at].Open) {
                    _hover = App.Every(700, delegate() {
                        StopHover();
                        if (_dragState == DragState.Dragging && _hoverRow >= 0 && _hoverRow < _rows.Count && !_rows[_hoverRow].Open) {
                            SetOpen(_rows[_hoverRow], true);
                        }
                    });
                }
            }
            return true;
        }

        /// <summary>Stops the timer of a resting drag.</summary>
        void StopHover() {
            if (_hover != null) {
                _hover.Stop();
                _hover = null;
            }
        }

        /// <summary>Forgets a press or drag.</summary>
        void EndDrag() {
            _dragState = DragState.None;
            _payload = null;
            _dropRow = -1;
            _hoverRow = -1;
            StopHover();
            App.Message = "";
            if (App.Capture == this) {
                App.Capture = null;
            }
        }

        /// <summary>Sees a mouse event after the tree handled it.</summary>
        public Action<KeyEvent> AfterMouse { get; set; }
        List<TreeNode> _rows = new List<TreeNode>();
        List<TreeNode> _builtRoots;     // the rows were built from this list, with this many roots, at this TreeNode.Version
        int _builtCount = -1;
        int _builtVersion;
        readonly LaneGrip _lane = new LaneGrip();       // mouse on the scroll lane

        /// <summary>The visible nodes in order, one per row; the same list until the tree changes, then a new one.</summary>
        public List<TreeNode> Rows {
            get {
                Rebuild();
                return _rows;
            }
        }

        /// <summary>Tree at a position with a size.</summary>
        public TreeView(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Nav.Selected = 0;
            Nav.Label = delegate(int k) { return k < _rows.Count ? _rows[k].Text : null; };
            Nav.Changed += delegate(int k) {
                if (AfterSelect != null && k >= 0 && k < _rows.Count) {
                    AfterSelect(this, EventArgs.Empty);
                }
            };
            Nav.Activate = delegate(int k) { ActivateRow(k); };
            Nav.Fold = delegate(int k, bool open) { FoldRow(k, open); };
        }

        /// <summary>Builds the tree again from Build; the selection keeps its line.</summary>
        public void Refresh() {
            Roots = Build != null ? Build() : Roots;
            int count = Rows.Count;
            if (Nav.Selected >= count) {
                Nav.Selected = Math.Max(0, count - 1);
            }
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            if (!Bounds.Contains(x, y)) {
                return null;
            }
            int k = Nav.Top + y - Bounds.Y;
            if (k >= Rows.Count) {
                return AreaMenu != null ? AreaMenu() : null;
            }
            if (k < 0 || LineMenu == null) {
                return null;
            }
            Nav.Selected = k;
            return LineMenu(k);
        }

        /// <summary>Adds a root node; returns it.</summary>
        public TreeNode Add(string text) {
            TreeNode n = new TreeNode(text);
            Roots.Add(n);
            TreeNode.Version++;
            return n;
        }

        /// <summary>The selected node, or null.</summary>
        public TreeNode SelectedNode {
            get {
                Rebuild();
                return Nav.Selected >= 0 && Nav.Selected < _rows.Count ? _rows[Nav.Selected] : null;
            }
        }

        /// <summary>Selects a node (its parents open).</summary>
        public void Select(TreeNode n) {
            for (TreeNode p = n.Parent; p != null; p = p.Parent) {
                p.Open = true;
            }
            Rebuild();
            Nav.Move(_rows.IndexOf(n));
        }

        /// <summary>Builds the rows again on the next access: after Children was changed directly (TreeNode.Add, Open and Roots are seen).</summary>
        public void Invalidate() {
            _builtCount = -1;
        }

        /// <summary>The visible nodes in order (kept while Roots, its count and the trees' change count stay the same).</summary>
        void Rebuild() {
            if (_builtRoots == Roots && _builtCount == Roots.Count && _builtVersion == TreeNode.Version) {
                Nav.Count = _rows.Count;
                Nav.Rows = Height;
                return;
            }
            _builtRoots = Roots;
            _builtCount = Roots.Count;
            _builtVersion = TreeNode.Version;
            _rows = new List<TreeNode>();
            for (int i = 0; i < Roots.Count; i++) {
                AddRows(Roots[i]);
            }
            Nav.Count = _rows.Count;
            Nav.Rows = Height;
        }

        /// <summary>A node and, when open, its visible children.</summary>
        void AddRows(TreeNode n) {
            _rows.Add(n);
            if (n.Open) {
                for (int i = 0; i < n.Children.Count; i++) {
                    if (n.Children[i].Parent == null) {
                        n.Children[i].Parent = n;
                    }
                    AddRows(n.Children[i]);
                }
            }
        }

        /// <summary>Opens or closes a node.</summary>
        public void SetOpen(TreeNode n, bool open) {
            if (Fold != null) {
                if (n.Branch && n.Open != open) {
                    Fold(n, open);
                }
                return;
            }
            if (open && !n.Open && Expanding != null) {
                Expanding(n);
            }
            n.Open = open && n.Branch;
            Rebuild();
        }

        /// <summary>Switches the box of a node as the user does: checked to empty, empty or mixed to checked. False when the
        /// node has no box or it cannot be switched.</summary>
        public bool Toggle(TreeNode n) {
            if (n == null || n.Check == TreeCheck.None || n.CheckDisabled) {
                return false;
            }
            n.Check = n.Check == TreeCheck.Checked ? TreeCheck.Unchecked : TreeCheck.Checked;
            CheckToggled?.Invoke(n);
            return true;
        }

        /// <summary>Right/Left on a row: open (or go to the first child) / close (or go to the parent).</summary>
        void FoldRow(int k, bool open) {
            if (k < 0 || k >= _rows.Count) {
                return;
            }
            TreeNode n = _rows[k];
            if (open) {
                if (n.Branch && !n.Open) {
                    SetOpen(n, true);
                } else if (n.Open && n.Children.Count > 0) {
                    Nav.Move(k + 1);
                }
            } else {
                if (n.Open) {
                    SetOpen(n, false);
                } else if (n.Parent != null) {
                    Nav.Move(_rows.IndexOf(n.Parent));
                }
            }
        }

        /// <summary>Enter or a double click: a leaf is activated, a branch opens or closes (unless ActivateBranches).</summary>
        void ActivateRow(int k) {
            if (k < 0 || k >= _rows.Count) {
                return;
            }
            TreeNode n = _rows[k];
            if (n.Branch && !ActivateBranches) {
                SetOpen(n, !n.Open);
                return;
            }
            if (ItemActivate != null) {
                ItemActivate(this, EventArgs.Empty);
            }
        }

        /// <summary>Opens a node and everything below it.</summary>
        void OpenAll(TreeNode n) {
            SetOpen(n, true);
            for (int i = 0; i < n.Children.Count; i++) {
                if (n.Children[i].Branch) {
                    OpenAll(n.Children[i]);
                }
            }
        }

        /// <summary>The text of a row: indentation, the open/close mark, the check box, the icon, the text.</summary>
        public static string RowText(TreeNode n, bool ascii) {
            string mark = n.Branch ? (n.Open ? (ascii ? "-" : "▾") : (ascii ? "+" : "▸")) : " ";
            string box = n.Check == TreeCheck.None ? "" : n.Check == TreeCheck.Checked ? "[x] " : n.Check == TreeCheck.Mixed ? "[-] " : "[ ] ";
            return new string(' ', n.Depth * 2) + mark + " " + box + (n.Icon != '\0' ? n.Icon + " " : "") + n.Text;
        }

        /// <summary>Draws the visible rows and the scroll lane.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rebuild();
            Nav.Follow();
            bool lane = _rows.Count > Height;
            int tw = lane ? Width - 1 : Width;
            for (int i = 0; i < Height; i++) {
                int k = Nav.Top + i;
                byte a = ListNav.RowAttr(t, k == Nav.Selected && k < _rows.Count, Focused || SteeredFocus, t.List);
                s.Fill(new Rect(Bounds.X, Bounds.Y + i, tw, 1), ' ', a);
                if (k < _rows.Count) {
                    string text = RowText(_rows[k], s.Ascii);
                    string note = _rows[k].Note;
                    int room = tw - 1;
                    if (!string.IsNullOrEmpty(note) && room - note.Length - 2 >= 8) {
                        room -= note.Length + 2;       // a blank before the note and one behind it
                    } else {
                        note = null;
                    }
                    if (text.Length > room) {
                        text = text.Substring(0, Math.Max(0, room - 1)) + "…";
                    }
                    bool gray = _rows[k].Check != TreeCheck.None && _rows[k].CheckDisabled && k != Nav.Selected;
                    if (k == _dropRow) {
                        a = t.ButtonFocus;              // where a drag would drop
                        s.Fill(new Rect(Bounds.X, Bounds.Y + i, tw, 1), ' ', a);
                    }
                    byte ink = gray ? (byte)((a & 0xF0) | Color.DarkGray) : a;
                    s.Text(Bounds.X + 1, Bounds.Y + i, text, ink);
                    if (note != null) {
                        s.Text(Bounds.X + tw - 1 - note.Length, Bounds.Y + i, note, ink);
                    }
                    for (int c = 0; gray && t.DisabledRgb >= 0 && c < tw - 1; c++) {
                        s.SetFgRgb(Bounds.X + 1 + c, Bounds.Y + i, t.DisabledRgb);
                    }
                    int mark = _rows[k].Depth * 2;
                    if (_rows[k].Branch && mark < text.Length && mark + 1 < tw) {
                        s.Picture(Bounds.X + 1 + mark, Bounds.Y + i, 1, IconPicture.Of(text[mark]));
                    }
                    int icon = mark + 2 + (_rows[k].Check == TreeCheck.None ? 0 : 4);
                    if (_rows[k].Icon != '\0' && icon < text.Length && icon + 1 < tw) {
                        s.Picture(Bounds.X + 1 + icon, Bounds.Y + i, 1, IconPicture.Of(_rows[k].Icon));
                    }
                    int rgb = RowRgb != null && !gray && !(k == Nav.Selected && Focused) ? RowRgb(k) : -1;
                    for (int c = 0; rgb >= 0 && c < text.Length && c + 1 < tw; c++) {
                        s.SetFgRgb(Bounds.X + 1 + c, Bounds.Y + i, rgb);
                    }
                    if (_rows[k].Heat > 0 && !(k == Nav.Selected && Focused)) {
                        NjTui.Heat.Paint(s, Bounds.X + 1, Bounds.Y + i, Math.Min(text.Length, tw - 1), _rows[k].Heat);
                    }
                }
            }
            if (lane) {
                ScrollLane.DrawV(s, t, Bounds.X + Width - 1, Bounds.Y, Height, (t.List >> 4) & 15, _rows.Count, Nav.Top, Height);
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>True while the filter line that steers this tree has the focus.</summary>
        bool SteeredFocus {
            get {
                if (Parent == null || Parent.Focus == null) {
                    return false;
                }
                InputLine f = Parent.Focus as InputLine;
                return f != null && f.Steers == this;
            }
        }

        /// <summary>Tree keys: + - * and Space (check box) besides the list keys.</summary>
        public override bool OnKey(KeyEvent e) {
            if (_dragState != DragState.None && e.Code == KeyCode.Esc) {
                EndDrag();
                return true;
            }
            if (KeyHook != null && KeyHook(e)) {
                return true;
            }
            Rebuild();
            TreeNode n = SelectedNode;
            if (n != null && e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) {
                if (e.Ch == '+' || e.Ch == '-' || e.Ch == '*' && Fold == null) {
                    if (e.Ch == '*') {
                        OpenAll(n);
                    } else {
                        SetOpen(n, e.Ch == '+');
                    }
                    Nav.Fit(true);              // a key on the selected node shows it
                    return true;
                }
                if (e.Ch == ' ' && n.Check != TreeCheck.None) {
                    Toggle(n);
                    Nav.Fit(true);
                    return true;
                }
            }
            return Nav.Key(e);
        }

        /// <summary>A click on ▸/▾ opens or closes the node; other clicks go to the list behaviour.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (_dragState != DragState.None) {
                return DragMouse(e);
            }
            bool taken = Point(e);
            if (AfterMouse != null) {
                AfterMouse(e);
            }
            return taken;
        }

        /// <summary>The tree's own mouse: wheel, scroll lane, rows.</summary>
        bool Point(KeyEvent e) {
            Rebuild();
            int row = e.Y - Bounds.Y;
            int top = Nav.Top;
            if (_lane.Mouse(e, this, _rows.Count > Height && e.X == Bounds.X + Width - 1, row, Height, _rows.Count, Height, ref top)) {
                Nav.Top = top;
                Nav.Fit(false);
                return true;
            }
            int k = Nav.Top + row;
            if (e.Mouse == MouseKind.Press && e.Button == 0 && row >= 0 && row < Height && k < _rows.Count && ClickActivates != null && Nav.Activate != null
                && ClickActivates(k)) {
                Nav.Selected = k;
                Nav.Activate(k);
                return true;
            }
            if (e.Mouse == MouseKind.Press && row >= 0 && row < Height && k < _rows.Count) {
                TreeNode n = _rows[k];
                int markX = Bounds.X + 1 + n.Depth * 2;
                if (n.Branch && e.X == markX) {
                    Nav.Move(k);
                    SetOpen(n, !n.Open);
                    return true;
                }
                if (e.Button == 0 && n.Check != TreeCheck.None && e.X >= markX + 2 && e.X <= markX + 4) {
                    Nav.Move(k);
                    Toggle(n);
                    return true;
                }
            }
            Nav.Mouse(e, row);
            if (e.Mouse == MouseKind.Press && row >= 0 && row < Height) {
                DragPress(e, k);
            }
            return true;
        }
    }
}
