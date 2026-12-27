// Text icons: 256 colored icons of 11 x 5 cells drawn with half blocks only (space, ▀, ▄, █), two pixels per cell,
// in the colors of the xterm 256-color palette (packed into src/NjTui/Base/Resources/). Palette indexes 0-15 are the 16 slots of the theme; 16-255 go out as RGB on a
// 256-color terminal and as the nearest slot of the theme elsewhere. IconControl shows one icon in a dialog.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>The built-in set of 256 text icons (11 x 5 cells each), by index or name.</summary>
    public static class TextIcons {
        /// <summary>Number of icons.</summary>
        public const int Count = 256;
        /// <summary>Width of an icon in cells.</summary>
        public const int Width = 11;
        /// <summary>Height of an icon in cells.</summary>
        public const int Height = 5;

        static readonly object _lock = new object();
        static string[] _names;
        static int[][][] _pixels;           // [icon][raster: half, quadrant, sextant] row by row: xterm index, -1 transparent
        // the rows of an icon as Sixel pictures, by icon, row and the colors they were made with
        static readonly Dictionary<(int, int, int), IconPicture> _rows = new Dictionary<(int, int, int), IconPicture>();

        /// <summary>Reads the icons once: per icon "@name", "palette a=4 ..." and the three pixel pictures "half", "quad"
        /// and "sext", in the order of icon-names.txt.</summary>
        static void Load() {
            lock (_lock) {
                if (_pixels != null) {
                    return;
                }
                string text;
                using (StreamReader sr = new StreamReader(UiData.Resource("icon-names.txt"))) {
                    text = sr.ReadToEnd();
                }
                _names = text.Replace("\r", "").TrimEnd('\n').Split('\n');
                using (StreamReader sr = new StreamReader(UiData.Resource("text-icons.txt"))) {
                    text = sr.ReadToEnd();
                }
                string[] lines = text.Replace("\r", "").TrimEnd('\n').Split('\n');
                int[][][] pixels = new int[Count][][];
                Dictionary<char, int> palette = new Dictionary<char, int>();
                int at = 0;
                for (int i = 0; i < Count; i++) {
                    at++;                                           // "@name"
                    palette.Clear();
                    palette['.'] = -1;
                    string[] entries = lines[at++].Split(' ');      // "palette a=4 b=15"
                    for (int k = 1; k < entries.Length; k++) {
                        palette[entries[k][0]] = int.Parse(entries[k].Substring(2));
                    }
                    pixels[i] = new int[3][];
                    for (int r = 0; r < 3; r++) {
                        int w = Width * BlockCells.Across((PixelRaster)r);
                        int h = Height * BlockCells.Down((PixelRaster)r);
                        at++;                                       // "half", "quad", "sext"
                        pixels[i][r] = new int[w * h];
                        for (int y = 0; y < h; y++) {
                            for (int x = 0; x < w; x++) {
                                pixels[i][r][y * w + x] = palette[lines[at][x]];
                            }
                            at++;
                        }
                    }
                }
                _pixels = pixels;
            }
        }

        /// <summary>The names of all icons in index order ("arrow-up", ..., "triangle-exclamation").</summary>
        public static string[] Names {
            get {
                Load();
                return _names;
            }
        }

        /// <summary>The index of an icon by name (case ignored); -1 when there is none.</summary>
        public static int IndexOf(string name) {
            Load();
            if (name == null) {
                return -1;
            }
            for (int i = 0; i < _names.Length; i++) {
                if (string.Equals(_names[i], name, StringComparison.OrdinalIgnoreCase)) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>An icon as a picture of the pixels of one raster: 11 x 10 (half blocks), 22 x 10 (quadrants) or
        /// 22 x 15 (sextants, also for Sixel); Clear where the background shows, the 16 theme colours as xterm shows
        /// them. The icon covers 11 x 5 cells of 1:2 in every raster, so its pixels are square only with half blocks.
        /// Null when there is no such icon.</summary>
        public static IconPicture Picture(int index, PixelRaster raster = PixelRaster.Sextant) {
            Load();
            if (index < 0 || index >= Count) {
                return null;
            }
            PixelRaster drawn = raster == PixelRaster.Sixel ? PixelRaster.Sextant : raster;
            int[] from = _pixels[index][(int)drawn];
            int[] pixels = new int[from.Length];
            for (int i = 0; i < from.Length; i++) {
                pixels[i] = from[i] < 0 ? IconPicture.Clear : ColorModels.Xterm(from[i]);
            }
            return new IconPicture(Width * BlockCells.Across(drawn), Height * BlockCells.Down(drawn), pixels);
        }

        /// <summary>The theme slot (0-15) nearest to an RGB color.</summary>
        static int NearestSlot(Screen s, int rgb) {
            int best = 0;
            long bestD = long.MaxValue;
            for (int k = 0; k < 16 && s.Rgb != null && k < s.Rgb.Length; k++) {
                int dr = ((s.Rgb[k] >> 16) & 255) - ((rgb >> 16) & 255);
                int dg = ((s.Rgb[k] >> 8) & 255) - ((rgb >> 8) & 255);
                int db = (s.Rgb[k] & 255) - (rgb & 255);
                long d = 3L * dr * dr + 4L * dg * dg + 2L * db * db;
                if (d < bestD) {
                    bestD = d;
                    best = k;
                }
            }
            return best;
        }

        /// <summary>
        /// Draws icon index with its top-left cell at x, y in the screen's raster (Screen.Resolve with SixelUse.Pictures);
        /// Sixel shows the sextant picture with real pixels over the sextant cells. Transparent pixels (the rounded
        /// corners) take the background of back; ASCII screens get the colors on blanks.
        /// </summary>
        public static void Draw(Screen s, int x, int y, int index, byte back) {
            Load();
            if (index < 0 || index >= Count) {
                return;
            }
            PixelRaster raster = s.Resolve(SixelUse.Pictures);
            bool sixel = raster == PixelRaster.Sixel;
            if (sixel) {
                raster = s.HasSextants ? PixelRaster.Sextant : PixelRaster.Quadrant;
            }
            int across = BlockCells.Across(raster), down = BlockCells.Down(raster);
            int[] from = _pixels[index][(int)raster];
            int backRgb = s.Rgb != null && s.Rgb.Length >= 16 ? s.Rgb[back >> 4] : ColorModels.Xterm(back >> 4);
            int[] q = new int[across * down];
            for (int r = 0; r < Height; r++) {
                for (int c = 0; c < Width; c++) {
                    for (int k = 0; k < q.Length; k++) {
                        int v = from[(r * down + k / across) * Width * across + c * across + k % across];
                        q[k] = v < 0 ? backRgb : Color(s, v);
                    }
                    int first = q[0], second = q[1], bits = 1;          // half blocks: upper and lower pixel
                    if (raster != PixelRaster.Half) {
                        BlockCells.Pick(q, q.Length, out first, out second, out bits);
                    }
                    int ch = s.Ascii ? ' ' : BlockCells.Cell(bits, raster);
                    if (s.Ascii) {
                        second = first;                                 // no block characters: one color per cell
                    }
                    int fg = NearestSlot(s, first), bg = NearestSlot(s, second);
                    s.Put(x + c, y + r, ch, NjTui.Color.Attr(fg, bg));
                    if (s.Rgb == null || s.Rgb.Length < 16 || s.Rgb[fg] != first) {     // theme colors stay the slot's
                        s.SetFgRgb(x + c, y + r, first);
                    }
                    if (s.Rgb == null || s.Rgb.Length < 16 || s.Rgb[bg] != second) {
                        s.SetBgRgb(x + c, y + r, second);
                    }
                }
                if (sixel) {
                    s.FillPicture(SixelUse.Pictures, x, y + r, Width, Row(s, index, r, backRgb));
                }
            }
        }

        /// <summary>The color of an xterm index: the theme's for the 16 slots.</summary>
        static int Color(Screen s, int index) {
            return index < 16 && s.Rgb != null && s.Rgb.Length >= 16 ? s.Rgb[index] : ColorModels.Xterm(index);
        }

        /// <summary>One row of cells of an icon's sextant picture in the screen's colors, for Sixel.</summary>
        static IconPicture Row(Screen s, int index, int row, int backRgb) {
            int colors = backRgb;
            for (int k = 0; k < 16 && s.Rgb != null && k < s.Rgb.Length; k++) {
                colors = colors * 31 + s.Rgb[k];
            }
            IconPicture p;
            if (!_rows.TryGetValue((index, row, colors), out p)) {
                int w = Width * 2;
                int[] from = _pixels[index][(int)PixelRaster.Sextant];
                int[] pixels = new int[w * 3];
                for (int i = 0; i < pixels.Length; i++) {
                    int v = from[row * 3 * w + i];
                    int c = v < 0 ? backRgb : Color(s, v);
                    pixels[i] = Screen.Rgb256(Screen.Index256(c));          // as the text cells around are shown
                }
                p = new IconPicture(w, 3, pixels);
                _rows[(index, row, colors)] = p;
            }
            return p;
        }
    }

    /// <summary>A control that shows one text icon (11 x 5 cells); it takes no focus.</summary>
    public sealed class IconControl : Control {
        /// <summary>The index of the icon shown (TextIcons); -1 shows nothing.</summary>
        public int Icon { get; set; }

        /// <summary>Icon control at a position, showing the icon of that name (TextIcons.Names).</summary>
        public IconControl(int x, int y, string name) {
            Left = x;
            Top = y;
            Width = TextIcons.Width;
            Height = TextIcons.Height;
            Focusable = false;
            Icon = TextIcons.IndexOf(name);
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            byte back = Parent != null ? Parent.BodyAttr : App.Theme.Dialog;
            TextIcons.Draw(s, Bounds.X, Bounds.Y, Icon, back);
        }
    }
}
