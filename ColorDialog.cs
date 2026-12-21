// The colour dialog (Windows' ChooseColor): the 16 basic colours, the 256-colour palette (6x6x6 cube and 24
// grays) and an RGB field (#RRGGBB) with a preview. ColorGrid is the grid of colour cells it is built from:
// arrows move, Enter or Space chooses, a click chooses, a double click chooses and closes.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A grid of colour cells.</summary>
    public sealed class ColorGrid : Control, IChoiceControl {
        /// <summary>RGB of each cell</summary>
        public List<int> Colors = new List<int>();
        /// <summary>Cells per row.</summary>
        public int Cols = 8;
        /// <summary>Width of one cell in columns.</summary>
        public int CellW = 3;
        /// <summary>Index of the chosen cell (-1: none).</summary>
        public int SelectedIndex { get; set; } = -1;
        /// <summary>Enter or a double click.</summary>
        public event EventHandler ItemActivate;
        /// <summary>One click activates (a drop-down).</summary>
        public bool ClickActivates;

        /// <summary>Grid at a position with a column count and cell width; its height follows the colours.</summary>
        public ColorGrid(int x, int y, int cols, int cellW, List<int> colors) {
            Left = x;
            Top = y;
            Cols = Math.Max(1, cols);
            CellW = Math.Max(1, cellW);
            Colors = colors;
            Width = Cols * CellW;
            Height = (colors.Count + Cols - 1) / Cols;
        }

        /// <summary>Selects the cell of a colour (or none).</summary>
        public void SelectColor(int rgb) {
            SelectedIndex = Colors.IndexOf(rgb);
        }

        /// <summary>Draws each cell in its colour; the chosen one with brackets (bold while focused).</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            for (int i = 0; i < Colors.Count; i++) {
                int x = Bounds.X + (i % Cols) * CellW;
                int y = Bounds.Y + i / Cols;
                for (int k = 0; k < CellW; k++) {
                    s.Put(x + k, y, ' ', t.List);
                    s.SetBgRgb(x + k, y, Colors[i]);
                }
                if (i == SelectedIndex) {
                    int c = Colors[i];
                    int lum = ((c >> 16) & 255) * 3 + ((c >> 8) & 255) * 6 + (c & 255);
                    int fg = lum > 1280 ? 0x000000 : 0xFFFFFF;
                    if (CellW >= 3) {
                        s.Put(x, y, '[', t.List);
                        s.Put(x + CellW - 1, y, ']', t.List);
                        s.SetFgRgb(x, y, fg);
                        s.SetFgRgb(x + CellW - 1, y, fg);
                    } else {
                        s.Put(x, y, s.Ascii ? '*' : '•', t.List);
                        s.SetFgRgb(x, y, fg);
                    }
                    for (int k = 0; k < CellW; k++) {
                        s.SetBgRgb(x + k, y, c);
                        if (Focused) {
                            s.SetStyle(x + k, y, Screen.StyleBold);
                        }
                    }
                }
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        int IChoiceControl.Count {
            get { return Colors.Count; }
        }

        /// <summary>The chosen item is another one.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises SelectedIndexChanged.</summary>
        void OnSelectedIndexChanged() {
            if (SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Moves to a cell and reports it.</summary>
        public void Choose(int i) {
            if (Colors.Count == 0) {
                return;
            }
            SelectedIndex = Math.Max(0, Math.Min(Colors.Count - 1, i));
            OnSelectedIndexChanged();
        }

        /// <summary>Arrows move the choice, Home/End go to the first and last cell, Enter activates.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Ctrl || e.Alt) {
                return false;
            }
            int cur = SelectedIndex < 0 ? 0 : SelectedIndex;
            switch (e.Code) {
                case KeyCode.Left: Choose(cur - 1); return true;
                case KeyCode.Right: Choose(SelectedIndex < 0 ? 0 : cur + 1); return true;
                case KeyCode.Up: Choose(cur - Cols >= 0 ? cur - Cols : cur); return true;
                case KeyCode.Down: Choose(cur + Cols < Colors.Count ? cur + Cols : cur); return true;
                case KeyCode.PgUp: Choose(cur % Cols); return true;
                case KeyCode.PgDn: Choose(cur + (Colors.Count - 1 - cur) / Cols * Cols); return true;
                case KeyCode.Home: Choose(0); return true;
                case KeyCode.End: Choose(Colors.Count - 1); return true;
                case KeyCode.Enter:
                    if (ItemActivate != null) {
                        ItemActivate(this, EventArgs.Empty);
                        return true;
                    }
                    return false;
            }
            if (e.Code == KeyCode.Char && e.Ch == ' ') {
                Choose(cur);
                return true;
            }
            return false;
        }

        DateTime _lastClick;
        int _lastCell = -1;

        /// <summary>A click chooses the cell under the pointer, a double click also activates.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Choose((SelectedIndex < 0 ? 0 : SelectedIndex) + (e.Mouse == MouseKind.WheelUp ? -1 : 1));
                return true;
            }
            if (e.Mouse != MouseKind.Press) {
                return true;
            }
            int col = (e.X - Bounds.X) / CellW;
            int row = e.Y - Bounds.Y;
            int i = row * Cols + col;
            if (col < 0 || col >= Cols || row < 0 || i >= Colors.Count) {
                return true;
            }
            Choose(i);
            if (ItemActivate != null && (ClickActivates || (i == _lastCell && (DateTime.Now - _lastClick).TotalMilliseconds < 500))) {
                ItemActivate(this, EventArgs.Empty);
            }
            _lastCell = i;
            _lastClick = DateTime.Now;
            return true;
        }
    }

    /// <summary>A field that shows one colour.</summary>
    public sealed class ColorSwatch : Control {
        /// <summary>The RGB color shown (0xRRGGBB).</summary>
        public int Rgb;

        /// <summary>Swatch at a position with a size.</summary>
        public ColorSwatch(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Focusable = false;
        }

        /// <summary>Fills the field with the colour.</summary>
        public override void Draw(Screen s) {
            for (int y = 0; y < Height; y++) {
                for (int x = 0; x < Width; x++) {
                    s.Put(Bounds.X + x, Bounds.Y + y, ' ', App.Theme.List);
                    s.SetBgRgb(Bounds.X + x, Bounds.Y + y, Rgb);
                }
            }
        }
    }

    /// <summary>The popup of ColorDialog.DropDown.</summary>
    sealed class ColorDrop : Dialog {
        public int Rgb = -1;
        readonly ColorGrid _grid;
        readonly Button _more;

        public ColorDrop(UiApp app, Rect anchor, int rgb) : base("", 38, 10) {
            App = app;
            UseTheme(app.Theme);
            int x = Math.Max(0, Math.Min(anchor.X - 1, app.Screen.Width - 38));
            int y = anchor.Y + 1;
            if (y + 10 > app.Screen.Height - 1) {
                y = Math.Max(0, anchor.Y - 10);
            }
            Bounds = new Rect(x, y, 38, 10);
            _grid = new ColorGrid(1, 1, 36, 1, ColorDialog.Palette256().GetRange(0, 240));
            _grid.SelectColor(rgb);
            _grid.ClickActivates = true;
            _grid.ItemActivate += delegate(object sender, System.EventArgs args) {
                if (_grid.SelectedIndex >= 0) {
                    Rgb = _grid.Colors[_grid.SelectedIndex];
                    Close(1);
                }
            };
            _more = new Button(1, 8, "~M~ore", 0);
            _more.Click += delegate(object sender, System.EventArgs args) { Close(2); };
            Add(_grid);
            Add(_more);
            FocusOn(_grid);
        }

        public override void Draw(Screen s) {
            Theme t = App.Theme;
            s.Fill(Bounds, ' ', t.List);
            s.RoundFrame(Bounds, t.List);
            _grid.Layout();
            _grid.Draw(s);
            _more.Layout();
            _more.Draw(s);
        }

        public override bool OnMouse(KeyEvent e) {
            if (!Bounds.Contains(e.X, e.Y)) {
                if (e.Mouse == MouseKind.Press) {
                    Close(0);
                }
                return true;
            }
            return base.OnMouse(e);
        }
    }

    /// <summary>The colour dialog: basic colours, the 256-colour palette and an RGB field with a preview.</summary>
    public static class ColorDialog {

        /// <summary>The 16 basic colours (the VGA palette).</summary>
        public static readonly int[] Basic = {
            0x000000, 0x0000AA, 0x00AA00, 0x00AAAA, 0xAA0000, 0xAA00AA, 0xAA5500, 0xAAAAAA,
            0x555555, 0x5555FF, 0x55FF55, 0x55FFFF, 0xFF5555, 0xFF55FF, 0xFFFF55, 0xFFFFFF
        };

        /// <summary>The 256-colour palette above the 16 basic entries: the 6x6x6 cube, then 24 grays.</summary>
        public static List<int> Palette256() {
            int[] lv = { 0, 95, 135, 175, 215, 255 };
            List<int> r = new List<int>();
            for (int g = 0; g < 6; g++) {
                for (int red = 0; red < 6; red++) {
                    for (int b = 0; b < 6; b++) {
                        r.Add((lv[red] << 16) | (lv[g] << 8) | lv[b]);
                    }
                }
            }
            for (int i = 0; i < 24; i++) {
                int v = 8 + 10 * i;
                r.Add((v << 16) | (v << 8) | v);
            }
            return r;
        }

        /// <summary>"#RRGGBB" of a colour.</summary>
        public static string Hex(int rgb) {
            return "#" + (rgb & 0xFFFFFF).ToString("X6");
        }

        /// <summary>A colour from "#RRGGBB", "RRGGBB" or "0xRRGGBB"; -1 when the text is none.</summary>
        public static int Parse(string t) {
            string v = (t ?? "").Trim();
            if (v.StartsWith("#")) {
                v = v.Substring(1);
            } else if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                v = v.Substring(2);
            }
            int n;
            if (v.Length == 6 && int.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out n)) {
                return n;
            }
            return -1;
        }

        /// <summary>
        /// A drop-down of the 256 xterm colours under (or above) a field at anchor (screen cells): a click or Enter takes a
        /// colour, "More" opens the colour dialog, Esc or a click outside gives -1.
        /// </summary>
        public static int DropDown(UiApp app, string title, Rect anchor, int rgb) {
            ColorDrop d = new ColorDrop(app, anchor, rgb);
            app.Exec(d);
            if (d.Result == 2) {
                return Ask(app, title, rgb);
            }
            return d.Result == 1 ? d.Rgb : -1;
        }

        /// <summary>Asks for a colour starting at rgb; the chosen RGB, or -1 on Cancel.</summary>
        public static int Ask(UiApp app, string title, int rgb) {
            int w = 62;
            int h = 20;
            Dialog d = new Dialog(title ?? "Color", w, h);
            d.Center(w, h, app);
            d.HelpContext = "menu:Color";
            ColorGrid basic = new ColorGrid(3, 3, 8, 3, new List<int>(Basic));
            ColorGrid pal = new ColorGrid(3, 7, 36, 1, Palette256().GetRange(0, 216));
            ColorGrid gray = new ColorGrid(3, 14, 24, 1, Palette256().GetRange(216, 24));
            InputLine text = new InputLine(3, 17, 12, Hex(rgb));
            ColorSwatch preview = new ColorSwatch(42, 3, 16, 3);
            preview.Rgb = rgb;
            Action<int> show = delegate(int c) {
                preview.Rgb = c;
                basic.SelectColor(c);
                pal.SelectColor(c);
                gray.SelectColor(c);
            };
            basic.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { int i = ((NjTui.ColorGrid)sender).SelectedIndex; text.Text = Hex(basic.Colors[i]); show(basic.Colors[i]); };
            pal.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { int i = ((NjTui.ColorGrid)sender).SelectedIndex; text.Text = Hex(pal.Colors[i]); show(pal.Colors[i]); };
            gray.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { int i = ((NjTui.ColorGrid)sender).SelectedIndex; text.Text = Hex(gray.Colors[i]); show(gray.Colors[i]); };
            text.TextChanged += delegate(object sender, System.EventArgs args) {
                int c = Parse(text.Text);
                if (c >= 0) {
                    show(c);
                }
            };
            show(rgb);
            Action done = delegate() { d.Close(1); };
            basic.ItemActivate += delegate(object sender, System.EventArgs args) { done(); };
            pal.ItemActivate += delegate(object sender, System.EventArgs args) { done(); };
            gray.ItemActivate += delegate(object sender, System.EventArgs args) { done(); };
            d.Add(new Label(2, 2, "~B~asic colors", basic));
            d.Add(basic);
            d.Add(new Label(41, 2, "Preview", null));
            d.Add(preview);
            d.Add(new Label(2, 6, "~P~alette (256 colors)", pal));
            d.Add(pal);
            d.Add(new Label(2, 13, "~G~rays", gray));
            d.Add(gray);
            d.Add(new Label(2, 16, "~R~GB (#RRGGBB)", text));
            d.Add(text);
            Button ok = new Button(w / 2 - 12, h - 2, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, h - 2, "Cancel", 0));
            d.FocusOn(basic);
            app.Exec(d);
            if (d.Result != 1) {
                return -1;
            }
            int r = Parse(text.Text);
            return r >= 0 ? r : preview.Rgb;
        }
    }
}
