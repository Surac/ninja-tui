// A tree view (Windows WC_TREEVIEW): nodes with children that open and close. It is a list of the visible nodes
// (ListNav: the program's one list behaviour) drawn with indentation and ▸ / ▾ marks. Keys: Up/Down/PgUp/PgDn/
// Home/End, Right opens a node (again: to its first child), Left closes it (again: to its parent), + and - open and
// close, * opens all below, Enter activates, letters type ahead; mouse: a click on ▸/▾ opens or closes, a click
// selects, a double click activates (or opens and closes a node with children), the wheel scrolls.
using System;
using System.Collections.Generic;

namespace NjTui {

    // One node of a tree.
    public sealed class TreeNode {
        public string Text;
        public char Icon;               // a character before the text ('\0': none)
        public List<TreeNode> Children = new List<TreeNode>();
        public bool Open;
        public bool HasLazyChildren;    // shows ▸ before its children exist (TreeView.Expanding fills them)
        public TreeNode Parent;
        public object Tag;              // the program's own data

        // Node with a text.
        public TreeNode(string text) {
            Text = text ?? "";
        }

        // Adds a child; returns it.
        public TreeNode Add(TreeNode child) {
            child.Parent = this;
            Children.Add(child);
            return child;
        }

        // Adds a child with a text; returns it.
        public TreeNode Add(string text) {
            return Add(new TreeNode(text));
        }

        // True when the node can open.
        public bool Branch {
            get { return Children.Count > 0 || HasLazyChildren; }
        }

        // Depth below the root nodes (0 for a root node).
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

    public sealed class TreeView : Control {
        public List<TreeNode> Roots = new List<TreeNode>();
        public readonly ListNav Nav = new ListNav();
        public Action<TreeNode> Activate;       // Enter or a double click on a node without children (or any node with ActivateBranches)
        public Action<TreeNode> SelectionChanged;
        public Action<TreeNode> Expanding;      // a node opens: a chance to fill its children
        public bool ActivateBranches;           // Enter on a branch activates it instead of opening it
        public Action<TreeNode, bool> Fold;     // a branch is to open (true) or close: the program does it (and may build the tree again); null: the node's Open flips
        public Func<int, int> RowRgb;           // RGB text color of row k (-1: the list's), e.g. a file that is not in the project gray
        List<TreeNode> _rows = new List<TreeNode>();
        readonly LaneGrip _lane = new LaneGrip();       // mouse on the scroll lane

        // The visible nodes in order, one per row; a new list after every change of the tree.
        public List<TreeNode> Rows {
            get {
                Rebuild();
                return _rows;
            }
        }

        // Tree at a position with a size.
        public TreeView(int x, int y, int w, int h) {
            RX = x;
            RY = y;
            W = w;
            H = h;
            Nav.Selected = 0;
            Nav.Label = delegate(int k) { return k < _rows.Count ? _rows[k].Text : null; };
            Nav.Changed = delegate(int k) {
                if (SelectionChanged != null && k >= 0 && k < _rows.Count) {
                    SelectionChanged(_rows[k]);
                }
            };
            Nav.Activate = delegate(int k) { ActivateRow(k); };
            Nav.Fold = delegate(int k, bool open) { FoldRow(k, open); };
        }

        // Adds a root node; returns it.
        public TreeNode Add(string text) {
            TreeNode n = new TreeNode(text);
            Roots.Add(n);
            return n;
        }

        // The selected node, or null.
        public TreeNode Selected {
            get {
                Rebuild();
                return Nav.Selected >= 0 && Nav.Selected < _rows.Count ? _rows[Nav.Selected] : null;
            }
        }

        // Selects a node (its parents open).
        public void Select(TreeNode n) {
            for (TreeNode p = n.Parent; p != null; p = p.Parent) {
                p.Open = true;
            }
            Rebuild();
            Nav.Move(_rows.IndexOf(n));
        }

        // The visible nodes in order.
        void Rebuild() {
            _rows = new List<TreeNode>();
            for (int i = 0; i < Roots.Count; i++) {
                AddRows(Roots[i]);
            }
            Nav.Count = _rows.Count;
            Nav.Rows = H;
        }

        // A node and, when open, its visible children.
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

        // Opens or closes a node.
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

