// The logic analyser as a dialog control: a time ruler and one trace row per channel of a WaveData, with a cursor.
// Left/Right move the cursor, + and - zoom around it, F shows everything, N and P jump to the next or previous edge.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The logic analyser as a dialog control: a time ruler and one trace row per channel, with a cursor.</summary>
    public sealed class WaveBox : Control {
        /// <summary>Draws the traces.</summary>
        public WaveRender Render;
        /// <summary>Cursor time, in time units.</summary>
        public long Cursor;
        /// <summary>told the cursor time and the values under it</summary>
        public Action<string> Info;
        int _name = 8;

        /// <summary>Shows a time window: from a time, a number of time units wide.</summary>
        public void Show(long from, long span) {
            Render.T0 = from;
            Render.UnitsPerCell = Math.Max(1e-3, (double)span / Math.Max(1, Width - _name - 1));
        }

        /// <summary>A wave box on a dump; it shows all channels, rows beyond its height are cut.</summary>
        public WaveBox(int x, int y, int w, int h, WaveData data) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Render = new WaveRender(data);
            Cursor = data.Start;
            for (int i = 0; i < data.Channels.Count; i++) {
                _name = Math.Max(_name, data.Channels[i].Name.Length + 8);
            }
            _name = Math.Min(_name, Math.Max(8, w / 3));
            Render.Fit(Math.Max(1, w - _name - 1));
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
            get { return Render.Order.Count > 0 && 2 * Render.Order.Count + 1 <= Height ? 2 : 1; }
        }

        /// <summary>The row of channel k inside the box (row 0 is the time ruler).</summary>
        static int RowOf(int k, int pitch) {
            return 1 + k * pitch + (pitch - 1);
        }

        /// <summary>Draws ruler, names with the values at the cursor, traces; the cursor column in the selection colour.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rect b = Bounds;
            int cells = Math.Max(1, Width - _name - 1);
            Render.Ascii = s.Ascii;
            s.Fill(b, ' ', t.EditText);
            s.Text(b.X + _name + 1, b.Y, Render.Ruler(cells, null), t.EditComment);
            int pitch = Pitch;
            for (int k = 0; k < Render.Order.Count && RowOf(k, pitch) < Height; k++) {
                WaveChannel c = Render.Order[k];
                int y = b.Y + RowOf(k, pitch);
                string val = c.TextAt(Cursor, Render.RadixOf(c));
                string name = c.Name.Length > _name - val.Length - 1 ? c.Name.Substring(0, Math.Max(0, _name - val.Length - 2)) + "~" : c.Name;
                s.Text(b.X, y, name, t.EditKeyword);
                s.Text(b.X + _name - val.Length, y, val, t.EditNumber);
                s.Text(b.X + _name + 1, y, Render.Trace(c, cells), c.Bits == 1 ? t.EditString : t.EditNumber);
            }
            int cell = Render.CellOf(Cursor);
            if (cell >= 0 && cell < cells) {
                // a thin cursor: the ruler cell in the selection colour with a marker, the traces below it in bold
                s.Put(b.X + _name + 1 + cell, b.Y, s.Ascii ? 'v' : '▼', Focused ? t.EditSel : t.EditExec);
                for (int y = 1; y < Math.Min(Height, RowOf(Render.Order.Count - 1, pitch) + 1); y++) {
                    s.SetStyle(b.X + _name + 1 + cell, b.Y + y, Screen.StyleBold);
                }
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>The keys of the box.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Alt) {
                return false;
            }
            WaveData d = Render.Data;
            long cellT = Math.Max(1, (long)Math.Round(Render.UnitsPerCell));
            int cells = Math.Max(1, Width - _name - 1);
            int cur = Math.Max(0, Math.Min(cells - 1, Render.CellOf(Cursor)));
            switch (e.Code) {
                case KeyCode.Left: Cursor = Math.Max(d.Start, Cursor - cellT * (e.Ctrl ? 8 : 1)); break;
                case KeyCode.Right: Cursor = Math.Min(d.End, Cursor + cellT * (e.Ctrl ? 8 : 1)); break;
                case KeyCode.Home: Cursor = d.Start; break;
                case KeyCode.End: Cursor = d.End; break;
                case KeyCode.Char:
                    switch (char.ToLowerInvariant(e.Ch)) {
                        case '+': case '=': Render.Zoom(0.5, Cursor, cur); break;
                        case '-': Render.Zoom(2, Cursor, cur); break;
                        case 'f': Render.Fit(cells); break;
                        case 'n': case 'p':
                            for (int i = 0; i < Render.Order.Count; i++) {
                                WaveChannel c = Render.Order[i];
                                int k = char.ToLowerInvariant(e.Ch) == 'n' ? c.NextAfter(Cursor) : c.IndexAt(Cursor - 1);
                                if (k >= 0 && k < c.Times.Count && c.Bits == 1) {
                                    Cursor = c.Times[k];
                                    break;
                                }
                            }
                            break;
                        default: return false;
                    }
                    break;
                default: return false;
            }
            int cc = Render.CellOf(Cursor);
            if (cc < 0 || cc >= cells) {
                Render.T0 = Cursor - (long)(cells / 2 * Render.UnitsPerCell);
            }
            Report();
            return true;
        }

        /// <summary>A click puts the cursor on that time; Ctrl+wheel zooms.</summary>
        public override bool OnMouse(KeyEvent e) {
            int cells = Math.Max(1, Width - _name - 1);
            int cell = Math.Max(0, Math.Min(cells - 1, e.X - Bounds.X - _name - 1));
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Render.Zoom(e.Mouse == MouseKind.WheelUp ? 0.5 : 2, Render.TimeAt(cell), cell);
                return true;
            }
            if (e.Mouse == MouseKind.Press || e.Mouse == MouseKind.Drag) {
                Cursor = Math.Max(Render.Data.Start, Math.Min(Render.Data.End, Render.TimeAt(cell)));
                Report();
                return true;
            }
            return false;
        }
    }
}
