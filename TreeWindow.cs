// A tree in a pane: a TreeView that fills a DockingPane, its nodes (TreeNode) built by a function (again by Refresh). The tree
// view draws and handles the rows (indentation, ▸ / ▾ marks, icon, text; Right opens a node, again: to its first child, Left
// closes it, again: to its parent, + and - open and close, a click on ▸ / ▾ opens or closes). The pane adds Enter and a double
// click (Activate), Del (DeleteLine), a right-click menu (LineMenu) and line colours (LineRgb). Fold lets the program keep the
// open state itself (e.g. by path) when the tree is built again.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A DockingPane with one tree view that fills it (the IDE's Solution Explorer).</summary>
    public class TreeWindow : DockingPane {
        /// <summary>The tree view that fills the pane.</summary>
        public readonly TreeView Tree = new TreeView(1, 1, 1, 1);
        /// <summary>the root nodes, built again by Refresh</summary>
        public Func<List<TreeNode>> Build;
        /// <summary>a node opens (true) or closes; null: only the node's Open flips</summary>
        public Action<TreeNode, bool> Fold;
        /// <summary>Enter or a double click on a line</summary>
        public Action<int> Activate;
        /// <summary>right click on a line (the line is selected first)</summary>
        public Func<int, Menu> LineMenu;

        /// <summary>Tree pane with a title and a function that builds the roots.</summary>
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

        /// <summary>The visible nodes, one per line.</summary>
        public List<TreeNode> Rows {
            get { return Tree.Rows; }
        }

        /// <summary>The highlighted line (-1: none).</summary>
        public int Selected {
            get { return Tree.Nav.Selected; }
            set { Tree.Nav.Selected = value; }
        }

        /// <summary>The first visible line.</summary>
        public int Top {
            get { return Tree.Nav.Top; }
            set { Tree.Nav.Top = value; }
        }

        /// <summary>Del on a line.</summary>
        public Action<int> DeleteLine {
            get { return Tree.Nav.Delete; }
            set { Tree.Nav.Delete = value; }
        }

        /// <summary>RGB text color of line k (-1: the pane's).</summary>
        public Func<int, int> LineRgb {
            get { return Tree.RowRgb; }
            set { Tree.RowRgb = value; }
        }

        /// <summary>Selects a line and scrolls it into view (without taking the focus).</summary>
        public void ShowLine(int line) {
            Arrange();
            Tree.Nav.Count = Tree.Rows.Count;
            Tree.Nav.Selected = line;
            Tree.Nav.Fit(true);
        }

        /// <summary>The node of line k, or null.</summary>
        public TreeNode Node(int k) {
            List<TreeNode> rows = Tree.Rows;
            return k >= 0 && k < rows.Count ? rows[k] : null;
        }

        /// <summary>True when the node of line k is open.</summary>
        public bool IsOpen(int k) {
            TreeNode n = Node(k);
            return n != null && n.Open && n.Branch;
        }

        /// <summary>Opens or closes the node of line k and builds the tree again; the line stays selected.</summary>
        public void SetOpen(int k, bool open) {
            TreeNode n = Node(k);
            if (n != null) {
                Tree.SetOpen(n, open);
            }
        }

        /// <summary>Builds the tree again; the selection keeps its line.</summary>
        public override void Refresh() {
            Tree.Roots = Build != null ? Build() : new List<TreeNode>();
            int count = Tree.Rows.Count;
            if (Tree.Nav.Selected >= count) {
                Tree.Nav.Selected = Math.Max(0, count - 1);
            }
        }

        /// <summary>Right click: the line under the pointer gets selected, its menu opens.</summary>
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
