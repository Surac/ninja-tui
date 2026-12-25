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
        public Func<List<ListViewItem>> Source {
            get { return List.Source; }
            set { List.Source = value; }
        }

        /// <summary>Del on an item</summary>
        public Action<ListViewItem> DeleteItem {
            get { return List.DeleteItem; }
            set { List.DeleteItem = value; }
        }

        /// <summary>Ins, or Enter while there are no items</summary>
        public Action AddItem {
            get { return List.AddItem; }
            set { List.AddItem = value; }
        }

        /// <summary>right click (the item under the pointer selected first; null: no item)</summary>
        public Func<ListViewItem, Menu> ItemMenu {
            get { return List.ItemMenu; }
            set { List.ItemMenu = value; }
        }

        /// <summary>lines shown while there are no items</summary>
        public List<string> EmptyText {
            get { return List.EmptyText; }
            set { List.EmptyText = value; }
        }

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
            List.Refresh();
        }

        /// <summary>Right click: the list's menu (ItemMenu).</summary>
        public override Menu ContextMenu(int x, int y) {
            Arrange();
            return List.MenuAt(x, y);
        }
    }
}
