// tui-demo --fuzz-emulator: random text and control sequences go to the terminal emulator and to a second, plain model
// of the same rules (VT100 User Guide; Thomas Dickey, "XTerm Control Sequences"); screen and cursor must agree.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>Compares the terminal emulator with a reference model.</summary>
    static class FuzzEmulator {
        /// <summary>The reference: a grid of characters, a cursor, a scroll region and the modes.</summary>
        sealed class Screen2 {
            public readonly int W, H;
            public readonly List<char[]> Rows = new List<char[]>();
            public int X, Y, Top, Bottom, SavedX, SavedY;
            public bool WrapNext, AutoWrap = true, Insert, Origin, SavedOrigin;
            char _last;

            public Screen2(int w, int h) {
                W = w;
                H = h;
                Bottom = h - 1;
                for (int i = 0; i < h; i++) {
                    Rows.Add(Blank());
                }
            }

            /// <summary>An empty row.</summary>
            char[] Blank() {
                return new string(' ', W).ToCharArray();
            }

            /// <summary>Rows top..bottom move up by n, blank rows enter at the bottom.</summary>
            public void Up(int top, int bottom, int n) {
                for (int i = 0; i < Math.Min(n, bottom - top + 1); i++) {
                    Rows.RemoveAt(top);
                    Rows.Insert(bottom, Blank());
                }
            }

            /// <summary>Rows top..bottom move down by n.</summary>
            public void Down(int top, int bottom, int n) {
                for (int i = 0; i < Math.Min(n, bottom - top + 1); i++) {
                    Rows.RemoveAt(bottom);
                    Rows.Insert(top, Blank());
                }
            }

            /// <summary>Line feed: scroll at the bottom margin, else one row down.</summary>
            public void Feed() {
                WrapNext = false;
                if (Y == Bottom) {
                    Up(Top, Bottom, 1);
                } else if (Y < H - 1) {
                    Y++;
                }
            }

            /// <summary>Reverse line feed.</summary>
            public void Back() {
                WrapNext = false;
                if (Y == Top) {
                    Down(Top, Bottom, 1);
                } else if (Y > 0) {
                    Y--;
                }
            }

            /// <summary>A printable character.</summary>
            public void Print(char c) {
                _last = c;
                if (WrapNext) {
                    WrapNext = false;
                    if (AutoWrap) {
                        X = 0;
                        Feed();
                    }
                }
                if (Insert) {
                    Array.Copy(Rows[Y], X, Rows[Y], X + 1, W - X - 1);
                }
                Rows[Y][X] = c;
                if (X < W - 1) {
                    X++;
                } else {
                    WrapNext = true;
                }
            }

            /// <summary>REP: the last printed character again.</summary>
            public void Repeat(int n) {
                if (_last != '\0') {
                    for (int i = 0; i < Math.Min(n, W * H); i++) {
                        Print(_last);
                    }
                }
            }

            /// <summary>Blanks cells from..to-1 of a row.</summary>
            public void Wipe(int y, int from, int to) {
                for (int x = from; x < Math.Min(W, to); x++) {
                    Rows[y][x] = ' ';
                }
            }

            /// <summary>Cursor position, counted from the region in origin mode.</summary>
            public void Go(int row, int column) {
                int top = Origin ? Top : 0, bottom = Origin ? Bottom : H - 1;
                Y = Math.Max(top, Math.Min(bottom, top + row - 1));
                X = Math.Max(0, Math.Min(W - 1, column - 1));
            }
        }

        /// <summary>One random input: the bytes for the emulator, the same change in the model.</summary>
        static string Step(Random r, Screen2 s) {
            int pick = r.Next(30);
            int p = r.Next(4) == 0 ? 0 : r.Next(1, 9);
            if (r.Next(30) == 0) {
                p = 999;
            }
            int n = Math.Max(1, p);
            string num = p == 0 && r.Next(2) == 0 ? "" : p.ToString(CultureInfo.InvariantCulture);
            string csi = "\x1b[";
            if (pick < 6) {
                StringBuilder sb = new StringBuilder();
                for (int i = r.Next(1, pick == 0 ? 60 : 8); i > 0; i--) {
                    char c = (char)('a' + r.Next(26));
                    sb.Append(c);
                    s.Print(c);
                }
                return sb.ToString();
            }
            int save = pick == 28 ? r.Next(2) : 0;      // 0 with pick 28: DECSC, which moves nothing
            if (pick != 24 && !(pick == 28 && save == 0)) {
                s.WrapNext = false;                 // every control function but SGR and DECSC ends the pending wrap
            }
            switch (pick) {
                case 6: s.X = 0; return "\r";
                case 7: s.Feed(); return "\n";
                case 8: s.X = Math.Max(0, s.X - 1); return "\b";
                case 9: s.X = Math.Min(s.W - 1, (s.X / 8 + 1) * 8); return "\t";
                case 10: s.Y = Math.Max(s.Y >= s.Top ? s.Top : 0, s.Y - n); return csi + num + "A";
                case 11: s.Y = Math.Min(s.Y <= s.Bottom ? s.Bottom : s.H - 1, s.Y + n); return csi + num + "B";
                case 12: s.X = Math.Min(s.W - 1, s.X + n); return csi + num + "C";
                case 13: s.X = Math.Max(0, s.X - n); return csi + num + "D";
                case 14: {
                    int col = r.Next(1, s.W + 3);
                    s.Go(n, col);
                    return csi + num + ";" + col + "H";
                }
                case 15: {
                    int how = r.Next(3);
                    if (how == 0) {
                        s.Wipe(s.Y, s.X, s.W);
                        for (int y = s.Y + 1; y < s.H; y++) {
                            s.Wipe(y, 0, s.W);
                        }
                    } else if (how == 1) {
                        s.Wipe(s.Y, 0, s.X + 1);
                        for (int y = 0; y < s.Y; y++) {
                            s.Wipe(y, 0, s.W);
                        }
                    } else {
                        for (int y = 0; y < s.H; y++) {
                            s.Wipe(y, 0, s.W);
                        }
                    }
                    return csi + how + "J";
                }
                case 16: {
                    int how = r.Next(3);
                    s.Wipe(s.Y, how == 0 ? s.X : 0, how == 1 ? s.X + 1 : s.W);
                    return csi + how + "K";
                }
                case 17:
                    if (s.Y >= s.Top && s.Y <= s.Bottom) {
                        s.Down(s.Y, s.Bottom, n);
                        s.X = 0;
                    }
                    return csi + num + "L";
                case 18:
                    if (s.Y >= s.Top && s.Y <= s.Bottom) {
                        s.Up(s.Y, s.Bottom, n);
                        s.X = 0;
                    }
                    return csi + num + "M";
                case 19:
                    for (int i = 0; i < n; i++) {
                        if (i < s.W - s.X) {
                            Array.Copy(s.Rows[s.Y], s.X + 1, s.Rows[s.Y], s.X, s.W - s.X - 1);
                            s.Rows[s.Y][s.W - 1] = ' ';
                        }
                    }
                    return csi + num + "P";
                case 20:
                    for (int i = 0; i < Math.Min(n, s.W - s.X); i++) {
                        Array.Copy(s.Rows[s.Y], s.X, s.Rows[s.Y], s.X + 1, s.W - s.X - 1);
                        s.Rows[s.Y][s.X] = ' ';
                    }
                    return csi + num + "@";
                case 21: {
                    int top = r.Next(1, s.H + 1), bottom = r.Next(5) == 0 ? 999 : r.Next(1, s.H + 1);
                    int b = Math.Min(bottom, s.H);
                    if (top < b) {
                        s.Top = top - 1;
                        s.Bottom = b - 1;
                        s.X = 0;
                        s.Y = s.Origin ? s.Top : 0;
                    }
                    return csi + top + ";" + bottom + "r";
                }
                case 22: {
                    int mode = r.Next(3);
                    bool on = r.Next(2) == 0;
                    if (mode == 0) {
                        s.Origin = on;
                        s.X = 0;
                        s.Y = on ? s.Top : 0;
                        return csi + "?6" + (on ? "h" : "l");
                    }
                    if (mode == 1) {
                        s.AutoWrap = on;
                        return csi + "?7" + (on ? "h" : "l");
                    }
                    s.Insert = on;
                    return csi + "4" + (on ? "h" : "l");
                }
                case 23:
                    if (r.Next(2) == 0) {
                        s.Feed();
                        return "\x1b" + "D";
                    }
                    s.Back();
                    return "\x1b" + "M";
                case 24:
                    return csi + r.Next(48) + "m";
                case 25:
                    s.Wipe(s.Y, s.X, s.X + n);
                    return csi + num + "X";
                case 26:
                    if (r.Next(2) == 0) {
                        s.Up(s.Top, s.Bottom, n);
                        return csi + num + "S";
                    }
                    s.Down(s.Top, s.Bottom, n);
                    return csi + num + "T";
                case 27:
                    if (r.Next(2) == 0) {
                        s.X = Math.Max(0, Math.Min(s.W - 1, n - 1));
                        return csi + num + "G";
                    }
                    s.Y = Math.Max(s.Origin ? s.Top : 0, Math.Min(s.Origin ? s.Bottom : s.H - 1, (s.Origin ? s.Top : 0) + n - 1));
                    return csi + num + "d";
                case 28:
                    if (save == 0) {
                        s.SavedX = s.X;
                        s.SavedY = s.Y;
                        s.SavedOrigin = s.Origin;
                        return "\x1b" + "7";
                    }
                    s.X = s.SavedX;
                    s.Y = s.SavedY;
                    s.Origin = s.SavedOrigin;
                    return "\x1b" + "8";
                default:
                    s.Repeat(n);
                    return csi + num + "b";
            }
        }

        /// <summary>--fuzz-emulator [--seconds n] [--seed n]</summary>
        public static int Run(string[] args) {
            double seconds = 30;
            int seed = 1;
            for (int i = 1; i + 1 < args.Length; i += 2) {
                if (args[i] == "--seconds") {
                    seconds = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
                } else if (args[i] == "--seed") {
                    seed = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                }
            }
            long end = Environment.TickCount64 + (long)(seconds * 1000);
            int session = 0;
            long steps = 0;
            int bad = 0;
            HashSet<string> seen = new HashSet<string>();
            while (Environment.TickCount64 < end) {
                Random r = new Random(unchecked(seed * 1000003 + session));
                int w = r.Next(2, 30), h = r.Next(2, 10);
                TermEmulator term = new TermEmulator(w, h);
                term.Emulation = "xterm";
                Screen2 model = new Screen2(w, h);
                List<string> log = new List<string>();
                for (int k = 0; k < 200; k++) {
                    string send = Step(r, model);
                    log.Add(send.Replace("\x1b", "ESC ").Replace("\r", "CR").Replace("\n", "LF").Replace("\b", "BS").Replace("\t", "TAB"));
                    steps++;
                    term.Feed(send);
                    string wrong = null;
                    if (term.CursorX != model.X || term.CursorY != model.Y) {
                        wrong = "cursor: expected " + model.X + "," + model.Y + ", is " + term.CursorX + "," + term.CursorY;
                    }
                    for (int y = 0; y < h && wrong == null; y++) {
                        string have = new string(term.Rows[y].Ch), want = new string(model.Rows[y]);
                        if (have != want) {
                            wrong = "row " + y + ": expected \"" + want + "\", shows \"" + have + "\"";
                        }
                    }
                    if (wrong != null) {
                        string kind = log[log.Count - 1];
                        if (seen.Add(kind.Substring(kind.Length - 1))) {
                            int first = Math.Max(0, log.Count - 10);
                            Stdio.Out.WriteLine("MISMATCH emulator " + w + "x" + h + " (seed " + seed + " session " + session + " step " + k + "): " + wrong
                                + "\n  last inputs: " + string.Join(" | ", log.GetRange(first, log.Count - first).ToArray()));
                        }
                        bad++;
                        break;
                    }
                }
                session++;
            }
            Stdio.Out.WriteLine("steps " + steps + ", sessions " + session + ", mismatches " + bad);
            return bad > 0 ? 1 : 0;
        }
    }
}
