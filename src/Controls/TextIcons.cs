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

        static uint[] _cells;
        static string[] _names;
        static readonly object _lock = new object();
        static readonly char[] Chars = { ' ', '▀', '▄', '█' };

        /// <summary>Loads the packed cells and names built into the assembly on first use.</summary>
        static void Load() {
            lock (_lock) {
                if (_cells != null) {
                    return;
                }
                byte[] bin;
                using (Stream s = UiData.Resource("text-icons-11x5.bin")) {
                    bin = new byte[s.Length];
                    s.ReadExactly(bin, 0, bin.Length);
                }
                uint[] cells = new uint[bin.Length / 4];
                for (int i = 0; i < cells.Length; i++) {
                    cells[i] = BitConverter.ToUInt32(bin, i * 4);
                }
                string text;
                using (StreamReader sr = new StreamReader(UiData.Resource("icon-names.txt"))) {
                    text = sr.ReadToEnd();
                }
                _names = text.Replace("\r", "").TrimEnd('\n').Split('\n');
                _cells = cells;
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

        /// <summary>An icon as a picture of its half block pixels (Width x 2 Height; Clear where the background shows, the
        /// 16 theme colours as xterm shows them); null when there is no such icon.</summary>
        public static IconPicture Picture(int index) {
            Load();
            if (index < 0 || index >= Count || (index + 1) * Width * Height > _cells.Length) {
                return null;
            }
            int[] pixels = new int[Width * Height * 2];
            for (int r = 0; r < Height; r++) {
                for (int c = 0; c < Width; c++) {
                    uint v = _cells[(index * Height + r) * Width + c];
                    int ch = (int)(v & 3);
                    int fg = (int)((v >> 2) & 511) - 1;
                    int bg = (int)((v >> 11) & 511) - 1;
                    int front = fg < 0 ? IconPicture.Clear : ColorModels.Xterm(fg);
                    int behind = bg < 0 ? IconPicture.Clear : ColorModels.Xterm(bg);
                    pixels[2 * r * Width + c] = ch == 1 || ch == 3 ? front : behind;
                    pixels[(2 * r + 1) * Width + c] = ch == 2 || ch == 3 ? front : behind;
                }
            }
            return new IconPicture(Width, Height * 2, pixels);
        }

        /// <summary>RGB (0xRRGGBB) of an xterm palette index 16-255: the 6x6x6 cube or the gray ramp.</summary>
        static int XtermRgb(int i) {
            if (i >= 232) {
                int g = 8 + (i - 232) * 10;
                return (g << 16) | (g << 8) | g;
            }
            i -= 16;
            int[] lv = { 0, 95, 135, 175, 215, 255 };
            return (lv[i / 36] << 16) | (lv[i / 6 % 6] << 8) | lv[i % 6];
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
        /// Draws icon index with its top-left cell at x, y. Cells in the default color (the rounded corners) take the
        /// background of back; ASCII screens get the colors on blanks.
        /// </summary>
        public static void Draw(Screen s, int x, int y, int index, byte back) {
            Load();
            if (index < 0 || index >= Count || (index + 1) * Width * Height > _cells.Length) {
                return;
            }
            int backSlot = back >> 4;
            for (int r = 0; r < Height; r++) {
                for (int c = 0; c < Width; c++) {
                    uint v = _cells[(index * Height + r) * Width + c];
                    int ch = (int)(v & 3);
                    int fg = (int)((v >> 2) & 511) - 1;
                    int bg = (int)((v >> 11) & 511) - 1;
                    if (s.Ascii && ch != 0) {
                        bg = ch == 2 ? bg : fg;     // no half blocks: the cell shows one color, the upper one where it has two
                        ch = 0;
                    }
                    int fgSlot = fg < 0 ? backSlot : fg < 16 ? fg : NearestSlot(s, XtermRgb(fg));
                    int bgSlot = bg < 0 ? backSlot : bg < 16 ? bg : NearestSlot(s, XtermRgb(bg));
                    s.Put(x + c, y + r, Chars[ch], Color.Attr(fgSlot, bgSlot));
                    if (fg >= 16) {
                        s.SetFgRgb(x + c, y + r, XtermRgb(fg));
                    }
                    if (bg >= 16) {
                        s.SetBgRgb(x + c, y + r, XtermRgb(bg));
                    }
                }
            }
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
