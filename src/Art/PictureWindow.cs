// A picture box in a window (pane): the IDE's Screen pane shows the picture of a machine that runs in the debugger.
// The picture fills the window's inner area with its aspect; a right click offers the modes (Auto, block graphics,
// Sixel) and the block kinds (half blocks, quadrants).
using System;

namespace NjTui {

    /// <summary>A DockingPane with one picture box that fills it.</summary>
    public class PictureWindow : DockingPane {
        /// <summary>The picture box that fills the pane.</summary>
        public readonly PictureBox Picture = new PictureBox(1, 1, 1, 1);
        /// <summary>Shown while there is no picture</summary>
        public string EmptyText {
            get { return Picture.EmptyText; }
            set { Picture.EmptyText = value; }
        }

        /// <summary>Pane with a title.</summary>
        public PictureWindow(UiApp app, string title) : base(app, title, 1, 1) {
            Picture.Anchor = Anchor.All;
            Add(Picture);
        }

        /// <summary>Right click: the picture's modes (PictureBox.MenuAt).</summary>
        public override Menu ContextMenu(int x, int y) {
            return Picture.MenuAt(x, y);
        }
    }
}
