// The logic analyser as a control: a name column (name and value at the cursor), a time ruler and one trace row per
// channel of a WaveData, with a time cursor, two measuring cursors, zoom and protocol decoders. WaveWindow (WaveWindow.cs)
// is a window around it.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>The logic analyser: a name column, a time ruler and the traces, with a cursor.</summary>
    public sealed class WaveBox : Control, ISplittable {
        /// <summary>Draws the traces.</summary>
        public WaveRender Render { get; set; }
        /// <summary>The selected channel (row)</summary>
        public int Selected { get; set; }
        /// <summary>The first channel shown</summary>
        public int TopRow { get; set; }
        /// <summary>The time cursor</summary>
        public long Cursor { get; set; }
        /// <summary>Measuring cursors, -1: not set</summary>
        public long MarkA { get; set; } = -1;
        /// <summary>Second measuring cursor (-1: not set).</summary>
        public long MarkB { get; set; } = -1;
        bool _fitted;

        /// <summary>Told the cursor time and the values under it</summary>
        public event Action<string> Info;

        /// <summary>A wave box on a dump; rows beyond its height are scrolled to.</summary>
        public WaveBox(int x, int y, int w, int h, WaveData data) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Render = new WaveRender(data);
            Cursor = data.Start;
        }

        /// <inheritdoc/>
        public Control NewView() {
            WaveBox second = new WaveBox(0, 0, 1, 1, Render.Data);
            second.App = App;
            second.Host = Host;
            second.Cursor = Cursor;
            second.Info += delegate(string text) {
                if (Info != null) {
                    Info(text);
                }
            };
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            WaveBox f = (WaveBox)first;
            if (Render.Data != f.Render.Data) {
                Render = new WaveRender(f.Render.Data);
            }
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <summary>The control's rectangle: where it was drawn, else its size.</summary>
        Rect Area {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>Shows a time window: from a time, a number of time units wide.</summary>
        public void Show(long from, long span) {
            _fitted = true;
            Render.T0 = from;
            Render.UnitsPerCell = Math.Max(1e-3, (double)span / Cells);
        }

        /// <summary>Tells the program where the cursor is.</summary>
        void Report() {
            if (Info == null) {
                return;
            }
            string t = "T " + Render.Data.TimeText(Cursor, false);
            for (int i = 0; i < Render.Order.Count; i++) {
                WaveChannel c = Render.Order[i];
                t += "  " + c.Name + "=" + c.TextAt(Cursor, Render.RadixOf(c));
            }
            Info(t);
        }

        /// <summary>
        /// Rows from one channel to the next: 2 (a blank row between the traces, and below the ruler) when all channels
        /// fit that way, else 1.
        /// </summary>
        int Pitch {
            get { return Render.Order.Count > 0 && 2 * Render.Order.Count + 1 <= Area.H ? 2 : 1; }
        }

        /// <summary>The width of the name column: the longest name with its value, within 8..28 columns (less on a narrow window).</summary>
        int NameW {
            get {
                int w = 8;
                for (int i = 0; i < Render.Order.Count; i++) {
                    WaveChannel c = Render.Order[i];
                    w = Math.Max(w, c.Name.Length + 2 + Math.Min(10, (c.Bits + 3) / 4 + 1));
                }
                return Math.Max(6, Math.Min(Math.Min(28, w), Area.W / 3));
            }
        }

        /// <summary>Cells of the trace area.</summary>
        int Cells {
            get { return Math.Max(1, Area.W - NameW - 1); }
        }

        /// <summary>Channel rows that fit below the ruler.</summary>
        int Rows {
            get { return Math.Max(1, (Area.H - 1) / Pitch); }
        }

        /// <summary>Shows the whole dump the first time the window has a size.</summary>
        void FitOnce() {
            if (!_fitted && Area.W > 0) {
                _fitted = true;
                Render.Fit(Cells);
            }
        }

        /// <summary>Keeps the cursor's cell in the trace area (pans when it leaves it).</summary>
        void ShowCursor() {
            int cell = Render.CellOf(Cursor);
            if (cell < 0) {
                Render.T0 = Cursor - (long)(Cells / 4 * Render.UnitsPerCell);
            } else if (cell >= Cells) {
                Render.T0 = Cursor - (long)(Cells * 3 / 4 * Render.UnitsPerCell);
            }
        }

        /// <summary>Keeps the selected channel on screen.</summary>
        void ShowSelected() {
            Selected = Math.Max(0, Math.Min(Render.Order.Count - 1, Selected));
            if (Selected < TopRow) {
                TopRow = Selected;
            } else if (Selected >= TopRow + Rows) {
                TopRow = Selected - Rows + 1;
            }
            TopRow = Math.Max(0, TopRow);
        }

        /// <summary>Draws the ruler, the names with their values at the cursor and the traces; cursor, A and B as coloured columns.</summary>
        public override void Draw(Screen s) {
            FitOnce();
            Theme t = App.Theme;
            Rect r = Area;
            s.Fill(r, ' ', t.EditText);
            if (r.W < 4 || r.H < 2) {
                return;
            }
            Render.Ascii = s.Ascii;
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
                int y = r.Y + k * Pitch + Pitch;
                bool sel = TopRow + k == Selected;
                string val = c.TextAt(Cursor, Render.RadixOf(c));
                string name = c.Name;
                int room = nw - val.Length - 1;
                if (name.Length > room) {
                    name = name.Substring(0, Math.Max(0, room - 1)) + (App.Screen.Ascii ? "~" : "…");
                }
                byte na = sel && Focused ? t.EditSel : t.EditKeyword;
                s.Fill(new Rect(r.X, y, nw, 1), ' ', na);
                s.Text(r.X, y, name, na);
                s.Text(r.X + nw - val.Length, y, val, sel && Focused ? t.EditSel : t.EditNumber);
                s.Text(x0, y, Render.Trace(c, cells), c.Bits == 1 ? t.EditString : t.EditNumber);
            }
            MarkColumn(s, r, x0, cells, MarkA, t.EditExec);
            MarkColumn(s, r, x0, cells, MarkB, t.EditBreak);
            MarkColumn(s, r, x0, cells, Cursor, t.EditSel);
        }

        /// <summary>Colours the column of a time over all rows.</summary>
        void MarkColumn(Screen s, Rect r, int x0, int cells, long time, byte a) {
            if (time < 0) {
                return;
            }
            int cell = Render.CellOf(time);
            if (cell < 0 || cell >= cells) {
                return;
            }
            int rows = Math.Min(r.H, 1 + Pitch * Math.Max(0, Render.Order.Count - TopRow));
            for (int y = 0; y < rows; y++) {
                s.SetAttr(x0 + cell, r.Y + y, a);
            }
        }

        /// <summary>A text cut to a width.</summary>
        static string Fit(string text, int w) {
            return text.Length <= w ? text : text.Substring(0, Math.Max(0, w));
        }

        /// <summary>For a status bar: the cursor time, A, B, their distance and its frequency.</summary>
        public string StatusText() {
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

        /// <summary>The keys that matter, for a footer.</summary>
        public List<StatusItem> FooterItems() {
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

        /// <summary>The channels as the vertical scroll range.</summary>
        public void VScroll(out int total, out int top, out int visible) {
            total = Render.Order.Count;
            top = TopRow;
            visible = Rows;
        }

        /// <summary>Scrolls the channels.</summary>
        public void SetVTop(int top) {
            TopRow = Math.Max(0, Math.Min(Math.Max(0, Render.Order.Count - Rows), top));
        }

        /// <summary>The dump's time (at the current zoom) as the horizontal scroll range, in cells.</summary>
        public void HScroll(out int total, out int left, out int visible) {
            WaveData d = Render.Data;
            double cellsAll = (d.End - d.Start) / Render.UnitsPerCell;
            total = (int)Math.Max(1, Math.Min(int.MaxValue / 2, cellsAll + 1));
            left = (int)Math.Max(0, Math.Min(total, (Render.T0 - d.Start) / Render.UnitsPerCell));
            visible = Cells;
        }

        /// <summary>Pans to a cell of the whole dump.</summary>
        public void SetHLeft(int left) {
            Render.T0 = Render.Data.Start + (long)Math.Floor(Math.Max(0, left) * Render.UnitsPerCell);
        }

        /// <summary>Moves the cursor to the next (or previous) change of the selected channel.</summary>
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

        /// <summary>D: a protocol decoder (UART, SPI, I2C) on the chosen channel; its bytes appear as a row below it.</summary>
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
            Label paramName = new Label(29, 5, "~B~aud or Mode", param);
            d.Add(paramName);
            d.Add(param);
            kind.CheckedChanged += delegate(object sender, System.EventArgs args) {
                param.Enabled = kind.Value != 2;            // I2C takes no baud rate or mode
                paramName.Enabled = param.Enabled;
            };
            d.Add(new Label(2, 8, "UART: one channel; SPI: clock, data and an optional chip select; I2C: SCL and SDA.", null));
            Button ok = new Button(0, 12, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(0, 12, "Cancel", 0));
            d.FocusOn(chans);
            while (true) {
                App.Exec(d);
                if (d.Result != DialogResult.Ok) {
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

        /// <summary>
        /// Keys: Left/Right move the cursor (Ctrl: 8 cells), Home/End, PgUp/PgDn pan a page, Up/Down choose a channel,
        /// + and - zoom around the cursor, F fits the whole dump, A and B set the measuring cursors (again: off),
        /// N and P go to the next and previous edge of the channel, R changes the radix of a bus, D adds a decoder.
        /// </summary>
        public override bool OnKey(KeyEvent e) {
            bool used = Keys(e);
            if (used) {
                Report();
            }
            return used;
        }

        /// <summary>Does what a key asks; false when it asks nothing.</summary>
        bool Keys(KeyEvent e) {
            if (e.Alt) {
                return false;
            }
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
                return false;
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
            return false;
        }

        /// <summary>
        /// Mouse: a click on a trace puts the cursor there and selects the channel (right click: sets B), the wheel
        /// scrolls the channels, Shift+wheel pans, Ctrl+wheel zooms around the pointer.
        /// </summary>
        public override bool OnMouse(KeyEvent e) {
            FitOnce();
            Rect r = Area;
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
            if ((e.Mouse == MouseKind.Press || e.Mouse == MouseKind.Drag) && r.Contains(e.X, e.Y)) {
                int row = e.Y - r.Y - 1;
                row = row >= 0 ? row / Pitch : -1;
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
                Report();
                return true;
            }
            return false;
        }
    }
}
