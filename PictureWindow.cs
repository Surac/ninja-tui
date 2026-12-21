// A picture box in a window (pane): the IDE's Screen pane shows the picture of a machine that runs in the debugger.
// The picture fills the window's inner area with its aspect; a right click offers the modes (Auto, block graphics,
// Sixel) and the block kinds (half blocks, quadrants).
using System;

namespace NjTui {

    /// <summary>A DockingPane with one picture box that fills it.</summary>
    public class PictureWindow : DockingPane {
        /// <summary>The picture box that fills the pane.</summary>
        public readonly PictureBox Picture = new PictureBox(1, 1, 1, 1);
        /// <summary>shown while there is no picture</summary>
        public string EmptyText = "";

        /// <summary>Pane with a title.</summary>
        public PictureWindow(UiApp app, string title) : base(app, title, 1, 1) {
            Picture.Anchors = Anchor.All;
            Add(Picture);
        }

        /// <summary>Draws the picture, or the empty text while there is none.</summary>
        public override void DrawContent(Screen s) {
            base.DrawContent(s);
            if (!Picture.HasPicture && EmptyText.Length > 0) {
                Rect r = Inner;
                string t = EmptyText.Length > r.W - 2 ? Hot.Shorten(EmptyText, Math.Max(0, r.W - 2)) : EmptyText;
                s.Text(r.X + 1, r.Y + Math.Max(0, r.H / 2 - 1), t, App.Theme.List);
            }
        }

        /// <summary>Right click: the picture's modes.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (!Inner.Contains(x, y)) {
                return null;
            }
            Menu m = new Menu("Picture");
            Entry(m, "~A~uto (half blocks)", delegate() { Picture.Mode = PictureMode.Auto; }, delegate() { return Picture.Mode == PictureMode.Auto; });
            Entry(m, "~B~lock graphics", delegate() { Picture.Mode = PictureMode.Blocks; }, delegate() { return Picture.Mode == PictureMode.Blocks; });
            Entry(m, "~S~ixel", delegate() { Picture.Mode = PictureMode.Sixel; }, delegate() { return Picture.Mode == PictureMode.Sixel; });
            Entry(m, "~K~itty graphics", delegate() { Picture.Mode = PictureMode.Kitty; }, delegate() { return Picture.Mode == PictureMode.Kitty; });
            Entry(m, "~W~hole-number scaling", delegate() { Picture.WholeScale = !Picture.WholeScale; }, delegate() { return Picture.WholeScale; });
            Entry(m, "~H~alf blocks", delegate() { Picture.Cells = PictureCells.Half; }, delegate() { return Picture.Cells == PictureCells.Half; });
            Entry(m, "~Q~uadrants", delegate() { Picture.Cells = PictureCells.Quadrant; }, delegate() { return Picture.Cells == PictureCells.Quadrant; });
            Entry(m, "Se~x~tants", delegate() { Picture.Cells = PictureCells.Sextant; }, delegate() { return Picture.Cells == PictureCells.Sextant; });
            return m;
        }

        /// <summary>Adds a switch to the window's menu: its text, what it does, when it is on.</summary>
        static void Entry(Menu m, string text, Action run, Func<bool> on) {
            m.Add(text, "", null, "");
            MenuItem it = m.All[m.All.Count - 1];
            it.Run = run;
            it.Checked = on;
        }
    }
}
