// A tree in a pane: a TreeView that fills a DockingPane, its nodes (TreeNode) built by a function (again by Refresh). The tree
// view draws and handles the rows (indentation, ▸ / ▾ marks, icon, text; Right opens a node, again: to its first child, Left
// closes it, again: to its parent, + and - open and close, a click on ▸ / ▾ opens or closes). The pane adds Enter and a double
// click (Activate), Del (DeleteLine), a right-click menu (LineMenu) and line colours (LineRgb). Fold lets the program keep the
// open state itself (e.g. by path) when the tree is built again.
using System;
using System.Collections.Generic;

namespace NjTui {

    // A DockingPane with one tree view that fills it (the IDE's Solution Explorer).
    public class TreeWindow : DockingPane {
        public readonly TreeView Tree = new TreeView(1, 1, 1, 1);
        public Func<List<TreeNode>> Build;          // the root nodes, built again by Refresh
        public Action<TreeNode, bool> Fold;         // a node opens (true) or closes; null: only the node's Open flips
        public Action<int> Activate;                // Enter or a double click on a line
        public Func<int, Menu> LineMenu;            // right click on a line (the line is selected first)

        // Tree pane with a title and a function that builds the roots.
        public TreeWindow(UiApp app, string title, Func<List<TreeNode>> build) : base(app, title, 1, 1) {
            Build = build;
            Tree.Anchors = Anchor.All;
            Tree.Fold = delegate(TreeNode n, bool open) {
                if (Fold != null) {
                    Fold(n, open);
                } else {
                    n.Open = open;
                }
                int k = Tree.Nav.Selected;
                Refresh();
                Tree.Nav.Selected = Math.Min(k, Math.Max(0, Tree.Rows.Count - 1));
            };
            Tree.Nav.Activate = delegate(int k) {
                if (Activate != null) {
                    Activate(k);
                }
            };
            Add(Tree);
        }

        // The visible nodes, one per line.
        public List<TreeNode> Rows {
            get { return Tree.Rows; }
        }

        // The highlighted line (-1: none).
        public int Selected {
            get { return Tree.Nav.Selected; }
            set { Tree.Nav.Selected = value; }
        }

        // The first visible line.
        public int Top {
            get { return Tree.Nav.Top; }
            set { Tree.Nav.Top = value; }
        }

        // Del on a line.
        public Action<int> DeleteLine {
            get { return Tree.Nav.Delete; }
            set { Tree.Nav.Delete = value; }
        }

        // RGB text color of line k (-1: the pane's).
        public Func<int, int> LineRgb {
            get { return Tree.RowRgb; }
            set { Tree.RowRgb = value; }
        }

        // Selects a line and scrolls it into view (without taking the focus).
        public void ShowLine(int line) {
            Arrange();
            Tree.Nav.Count = Tree.Rows.Count;
            Tree.Nav.Selected = line;
            Tree.Nav.Fit(true);
        }

        // The node of line k, or null.
        public TreeNode Node(int k) {
            List<TreeNode> rows = Tree.Rows;
            return k >= 0 && k < rows.Count ? rows[k] : null;
        }

        // True when the node of line k is open.
        public bool IsOpen(int k) {
            TreeNode n = Node(k);
            return n != null && n.Open && n.Branch;
        }

        // Opens or closes the node of line k and builds the tree again; the line stays selected.
        public void SetOpen(int k, bool open) {
            TreeNode n = Node(k);
            if (n != null) {
                Tree.SetOpen(n, open);
            }
        }

        // Builds the tree again; the selection keeps its line.
        public override void Refresh() {
            Tree.Roots = Build != null ? Build() : new List<TreeNode>();
            int count = Tree.Rows.Count;
            if (Tree.Nav.Selected >= count) {
                Tree.Nav.Selected = Math.Max(0, count - 1);
            }
        }

        // Right click: the line under the pointer gets selected, its menu opens.
        public override Menu ContextMenu(int x, int y) {
            if (LineMenu == null || !Inner.Contains(x, y)) {
                return null;
            }
            Arrange();
            int k = Tree.Nav.Top + y - Tree.Bounds.Y;
            if (k < 0 || k >= Tree.Rows.Count) {
                return null;
            }
            Tree.Nav.Selected = k;
            return LineMenu(k);
        }
    }
}
