// A list view in a pane: the items of a ListView built by a function (again before each paint with
// AutoRefresh), shown in the details view with column heads (a click sorts, dragging a head edge sizes a column).
// Enter or a double click activates an item, Del removes it (DeleteItem), Ins adds one (AddItem), a right click opens ItemMenu; while there
// are no items, EmptyText shows below the heads. The IDE's Breakpoints and Watches panes build on it.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A DockingPane with one list view that fills it, whose items come from a function.</summary>
    public class ListViewWindow : DockingPane {
        /// <summary>The list view that fills the pane.</summary>
        public readonly ListView List = new ListView(1, 1, 1, 1);
        /// <summary>Gives the items; called by Refresh.</summary>
        public Func<List<ListViewItem>> Source;
        /// <summary>Del on an item</summary>
        public Action<ListViewItem> DeleteItem;
        /// <summary>Ins, or Enter while there are no items</summary>
        public Action AddItem;
        /// <summary>right click (the item under the pointer selected first; null: no item)</summary>
        public Func<ListViewItem, Menu> ItemMenu;
        /// <summary>lines shown while there are no items</summary>
        public List<string> EmptyText = new List<string>();

        /// <summary>Pane with a title, column heads and an item source.</summary>
        public ListViewWindow(UiApp app, string title, Func<List<ListViewItem>> source, params string[] columns) : base(app, title, 1, 1) {
            Source = source;
            List.Mode = ListViewMode.Details;
            List.Anchor = Anchor.All;
            for (int i = 0; i < columns.Length; i++) {
                List.Columns.Add(columns[i]);
            }
            Add(List);
        }

        /// <summary>Enter or double click on an item; the sender is List (its SelectedItem).</summary>
        public event EventHandler ItemActivate {
            add { List.ItemActivate += value; }
            remove { List.ItemActivate -= value; }
        }

        /// <summary>Fetches the items again; the selection keeps its row.</summary>
        public override void Refresh() {
            if (Source != null) {
                List.Items = Source();
            }
            if (List.SelectedIndex >= List.Items.Count) {
                List.SelectedIndex = Math.Max(0, List.Items.Count - 1);
            }
        }

        /// <summary>Draws the heads and items, or the empty text below the heads.</summary>
        public override void DrawContent(Screen s) {
            base.DrawContent(s);
            if (List.Items.Count == 0) {
                Rect r = Inner;
                for (int i = 0; i < EmptyText.Count && i + 1 < r.H; i++) {
                    s.Text(r.X + 1, r.Y + 1 + i, EmptyText[i].Length > r.W - 1 ? EmptyText[i].Substring(0, Math.Max(0, r.W - 1)) : EmptyText[i], App.Theme.List);
                }
            }
        }

        /// <summary>Del removes the selected item, Ins adds one; the other keys go to the list.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Del && !e.Ctrl && !e.Alt && DeleteItem != null && List.SelectedItem != null) {
                DeleteItem(List.SelectedItem);
                Refresh();
                return true;
            }
            if (AddItem != null && !e.Ctrl && !e.Alt && (e.Code == KeyCode.Ins || (e.Code == KeyCode.Enter && List.Items.Count == 0))) {
                AddItem();
                Refresh();
                return true;
            }
            return base.OnKey(e);
        }

        /// <summary>Right click: the item under the pointer gets selected, its menu opens.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (ItemMenu == null || !Inner.Contains(x, y)) {
                return null;
            }
            Arrange();
            ListViewItem item = null;
            int k = List.IndexAt(x, y);
            if (k >= 0) {
                List.SelectedIndex = k;
                item = List.SelectedItem;
            }
            return ItemMenu(item);
        }
    }
}
