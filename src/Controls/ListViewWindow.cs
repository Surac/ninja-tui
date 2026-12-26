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

        /// <summary>Pane with a title, column heads and an item source.</summary>
        public ListViewWindow(UiApp app, string title, Func<List<ListViewItem>> source, params string[] columns) : base(app, title, 1, 1) {
            List.Source = source;
            List.Mode = ListViewMode.Details;
            List.Anchor = Anchor.All;
            for (int i = 0; i < columns.Length; i++) {
                List.Columns.Add(columns[i]);
            }
            Add(List);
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
