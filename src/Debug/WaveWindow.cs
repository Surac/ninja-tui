// The logic analyser view: channels of a WaveData as traces in text cells. WaveRender turns a time window into one
// string per channel (single bits as ▁ ▔ with ╱ ╲ edges, buses as ═ runs with their value and ╳ where it changes)
// and a time ruler; a command line tool can print these strings, WaveWindow shows them in a window with a time
// cursor, two measuring cursors A and B (Δt and 1/Δt in the status bar), zoom, pan and a search for the next edge.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>Draws channels as text: a window of time (T0, UnitsPerCell) into cells.</summary>
    public sealed class WaveRender {
        /// <summary>The channels and the time base.</summary>
        public WaveData Data { get; set; }
        /// <summary>The channels shown, top to bottom</summary>
        public readonly List<WaveChannel> Order = new List<WaveChannel>();
        /// <summary>Per bus: 16, 10, 2, 97 (ASCII)</summary>
        public readonly Dictionary<WaveChannel, int> Radix = new Dictionary<WaveChannel, int>();
        /// <summary>The time at the left edge of the first cell</summary>
        public long T0 { get; set; }
        /// <summary>Time units one cell stands for</summary>
        public double UnitsPerCell { get; set; } = 1;
        /// <summary>Plain characters only (_ - / \ = X) for simple terminals and logs</summary>
        public bool Ascii { get; set; }

        /// <summary>A renderer for all channels of the data, in their order.</summary>
        public WaveRender(WaveData data) {
            Data = data;
            Order.AddRange(data.Channels);
        }

        /// <summary>The radix a channel's values are shown in.</summary>
        public int RadixOf(WaveChannel c) {
            int r;
            return Radix.TryGetValue(c, out r) ? r : 16;
        }

        /// <summary>Shows the whole dump in a number of cells.</summary>
        public void Fit(int cells) {
            long start = Data.Start;
            long span = Math.Max(1, Data.End - start);
            T0 = start;
            UnitsPerCell = Math.Max(1e-3, (double)span / Math.Max(1, cells));
        }

        /// <summary>The time at the left edge of a cell.</summary>
        public long TimeAt(int cell) {
            return T0 + (long)Math.Floor(cell * UnitsPerCell);
        }

        /// <summary>The cell a time lies in (may be outside 0..cells-1).</summary>
        public int CellOf(long time) {
            return (int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, Math.Floor((time - T0) / UnitsPerCell)));
        }

        /// <summary>Zooms by a factor around a time that keeps its cell (factor &lt; 1: in, &gt; 1: out).</summary>
        public void Zoom(double factor, long around, int cell) {
            UnitsPerCell = Math.Max(1e-3, Math.Min(1e15, UnitsPerCell * factor));
            T0 = around - (long)Math.Floor(cell * UnitsPerCell);
        }

        /// <summary>One channel as a string of cells.</summary>
        public string Trace(WaveChannel c, int cells) {
            char[] row = new char[Math.Max(0, cells)];
            if (c.Bits == 1) {
                SingleBit(c, row);
            } else {
                Bus(c, row);
            }
            return new string(row);
        }

        /// <summary>The changes in a cell: index of the first change at or after its start, and how many lie inside it.</summary>
        void CellChanges(WaveChannel c, int cell, out int first, out int count) {
            long a = TimeAt(cell);
            long b = Math.Max(a + 1, TimeAt(cell + 1));
            first = c.IndexAt(a - 1) + 1;
            count = 0;
            for (int j = first; j < c.Times.Count && c.Times[j] < b; j++) {
                count++;
            }
        }

        /// <summary>A single bit: levels, edges and many edges in one cell.</summary>
        void SingleBit(WaveChannel c, char[] row) {
            for (int i = 0; i < row.Length; i++) {
                long a = TimeAt(i);
                int first, count;
                CellChanges(c, i, out first, out count);
                int before = first - 1;          // the change in force just before the cell
                if (a > Data.End || (before < 0 && count == 0)) {
                    row[i] = ' ';
                    continue;
                }
                if (count == 0) {
                    row[i] = Level(c.Values[before], c.States[before]);
                } else if (count == 1 && before >= 0) {
                    row[i] = Edge(c.Values[before], c.States[before], c.Values[first], c.States[first]);
                } else if (count == 1) {
                    row[i] = Level(c.Values[first], c.States[first]);
                } else {
                    row[i] = Ascii ? '#' : '┃';        // several edges in one cell: zoom in to see them
                }
            }
        }

        /// <summary>The character of a steady level.</summary>
        char Level(ulong v, WaveState st) {
            if (st == WaveState.Unknown) {
                return Ascii ? 'x' : '░';
            }
            if (st == WaveState.HighZ) {
                return Ascii ? '~' : '─';
            }
            return v != 0 ? (Ascii ? '-' : '▔') : (Ascii ? '_' : '▁');
        }

        /// <summary>The character of one change from a level to another.</summary>
        char Edge(ulong v0, WaveState s0, ulong v1, WaveState s1) {
            if (s0 != WaveState.Known || s1 != WaveState.Known) {
                return Ascii ? 'X' : '╳';
            }
            return v1 != 0 ? (Ascii ? '/' : '╱') : (Ascii ? '\\' : '╲');
        }

        /// <summary>A bus: runs of one value with the value written in them, ╳ where the value changes.</summary>
        void Bus(WaveChannel c, char[] row) {
            int n = row.Length;
            bool[] change = new bool[n];
            int[] index = new int[n];           // the change in force in the cell (after its changes), -1: none yet
            for (int i = 0; i < n; i++) {
                int first, count;
                CellChanges(c, i, out first, out count);
                change[i] = count > 0 && first > 0;
                index[i] = first - 1 + count;
                if (TimeAt(i) > Data.End) {
                    index[i] = -2;              // after the end of the dump
                }
            }
            int k = 0;
            while (k < n) {
                if (index[k] < 0) {
                    row[k] = ' ';
                    k++;
                    continue;
                }
                if (change[k]) {
                    row[k] = Ascii ? 'X' : '╳';
                    k++;
                    continue;
                }
                int s = k;
                while (k < n && index[k] == index[s] && !change[k]) {
                    k++;
                }
                int len = k - s;
                int ix = index[s];
                WaveState st = c.States[ix];
                char fill = st == WaveState.Unknown ? (Ascii ? 'x' : '░') : st == WaveState.HighZ ? (Ascii ? '~' : '─') : (Ascii ? '=' : '═');
                for (int j = s; j < k; j++) {
                    row[j] = fill;
                }
                string text = c.Format(c.Values[ix], st, RadixOf(c));
                if (st == WaveState.Known && text.Length + 2 <= len) {
                    int at = s + (len - text.Length) / 2;
                    for (int j = 0; j < text.Length; j++) {
                        row[at + j] = text[j];
                    }
                } else if (st == WaveState.Known && text.Length <= len && len >= 1) {
                    for (int j = 0; j < text.Length; j++) {
                        row[s + j] = text[j];
                    }
                }
            }
        }

        /// <summary>The tick step in time units: 1, 2 or 5 times a power of ten, at least minCells cells apart.</summary>
        public long TickStep(int minCells) {
            double want = UnitsPerCell * Math.Max(1, minCells);
            long step = 1;
            while (true) {
                if (step >= want) {
                    return step;
                }
                if (step * 2 >= want) {
                    return step * 2;
                }
                if (step * 5 >= want) {
                    return step * 5;
                }
                if (step > long.MaxValue / 20) {
                    return step;
                }
                step *= 10;
            }
        }

        /// <summary>The time ruler: a ┆ at every tick with its time after it; ticks lists their cells.</summary>
        public string Ruler(int cells, List<int> ticks) {
            char[] row = new char[Math.Max(0, cells)];
            for (int i = 0; i < row.Length; i++) {
                row[i] = ' ';
            }
            long step = TickStep(12);
            long t = (long)Math.Ceiling((double)TimeAt(0) / step) * step;
            for (; ; t += step) {
                int cell = CellOf(t);
                if (cell >= cells) {
                    break;
                }
                if (cell < 0) {
                    continue;
                }
                if (ticks != null) {
                    ticks.Add(cell);
                }
                row[cell] = Ascii ? '|' : '┆';
                string label = Data.TimeText(t, Ascii);
                if (cell + 1 + label.Length > cells) {
                    continue;                   // only the tick where its time does not fit
                }
                for (int j = 0; j < label.Length; j++) {
                    row[cell + 1 + j] = label[j];
                }
            }
            return new string(row);
        }

        /// <summary>The whole picture as text lines (command line): the ruler, then one line per channel with its name.</summary>
        public List<string> Lines(int cells, int nameW) {
            List<string> lines = new List<string>();
            lines.Add(new string(' ', nameW + 1) + Ruler(cells, null));
            for (int i = 0; i < Order.Count; i++) {
                WaveChannel c = Order[i];
                string name = c.Name + (c.Bits > 1 && c.Decoder.Length == 0 && c.Name.IndexOf('[') < 0 ? "[" + (c.Bits - 1) + ":0]" : "");
                if (name.Length > nameW) {
                    name = name.Substring(0, Math.Max(0, nameW - 1)) + (Ascii ? "~" : "…");
                }
                lines.Add(name.PadRight(nameW) + " " + Trace(c, cells));
            }
            return lines;
        }
    }

    /// <summary>The logic analyser window: a WaveBox with a frame, scroll bars and status.</summary>
    public sealed class WaveWindow : Window, ISplitView {
        /// <summary>The first view, laid into the window: where the program sets up what it shows and listens.</summary>
        public WaveBox Box {
            get { return (WaveBox)Splitter.First; }
        }
        readonly WaveBox _first;

        /// <summary>A wave window on an app for a dump.</summary>
        public WaveWindow(UiApp app, WaveData data) {
            App = app;
            _first = new WaveBox(0, 0, 1, 1, data);
            _first.App = app;
            _first.Host = this;
            Title = "Wave - " + (data.Source.Length > 0 ? System.IO.Path.GetFileName(data.Source) : "capture");
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:wave";
            VBar = true;
            HBar = true;
        }

        /// <summary>The box that holds the view or views, laid into the window as it is now.</summary>
        public SplitBox Splitter {
            get {
                if (_split == null) {
                    _split = new SplitBox(_first);
                }
                _split.App = App;
                _split.Host = this;
                _first.App = App;
                _split.Bounds = Inner;
                _split.Arrange();
                return _split;
            }
        }
        SplitBox _split;

        /// <summary>The view with the keys, laid into the window as it is now.</summary>
        public WaveBox Current {
            get { return (WaveBox)Splitter.Current; }
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Current.StatusText();
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Current.FooterItems();
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Current.VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Current.SetVTop(top);
        }

        /// <inheritdoc/>
        public override void HScroll(out int total, out int left, out int visible) {
            Current.HScroll(out total, out left, out visible);
        }

        /// <inheritdoc/>
        public override void SetHLeft(int left) {
            Current.SetHLeft(left);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Splitter.OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            return Splitter.OnMouse(e) || base.OnMouse(e);
        }
    }
}