        // Right/Left on a row: open (or go to the first child) / close (or go to the parent).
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

        // Enter or a double click: a leaf is activated, a branch opens or closes (unless ActivateBranches).
        void ActivateRow(int k) {
            if (k < 0 || k >= _rows.Count) {
                return;
            }
            TreeNode n = _rows[k];
            if (n.Branch && !ActivateBranches) {
                SetOpen(n, !n.Open);
                return;
            }
            if (Activate != null) {
                Activate(n);
            }
        }

        // Opens a node and everything below it.
        void OpenAll(TreeNode n) {
            SetOpen(n, true);
            for (int i = 0; i < n.Children.Count; i++) {
                if (n.Children[i].Branch) {
                    OpenAll(n.Children[i]);
                }
            }
        }

        // The text of a row: indentation, the open/close mark, the icon, the text.
        public static string RowText(TreeNode n, bool ascii) {
            string mark = n.Branch ? (n.Open ? (ascii ? "-" : "▾") : (ascii ? "+" : "▸")) : " ";
            return new string(' ', n.Depth * 2) + mark + " " + (n.Icon != '\0' ? n.Icon + " " : "") + n.Text;
        }

        // Draws the visible rows and the scroll lane.
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rebuild();
            Nav.Fit(true);
            bool lane = _rows.Count > H;
            int tw = lane ? W - 1 : W;
            for (int i = 0; i < H; i++) {
                int k = Nav.Top + i;
                byte a = ListNav.RowAttr(t, k == Nav.Selected && k < _rows.Count, Focused || SteeredFocus, t.List);
                s.Fill(new Rect(Bounds.X, Bounds.Y + i, tw, 1), ' ', a);
                if (k < _rows.Count) {
                    string text = RowText(_rows[k], s.Ascii);
                    if (text.Length > tw - 1) {
                        text = text.Substring(0, Math.Max(0, tw - 2)) + "…";
                    }
                    s.Text(Bounds.X + 1, Bounds.Y + i, text, a);
                    int rgb = RowRgb != null && !(k == Nav.Selected && Focused) ? RowRgb(k) : -1;
                    for (int c = 0; rgb >= 0 && c < text.Length && c + 1 < tw; c++) {
                        s.SetFgRgb(Bounds.X + 1 + c, Bounds.Y + i, rgb);
                    }
                }
            }
            if (lane) {
                ScrollLane.DrawV(s, t, App.Workbench, Bounds.X + W - 1, Bounds.Y, H, (t.List >> 4) & 15, _rows.Count, Nav.Top, H);
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        // True while the filter line that steers this tree has the focus.
        bool SteeredFocus {
            get {
                if (Owner == null || Owner.Focus == null) {
                    return false;
                }
                InputLine f = Owner.Focus as InputLine;
                return f != null && f.Steers == this;
            }
        }

        // Tree keys: + - * besides the list keys.
        public override bool OnKey(KeyEvent e) {
            Rebuild();
            TreeNode n = Selected;
            if (n != null && e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) {
                if (e.Ch == '+') {
                    SetOpen(n, true);
                    return true;
                }
                if (e.Ch == '-') {
                    SetOpen(n, false);
                    return true;
                }
                if (e.Ch == '*' && Fold == null) {
                    OpenAll(n);
                    return true;
                }
            }
            return Nav.Key(e);
        }

        // A click on ▸/▾ opens or closes the node; other clicks go to the list behaviour.
        public override bool OnMouse(KeyEvent e) {
            Rebuild();
            int row = e.Y - Bounds.Y;
            int top = Nav.Top;
            if (_lane.Mouse(e, this, _rows.Count > H && e.X == Bounds.X + W - 1, row, H, _rows.Count, H, ref top)) {
                Nav.Top = top;
                Nav.Fit(false);
                return true;
            }
            int k = Nav.Top + row;
            if (e.Mouse == MouseKind.Press && row >= 0 && row < H && k < _rows.Count) {
                TreeNode n = _rows[k];
                int markX = Bounds.X + 1 + n.Depth * 2;
                if (n.Branch && e.X == markX) {
                    Nav.Move(k);
                    SetOpen(n, !n.Open);
                    return true;
                }
            }
            Nav.Mouse(e, row);
            return true;
        }
    }
}
