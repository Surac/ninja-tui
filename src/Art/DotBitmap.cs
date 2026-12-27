// A bitmap of single dots for point and vector screens (storage tube terminals, scope displays): plot dots and lines,
// then show them as real pixels (Pixels, Sixel; or PictureBox.SetPicture with KeepLit) or, on a terminal without graphics, as
// block characters (BlockRows: half blocks, quadrants or sextants). Dots stay visible at every size: a lit dot lights all it falls on.
using System;
using System.Text;

namespace NjTui {

    /// <summary>A grid of dots that are lit or dark, shown as pixels or as block characters.</summary>
    public sealed class DotBitmap {
        /// <summary>Dots across.</summary>
        public readonly int Width;
        /// <summary>Dots down.</summary>
        public readonly int Height;
        readonly bool[] _dots;

        /// <summary>A dark bitmap of width x height dots.</summary>
        public DotBitmap(int width, int height) {
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            _dots = new bool[Width * Height];
        }

        /// <summary>Counts the changes, so that a viewer sends a picture again only after one.</summary>
        public long Version { get; private set; }

        /// <summary>All dots dark.</summary>
        public void Clear() {
            Array.Clear(_dots, 0, _dots.Length);
            Version++;
        }

        /// <summary>Lights a dot (0, 0 is the top left); outside the bitmap nothing happens.</summary>
        public void Set(int x, int y) {
            if (x < 0 || x >= Width || y < 0 || y >= Height) {
                return;
            }
            _dots[y * Width + x] = true;
            Version++;
        }

        /// <summary>True when a dot is lit.</summary>
        public bool IsSet(int x, int y) {
            return x >= 0 && x < Width && y >= 0 && y < Height && _dots[y * Width + x];
        }

        /// <summary>Lights a straight line between two dots (Bresenham).</summary>
        public void Line(int x0, int y0, int x1, int y1) {
            int dx = Math.Abs(x1 - x0);
            int dy = -Math.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            while (true) {
                Set(x0, y0);
                if (x0 == x1 && y0 == y1) {
                    return;
                }
                int e2 = 2 * err;
                if (e2 >= dy) {
                    err += dy;
                    x0 += sx;
                }
                if (e2 <= dx) {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        /// <summary>The picture scaled to w x h pixels in the colours 0xRRGGBB, row by row.</summary>
        public int[] Pixels(int w, int h, int fore, int back) {
            int[] px = new int[w * h];
            Array.Fill(px, back);
            for (int y = 0; y < Height; y++) {
                int y0 = y * h / Height;
                int y1 = Math.Max(y0 + 1, (y + 1) * h / Height);
                for (int x = 0; x < Width; x++) {
                    if (!_dots[y * Width + x]) {
                        continue;
                    }
                    int x0 = x * w / Width;
                    int x1 = Math.Max(x0 + 1, (x + 1) * w / Width);
                    for (int py = y0; py < y1; py++) {
                        for (int qx = x0; qx < x1; qx++) {
                            px[py * w + qx] = fore;
                        }
                    }
                }
            }
            return px;
        }

        /// <summary>The Sixel sequence of the picture scaled to w x h pixels, to be written at the cursor.</summary>
        public string Sixel(int w, int h, int fore, int back) {
            return SixelCodec.Encode(Pixels(w, h, fore, back), w, h);
        }

        /// <summary>The picture as rows of block characters in cols x rows cells, in the given raster (Sixel counts as
        /// quadrants).</summary>
        public string[] BlockRows(int cols, int rows, PixelRaster raster) {
            int across = BlockCells.Across(raster), down = BlockCells.Down(raster);
            int w = cols * across;
            int[] px = Pixels(w, rows * down, 1, 0);
            string[] lines = new string[rows];
            for (int row = 0; row < rows; row++) {
                StringBuilder sb = new StringBuilder(cols);
                for (int col = 0; col < cols; col++) {
                    int bits = 0;
                    for (int k = 0; k < across * down; k++) {
                        bits |= px[(row * down + k / across) * w + col * across + k % across] << k;
                    }
                    Screen.AppendCode(sb, BlockCells.Cell(bits, raster));
                }
                lines[row] = sb.ToString();
            }
            return lines;
        }
    }
}
