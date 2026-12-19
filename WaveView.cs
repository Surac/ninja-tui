// The logic analyser view: channels of a WaveData as traces in text cells. WaveRender turns a time window into one
// string per channel (single bits as ▁ ▔ with ╱ ╲ edges, buses as ═ runs with their value and ╳ where it changes)
// and a time ruler; the command line (ninja wave) prints these strings, WaveView shows them in a window with a time
// cursor, two measuring cursors A and B (Δt and 1/Δt in the status bar), zoom, pan and a search for the next edge.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    // Draws channels as text: a window of time (T0, UnitsPerCell) into cells.
    public sealed class WaveRender {
        public WaveData Data;
        public readonly List<WaveChannel> Order = new List<WaveChannel>();      // the channels shown, top to bottom
        public readonly Dictionary<WaveChannel, int> Radix = new Dictionary<WaveChannel, int>();   // per bus: 16, 10, 2, 97 (ASCII)
        public long T0;                 // the time at the left edge of the first cell
        public double UnitsPerCell = 1; // time units one cell stands for
        public bool Ascii;              // plain characters only (_ - / \ = X) for simple terminals and logs

        // A renderer for all channels of the data, in their order.
        public WaveRender(WaveData data) {
            Data = data;
            Order.AddRange(data.Channels);
        }

        // The radix a channel's values are shown in.
        public int RadixOf(WaveChannel c) {
            int r;
            return Radix.TryGetValue(c, out r) ? r : 16;
        }

        // Shows the whole dump in a number of cells.
        public void Fit(int cells) {
            long start = Data.Start;
            long span = Math.Max(1, Data.End - start);
            T0 = start;
            UnitsPerCell = Math.Max(1e-3, (double)span / Math.Max(1, cells));
        }

        // The time at the left edge of a cell.
        public long TimeAt(int cell) {
            return T0 + (long)Math.Floor(cell * UnitsPerCell);
        }

        // The cell a time lies in (may be outside 0..cells-1).
        public int CellOf(long time) {
            return (int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, Math.Floor((time - T0) / UnitsPerCell)));
        }

        // Zooms by a factor around a time that keeps its cell (factor < 1: in, > 1: out).
        public void Zoom(double factor, long around, int cell) {
            UnitsPerCell = Math.Max(1e-3, Math.Min(1e15, UnitsPerCell * factor));
            T0 = around - (long)Math.Floor(cell * UnitsPerCell);
        }

        // One channel as a string of cells.
        public string Trace(WaveChannel c, int cells) {
            char[] row = new char[Math.Max(0, cells)];
            if (c.Bits == 1) {
                SingleBit(c, row);
            } else {
                Bus(c, row);
            }
            return new string(row);
        }

        // The changes in a cell: index of the first change at or after its start, and how many lie inside it.
        void CellChanges(WaveChannel c, int cell, out int first, out int count) {
            long a = TimeAt(cell);
            long b = Math.Max(a + 1, TimeAt(cell + 1));
            first = c.IndexAt(a - 1) + 1;
            count = 0;
            for (int j = first; j < c.Times.Count && c.Times[j] < b; j++) {
                count++;
            }
        }

        // A single bit: levels, edges and many edges in one cell.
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

        // The character of a steady level.
        char Level(ulong v, WaveState st) {
            if (st == WaveState.Unknown) {
                return Ascii ? 'x' : '░';
            }
            if (st == WaveState.HighZ) {
                return Ascii ? '~' : '─';
            }
            return v != 0 ? (Ascii ? '-' : '▔') : (Ascii ? '_' : '▁');
        }

        // The character of one change from a level to another.
        char Edge(ulong v0, WaveState s0, ulong v1, WaveState s1) {
            if (s0 != WaveState.Known || s1 != WaveState.Known) {
                return Ascii ? 'X' : '╳';
            }
            return v1 != 0 ? (Ascii ? '/' : '╱') : (Ascii ? '\\' : '╲');
        }

        // A bus: runs of one value with the value written in them, ╳ where the value changes.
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

        // The tick step in time units: 1, 2 or 5 times a power of ten, at least minCells cells apart.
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

        // The time ruler: a ┆ at every tick with its time after it; ticks lists their cells.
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

        // The whole picture as text lines (command line): the ruler, then one line per channel with its name.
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

    // The logic analyser window: a name column (name and value at the cursor), a time ruler and the traces.
    public sealed class WaveView : Window {
        public WaveRender Render;
        public int Selected;            // the selected channel (row)
        public int TopRow;              // the first channel shown
        public long Cursor;             // the time cursor
        public long MarkA = -1;         // measuring cursors, -1: not set
        public long MarkB = -1;
        bool _fitted;

        // A wave window on an app for a dump.
        public WaveView(UiApp app, WaveData data) {
            App = app;
            Render = new WaveRender(data);
            Title = "Wave - " + (data.Source.Length > 0 ? System.IO.Path.GetFileName(data.Source) : "capture");
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:wave";
            VBar = true;
            HBar = true;
            Cursor = data.Start;
        }

        // The width of the name column: the longest name with its value, within 8..28 columns (less on a narrow window).
        int NameW {
            get {
                int w = 8;
                for (int i = 0; i < Render.Order.Count; i++) {
                    WaveChannel c = Render.Order[i];
                    w = Math.Max(w, c.Name.Length + 2 + Math.Min(10, (c.Bits + 3) / 4 + 1));
                }
                return Math.Max(6, Math.Min(Math.Min(28, w), Inner.W / 3));
            }
        }

        // Cells of the trace area.
        int Cells {
            get { return Math.Max(1, Inner.W - NameW - 1); }
        }

        // Channel rows that fit below the ruler.
        int Rows {
            get { return Math.Max(1, Inner.H - 1); }
        }

        // Shows the whole dump the first time the window has a size.
        void FitOnce() {
            if (!_fitted && Inner.W > 0) {
                _fitted = true;
                Render.Fit(Cells);
            }
        }

        // Keeps the cursor's cell in the trace area (pans when it leaves it).
        void ShowCursor() {
            int cell = Render.CellOf(Cursor);
            if (cell < 0) {
                Render.T0 = Cursor - (long)(Cells / 4 * Render.UnitsPerCell);
            } else if (cell >= Cells) {
                Render.T0 = Cursor - (long)(Cells * 3 / 4 * Render.UnitsPerCell);
            }
        }

        // Keeps the selected channel on screen.
        void ShowSelected() {
            Selected = Math.Max(0, Math.Min(Render.Order.Count - 1, Selected));
            if (Selected < TopRow) {
                TopRow = Selected;
            } else if (Selected >= TopRow + Rows) {
                TopRow = Selected - Rows + 1;
            }
            TopRow = Math.Max(0, TopRow);
        }

        // Draws the ruler, the names with their values at the cursor and the traces; cursor, A and B as coloured columns.
        public override void DrawContent(Screen s) {
            FitOnce();
            Theme t = App.Theme;
            Rect r = Inner;
            s.Fill(r, ' ', t.EditText);
            if (r.W < 4 || r.H < 2) {
                return;
            }
            Render.Ascii = App.Screen.Ascii;
            int nw = NameW;
            int x0 = r.X + nw + 1;
            int cells = Cells;
            string unit = Render.Data.TimeText((long)Math.Max(1, Math.Round(Render.UnitsPerCell)), App.Screen.Ascii) + "/cell";
            if (Render.UnitsPerCell < 1) {
                unit = WaveData.FormatSeconds(Render.UnitsPerCell * Render.Data.TimescaleFs * 1e-15, App.Screen.Ascii) + "/cell";
            }
            s.Text(r.X, r.Y, Fit(unit, nw), t.EditComment);
            s.Text(x0, r.Y, Render.Ruler(cells, null), t.EditComment);
            for (int k = 0; k < Rows && TopRow + k < Render.Order.Count; k++) {
                WaveChannel c = Render.Order[TopRow + k];
                int y = r.Y + 1 + k;
                bool sel = TopRow + k == Selected;
                string val = c.TextAt(Cursor, Render.RadixOf(c));
                string name = c.Name;
                int room = nw - val.Length - 1;
                if (name.Length > room) {
                    name = name.Substring(0, Math.Max(0, room - 1)) + (App.Screen.Ascii ? "~" : "…");
                }
                byte na = sel && Active ? t.EditSel : t.EditKeyword;
                s.Fill(new Rect(r.X, y, nw, 1), ' ', na);
                s.Text(r.X, y, name, na);
                s.Text(r.X + nw - val.Length, y, val, sel && Active ? t.EditSel : t.EditNumber);
                s.Text(x0, y, Render.Trace(c, cells), c.Bits == 1 ? t.EditString : t.EditNumber);
            }
            MarkColumn(s, r, x0, cells, MarkA, t.EditExec);
            MarkColumn(s, r, x0, cells, MarkB, t.EditBreak);
            MarkColumn(s, r, x0, cells, Cursor, t.EditSel);
        }

        // Colours the column of a time over all rows.
        void MarkColumn(Screen s, Rect r, int x0, int cells, long time, byte a) {
            if (time < 0) {
                return;
            }
            int cell = Render.CellOf(time);
            if (cell < 0 || cell >= cells) {
                return;
            }
            int rows = Math.Min(r.H, 1 + Math.Max(0, Render.Order.Count - TopRow));
            for (int y = 0; y < rows; y++) {
                s.SetAttr(x0 + cell, r.Y + y, a);
            }
        }

        // A text cut to a width.
        static string Fit(string text, int w) {
            return text.Length <= w ? text : text.Substring(0, Math.Max(0, w));
        }

        // Status bar: the cursor time, A, B, their distance and its frequency.
        public override string StatusInfo() {
            WaveData d = Render.Data;
            bool ascii = App.Screen.Ascii;
            StringBuilder b = new StringBuilder();
            b.Append("T ").Append(d.TimeText(Cursor, ascii));
            if (MarkA >= 0) {
                b.Append("  A ").Append(d.TimeText(MarkA, ascii));
            }
            if (MarkB >= 0) {
                b.Append("  B ").Append(d.TimeText(MarkB, ascii));
            }
            if (MarkA >= 0 && MarkB >= 0 && MarkA != MarkB) {
                long dt = Math.Abs(MarkB - MarkA);
                double sec = (double)dt * d.TimescaleFs * 1e-15;
                b.Append(ascii ? "  dt " : "  Δt ").Append(d.TimeText(dt, ascii)).Append(" (").Append(WaveData.FormatHertz(1.0 / sec)).Append(")");
            }
            return b.ToString();
        }

        // Footer keys of the wave window.
        public override List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~F1~ Help", "help.context"));
            k.Add(new StatusItem("~+/-~ Zoom", ""));
            k.Add(new StatusItem("~F~ Fit", ""));
            k.Add(new StatusItem("~A/B~ Cursors", ""));
            k.Add(new StatusItem("~N/P~ Edge", ""));
            k.Add(new StatusItem("~R~ Radix", ""));
            k.Add(new StatusItem("~D~ Decode", ""));
            return k;
        }

        // The channels as the vertical scroll range.
        public override void VScroll(out int total, out int top, out int visible) {
            total = Render.Order.Count;
            top = TopRow;
            visible = Rows;
        }

        // Scrolls the channels.
        public override void SetVTop(int top) {
            TopRow = Math.Max(0, Math.Min(Math.Max(0, Render.Order.Count - Rows), top));
        }

        // The dump's time (at the current zoom) as the horizontal scroll range, in cells.
        public override void HScroll(out int total, out int left, out int visible) {
            WaveData d = Render.Data;
            double cellsAll = (d.End - d.Start) / Render.UnitsPerCell;
            total = (int)Math.Max(1, Math.Min(int.MaxValue / 2, cellsAll + 1));
            left = (int)Math.Max(0, Math.Min(total, (Render.T0 - d.Start) / Render.UnitsPerCell));
            visible = Cells;
        }

        // Pans to a cell of the whole dump.
        public override void SetHLeft(int left) {
            Render.T0 = Render.Data.Start + (long)Math.Floor(Math.Max(0, left) * Render.UnitsPerCell);
        }

        // Moves the cursor to the next (or previous) change of the selected channel.
        void NextEdge(bool back) {
            if (Selected < 0 || Selected >= Render.Order.Count) {
                return;
            }
            WaveChannel c = Render.Order[Selected];
            int i;
            if (back) {
                i = c.IndexAt(Cursor - 1);
                if (i >= 0 && c.Times[i] == Cursor) {
                    i--;
                }
            } else {
                i = c.NextAfter(Cursor);
            }
            if (i >= 0 && i < c.Times.Count) {
                Cursor = c.Times[i];
                ShowCursor();
            }
        }

        // D: a protocol decoder (UART, SPI, I2C) on the chosen channel; its bytes appear as a row below it.
        void AskDecoder() {
            string sel = Selected >= 0 && Selected < Render.Order.Count ? Render.Order[Selected].Name : "";
            Dialog d = new Dialog("Protocol Decoder", 0, 0);
            d.Center(60, 15, App);
            d.HelpContext = "window:wave";
            CheckGroup kind = new CheckGroup(3, 3, 24, new string[] { "~U~ART", "~S~PI", "~I~2C" }, true);
            d.Add(new Label(2, 2, "Protocol", kind));
            d.Add(kind);
            InputLine chans = new InputLine(30, 3, 27, sel);
            chans.Placeholder = "RX | CLK,DATA[,CS] | SCL,SDA";
            d.Add(new Label(29, 2, "~C~hannels", chans));
            d.Add(chans);
            InputLine param = new InputLine(30, 6, 27, "9600");
            param.Placeholder = "UART: baud[:8N1]  SPI: mode 0-3";
            d.Add(new Label(29, 5, "~B~aud or mode", param));
            d.Add(param);
            d.Add(new Label(2, 8, "UART: one channel; SPI: clock, data and an optional chip select; I2C: SCL and SDA.", null));
            Button ok = new Button(0, 12, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(0, 12, "Cancel", 0));
            d.FocusOn(chans);
            while (true) {
                App.Exec(d);
                if (d.Result != 1) {
                    return;
                }
                string k = kind.Value == 1 ? "spi" : kind.Value == 2 ? "i2c" : "uart";
                string p = param.Text.Trim();
                string spec = k + ":" + chans.Text.Trim() + (k == "i2c" || p.Length == 0 ? "" : ":" + p);
                string err;
                WaveChannel c = WaveDecode.Add(Render.Data, spec, out err);
                if (c == null) {
                    App.MessageBox("Protocol Decoder", err, "O~K~");
                    continue;
                }
                int at = Math.Min(Render.Order.Count, Selected + 1);
                Render.Order.Insert(at, c);
                Selected = at;
                ShowSelected();
                return;
            }
        }

        // Keys: Left/Right move the cursor (Ctrl: 8 cells), Home/End, PgUp/PgDn pan a page, Up/Down choose a channel,
        // + and - zoom around the cursor, F fits the whole dump, A and B set the measuring cursors (again: off),
        // N and P go to the next and previous edge of the channel, R changes the radix of a bus, D adds a decoder.
        public override bool OnKey(KeyEvent e) {
            FitOnce();
            WaveData d = Render.Data;
            long cellT = Math.Max(1, (long)Math.Round(Render.UnitsPerCell));
            int cursorCell = Math.Max(0, Math.Min(Cells - 1, Render.CellOf(Cursor)));
            switch (e.Code) {
                case KeyCode.Left:
                    Cursor = Math.Max(d.Start, Cursor - cellT * (e.Ctrl ? 8 : 1));
                    ShowCursor();
                    return true;
                case KeyCode.Right:
                    Cursor = Math.Min(d.End, Cursor + cellT * (e.Ctrl ? 8 : 1));
                    ShowCursor();
                    return true;
                case KeyCode.Home:
                    Cursor = d.Start;
                    ShowCursor();
                    return true;
                case KeyCode.End:
                    Cursor = d.End;
                    ShowCursor();
                    return true;
                case KeyCode.PgUp:
                    Render.T0 -= (long)(Cells * Render.UnitsPerCell);
                    Cursor = Math.Max(d.Start, Cursor - (long)(Cells * Render.UnitsPerCell));
                    return true;
                case KeyCode.PgDn:
                    Render.T0 += (long)(Cells * Render.UnitsPerCell);
                    Cursor = Math.Min(d.End, Cursor + (long)(Cells * Render.UnitsPerCell));
                    return true;
                case KeyCode.Up:
                    Selected--;
                    ShowSelected();
                    return true;
                case KeyCode.Down:
                    Selected++;
                    ShowSelected();
                    return true;
            }
            if (e.Code != KeyCode.Char || e.Ctrl || e.Alt) {
                return base.OnKey(e);
            }
            switch (char.ToLowerInvariant(e.Ch)) {
                case '+':
                case '=':
                    Render.Zoom(0.5, Cursor, cursorCell);
                    return true;
                case '-':
                    Render.Zoom(2, Cursor, cursorCell);
                    return true;
                case 'f':
                case '0':
                    Render.Fit(Cells);
                    return true;
                case 'a':
                    MarkA = MarkA == Cursor ? -1 : Cursor;
                    return true;
                case 'b':
                    MarkB = MarkB == Cursor ? -1 : Cursor;
                    return true;
                case 'n':
                    NextEdge(false);
                    return true;
                case 'p':
                    NextEdge(true);
                    return true;
                case 'd':
                    AskDecoder();
                    return true;
                case 'r':
                    if (Selected >= 0 && Selected < Render.Order.Count && Render.Order[Selected].Bits > 1) {
                        WaveChannel c = Render.Order[Selected];
                        int rd = Render.RadixOf(c);
                        Render.Radix[c] = rd == 16 ? 10 : rd == 10 ? 2 : rd == 2 ? 97 : 16;
                    }
                    return true;
            }
            return base.OnKey(e);
        }

        // Mouse: a click on a trace puts the cursor there and selects the channel (right click: sets B), the wheel
        // scrolls the channels, Shift+wheel pans, Ctrl+wheel zooms around the pointer.
        public override bool OnMouse(KeyEvent e) {
            FitOnce();
            Rect r = Inner;
            int x0 = r.X + NameW + 1;
            int cell = Math.Max(0, Math.Min(Cells - 1, e.X - x0));
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                bool up = e.Mouse == MouseKind.WheelUp;
                if (e.Ctrl) {
                    Render.Zoom(up ? 0.5 : 2, Render.TimeAt(cell), cell);
                } else if (e.Shift) {
                    Render.T0 += (long)((up ? -8 : 8) * Render.UnitsPerCell);
                } else {
                    SetVTop(TopRow + (up ? -3 : 3));
                }
                return true;
            }
            if (e.Mouse == MouseKind.Press && r.Contains(e.X, e.Y)) {
                int row = e.Y - r.Y - 1;
                if (row >= 0 && TopRow + row < Render.Order.Count) {
                    Selected = TopRow + row;
                }
                if (e.X >= x0) {
                    long time = Math.Max(Render.Data.Start, Math.Min(Render.Data.End, Render.TimeAt(cell)));
                    if (e.Button == 2) {
                        MarkB = time;
                    } else {
                        Cursor = time;
                    }
                }
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
