// Small pictures for symbols (window buttons, tool bar, check boxes, arrows, seals): shown as Sixel pixels over their
// cells when the terminal has Sixel and the program switched them on (UiApp.IconPictures); else the characters stay.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A small picture in one ink (the text color of its cells) or in own colors, scaled smoothly to the cells it covers.</summary>
    public sealed class IconPicture {
        /// <summary>A pixel that shows the background.</summary>
        public const int Clear = -1;
        /// <summary>A pixel in the text color of the cell.</summary>
        public const int Ink = -2;

        /// <summary>Pixels across.</summary>
        public readonly int Width;
        /// <summary>Pixels down.</summary>
        public readonly int Height;
        /// <summary>Row by row: Clear, Ink or 0xRRGGBB.</summary>
        public readonly int[] Pixels;

        /// <summary>A picture of width x height pixels (Clear, Ink or 0xRRGGBB, row by row).</summary>
        public IconPicture(int width, int height, int[] pixels) {
            if (width < 1 || height < 1 || pixels == null || pixels.Length != width * height) {
                throw new ArgumentException("pixels must hold width x height values");
            }
            Width = width;
            Height = height;
            Pixels = pixels;
        }

        /// <summary>A one-ink picture of rows of text: '#' is ink, anything else background.</summary>
        public IconPicture(params string[] rows) {
            if (rows == null || rows.Length == 0) {
                throw new ArgumentException("a picture needs rows");
            }
            Height = rows.Length;
            for (int y = 0; y < rows.Length; y++) {
                Width = Math.Max(Width, rows[y].Length);
            }
            Width = Math.Max(1, Width);
            Pixels = new int[Width * Height];
            for (int y = 0; y < Height; y++) {
                for (int x = 0; x < Width; x++) {
                    Pixels[y * Width + x] = x < rows[y].Length && rows[y][x] == '#' ? Ink : Clear;
                }
            }
        }

        /// <summary>The picture centered in w x h pixels, its proportions kept, edges blended from ink to background.</summary>
        internal int[] Render(int w, int h, int ink, int back) {
            const int Samples = 4;
            int[] px = new int[w * h];
            // a margin around the picture, as around a character
            double scale = Math.Min((w - 1) / (double)Width, h * 0.7 / Height);
            double left = (w - Width * scale) / 2;
            double top = (h - Height * scale) / 2;
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < w; x++) {
                    int r = 0, g = 0, b = 0;
                    for (int sy = 0; sy < Samples; sy++) {
                        for (int sx = 0; sx < Samples; sx++) {
                            double fx = (x + (sx + 0.5) / Samples - left) / scale;
                            double fy = (y + (sy + 0.5) / Samples - top) / scale;
                            int c = fx >= 0 && fy >= 0 && fx < Width && fy < Height ? Pixels[(int)fy * Width + (int)fx] : Clear;
                            c = c == Clear ? back : c == Ink ? ink : c;
                            r += (c >> 16) & 255;
                            g += (c >> 8) & 255;
                            b += c & 255;
                        }
                    }
                    int n = Samples * Samples;
                    // few steps per channel keep the Sixel palette and data small
                    px[y * w + x] = (Step(r / n) << 16) | (Step(g / n) << 8) | Step(b / n);
                }
            }
            return px;
        }

        /// <summary>A channel value on a grid of steps of 5 (pure ink and background survive the Sixel percent scale).</summary>
        static int Step(int v) {
            return Math.Min(255, (v + 8) / 17 * 17);
        }

        /// <summary>The library's picture for a symbol character it draws (null: none).</summary>
        public static IconPicture Of(char symbol) {
            IconPicture p;
            return Symbols.TryGetValue(symbol, out p) ? p : null;
        }

        /// <summary>A checked check box.</summary>
        public static readonly IconPicture BoxOn = new IconPicture(
            "############", "#..........#", "#........###", "#.......###.", "#......###.#", "###...###..#", "#.###.##...#", "#..#####...#",
            "#...###....#", "#....#.....#", "#..........#", "############");

        /// <summary>An empty check box.</summary>
        public static readonly IconPicture BoxOff = new IconPicture(
            "############", "#..........#", "#..........#", "#..........#", "#..........#", "#..........#", "#..........#", "#..........#",
            "#..........#", "#..........#", "#..........#", "############");

        /// <summary>A check box in the third state.</summary>
        public static readonly IconPicture BoxSome = new IconPicture(
            "############", "#..........#", "#..........#", "#..........#", "#..######..#", "#..######..#", "#..######..#", "#..######..#",
            "#..........#", "#..........#", "#..........#", "############");

        /// <summary>A chosen radio button.</summary>
        public static readonly IconPicture RadioOn = new IconPicture(
            "....####....", "..##....##..", ".#........#.", ".#..####..#.", "#..######..#", "#..######..#", "#..######..#", "#..######..#",
            ".#..####..#.", ".#........#.", "..##....##..", "....####....");

        /// <summary>A radio button that is not chosen.</summary>
        public static readonly IconPicture RadioOff = new IconPicture(
            "....####....", "..##....##..", ".#........#.", ".#........#.", "#..........#", "#..........#", "#..........#", "#..........#",
            ".#........#.", ".#........#.", "..##....##..", "....####....");

        static readonly Dictionary<char, IconPicture> Symbols = MakeSymbols();

        /// <summary>The pictures of the symbols the library and its programs draw on buttons and arrows.</summary>
        static Dictionary<char, IconPicture> MakeSymbols() {
            Dictionary<char, IconPicture> d = new Dictionary<char, IconPicture>();
            IconPicture right = new IconPicture("...#......", "...###....", "...#####..", "...#######", "...#####..", "...###....", "...#......");
            IconPicture left = new IconPicture("......#...", "....###...", "..#####...", "#######...", "..#####...", "....###...", "......#...");
            IconPicture down = new IconPicture("..........", "##########", ".########.", "..######..", "...####...", "....##....", "..........");
            IconPicture up = new IconPicture("..........", "....##....", "...####...", "..######..", ".########.", "##########", "..........");
            d['▸'] = right;
            d['►'] = right;
            d['◂'] = left;
            d['◄'] = left;
            d['▾'] = down;
            d['▼'] = down;
            d['▴'] = up;
            d['▲'] = up;
            d['▶'] = new IconPicture("##........", "####......", "######....", "########..", "##########", "########..", "######....", "####......", "##........");
            d['‖'] = new IconPicture("###..###", "###..###", "###..###", "###..###", "###..###", "###..###", "###..###", "###..###", "###..###");
            d['■'] = new IconPicture("########", "########", "########", "########", "########", "########", "########", "########");
            d['↓'] = new IconPicture("....##....", "....##....", "....##....", "....##....", "##..##..##", ".##.##.##.", "..######..", "...####...", "....##....", "##########");
            d['↑'] = new IconPicture("##########", "....##....", "...####...", "..######..", ".##.##.##.", "##..##..##", "....##....", "....##....", "....##....", "....##....");
            d['⤼'] = new IconPicture("...######...", ".##......##.", "#..........#", "#.....##...#", "......######", ".......####.", "........##..", "............", ".....##.....", "....####....", ".....##.....");
            d['×'] = new IconPicture("##......##", "###....###", ".###..###.", "..######..", "...####...", "..######..", ".###..###.", "###....###", "##......##");
            d['□'] = new IconPicture("############", "############", "##........##", "##........##", "##........##", "##........##", "##........##", "##........##", "##........##", "############", "############");
            d['▣'] = new IconPicture("############", "############", "##........##", "##.######.##", "##.######.##", "##.######.##", "##.######.##", "##.######.##", "##........##", "############", "############");
            d['◨'] = new IconPicture("############", "#.....#....#", "#.....#....#", "#.....#....#", "#.....#....#", "#.....#....#", "#.....#....#", "#.....#....#", "#.....#....#", "############");
            d['⬓'] = new IconPicture("############", "#..........#", "#..........#", "#..........#", "############", "#..........#", "#..........#", "#..........#", "#..........#", "############");
            d['◉'] = RadioOn;
            d['○'] = RadioOff;
            d['#'] = new IconPicture("...##..##...", "...##..##...", "############", "############", "..##..##....", "..##..##....", "############", "############", ".##..##.....", ".##..##.....");
            d['⏎'] = new IconPicture(".........##.", ".........##.", ".........##.", "..##.....##.", ".###.....##.", "###########.", "###########.", ".###........", "..##........");
            d['¶'] = new IconPicture(".########", "####.#.#.", "####.#.#.", "####.#.#.", ".###.#.#.", "..##.#.#.", ".....#.#.", ".....#.#.", ".....#.#.", ".....#.#.");
            d['▤'] = new IconPicture("############", "#..........#", "#.########.#", "#..........#", "#.########.#", "#..........#", "#.########.#", "#..........#", "#.########.#", "#..........#", "############");
            d['≣'] = new IconPicture("############", "............", "............", "############", "............", "............", "############", "............", "............", "############");
            d['≡'] = new IconPicture("############", "############", "............", "............", "############", "############", "............", "............", "############", "############");
            d['✚'] = new IconPicture("....####....", "....####....", "....####....", "....####....", "############", "############", "############", "############", "....####....", "....####....", "....####....", "....####....");
            d['⤓'] = new IconPicture(".....##.....", ".....##.....", ".....##.....", "..##.##.##..", "...######...", "....####....", ".....##.....", "............", "##........##", "############", "############");
            d['⇧'] = new IconPicture(".....##.....", "....####....", "...##..##...", "..##....##..", ".##......##.", "####....####", "...##..##...", "...##..##...", "...##..##...", "...######...");
            d['»'] = new IconPicture("##...##.....", ".##...##....", "..##...##...", "...##...##..", "....##...##.", "...##...##..", "..##...##...", ".##...##....", "##...##.....");
            d['?'] = new IconPicture("..######..", ".##....##.", ".##....##.", ".......##.", "......##..", ".....##...", "....##....", "....##....", "..........", "....##....", "....##....");
            d['↶'] = new IconPicture("...#........", "..##........", ".########...", "##########..", ".##....####.", "..##.....##.", "...#......##", "..........##", ".........##.", ".....#####..", ".....####...");
            d['↷'] = new IconPicture("........#...", "........##..", "...########.", "..##########", ".####....##.", ".##.....##..", "##......#...", "##..........", ".##.........", "..#####.....", "...####.....");
            d['✓'] = new IconPicture("..........##", ".........###", "........###.", ".......###..", "##....###...", "###..###....", ".######.....", "..####......", "...##.......");
            d['ⓘ'] = new IconPicture("...######...", ".##......##.", ".#...##...#.", "#....##....#", "#..........#", "#...###....#", "#....##....#", "#....##....#", ".#..####..#.", ".##......##.", "...######...");
            d['⇅'] = new IconPicture("..#.....###.", ".###....###.", "#####...###.", "..#.....###.", "..#...#######", "..#....#####.", "..#.....###..", "..#......#...");
            d['⬡'] = new IconPicture(".....##.....", "...##..##...", ".##......##.", "##........##", "##........##", "##........##", "##........##", ".##......##.", "...##..##...", ".....##.....");
            return d;
        }
    }
}
