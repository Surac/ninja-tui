// Small pictures of the tools, shown as Sixel pixels over their characters when the terminal can and the program's
// settings switch small pictures on; else the characters stay.
using NjTui;

namespace Ninja.Art {
    /// <summary>The pictures of the picture tools and the drawing tools, 12 x 12 pixels in the text color.</summary>
    public static class ToolArt {
        /// <summary>Move: a cross of arrows.</summary>
        public static readonly IconPicture Move = new IconPicture(
            ".....##.....", "....####....", "...######...", ".....##.....", ".#...##...#.", "############", "############", ".#...##...#.",
            ".....##.....", "...######...", "....####....", ".....##.....");
        /// <summary>Select a box: a dashed rectangle.</summary>
        public static readonly IconPicture SelectBox = new IconPicture(
            "............", "###.###..###", "#..........#", "#..........#", "............", "#..........#", "#..........#", "............",
            "#..........#", "#..........#", "###.###..###", "............");
        /// <summary>Select an oval: a dashed oval.</summary>
        public static readonly IconPicture SelectOval = new IconPicture(
            "............", "....####....", "..##....##..", "............", ".#........#.", "#..........#", "#..........#", ".#........#.",
            "............", "..##....##..", "....####....", "............");
        /// <summary>Lasso: a loop with its rope.</summary>
        public static readonly IconPicture Lasso = new IconPicture(
            "....#####...", "..##.....##.", ".#.........#", "#..........#", "#..........#", ".#........#.", "..##...###..", "....###.....",
            "...##.......", "..#..#......", "..#..#......", "...##.......");
        /// <summary>Magic wand: a stick with sparks.</summary>
        public static readonly IconPicture Wand = new IconPicture(
            "..#.....#...", "..#....###..", "#####...#...", "..#.........", "..#..##.....", "....####..#.", ".....###.###", "......###.#.",
            ".......###..", "........###.", ".........###", "..........##");
        /// <summary>Move the selection: a dashed box with an arrow out of it.</summary>
        public static readonly IconPicture MoveSelection = new IconPicture(
            "##.##.##....", "#...........", "............", "#...#####...", "#...######..", "....##..##..", "#...##...##.", "#........###",
            ".....#....##", "#.....#.####", "#......#####", "##.##...####");
        /// <summary>Pencil.</summary>
        public static readonly IconPicture Pencil = new IconPicture(
            ".........##.", "........####", ".......#.###", "......#...#.", ".....#...#..", "....#...#...", "...#...#....", "..#...#.....",
            ".##..#......", ".###.#......", "####........", "##..........");
        /// <summary>Eraser.</summary>
        public static readonly IconPicture Eraser = new IconPicture(
            "............", "......####..", ".....#....#.", "....#.....##", "...#.....#.#", "..####..#..#", ".######.#.#.", "#######.##..",
            "######..#...", ".####..#....", "..######....", "############");
        /// <summary>Fill: a tipped bucket and a drop.</summary>
        public static readonly IconPicture Fill = new IconPicture(
            "....##......", "...#..#.....", "...#.##.....", "...##..#....", "..##....#...", ".##########.", "###########.", ".########.##",
            "..######..##", "...####...##", "....##....##", "..........#.");
        /// <summary>Colour picker: a dropper.</summary>
        public static readonly IconPicture Picker = new IconPicture(
            "........###.", ".......#####", "......######", ".....######.", "......####..", ".....#..#...", "....#..#....", "...#..#.....",
            "..#..#......", ".#..#.......", ".###........", "#...........");
        /// <summary>Line.</summary>
        public static readonly IconPicture Line = new IconPicture(
            "..........##", ".........###", "........###.", ".......###..", "......###...", ".....###....", "....###.....", "...###......",
            "..###.......", ".###........", "###.........", "##..........");
        /// <summary>Rectangle.</summary>
        public static readonly IconPicture Rectangle = new IconPicture(
            "............", "############", "############", "##........##", "##........##", "##........##", "##........##", "##........##",
            "##........##", "############", "############", "............");
        /// <summary>Oval.</summary>
        public static readonly IconPicture Oval = new IconPicture(
            "............", "...######...", ".###....###.", ".#........#.", "##........##", "##........##", "##........##", ".#........#.",
            ".###....###.", "...######...", "............", "............");
        /// <summary>Arrow.</summary>
        public static readonly IconPicture Arrow = new IconPicture(
            "....########", "......######", ".......#####", "......######", ".....###.###", "....###...##", "...###.....#", "..###.......",
            ".###........", "###.........", "##..........", "............");
        /// <summary>Polygon: five corners.</summary>
        public static readonly IconPicture Polygon = new IconPicture(
            ".....##.....", "...##..##...", ".##......##.", "##........##", ".#........#.", ".##......##.", "..#......#..", "..#......#..",
            "..##....##..", "...#....#...", "...######...", "............");
        /// <summary>Text: a capital T.</summary>
        public static readonly IconPicture Text = new IconPicture(
            "############", "############", "##...##...##", "#....##....#", ".....##.....", ".....##.....", ".....##.....", ".....##.....",
            ".....##.....", ".....##.....", "...######...", "...######...");
        /// <summary>Symbol: a part of a circuit.</summary>
        public static readonly IconPicture Symbol = new IconPicture(
            "............", "...######...", "...#....#...", "...#....#...", "####....####", "...#....#...", "...#....#...", "...#....#...",
            "...######...", "............", "............", "............");
        /// <summary>Pin: a contact with its lead.</summary>
        public static readonly IconPicture Pin = new IconPicture(
            "............", "............", "......###...", ".....#...#..", ".....#...#..", "######...#..", ".....#...#..", ".....#...#..",
            "......###...", "............", "............", "............");
        /// <summary>Table: a grid.</summary>
        public static readonly IconPicture Table = new IconPicture(
            "############", "#...#..#...#", "#...#..#...#", "############", "#...#..#...#", "#...#..#...#", "############", "#...#..#...#",
            "#...#..#...#", "############", "............", "............");
        /// <summary>Type: characters and the text cursor.</summary>
        public static readonly IconPicture Type = new IconPicture(
            "............", "........###.", ".........#..", ".####....#..", ".....#...#..", ".#####...#..", "#....#...#..", "#....#...#..",
            ".#####...#..", "........###.", "............", "............");
        /// <summary>Brush.</summary>
        public static readonly IconPicture Brush = new IconPicture(
            "..........##", ".........###", "........###.", ".......###..", "......###...", "....####....", "...#####....", "..######....",
            "..#####.....", ".#####......", "####........", "##..........");
        /// <summary>Colour: a palette of paints.</summary>
        public static readonly IconPicture Colour = new IconPicture(
            "....#####...", "..##.....##.", ".#..##....#.", "#...##.##..#", "#......##..#", "#.##.......#", "#.##....####", "#......#....",
            ".#..##.#....", ".#..##..#...", "..##....#...", "....####....");
    }
}
