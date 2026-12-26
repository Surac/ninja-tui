// Pixel art of a fixed size: half blocks, one column per pixel, two pixel rows per cell, no scaling, with a
// transparent colour (device pictures, board photographs).
using System;

namespace NjTui {

    /// <summary>A picture of fixed size in half blocks.</summary>
    public sealed class PixelArt : Control {
        /// <summary>A colour whose pixels are not drawn (-1: none); negative pixels are never drawn.</summary>
        public int Transparent { get; set; } = -1;
        /// <summary>The background where one half of a cell is transparent (-1: the dialog's).</summary>
        public int BackRgb { get; set; } = -1;
        int[] _px;
        int _w, _rows;

        /// <summary>Art of w x h pixels (0xRRGGBB, row by row) at a position.</summary>
        public PixelArt(int x, int y, int[] px, int w, int h) {
            Left = x;
            Top = y;
            Set(px, w, h);
            Focusable = false;
        }

        /// <summary>Another picture of w x h pixels; the control takes its size.</summary>
        public void Set(int[] px, int w, int h) {
            _w = Math.Max(0, w);
            Width = _w;
            Height = (Math.Max(0, h) + 1) / 2;
            _rows = Math.Max(0, h);
            _px = px ?? new int[0];
            BaseW = DesignW = Width;            // the new size is the one a dialog's layout keeps
            BaseH = DesignH = Height;
            Bounds = new Rect(Bounds.X, Bounds.Y, Width, Height);
        }

        /// <summary>A pixel, or -1 where nothing is drawn.</summary>
        int At(int x, int y) {
            int i = y * _w + x;
            int c = x < _w && y < _rows && i < _px.Length ? _px[i] : -1;
            return c == Transparent ? -1 : c;
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            for (int y = 0; y < b.H; y++) {
                for (int x = 0; x < b.W; x++) {
                    int top = At(x, 2 * y), low = At(x, 2 * y + 1);
                    bool upper = top >= 0, lower = low >= 0;
                    if (!upper && !lower) {
                        continue;           // what lies below shows
                    }
                    char c = s.Ascii ? '#' : upper ? '\u2580' : '\u2584';
                    s.Put(b.X + x, b.Y + y, c, App.Theme.Dialog);
                    s.SetFgRgb(b.X + x, b.Y + y, upper ? top : low);
                    if (upper && lower) {
                        s.SetBgRgb(b.X + x, b.Y + y, low);
                    } else if (BackRgb >= 0) {
                        s.SetBgRgb(b.X + x, b.Y + y, BackRgb);
                    }
                }
            }
        }
    }
}
