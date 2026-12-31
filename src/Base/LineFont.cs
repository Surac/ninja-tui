// The line face of the large big fonts and of Sixel text: every character of Windows-1252 as a few polylines without
// serifs, drawn at run time into pixels of any size, normal, bold, italic and bold italic, hinted: pens are whole pixels
// wide, stems and the heights of the letters lie on pixel edges. Grid: x 0 to 8; y 0 cap top, 6 small top, 16 baseline,
// 21 descender. Strokes are separated by ';', points are "x,y", '~' marks a round corner, one point alone is a dot.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NjTui {
    /// <summary>Draws the letters of the line face into pixel boxes.</summary>
    static class LineFont {
        /// <summary>The grey steps of a drawn pixel: 0 (empty) to Steps (full).</summary>
        public const int Steps = 15;

        static readonly Dictionary<char, string> Shapes = new Dictionary<char, string> {
            { '!', "4,0 4,11;4,16" },
            { '"', "2.5,0 2.5,4;5.5,0 5.5,4" },
            { '#', "3,0 1.5,16;6.5,0 5,16;0.5,5 8,5;0,11 7.5,11" },
            { '$', "7.5,3.5 ~7,2 ~0.5,2 ~0.5,8 ~7.5,8 ~7.5,14 ~1,14 0.5,12.5;4,0 4,16" },
            { '%', "0,16 8,0;~1.8,0 ~3.6,0 ~3.6,5 ~0,5 ~0,0 ~1.8,0;~6.2,11 ~8,11 ~8,16 ~4.4,16 ~4.4,11 ~6.2,11" },
            { '&', "8,16 ~1,6 ~1,0 ~6,0 ~6,5 ~0,10 ~0,16 ~5,16 8,10" },
            { '\'', "4,0 4,4" },
            { '(', "5.5,0 ~2.5,4 ~2.5,14 5.5,18" },
            { ')', "2.5,0 ~5.5,4 ~5.5,14 2.5,18" },
            { '*', "4,3 4,11;0.8,5 7.2,9;7.2,5 0.8,9" },
            { '+', "4,5 4,13;0,9 8,9" },
            { ',', "4.3,15 4.3,16 3,19" },
            { '-', "1.5,9 6.5,9" },
            { '.', "4,16" },
            { '/', "0.5,16 7.5,0" },
            { '0', "~4,0 ~8,0 ~8,16 ~0,16 ~0,0 ~4,0;0,12.5 8,3.5" },
            { '1', "1,3 4.5,0 4.5,16;1,16 8,16" },
            { '2', "0,2.5 ~1,0 ~8,0 ~8,7 0,16 8,16" },
            { '3', "0,1.5 ~1,0 ~8,0 ~8,7.5 2.5,7.5;5,7.5 ~8,7.5 ~8,16 ~1,16 0,14.5" },
            { '4', "6,16 6,0 0,11 8,11" },
            { '5', "7.5,0 0.5,0 0.5,7 ~2,6.5 ~8,6.5 ~8,16 ~1,16 0,14.5" },
            { '6', "7,1 ~5,0 ~0,0 ~0,16 ~8,16 ~8,7 ~1.5,7 0,9" },
            { '7', "0,0 8,0 2.5,16" },
            { '8', "~4,7.5 ~1,7.5 ~1,0 ~7,0 ~7,7.5 ~4,7.5 ~0,7.5 ~0,16 ~8,16 ~8,7.5 4,7.5" },
            { '9', "8,7 ~6.5,9 ~0,9 ~0,0 ~8,0 ~8,16 ~3,16 1,15" },
            { ':', "4,7;4,16" },
            { ';', "4.3,7;4.3,15 4.3,16 3,19" },
            { '<', "7,4 1,9.5 7,15" },
            { '=', "0.5,7 7.5,7;0.5,12 7.5,12" },
            { '>', "1,4 7,9.5 1,15" },
            { BigFont.Glyph0, "0,0 8,0 8,16 0,16 0,0" },
            { '?', "0,2.5 ~1,0 ~8,0 ~8,6 ~4,8 4,11.5;4,16" },
            { '@', "6,11 ~5,12.5 ~2.8,12.5 ~2.8,6 ~6,6 6,7;6,6 6,11 ~6.5,12.5 ~8,12.5 ~8,0 ~0,0 ~0,19 7,19" },
            { 'A', "0,16 ~0,0 ~8,0 8,16;0,9 8,9" },
            { 'B', "0,0 0,16 ~8,16 ~8,7.5 0,7.5;0,0 ~7,0 ~7,7.5 4,7.5" },
            { 'C', "8,2 ~7,0 ~0,0 ~0,16 ~7,16 8,14" },
            { 'D', "0,0 ~8,0 ~8,16 0,16 0,0" },
            { 'E', "8,0 0,0 0,16 8,16;0,8 6,8" },
            { 'F', "8,0 0,0 0,16;0,8 6,8" },
            { 'G', "8,2 ~7,0 ~0,0 ~0,16 ~8,16 8,9 4.5,9" },
            { 'H', "0,0 0,16;8,0 8,16;0,8 8,8" },
            { 'I', "1.5,0 6.5,0;4,0 4,16;1.5,16 6.5,16" },
            { 'J', "8,0 ~8,16 ~0,16 0,12" },
            { 'K', "0,0 0,16;8,0 0,10;2.8,7.2 8,16" },
            { 'L', "0,0 0,16 8,16" },
            { 'M', "0,16 0,0 4,8 8,0 8,16" },
            { 'N', "0,16 0,0 8,16 8,0" },
            { 'O', "~4,0 ~8,0 ~8,16 ~0,16 ~0,0 ~4,0" },
            { 'P', "0,16 0,0 ~8,0 ~8,9 0,9" },
            { 'Q', "~4,0 ~8,0 ~8,16 ~0,16 ~0,0 ~4,0;4.5,11.5 8,18" },
            { 'R', "0,16 0,0 ~8,0 ~8,8 0,8;4,8 8,16" },
            { 'S', "8,2 ~7,0 ~0,0 ~0,7.5 ~8,8.5 ~8,16 ~1,16 0,14" },
            { 'T', "0,0 8,0;4,0 4,16" },
            { 'U', "0,0 ~0,16 ~8,16 8,0" },
            { 'V', "0,0 4,16 8,0" },
            { 'W', "0,0 1.7,16 4,5 6.3,16 8,0" },
            { 'X', "0,0 8,16;8,0 0,16" },
            { 'Y', "0,0 4,8 8,0;4,8 4,16" },
            { 'Z', "0,0 8,0 0,16 8,16" },
            { '[', "6,0 2.5,0 2.5,18 6,18" },
            { '\\', "0.5,0 7.5,16" },
            { ']', "2,0 5.5,0 5.5,18 2,18" },
            { '^', "1,6 4,0 7,6" },
            { '_', "0,19 8,19" },
            { '`', "2.5,0 5,3" },
            { 'a', "0.5,7.5 ~2,6 ~7,6 7,8 7,16;7,10.5 ~1,10.5 ~0,13 ~1,16 ~4.5,16 7,13.5" },
            { 'b', "0,0 0,16;0,9 ~2,6 ~8,6 ~8,16 ~2,16 0,13" },
            { 'c', "8,7 ~6.5,6 ~0,6 ~0,16 ~6.5,16 8,15" },
            { 'd', "8,0 8,16;8,9 ~6,6 ~0,6 ~0,16 ~6,16 8,13" },
            { 'e', "0,11 8,11 ~8,6 ~0,6 ~0,16 ~6,16 8,14.5" },
            { 'f', "7.5,0.5 ~6,0 ~3,0 3,3 3,16;0.5,6 6.5,6" },
            { 'g', "8,6 8,19 ~7,21 1,21;8,9 ~6,6 ~0,6 ~0,15 ~6,15 8,12" },
            { 'h', "0,0 0,16;0,9 ~2,6 ~8,6 8,9 8,16" },
            { 'i', "4,2;1.5,6 4,6 4,16;1.5,16 6.5,16" },
            { 'j', "5.5,2;2,6 5.5,6 5.5,19 ~4.5,21 1,21" },
            { 'k', "0,0 0,16;7,6 0,13;2.6,10.5 8,16" },
            { 'l', "1.5,0 4,0 ~4,16 7,16" },
            { 'm', "0,6 0,16;0,8 ~1.5,6 ~4,6 4,9 4,16;4,9 ~5.5,6 ~8,6 8,9 8,16" },
            { 'n', "0,6 0,16;0,9 ~2,6 ~8,6 8,9 8,16" },
            { 'o', "~4,6 ~8,6 ~8,16 ~0,16 ~0,6 ~4,6" },
            { 'p', "0,6 0,21;0,9 ~2,6 ~8,6 ~8,16 ~2,16 0,13" },
            { 'q', "8,6 8,21;8,9 ~6,6 ~0,6 ~0,16 ~6,16 8,13" },
            { 'r', "0.5,6 0.5,16;0.5,10 ~3,6 ~7,6 8,7.5" },
            { 's', "7.5,7 ~6,6 ~0.5,6 ~0.5,10.5 ~7.5,11.5 ~7.5,16 ~1.5,16 0.5,15" },
            { 't', "3,1.5 3,13 ~3,16 ~6,16 7.5,15;0.5,6 7,6" },
            { 'u', "0,6 0,13 ~0,16 ~6,16 8,13;8,6 8,16" },
            { 'v', "0.5,6 4,16 7.5,6" },
            { 'w', "0,6 1.8,16 4,8 6.2,16 8,6" },
            { 'x', "0.5,6 7.5,16;7.5,6 0.5,16" },
            { 'y', "0,6 4,16;8,6 4,16 ~2,21 0.5,21" },
            { 'z', "0.5,6 7.5,6 0.5,16 7.5,16" },
            { '{', "6,0 ~3.5,0 ~3.5,9 1.5,9 ~3.5,9 ~3.5,18 6,18" },
            { '|', "4,0 4,19" },
            { '}', "2,0 ~4.5,0 ~4.5,9 6.5,9 ~4.5,9 ~4.5,18 2,18" },
            { '~', "0.5,10.5 ~2,8 ~6,11 7.5,8.5" },
            { '€', "8,2 ~7,0 ~2,0 ~2,16 ~7,16 8,14;0,6 6,6;0,10 5.5,10" },
            { '‚', "4.3,15 4.3,16 3,19" },
            { 'ƒ', "8,0.5 ~7,0 ~5,0 3,19 ~2,21 0,21;1.5,7 7,7" },
            { '„', "1.6,14.3 2.5,14.3 2.5,15.7 1.6,15.7 1.6,14.3;2.5,15.7 1,18.5;5.6,14.3 6.5,14.3 6.5,15.7 5.6,15.7 5.6,14.3;6.5,15.7 5,18.5" },
            { '…', "0.5,16;4,16;7.5,16" },
            { '†', "4,0 4,18;1,5 7,5" },
            { '‡', "4,0 4,18;1,5 7,5;1,13 7,13" },
            { 'ˆ', "2,3 4,0 6,3" },
            { '‰', "0,16 7,0;~1.4,0 ~2.8,0 ~2.8,5 ~0,5 ~0,0 ~1.4,0;~3.4,11 ~4.6,11 ~4.6,16 ~2.2,16 ~2.2,11 ~3.4,11;~6.8,11 ~8,11 ~8,16 ~5.6,16 ~5.6,11 ~6.8,11" },
            { '‹', "5.5,6 2.5,11 5.5,16" },
            { '›', "2.5,6 5.5,11 2.5,16" },
            { '‘', "3.3,2.8 4.2,2.8 4.2,4.2 3.3,4.2 3.3,2.8;3.3,2.8 4.8,0" },
            { '’', "3.6,0 4.5,0 4.5,1.4 3.6,1.4 3.6,0;4.5,1.4 3,4.2" },
            { '“', "1.3,2.8 2.2,2.8 2.2,4.2 1.3,4.2 1.3,2.8;1.3,2.8 2.8,0;5.3,2.8 6.2,2.8 6.2,4.2 5.3,4.2 5.3,2.8;5.3,2.8 6.8,0" },
            { '”', "1.6,0 2.5,0 2.5,1.4 1.6,1.4 1.6,0;2.5,1.4 1,4.2;5.6,0 6.5,0 6.5,1.4 5.6,1.4 5.6,0;6.5,1.4 5,4.2" },
            { '•', "4,10" },
            { '–', "0.5,9 7.5,9" },
            { '—', "0,9 8,9" },
            { '˜', "1.5,3 ~3,0.5 ~5,3 6.5,0.5" },
            { '™', "0,0 3.4,0;1.7,0 1.7,7;4.6,7 4.6,0 6.3,4 8,0 8,7" },
            { '\u00A0', "" },
            { '¡', "4,6;4,11 4,21" },
            { '¢', "7.5,7 ~6,6 ~0.5,6 ~0.5,16 ~6,16 7.5,15;4,3 4,19" },
            { '£', "7.5,2 ~6.5,0 ~2,0 ~2,12 0.5,16 8,16;0,8.5 6,8.5" },
            { '¤', "~4,5 ~7,5 ~7,12 ~1,12 ~1,5 ~4,5;0,3 1.5,5.5;8,3 6.5,5.5;0,14 1.5,11.5;8,14 6.5,11.5" },
            { '¥', "0,0 4,8 8,0;4,8 4,16;1,9 7,9;1,13 7,13" },
            { '¦', "4,0 4,7;4,12 4,19" },
            { '§', "7,1 ~6,0 ~1,0 ~1,5 ~7,8 ~7,12 4,13;4,6 ~1,7 ~1,11 ~7,14 ~7,19 ~2,19 1,18" },
            { '¨', "2,2;6,2" },
            { '©', "~4,2 ~8,2 ~8,14 ~0,14 ~0,2 ~4,2;5.5,6 ~4.5,5 ~2.3,5 ~2.3,11 ~4.5,11 5.5,10" },
            { 'ª', "2,1 ~3,0 ~6,0 6,7;6,3.5 ~2,3.5 ~2,7 ~4,7 6,5.5;1.5,10 6.5,10" },
            { '«', "4,6 1,11 4,16;7,6 4,11 7,16" },
            { '¬', "0.5,9 7.5,9 7.5,13" },
            { '\u00AD', "1.5,9 6.5,9" },
            { '®', "~4,2 ~8,2 ~8,14 ~0,14 ~0,2 ~4,2;2.7,11 2.7,5 ~5.7,5 ~5.7,8 2.7,8;4,8 5.7,11" },
            { '¯', "1,1 7,1" },
            { '°', "~4,0 ~6,0 ~6,5 ~2,5 ~2,0 ~4,0" },
            { '±', "4,3 4,11;0,7 8,7;0,15 8,15" },
            { '²', "2,1 ~3,0 ~6,0 ~6,3 2,8 6,8" },
            { '³', "2,0.5 ~3,0 ~6,0 ~6,4 3.5,4 ~6,4 ~6,8 ~3,8 2,7.5" },
            { '´', "3,3 5.5,0" },
            { 'µ', "0,6 0,21;0,13 ~1,16 ~6,16 8,13;8,6 8,16" },
            { '¶', "6,16 6,0 ~0,0 ~0,9 3.5,9;3.5,0 3.5,16" },
            { '·', "4,10" },
            { '¸', "4,16 4,18 ~6,19 ~5,21 2.5,21" },
            { '¹', "2.5,1.5 4.5,0 4.5,8;2.5,8 6.5,8" },
            { 'º', "~4,0 ~6,0 ~6,7 ~2,7 ~2,0 ~4,0;1.5,10 6.5,10" },
            { '»', "1,6 4,11 1,16;4,6 7,11 4,16" },
            { '¿', "4,6;4,10.5 4,14 ~0,16 ~0,21 ~7,21 8,18.5" },
            { '¼', "0,16 8,0;0.5,1 2,0 2,7;7,9 4.5,14 8,14;7,12 7,19" },
            { '½', "0,16 8,0;0.5,1 2,0 2,7;5,11 ~6,9 ~8,9 ~8,12 5,19 8,19" },
            { '¾', "0,16 8,0;0,0 ~3,0 ~3,3.5 1.5,3.5 ~3,3.5 ~3,7 0,7;7,9 4.5,14 8,14;7,12 7,19" },
            { '×', "1,5.5 7,13.5;7,5.5 1,13.5" },
            { '÷', "0,9.5 8,9.5;4,4.5;4,14.5" },
            { 'Æ', "0,16 3.5,0 8,0;4,0 4,16 8,16;4,8 7,8;1.6,11 4,11" },
            { 'Ð', "1,0 ~8,0 ~8,16 1,16 1,0;0,8 4.5,8" },
            { 'Ø', "~4,0 ~8,0 ~8,16 ~0,16 ~0,0 ~4,0;0,17 8,-1" },
            { 'Þ', "0,0 0,16;0,3.5 ~8,3.5 ~8,12 0,12" },
            { 'ß', "0,16 ~0,0 ~7,0 ~7,7 3,7.5 ~8,8 ~8,16 3,16" },
            { 'æ', "0,7 ~1,6 ~4,6 4,9 4,16;4,11 ~0,11 ~0,16 ~2.5,16 4,13.5;4,9 ~5,6 ~8,6 8,11 4,11;4,13 ~5,16 ~7,16 8,15" },
            { 'ð', "1.5,0 ~7,3 ~8,8 ~8,16 ~0,16 ~0,7 ~6,7 8,9;2,4 6,0" },
            { 'ø', "~4,6 ~8,6 ~8,16 ~0,16 ~0,6 ~4,6;0,17 8,5" },
            { 'þ', "0,0 0,21;0,9 ~2,6 ~8,6 ~8,16 ~2,16 0,13" },
            { 'œ', "~2,6 ~4,6 ~4,16 ~0,16 ~0,6 ~2,6;4,11 8,11 ~8,6 ~4,6 ~4,16 ~7,16 8,15" },
            { 'Œ', "8,0 ~0,0 ~0,16 8,16;4,0 4,16;4,8 7,8" },
            { 'ı', "1.5,6 4,6 4,16;1.5,16 6.5,16" },
        };

        static readonly string[] Accents = {
            "2.5,0 5,3",    // grave
            "3,3 5.5,0",    // acute
            "1.8,3 4,0 6.2,3",    // circ
            "1.5,3 ~3,0.5 ~5,3 6.5,0.5",    // tilde
            "2,2;6,2",    // uml
            "~4,0 ~5.8,0 ~5.8,3 ~2.2,3 ~2.2,0 ~4,0",    // ring
            "1.8,0 4,3 6.2,0",    // caron
            "4,16 4,18 ~6,19 ~5,21 2.5,21",    // cedilla
        };

        const int Cedilla = 7;

        // accented letters: the character, then its base; one group per accent in the order of Accents
        static readonly string[] Marked = {
            "ÀAÈEÌIÒOÙUàaèeìıòoùu",
            "ÁAÉEÍIÓOÚUÝYáaéeíıóoúuýy",
            "ÂAÊEÎIÔOÛUâaêeîıôoûu",
            "ÃAÑNÕOãañnõo",
            "ÄAËEÏIÖOÜUŸYäaëeïıöoüuÿy",
            "ÅAåa",
            "ŠSŽZšsžz",
            "ÇCçc",
        };

        static readonly Dictionary<char, List<double[][]>> Parsed = new Dictionary<char, List<double[][]>>();

        /// <summary>True when the face has the character (all of Windows-1252).</summary>
        public static bool Has(char c) {
            char letter;
            int accent;
            return c == ' ' || Shapes.ContainsKey(c) || Find(c, out letter, out accent);
        }

        /// <summary>The characters of the face.</summary>
        public static List<char> Characters() {
            List<char> all = new List<char>(Shapes.Keys);
            all.Add(' ');
            for (int i = 0; i < Marked.Length; i++) {
                for (int k = 0; k < Marked[i].Length; k += 2) {
                    all.Add(Marked[i][k]);
                }
            }
            return all;
        }

        /// <summary>The base letter and the accent of an accented letter.</summary>
        static bool Find(char c, out char letter, out int accent) {
            for (int i = 0; i < Marked.Length; i++) {
                for (int k = 0; k < Marked[i].Length; k += 2) {
                    if (Marked[i][k] == c) {
                        letter = Marked[i][k + 1];
                        accent = i;
                        return true;
                    }
                }
            }
            letter = c;
            accent = -1;
            return false;
        }

        /// <summary>One stroke as points, the marked corners rounded with a quadratic curve.</summary>
        internal static double[][] Stroke(string text) {
            string[] words = text.Split(' ');
            double[][] pts = new double[words.Length][];
            bool[] round = new bool[words.Length];
            for (int i = 0; i < words.Length; i++) {
                round[i] = words[i][0] == '~';
                string[] xy = words[i].TrimStart('~').Split(',');
                pts[i] = new double[] { double.Parse(xy[0], CultureInfo.InvariantCulture), double.Parse(xy[1], CultureInfo.InvariantCulture) };
            }
            List<double[]> path = new List<double[]>();
            path.Add(pts[0]);
            for (int i = 1; i + 1 < pts.Length; i++) {
                double[] a = pts[i - 1], b = pts[i], c = pts[i + 1];
                if (!round[i]) {
                    path.Add(b);
                    continue;
                }
                double d1 = Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
                double d2 = Math.Sqrt((c[0] - b[0]) * (c[0] - b[0]) + (c[1] - b[1]) * (c[1] - b[1]));
                double t1 = Math.Min(3.0, d1 / 2) / d1, t2 = Math.Min(3.0, d2 / 2) / d2;
                double x0 = b[0] + (a[0] - b[0]) * t1, y0 = b[1] + (a[1] - b[1]) * t1;
                double x2 = b[0] + (c[0] - b[0]) * t2, y2 = b[1] + (c[1] - b[1]) * t2;
                for (int k = 0; k <= 12; k++) {
                    double u = k / 12.0, v = 1 - u;
                    path.Add(new double[] { v * v * x0 + 2 * u * v * b[0] + u * u * x2, v * v * y0 + 2 * u * v * b[1] + u * u * y2 });
                }
            }
            if (pts.Length > 1) {
                path.Add(pts[pts.Length - 1]);
            }
            return path.ToArray();
        }

        /// <summary>The strokes of a character in grid units; capitals under an accent are pressed down.</summary>
        internal static List<double[][]> Strokes(char c) {
            List<double[][]> all;
            if (Parsed.TryGetValue(c, out all)) {
                return all;
            }
            all = new List<double[][]>();
            char letter;
            int accent;
            if (Find(c, out letter, out accent)) {
                bool press = accent != Cedilla && char.IsUpper(letter);
                List<double[][]> body = Strokes(letter);
                for (int i = 0; i < body.Count; i++) {
                    double[][] copy = new double[body[i].Length][];
                    for (int k = 0; k < copy.Length; k++) {
                        double y = body[i][k][1];
                        copy[k] = new double[] { body[i][k][0], press ? 4.0 + y * 12 / 16 : y };
                    }
                    all.Add(copy);
                }
                string[] marks = Accents[accent].Split(';');
                for (int i = 0; i < marks.Length; i++) {
                    double[][] mark = Stroke(marks[i]);
                    for (int k = 0; press && k < mark.Length; k++) {
                        mark[k] = new double[] { mark[k][0], mark[k][1] - 1.8 };
                    }
                    all.Add(mark);
                }
            } else {
                string[] parts = Shapes[c].Split(';');
                for (int i = 0; i < parts.Length; i++) {
                    if (parts[i].Length > 0) {
                        all.Add(Stroke(parts[i]));
                    }
                }
            }
            Parsed[c] = all;
            return all;
        }

        /// <summary>Moves a stroke's centre so that both edges of a pen of this width fall on pixel edges.</summary>
        static double Snap(double v, int pen) {
            return Math.Floor(v - pen / 2.0 + 0.5) + pen / 2.0;
        }

        /// <summary>The knots of one axis: the metric lines first, then the straight stems not close to one of them.</summary>
        static List<double[]> Knots(double[] metrics, List<double> stems, int pen) {
            stems.Sort();
            List<double> lines = new List<double>(metrics);
            lines.AddRange(stems);
            List<double[]> knots = new List<double[]>();
            for (int i = 0; i < lines.Count; i++) {
                bool near = false;
                for (int k = 0; k < knots.Count; k++) {
                    near = near || Math.Abs(lines[i] - knots[k][0]) <= 0.75;
                }
                if (!near) {
                    knots.Add(new double[] { lines[i], Snap(lines[i], pen) });
                }
            }
            knots.Sort((a, b) => a[0].CompareTo(b[0]));
            return knots;
        }

        /// <summary>A coordinate mapped by the knots, linear between two of them, so that curves follow their stems.</summary>
        static double Fit(double v, List<double[]> knots) {
            if (knots.Count == 0) {
                return v;
            }
            if (v <= knots[0][0]) {
                return v + knots[0][1] - knots[0][0];
            }
            for (int i = 0; i + 1 < knots.Count; i++) {
                double[] a = knots[i], b = knots[i + 1];
                if (v <= b[0]) {
                    return a[1] + (v - a[0]) / (b[0] - a[0]) * (b[1] - a[1]);
                }
            }
            return v + knots[knots.Count - 1][1] - knots[knots.Count - 1][0];
        }

        /// <summary>A character of size rows in a box of w x h pixels, row by row: each pixel 0 to Steps. The box is as
        /// many cells wide as high, a cell twice as high as wide.</summary>
        public static byte[] Cover(char c, int rows, int w, int h, bool bold, bool italic) {
            byte[] pixels = new byte[w * h];
            if (c == ' ' || !Has(c)) {
                return pixels;
            }
            double sx = w / (10.0 * rows), sy = h / (20.0 * rows);      // pixels per pixel of a 10 x 20 cell
            int light = Math.Max(1, (int)((int)(1.5 * rows + 0.5) * sx + 0.5));
            int design = (int)((bold ? italic ? 2.0 : 2.25 : 1.5) * rows + 0.5);
            int penX = Math.Max(bold ? light + 1 : 1, (int)(design * sx + 0.5));
            int penY = Math.Max(1, (int)(design * sy + 0.5));
            double lean = italic ? 0.14 : 0;
            double cap = penY / 2.0 + h * 0.08, baseline = h * 0.74;
            double left = penX / 2.0 + w * 0.04, right = w * 0.92 - penX / 2.0;
            double slant = lean * (baseline - cap) / sy * sx;
            left += slant * 0.35;
            right -= slant * 0.35;

            List<double[][]> strokes = Strokes(c);
            List<double[][]> lines = new List<double[][]>(strokes.Count);
            List<double> xs = new List<double>(), ys = new List<double>();
            for (int i = 0; i < strokes.Count; i++) {
                double[][] line = new double[strokes[i].Length][];
                for (int k = 0; k < line.Length; k++) {
                    line[k] = new double[] { left + strokes[i][k][0] / 8 * (right - left), cap + strokes[i][k][1] / 16 * (baseline - cap) };
                    if (k > 0 && Math.Abs(line[k][0] - line[k - 1][0]) < 0.01) {
                        xs.Add(line[k][0]);
                    }
                    if (k > 0 && Math.Abs(line[k][1] - line[k - 1][1]) < 0.01) {
                        ys.Add(line[k][1]);
                    }
                }
                lines.Add(line);
            }
            // cap height, small letter height, baseline and descender are the same in every character
            double[] metrics = new double[] { cap, cap + 6 / 16.0 * (baseline - cap), baseline, cap + 21 / 16.0 * (baseline - cap) };
            List<double[]> ky = Knots(metrics, ys, penY);
            List<double[]> kx = italic ? new List<double[]>() : Knots(new double[0], xs, penX);

            int k4 = w * h <= 4000 ? 8 : 4;                             // samples per pixel and direction
            bool[] set = new bool[w * k4 * h * k4];
            for (int i = 0; i < lines.Count; i++) {
                double[][] line = lines[i];
                for (int k = 0; k < line.Length; k++) {
                    double y = Fit(line[k][1], ky);
                    double x = italic ? line[k][0] + lean * ((cap + baseline) / 2 - y) / sy * sx : Fit(line[k][0], kx);
                    line[k] = new double[] { x, y };
                }
                double grow = line.Length == 1 ? c == '\u2022' ? 3 : 1.25 : 1;
                double rx = penX / 2.0 * grow, ry = penY / 2.0 * grow;
                for (int k = 0; k == 0 || k + 1 < line.Length; k++) {
                    Segment(set, w * k4, h * k4, k4, line[k], line[line.Length == 1 ? k : k + 1], rx, ry);
                }
            }
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < w; x++) {
                    int n = 0;
                    for (int j = 0; j < k4; j++) {
                        for (int i = 0; i < k4; i++) {
                            n += set[(y * k4 + j) * w * k4 + x * k4 + i] ? 1 : 0;
                        }
                    }
                    pixels[y * w + x] = (byte)((n * Steps + k4 * k4 / 2) / (k4 * k4));
                }
            }
            return pixels;
        }

        /// <summary>Sets the samples within the pen (radii rx, ry) of the line from a to b.</summary>
        static void Segment(bool[] set, int w, int h, int k, double[] a, double[] b, double rx, double ry) {
            int x0 = Math.Max(0, (int)((Math.Min(a[0], b[0]) - rx) * k)), x1 = Math.Min(w - 1, (int)((Math.Max(a[0], b[0]) + rx) * k) + 1);
            int y0 = Math.Max(0, (int)((Math.Min(a[1], b[1]) - ry) * k)), y1 = Math.Min(h - 1, (int)((Math.Max(a[1], b[1]) + ry) * k) + 1);
            // in units of the pen radii the pen is a circle of radius 1
            double ax = a[0] / rx, ay = a[1] / ry, dx = b[0] / rx - ax, dy = b[1] / ry - ay, length = dx * dx + dy * dy;
            for (int y = y0; y <= y1; y++) {
                double py = (y + 0.5) / k / ry - ay;
                for (int x = x0; x <= x1; x++) {
                    double px = (x + 0.5) / k / rx - ax;
                    double t = length > 0 ? Math.Max(0, Math.Min(1, (px * dx + py * dy) / length)) : 0;
                    double ex = px - t * dx, ey = py - t * dy;
                    if (ex * ex + ey * ey <= 1) {
                        set[y * w + x] = true;
                    }
                }
            }
        }
    }
}
