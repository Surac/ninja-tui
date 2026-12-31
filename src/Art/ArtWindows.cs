// The windows of a pixel program besides the canvas: the layers list (eye and lock columns, drag to reorder, rename,
// double click for properties), the history list (click to jump), the navigator (the whole picture with a frame
// for the visible part, zoom buttons), the tool box (radio list of tools) and the colours window (foreground and
// background, the 256 colour grid, colour models, hex field, recent colours). Models are interfaces the program
// implements; the windows never own the document.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What the layers window shows: a flat list, top layer first, groups given by their depth.</summary>
    public interface ILayerThumbs {
        /// <summary>A small picture of row i: width x height samples as 0xAARRGGBB (transparent ones show the checker), or null for none (a group).</summary>
        int[] Thumb(int i, int width, int height);
    }

    /// <summary>The layers of a picture for a LayersWindow; a model that also implements ILayerThumbs gets a small picture in every row.</summary>
    public interface ILayerModel {
        /// <summary>The number of rows.</summary>
        int Count { get; }
        /// <summary>The name of row i.</summary>
        string Name(int i);
        /// <summary>The eye is on.</summary>
        bool Visible(int i);
        /// <summary>The lock is on.</summary>
        bool Locked(int i);
        /// <summary>The opacity in percent (0..100).</summary>
        int Opacity(int i);
        /// <summary>The blend mode name.</summary>
        string Mode(int i);
        /// <summary>The nesting depth (0 at the top level).</summary>
        int Depth(int i);
        /// <summary>The row is a group.</summary>
        bool IsGroup(int i);
        /// <summary>Turns the eye (eye true) or the lock (false) of row i.</summary>
        void Toggle(int i, bool eye);
        /// <summary>Moves a row to another place in the list.</summary>
        void Move(int from, int to);
        /// <summary>Makes row i the active layer.</summary>
        void Select(int i);
        /// <summary>The active row.</summary>
        int Active { get; }
    }

    /// <summary>A layer model with groups that open and close (LayersWindow): the rows below a group row with a greater Depth are its content.</summary>
    public interface ILayerFolds {
        /// <summary>Group row i is closed: its content is not shown.</summary>
        bool Folded(int i);
        /// <summary>Opens or closes group row i.</summary>
        void SetFolded(int i, bool folded);
        /// <summary>A row was dropped on a group row: put it (and its own content) into the group.</summary>
        void Into(int from, int group);
    }

    /// <summary>A layer model that marks layers with seals (LayersWindow shows them at the right edge of the row).</summary>
    public interface ILayerSeals {
        /// <summary>The seal of row i; the default value: none.</summary>
        Seal SealOf(int i);
    }

    /// <summary>The undo steps of a document.</summary>
    public interface IHistory {
        /// <summary>The number of steps.</summary>
        int Count { get; }
        /// <summary>The name of step i.</summary>
        string Name(int i);
        /// <summary>The step the document stands at (-1: before the first).</summary>
        int Current { get; }
        /// <summary>Undoes or redoes as many steps as needed to stand at step i.</summary>
        void JumpTo(int i);
        /// <summary>Undoes one step.</summary>
        void Undo();
        /// <summary>Redoes one step.</summary>
        void Redo();
    }

    /// <summary>A palette: fixed (a colour typed in any model snaps to an entry) or free.</summary>
    public interface IPalette {
        /// <summary>The number of entries.</summary>
        int Count { get; }
        /// <summary>The colour of entry i (0xRRGGBB).</summary>
        int Rgb(int i);
        /// <summary>The entry nearest to a colour.</summary>
        int Nearest(int rgb);
        /// <summary>True when only the entries may be used.</summary>
        bool Fixed { get; }
    }

    /// <summary>The xterm 256 colour table as a fixed palette.</summary>
    public sealed class XtermPalette : IPalette {
        /// <inheritdoc/>
        public int Count {
            get { return 256; }
        }

        /// <inheritdoc/>
        public int Rgb(int i) {
            return ColorModels.Xterm(i);
        }

        /// <inheritdoc/>
        public int Nearest(int rgb) {
            return ColorModels.Nearest(rgb);
        }

        /// <inheritdoc/>
        public bool Fixed {
            get { return true; }
        }
    }

    /// <summary>The layers window: one row per layer.</summary>
    public class LayersWindow : TextWindow {
        /// <summary>The layers.</summary>
        public readonly ILayerModel Model;
        /// <summary>Double click on a row or Enter: the program opens its properties.</summary>
        public Action<int> Properties;
        /// <summary>F2 or double click on the name asks for a new name and calls this; null: no renaming.</summary>
        public Action<int, string> Rename;
        /// <summary>Screen rows of a layer (1..4); from 2 on the rows have a larger small picture, the name over opacity and mode, and alternating backgrounds.</summary>
        public int RowsPerLayer = 1;
        int _from = -1;
        readonly List<int> _rows = new List<int>();     // the model row of each shown row (folded content is left out)
        int _seen = -1;                 // tall rows: the active layer at the last drawing, a change brings it into view

        /// <summary>A layers window on a model.</summary>
        public LayersWindow(UiApp app, ILayerModel model) : base(app, "Layers", null) {
            Model = model;
            Box.AutoRefresh = true;
            Box.Source = Build;
        }

        /// <summary>The rows: eye, lock, indented name, opacity and mode.</summary>
        List<string> Build() {
            List<string> l = new List<string>();
            Shown();
            for (int k = 0; k < _rows.Count; k++) {
                int i = _rows[k];
                string indent = new string(' ', 2 * Model.Depth(i));
                l.Add((Model.Visible(i) ? "◉ " : "○ ") + (Model.Locked(i) ? "▪ " : "  ") + (Model is ILayerThumbs ? "    " : "") + indent + Mark(i) + Model.Name(i)
                      + "  " + Model.Opacity(i) + "% " + Model.Mode(i));
            }
            return l;
        }

        /// <summary>Lists the model rows that are shown: the content of closed groups is left out.</summary>
        void Shown() {
            ILayerFolds folds = Model as ILayerFolds;
            _rows.Clear();
            int closed = int.MaxValue;          // the depth of the closed group whose content is skipped
            for (int i = 0; i < Model.Count; i++) {
                if (Model.Depth(i) > closed) {
                    continue;
                }
                closed = folds != null && Model.IsGroup(i) && folds.Folded(i) ? Model.Depth(i) : int.MaxValue;
                _rows.Add(i);
            }
        }

        /// <summary>The sign in front of a group's name.</summary>
        string Mark(int i) {
            ILayerFolds folds = Model as ILayerFolds;
            return !Model.IsGroup(i) ? "" : folds != null && folds.Folded(i) ? "▸ " : "▾ ";
        }

        /// <summary>Opens or closes a group; closing one makes it the active row when the active row was inside.</summary>
        void Fold(int i, bool folded) {
            ILayerFolds folds = (ILayerFolds)Model;
            folds.SetFolded(i, folded);
            Shown();
            if (folded && !_rows.Contains(Model.Active)) {
                Model.Select(i);
            }
        }

        /// <summary>Screen rows of one layer.</summary>
        int Each {
            get { return Math.Max(1, Math.Min(4, RowsPerLayer)); }
        }

        /// <summary>Tall layers that fit into the window.</summary>
        int Room {
            get { return Math.Max(1, Inner.H / Each); }
        }

        /// <summary>The layer under a screen row (-1: none).</summary>
        int RowAt(int y) {
            Rect r = Inner;
            int k = y < r.Y || y >= r.Y + r.H ? -1 : Box.FirstLine + (y - r.Y) / Each;
            return k >= 0 && k < _rows.Count ? _rows[k] : -1;
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            if (Each == 1) {
                base.VScroll(out total, out top, out visible);
                return;
            }
            total = _rows.Count;
            top = Box.FirstLine;
            visible = Room;
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            if (Each == 1) {
                base.SetVTop(top);
                return;
            }
            Box.FirstLine = Math.Max(0, Math.Min(top, _rows.Count - Room));
        }

        /// <summary>Tall rows: eye, lock, small picture, name, and below the name opacity and mode.</summary>
        void DrawTall(Screen s) {
            Rect r = Inner;
            int each = Each;
            if (Model.Active != _seen) {
                _seen = Model.Active;
                int at = _rows.IndexOf(_seen);
                if (at >= 0 && at < Box.FirstLine) {
                    Box.FirstLine = at;
                } else if (at >= Box.FirstLine + Room) {
                    Box.FirstLine = at - Room + 1;
                }
            }
            SetVTop(Box.FirstLine);
            Theme t = App.Theme;
            byte plain = BodyAttr;
            s.Fill(r, ' ', plain);
            // every other layer a little lighter or darker than the theme's background
            int back = ColorModels.Xterm((plain >> 4) & 15);
            bool dark = ((back >> 16) & 255) + ((back >> 8) & 255) + (back & 255) < 384;
            int other = 0;
            for (int sh = 0; sh <= 16; sh += 8) {
                other |= Math.Max(0, Math.Min(255, ((back >> sh) & 255) + (dark ? 28 : -28))) << sh;
            }
            ILayerThumbs th = Model as ILayerThumbs;
            int wide = th != null ? 3 * each : 0;
            for (int y = 0; y < r.H; y++) {
                int k = Box.FirstLine + y / each;
                if (k >= _rows.Count) {
                    break;
                }
                int i = _rows[k];
                int line = y % each;
                bool active = i == Model.Active;
                byte a = active ? t.EditSel : plain;
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', a);
                for (int x = 0; !active && k % 2 == 1 && x < r.W; x++) {
                    s.SetBgRgb(r.X + x, r.Y + y, other);
                }
                int indent = 2 * Model.Depth(i);
                string text = line == 0 ? Mark(i) + Model.Name(i) : line == 1 ? Model.Opacity(i) + "% " + Model.Mode(i) : "";
                Cells(s, r, 4 + indent + (wide > 0 ? wide + 1 : 0), y, text, a, !active && k % 2 == 1 ? other : -1);
                if (line == 0) {
                    Cells(s, r, 0, y, (Model.Visible(i) ? "◉ " : "○ ") + (Model.Locked(i) ? "▪ " : "  "), a, !active && k % 2 == 1 ? other : -1);
                }
                if (th != null && line == 0) {
                    DrawThumb(s, r.X + 4 + indent, r.Y + y, Math.Min(wide, r.W - 4 - indent), Math.Min(each, r.H - y), th, i, a);
                }
                if (line == 0) {
                    PutRowSeal(s, r, y, i);
                }
            }
        }

        /// <summary>Puts a row's seal at the right edge of the screen row.</summary>
        void PutRowSeal(Screen s, Rect r, int y, int i) {
            ILayerSeals seals = Model as ILayerSeals;
            if (seals != null) {
                s.PutSeal(r.X + r.W - 1, r.Y + y, seals.SealOf(i));
            }
        }

        /// <summary>Writes text into a row of the window, cut at its right edge; back: its background colour, -1 the attribute's.</summary>
        static void Cells(Screen s, Rect r, int x, int y, string text, byte a, int back) {
            for (int k = 0; k < text.Length && x + k < r.W; k++) {
                s.Put(r.X + x + k, r.Y + y, text[k], a);
                if (back >= 0) {
                    s.SetBgRgb(r.X + x + k, r.Y + y, back);
                }
            }
        }

        /// <summary>Keeps the selection on the active layer.</summary>
        public override void DrawContent(Screen s) {
            Box.Lines = Build();
            if (_rows.IndexOf(Model.Active) >= 0) {
                Box.Selected = _rows.IndexOf(Model.Active);
            }
            if (Each > 1) {
                DrawTall(s);
                return;
            }
            base.DrawContent(s);
            ILayerThumbs th = Model as ILayerThumbs;
            Rect r = Inner;
            for (int y = 0; y < r.H && Box.FirstLine + y < _rows.Count; y++) {
                PutRowSeal(s, r, y, _rows[Box.FirstLine + y]);
            }
            for (int y = 0; th != null && y < r.H; y++) {
                if (Box.FirstLine + y >= _rows.Count) {
                    break;
                }
                DrawThumb(s, r.X + 4, r.Y + y, Math.Min(3, r.W - 4), 1, th, _rows[Box.FirstLine + y], App.Theme.Dialog);
            }
        }

        /// <summary>A layer's small picture over cols x rows cells, in the raster of the program's setting.</summary>
        void DrawThumb(Screen s, int x, int y, int cols, int rows, ILayerThumbs th, int layer, byte attr) {
            if (cols < 1 || rows < 1) {
                return;
            }
            PixelRaster raster = s.Resolve(SixelUse.Pictures);
            if (raster == PixelRaster.Sixel) {
                int cw = App.CellPixelW, ch = App.CellPixelH;
                if (cw > 0 && ch > 0 && s.GraphicsAllowed && y + rows < s.Height && !PixelCanvas.Covered(App, this, new Rect(x, y, cols, rows))) {
                    int[] fine = th.Thumb(layer, cols * cw, rows * ch);
                    if (fine != null) {
                        int[] rgb = new int[fine.Length];
                        for (int n = 0; n < fine.Length; n++) {
                            rgb[n] = Flat(fine[n], n % (cols * cw) / cw, n / (cols * cw) * 2 / ch);
                        }
                        string data = SixelCodec.Encode(rgb, cols * cw, rows * ch);
                        s.Fill(new Rect(x, y, cols, rows), ' ', attr);
                        s.AddGraphic(x, y, cols, rows, data, data.GetHashCode());
                    }
                    return;
                }
                raster = PixelRaster.Quadrant;
            }
            if (s.Ascii) {
                raster = PixelRaster.Half;
            }
            int nx = BlockCells.Across(raster), ny = BlockCells.Down(raster);
            int[] px = th.Thumb(layer, cols * nx, rows * ny);
            if (px == null) {
                return;
            }
            int[] q = new int[6];
            for (int cy = 0; cy < rows; cy++) {
                for (int cx = 0; cx < cols; cx++) {
                    for (int k = 0; k < nx * ny; k++) {
                        // the checker behind transparent parts has squares of half a cell in every raster
                        q[k] = Flat(px[(cy * ny + k / nx) * cols * nx + cx * nx + k % nx], cx, cy * 2 + k / nx * 2 / ny);
                    }
                    BlockCells.Draw(s, x + cx, y + cy, q, raster, attr);
                    s.MixedCell(x + cx, y + cy, q, nx, ny);
                }
            }
        }

        /// <summary>A sample on the checker: a transparent one shows grey, a half transparent one is mixed.</summary>
        static int Flat(int argb, int x, int y) {
            int a = (argb >> 24) & 255;
            int back = ((x + y) & 1) == 0 ? 0x999999 : 0x666666;
            int rgb = 0;
            for (int sh = 0; sh <= 16; sh += 8) {
                int f = (argb >> sh) & 255, b = (back >> sh) & 255;
                rgb |= ((f * a + b * (255 - a)) / 255) << sh;
            }
            return rgb;
        }

        /// <summary>Up and Down choose a layer, Left and Right close and open a group, Space turns the eye, L the lock, F2 renames, Enter opens the properties.</summary>
        public override bool OnKey(KeyEvent e) {
            int a = Model.Active;
            Shown();
            int at = _rows.IndexOf(a);
            if (e.Code == KeyCode.Up && at > 0) {
                Model.Select(_rows[at - 1]);
                return true;
            }
            if (e.Code == KeyCode.Down && at < _rows.Count - 1) {
                Model.Select(_rows[at + 1]);
                return true;
            }
            if ((e.Code == KeyCode.Left || e.Code == KeyCode.Right) && Model is ILayerFolds && a >= 0 && a < Model.Count && Model.IsGroup(a)) {
                Fold(a, e.Code == KeyCode.Left);
                return true;
            }
            if (a >= 0 && a < Model.Count) {
                if (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt) {
                    Model.Toggle(a, true);
                    return true;
                }
                if (e.Code == KeyCode.Char && (e.Ch == 'l' || e.Ch == 'L') && !e.Ctrl && !e.Alt) {
                    Model.Toggle(a, false);
                    return true;
                }
                if (e.Code == KeyCode.F2) {
                    AskName(a);
                    return true;
                }
                if (e.Code == KeyCode.Enter && Properties != null) {
                    Properties(a);
                    return true;
                }
            }
            return base.OnKey(e);
        }

        /// <summary>Asks for a new name of a row.</summary>
        void AskName(int i) {
            if (Rename == null) {
                return;
            }
            string n = App.InputBox("Rename Layer", "~N~ame", Model.Name(i));
            if (n != null && n.Trim().Length > 0) {
                Rename(i, n.Trim());
            }
        }

        /// <summary>A click on the eye or lock turns it, on the name chooses the layer (a double click opens the properties, on the name renames), a drag moves the layer.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            int row = RowAt(e.Y);
            bool inside = r.Contains(e.X, e.Y) && row >= 0;
            if (Each > 1 && (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown)) {
                SetVTop(Box.FirstLine + (e.Mouse == MouseKind.WheelUp ? -1 : 1));
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && inside && !Dragging) {
                int col = e.X - r.X;
                if (col <= 1) {
                    Model.Toggle(row, true);
                    return true;
                }
                if (col <= 3) {
                    Model.Toggle(row, false);
                    return true;
                }
                int mark = 4 + 2 * Model.Depth(row) + (Model is ILayerThumbs ? (Each > 1 ? 3 * Each + 1 : 4) : 0);
                if (Model is ILayerFolds && Model.IsGroup(row) && col >= mark && col <= mark + 1) {
                    Fold(row, !((ILayerFolds)Model).Folded(row));
                    return true;
                }
                Model.Select(row);
                if (e.Clicks >= 2) {
                    if (Rename != null && col >= 4) {
                        AskName(row);
                    } else if (Properties != null) {
                        Properties(row);
                    }
                    return true;
                }
                _from = row;
                App.Capture = this;
                return true;
            }
            if (e.Mouse == MouseKind.Release && _from >= 0) {
                int to = row >= 0 ? row : e.Y < r.Y || _rows.Count == 0 ? 0 : _rows[_rows.Count - 1];
                int from = _from;
                _from = -1;
                App.Capture = null;
                if (to != from) {
                    ILayerFolds folds = Model as ILayerFolds;
                    if (folds != null && row >= 0 && Model.IsGroup(row)) {
                        folds.Into(from, row);
                    } else {
                        Model.Move(from, to);
                    }
                }
                return true;
            }
            if (e.Mouse == MouseKind.Drag && _from >= 0) {
                return true;
            }
            return base.OnMouse(e);
        }
    }

    /// <summary>The history window: the undo steps by name; a click jumps there.</summary>
    public class HistoryWindow : TextWindow {
        /// <summary>The steps.</summary>
        public readonly IHistory History;

        /// <summary>A history window on a model.</summary>
        public HistoryWindow(UiApp app, IHistory history) : base(app, "History", null) {
            History = history;
            Box.AutoRefresh = true;
            Box.Source = Build;
            Box.Nav.Activate = delegate(int i) { History.JumpTo(i); };
        }

        /// <summary>The steps with a mark at the current one.</summary>
        List<string> Build() {
            List<string> l = new List<string>();
            for (int i = 0; i < History.Count; i++) {
                l.Add((i == History.Current ? "▶ " : i > History.Current ? "· " : "  ") + History.Name(i));
            }
            return l;
        }

        /// <summary>Selects the current step.</summary>
        public override void DrawContent(Screen s) {
            Box.Lines = Build();
            if (History.Current >= 0 && History.Current < Box.Lines.Count) {
                Box.Selected = History.Current;
            }
            base.DrawContent(s);
        }

        /// <summary>The steps have no right click menu (the text window's copy and find mean nothing here).</summary>
        public override bool OwnsRightClick(int x, int y) {
            return Inner.Contains(x, y);
        }

        /// <summary>A click on a step jumps to it; the right button does nothing.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            if (e.Button == 2 && r.Contains(e.X, e.Y)) {
                return true;
            }
            int row = Box.FirstLine + e.Y - r.Y;
            if (e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y) && row >= 0 && row < History.Count && !Dragging) {
                History.JumpTo(row);
                return true;
            }
            return base.OnMouse(e);
        }
    }

    /// <summary>The whole picture small, with a frame for the part the canvas shows; drag or click to scroll, buttons to zoom.</summary>
    public class NavigatorWindow : Window {
        /// <summary>The canvas it follows.</summary>
        public readonly PixelCanvas Canvas;
        /// <summary>where the workbench docks the window</summary>
        public DockSite Site = DockSite.Right;
        /// <summary>This window's own raster; null follows the program's graphics setting.</summary>
        public PixelRaster? Raster;
        static readonly string[] KindNames = { "Auto", "Half", "Quad", "Sext", "Sixel" };
        string _sixel;
        int _sixelHash;
        Rect _view;                     // the cells of the small picture, last drawn
        int _kindY;                     // the row of the last button (the kind), the others are on the first row
        readonly List<KeyValuePair<int, string>> _buttons = new List<KeyValuePair<int, string>>();
        int _holdX, _holdY;             // while dragging: the pointer's picture pixel minus the view's centre
        int[] _rgb = new int[0];
        byte[] _cover = new byte[0];

        /// <summary>A navigator for a canvas.</summary>
        public NavigatorWindow(UiApp app, PixelCanvas canvas) {
            App = app;
            Canvas = canvas;
            Title = "Navigator";
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "window:navigator";
            MinW = 12;
            MinH = 5;
        }

        /// <summary>The cells for the small picture: the window without the button rows.</summary>
        Rect ViewCells() {
            Rect r = Inner;
            return new Rect(r.X, r.Y, r.W, Math.Max(1, r.H - ButtonRows()));
        }

        /// <summary>How the small picture is drawn, as the last button says it.</summary>
        string KindName() {
            return KindNames[Raster != null ? (int)Raster.Value + 1 : 0];
        }

        /// <summary>One row when the buttons, the zoom and the kind fit side by side, else two.</summary>
        int ButtonRows() {
            return Inner.W >= 29 || Inner.H < 4 ? 1 : 2;
        }

        /// <summary>Right click: how the small picture is drawn.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (!Inner.Contains(x, y)) {
                return null;
            }
            return BlockCells.KindMenu("Navigator", delegate() { return Raster; }, delegate(PixelRaster? r) { Raster = r; });
        }

        /// <summary>Draws the picture reduced to the room, the frame and the buttons.</summary>
        public override void DrawContent(Screen s) {
            Rect v = ViewCells();
            IPixelDocument d = Canvas.Overview;
            s.Fill(Inner, ' ', BodyAttr);
            if (d == null || d.Width <= 0 || d.Height <= 0) {
                return;
            }
            // the picture takes as much of the room as fits, a pixel being 1 column by half a row (like the canvas at 100 %)
            int cw = v.W, ch2 = v.H * 2;
            int pw, ph;
            if ((long)d.Width * ch2 >= (long)d.Height * cw) {
                pw = cw;
                ph = Math.Max(1, (int)((long)d.Height * cw / d.Width));
            } else {
                ph = ch2;
                pw = Math.Max(1, (int)((long)d.Width * ch2 / d.Height));
            }
            int cols = pw, rows = (ph + 1) / 2;
            int ox = v.X + (v.W - cols) / 2, oy = v.Y + (v.H - rows) / 2;
            _view = new Rect(ox, oy, cols, rows);
            if (_rgb.Length < d.Width) {
                _rgb = new int[d.Width];
                _cover = new byte[d.Width];
            }
            bool all = Canvas.ViewX <= 0 && Canvas.ViewY <= 0 && Canvas.ViewX + Canvas.ViewW >= d.Width && Canvas.ViewY + Canvas.ViewH >= d.Height;
            PixelRaster raster = s.Resolve(SixelUse.Pictures, Raster);
            bool sixel = raster == PixelRaster.Sixel && s.GraphicsAllowed;
            if (sixel) {
                int gw = cols * App.CellPixelW, gh = Math.Max(1, ph * App.CellPixelH / 2);
                int[] px = Small(d, gw, gh, gh, cols, ph, all);
                int hash = gw * 31 + gh;
                for (int i = 0; i < px.Length; i++) {
                    hash = unchecked(hash * 16777619 ^ px[i]);
                }
                if (_sixel == null || hash != _sixelHash) {
                    _sixel = SixelCodec.Encode(px, gw, gh);
                    _sixelHash = hash;
                }
                s.AddGraphic(ox, oy, cols, rows, _sixel, ((long)hash << 1) | 1);
            } else {
                if (raster == PixelRaster.Sixel) {          // pictures are not allowed here: the block form
                    raster = PixelRaster.Quadrant;
                }
                int nx = BlockCells.Across(raster), ny = BlockCells.Down(raster);
                int[] px = Small(d, cols * nx, rows * ny, Math.Max(1, ph * ny / 2), cols, ph, all);
                int[] q = new int[6];
                for (int y = 0; y < rows; y++) {
                    for (int x = 0; x < cols; x++) {
                        for (int k = 0; k < nx * ny; k++) {
                            q[k] = px[(y * ny + k / nx) * cols * nx + x * nx + k % nx];
                        }
                        BlockCells.Draw(s, ox + x, oy + y, q, raster, BodyAttr);
                        s.MixedCell(ox + x, oy + y, q, nx, ny);
                    }
                }
            }
            Buttons(s);
        }

        /// <summary>
        /// The picture made small: gw x gh samples of which gh0 rows cover the picture's height; every sample is the average of
        /// its pixels, so thin lines stay (a huge picture is thinned out first). cw x ch is the checker of transparent pixels.
        /// </summary>
        int[] Small(IPixelDocument d, int gw, int gh, int gh0, int cw, int ch, bool all) {
            int step = Math.Max(1, (int)Math.Sqrt((double)d.Width * d.Height / 1000000));
            int[] red = new int[gw], green = new int[gw], blue = new int[gw], count = new int[gw];
            int[] r = new int[gw * gh];
            for (int sy = 0; sy < gh; sy++) {
                int y0 = Math.Min(d.Height - 1, (int)((long)sy * d.Height / gh0));
                int y1 = Math.Max(y0 + 1, Math.Min(d.Height, (int)((long)(sy + 1) * d.Height / gh0)));
                Array.Clear(red);
                Array.Clear(green);
                Array.Clear(blue);
                Array.Clear(count);
                for (int py = y0; py < y1; py += step) {
                    d.Row(py, 0, d.Width, _rgb, _cover);
                    for (int x = 0; x < gw; x++) {
                        int x0 = (int)((long)x * d.Width / gw);
                        int x1 = Math.Max(x0 + 1, Math.Min(d.Width, (int)((long)(x + 1) * d.Width / gw)));
                        int checker = (((int)((long)x * cw / gw) + (int)((long)sy * ch / gh0)) & 1) == 0 ? 0x999999 : 0x666666;
                        for (int px = Math.Min(d.Width - 1, x0); px < x1 && px < d.Width; px += step) {
                            int c = _cover[px] < 128 ? checker : _rgb[px];
                            red[x] += (c >> 16) & 255;
                            green[x] += (c >> 8) & 255;
                            blue[x] += c & 255;
                            count[x]++;
                        }
                    }
                }
                int cy = (y0 + y1) / 2;
                for (int x = 0; x < gw; x++) {
                    int k = Math.Max(1, count[x]);
                    int c = (red[x] / k << 16) | (green[x] / k << 8) | (blue[x] / k);
                    int cx = (int)((2L * x + 1) * d.Width / (2L * gw));
                    if (!all && (cx < Canvas.ViewX || cx >= Canvas.ViewX + Canvas.ViewW || cy < Canvas.ViewY || cy >= Canvas.ViewY + Canvas.ViewH)) {
                        c = (c >> 1) & 0x7F7F7F;        // what the canvas does not show is darker
                    }
                    r[sy * gw + x] = c;
                }
            }
            return r;
        }

        /// <summary>The row of buttons: out, in, fit, 100 % and the zoom.</summary>
        void Buttons(Screen s) {
            Rect r = Inner;
            int y = r.Y + r.H - ButtonRows();
            _buttons.Clear();
            string[] names = { "-", "+", "Fit", "1:1" };
            int x = r.X;
            Theme t = App.Theme;
            for (int i = 0; i < names.Length; i++) {
                string text = "[" + names[i] + "]";
                if (x + text.Length > r.X + r.W) {
                    break;
                }
                s.Text(x, y, text, t.Button);
                _buttons.Add(new KeyValuePair<int, string>(x, names[i]));
                x += text.Length + 1;
            }
            string z = Canvas.Zoom + "%";
            if (x + z.Length <= r.X + r.W) {
                s.Text(x, y, z, BodyAttr);
                x += z.Length + 1;
            }
            string kind = "[" + KindName() + "]";
            if (ButtonRows() == 2) {
                x = r.X;
                y++;
            }
            if (x + kind.Length <= r.X + r.W) {
                s.Text(x, y, kind, t.Button);
                _buttons.Add(new KeyValuePair<int, string>(x, KindName()));
            }
            _kindY = y;
        }

        /// <summary>A click on the picture centres the canvas there, a drag of the shown part moves it; the wheel and the buttons zoom.</summary>
        public override bool OnMouse(KeyEvent e) {
            IPixelDocument d = Canvas.Document;
            Rect r = Inner;
            if ((e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) && d != null && _view.Contains(e.X, e.Y)) {
                int zx, zy;
                PictureAt(e, out zx, out zy);
                Canvas.ZoomBy(e.Mouse == MouseKind.WheelUp ? 1 : -1, zx, zy);
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && e.Y >= r.Y + r.H - ButtonRows() && r.Contains(e.X, e.Y)) {
                for (int i = 0; i < _buttons.Count; i++) {
                    int x = _buttons[i].Key;
                    string n = _buttons[i].Value;
                    int row = Array.IndexOf(KindNames, n) >= 0 ? _kindY : r.Y + r.H - ButtonRows();
                    if (e.Y == row && e.X >= x && e.X < x + n.Length + 2) {
                        if (n == "-") {
                            Canvas.ZoomBy(-1, -1, -1);
                        } else if (n == "+") {
                            Canvas.ZoomBy(1, -1, -1);
                        } else if (n == "Fit") {
                            Canvas.Fit();
                        } else if (n == "1:1") {
                            Canvas.Actual();
                        } else {
                            int next = (Array.IndexOf(KindNames, KindName()) + 1) % KindNames.Length;
                            Raster = next == 0 ? (PixelRaster?)null : (PixelRaster)(next - 1);
                        }
                        return true;
                    }
                }
                return true;
            }
            bool press = e.Mouse == MouseKind.Press && e.Button == 0 && _view.Contains(e.X, e.Y) && !Dragging;
            if (press || (e.Mouse == MouseKind.Drag && App.Capture == this)) {
                if (d != null && _view.W > 0 && _view.H > 0) {
                    int px, py;
                    PictureAt(e, out px, out py);
                    if (press) {
                        App.Capture = this;
                        // taken hold of inside the shown part: it moves with the pointer instead of jumping to it
                        bool inside = px >= Canvas.ViewX && px < Canvas.ViewX + Canvas.ViewW && py >= Canvas.ViewY && py < Canvas.ViewY + Canvas.ViewH;
                        _holdX = inside ? px - (Canvas.ViewX + Canvas.ViewW / 2) : 0;
                        _holdY = inside ? py - (Canvas.ViewY + Canvas.ViewH / 2) : 0;
                    }
                    Canvas.CenterOn(px - _holdX, py - _holdY);
                }
                return true;
            }
            if (e.Mouse == MouseKind.Release && App.Capture == this) {
                App.Capture = null;
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>The picture pixel under the pointer (kept inside the small picture).</summary>
        void PictureAt(KeyEvent e, out int px, out int py) {
            IPixelDocument d = Canvas.Document;
            px = (int)((long)Math.Max(0, Math.Min(_view.W - 1, e.X - _view.X)) * d.Width / Math.Max(1, _view.W));
            py = (int)((long)Math.Max(0, Math.Min(_view.H - 1, e.Y - _view.Y)) * d.Height / Math.Max(1, _view.H));
        }
    }

    /// <summary>What a tool receives with a pointer event.</summary>
    public sealed class ToolContext {
        /// <summary>The picture pixel.</summary>
        public int X;
        /// <summary>The picture pixel.</summary>
        public int Y;
        /// <summary>0 left, 1 middle, 2 right</summary>
        public int Button;
        /// <summary>Shift was held.</summary>
        public bool Shift;
        /// <summary>Ctrl was held.</summary>
        public bool Ctrl;
        /// <summary>Alt was held.</summary>
        public bool Alt;
        /// <summary>1 click, 2 double click, 3 triple click</summary>
        public int Clicks;
        /// <summary>The pixel lies inside the picture.</summary>
        public bool Inside;
        /// <summary>The canvas the event came from.</summary>
        public PixelCanvas Canvas;
    }

    /// <summary>The controls of the active tool's options (a brush width, a fill mode, a tolerance); the tool fills it when it becomes active.</summary>
    public sealed class ToolOptions {
        /// <summary>The fields shown in the options pane.</summary>
        public readonly List<FormField> Fields = new List<FormField>();
        /// <summary>Runs when a field changed (the tool reads the new value from the field).</summary>
        public Action<FormField> Changed;
    }

    /// <summary>A mouse tool of a pixel program.</summary>
    public interface ITool {
        /// <summary>The name shown in the tool box.</summary>
        string Name { get; }
        /// <summary>The key that selects the tool (0: none).</summary>
        char Key { get; }
        /// <summary>The icon (a character or two) in the tool box.</summary>
        string Icon { get; }
        /// <summary>The icon as a small picture (null: the characters only).</summary>
        IconPicture Picture { get; }
        /// <summary>Fills the options of the tool when it becomes active.</summary>
        void Options(ToolOptions bar);
        /// <summary>A button went down on the picture; false: the tool did not use it.</summary>
        bool Press(ToolContext c);
        /// <summary>The pointer moved with the button down.</summary>
        void Drag(ToolContext c);
        /// <summary>The button went up.</summary>
        void Release(ToolContext c);
        /// <summary>The pointer moved over the picture with no button down.</summary>
        void Hover(ToolContext c);
        /// <summary>Frames in picture pixels the canvas draws while the tool is active (a brush outline, a selection).</summary>
        IEnumerable<Rect> Overlay { get; }
    }

    /// <summary>The tool box: a vertical list of the tools, one active (radio).</summary>
    public class ToolsWindow : TextWindow {
        /// <summary>The tools in the order they were added.</summary>
        public readonly List<ITool> Tools = new List<ITool>();
        /// <summary>The active tool changed.</summary>
        public Action<ITool> Chosen;

        /// <summary>A tool box.</summary>
        public ToolsWindow(UiApp app) : base(app, "Tools", null) {
            Box.AutoRefresh = true;
            Box.Source = Build;
            Box.Nav.Activate = delegate(int i) { Choose(i); };
        }

        /// <summary>The active tool.</summary>
        public ITool Current {
            get { return Box.Selected >= 0 && Box.Selected < Tools.Count ? Tools[Box.Selected] : null; }
        }

        /// <summary>Makes tool i active.</summary>
        public void Choose(int i) {
            if (i >= 0 && i < Tools.Count) {
                Box.Selected = i;
                if (Chosen != null) {
                    Chosen(Tools[i]);
                }
            }
        }

        /// <summary>The rows, and over each icon its picture where small pictures are shown.</summary>
        public override void DrawContent(Screen s) {
            base.DrawContent(s);
            Rect r = Inner;
            for (int row = 0; row < r.H; row++) {
                int i = Box.FirstLine + row;
                if (i >= 0 && i < Tools.Count) {
                    s.Picture(r.X + 2, r.Y + row, 2, Tools[i].Picture);
                }
            }
        }

        /// <summary>The rows: a mark for the active one, the icon, the name and the key.</summary>
        List<string> Build() {
            List<string> l = new List<string>();
            for (int i = 0; i < Tools.Count; i++) {
                ITool t = Tools[i];
                l.Add((i == Box.Selected ? "▸ " : "  ") + t.Icon + " " + t.Name + (t.Key != 0 ? "  (" + t.Key + ")" : ""));
            }
            return l;
        }

        /// <summary>A tool's key selects it.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) {
                for (int i = 0; i < Tools.Count; i++) {
                    if (Tools[i].Key != 0 && char.ToLowerInvariant(Tools[i].Key) == char.ToLowerInvariant(e.Ch)) {
                        Choose(i);
                        return true;
                    }
                }
            }
            return base.OnKey(e);
        }

        /// <summary>The tools have no right click menu (the text window's copy and find mean nothing here).</summary>
        public override bool OwnsRightClick(int x, int y) {
            return Inner.Contains(x, y);
        }

        /// <summary>A click chooses a tool; the right button does nothing, so the tool stays.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            if (e.Button == 2 && r.Contains(e.X, e.Y)) {
                return true;
            }
            int row = Box.FirstLine + e.Y - r.Y;
            if (e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y) && row >= 0 && row < Tools.Count && !Dragging) {
                Choose(row);
                return true;
            }
            return base.OnMouse(e);
        }
    }

    /// <summary>The colours window: foreground and background, the palette grid, the colour models, a hex field and the recent colours.</summary>
    public class ColorsWindow : DockingPane {
        /// <summary>The foreground colour.</summary>
        public int Fore = 0x000000;
        /// <summary>The background colour.</summary>
        public int Back = 0xFFFFFF;
        /// <summary>The palette; a fixed one snaps every colour typed in any model to its nearest entry.</summary>
        public IPalette Palette = new XtermPalette();
        /// <summary>Runs when the foreground or background changed.</summary>
        public Action Changed;
        /// <summary>The recent colours, newest first (at most 16).</summary>
        public readonly List<int> Recent = new List<int>();
        bool _editBack;
        bool _busy;
        readonly ColorSwatch _fore = new ColorSwatch(2, 1, 6, 2);
        readonly ColorSwatch _back = new ColorSwatch(6, 2, 6, 2);
        readonly SpinBox _r, _g, _b, _h, _s, _v;
        readonly InputLine _hex = new InputLine(5, 11, 9, "");
        readonly ColorGrid _grid;
        readonly ColorGrid _recent;
        readonly Button _which;

        /// <summary>A colours window.</summary>
        public ColorsWindow(UiApp app) : base(app, "Colors", 36, 14) {
            Site = DockSite.Right;
            List<int> all = new List<int>();
            for (int i = 0; i < 256; i++) {
                all.Add(ColorModels.Xterm(i));
            }
            Add(_back);
            Add(_fore);
            _which = new Button(14, 1, "~E~dit: Fore", DialogResult.Cancelled);
            _which.Click += delegate(object sender, System.EventArgs args) {
                _editBack = !_editBack;
                _which.Text = _editBack ? "~E~dit: Back" : "~E~dit: Fore";
                _which.Width = Hot.Length(_which.Text) + 4;
                Show();
            };
            Add(_which);
            Button swap = new Button(14, 2, "S~w~ap", DialogResult.Cancelled);
            swap.Click += delegate(object sender, System.EventArgs args) {
                int t = Fore;
                Fore = Back;
                Back = t;
                Show();
                Tell();
            };
            Add(swap);
            Button reset = new Button(24, 2, "Rese~t~", DialogResult.Cancelled);
            reset.Click += delegate(object sender, System.EventArgs args) {
                Fore = 0x000000;
                Back = 0xFFFFFF;
                Show();
                Tell();
            };
            Add(reset);
            _grid = new ColorGrid(2, 4, 16, 2, all);
            _grid.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { int i = ((NjTui.ColorGrid)sender).SelectedIndex; Set(all[i]); };
            Add(_grid);
            _r = Spin(2, 21, 0, 255);
            _g = Spin(13, 21, 0, 255);
            _b = Spin(24, 21, 0, 255);
            _h = Spin(2, 22, 0, 359);
            _s = Spin(13, 22, 0, 255);
            _v = Spin(24, 22, 0, 255);
            _r.ValueChanged += delegate(object sender, System.EventArgs args) { FromRgb(); };
            _g.ValueChanged += delegate(object sender, System.EventArgs args) { FromRgb(); };
            _b.ValueChanged += delegate(object sender, System.EventArgs args) { FromRgb(); };
            _h.ValueChanged += delegate(object sender, System.EventArgs args) { FromHsv(); };
            _s.ValueChanged += delegate(object sender, System.EventArgs args) { FromHsv(); };
            _v.ValueChanged += delegate(object sender, System.EventArgs args) { FromHsv(); };
            _hex.Top = 23;
            _hex.Left = 6;
            _hex.TextChanged += delegate(object sender, System.EventArgs args) {
                if (_busy) {
                    return;
                }
                int rgb = ColorDialog.Parse(_hex.Text);
                if (rgb >= 0) {
                    Set(rgb);
                }
            };
            Add(new Label(2, 23, "~#~", _hex));
            Add(_hex);
            _recent = new ColorGrid(2, 25, 16, 2, Recent);
            _recent.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { int i = ((NjTui.ColorGrid)sender).SelectedIndex; Set(Recent[i]); };
            Add(_recent);
            Show();
        }

        /// <summary>A spin box with its label letter.</summary>
        SpinBox Spin(int x, int y, int min, int max) {
            SpinBox sb = new SpinBox(x + 2, y, 8, 0);
            sb.Minimum = min;
            sb.Maximum = max;
            Add(sb);
            return sb;
        }

        /// <summary>The colour being edited (foreground or background).</summary>
        public int Current {
            get { return _editBack ? Back : Fore; }
        }

        /// <summary>Sets the colour being edited (a fixed palette snaps it to the nearest entry) and tells Changed.</summary>
        public void Set(int rgb) {
            if (Palette != null && Palette.Fixed) {
                rgb = Palette.Rgb(Palette.Nearest(rgb));
            }
            if (_editBack) {
                Back = rgb;
            } else {
                Fore = rgb;
            }
            Recent.Remove(rgb);
            Recent.Insert(0, rgb);
            while (Recent.Count > 16) {
                Recent.RemoveAt(Recent.Count - 1);
            }
            Show();
            Tell();
        }

        /// <summary>Tells the program.</summary>
        void Tell() {
            if (Changed != null) {
                Changed();
            }
        }

        /// <summary>The red, green and blue boxes changed.</summary>
        void FromRgb() {
            if (!_busy) {
                Set(ColorModels.Rgb(_r.Value, _g.Value, _b.Value));
            }
        }

        /// <summary>The hue, saturation and value boxes changed.</summary>
        void FromHsv() {
            if (!_busy) {
                Set(ColorModels.FromHsv(_h.Value, _s.Value, _v.Value));
            }
        }

        /// <summary>Puts the colours into the swatches and boxes.</summary>
        void Show() {
            _busy = true;
            _fore.Rgb = Fore;
            _back.Rgb = Back;
            int c = Current;
            _r.Value = (c >> 16) & 255;
            _g.Value = (c >> 8) & 255;
            _b.Value = c & 255;
            int h, s, v;
            ColorModels.ToHsv(c, out h, out s, out v);
            _h.Value = h;
            _s.Value = s;
            _v.Value = v;
            _hex.Text = ColorDialog.Hex(c);
            _grid.SelectColor(c);
            _busy = false;
        }

        /// <summary>Draws the labels of the boxes and the pane.</summary>
        public override void DrawContent(Screen s) {
            base.DrawContent(s);
            Rect r = Inner;
            Theme t = App.Theme;
            string[] names = { "R", "G", "B", "H", "S", "V" };
            int[] xs = { 2, 13, 24, 2, 13, 24 };
            int[] ys = { 21, 21, 21, 22, 22, 22 };
            for (int i = 0; i < names.Length; i++) {
                int y = ys[i] - 1 - ScrollY;
                if (y >= 0 && y < r.H) {
                    s.Text(r.X + xs[i] - 1, r.Y + y, names[i], t.Tool);
                }
            }
        }
    }
}
