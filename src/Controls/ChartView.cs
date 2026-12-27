// Charts as a dialog control, drawn with quadrant blocks (▘▝▀▖▌▞▛▗▚▐▜▄▙▟█): every character cell is a 2 x 2 grid of
// dots, so a chart of 60 x 12 cells has 120 x 24 dots. Kinds: column (grouped), line, area, scatter and pie; the
// value axis has round tick labels, the category axis the names, a legend names the series. Left/Right move the
// marker over the categories (the status line of the control tells the values), Tab-free: K changes the kind.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>The kind of chart a ChartView draws.</summary>
    public enum ChartKind {
        /// <summary>Vertical bars per category.</summary>
        Column,
        /// <summary>A line per series.</summary>
        Line,
        /// <summary>A filled area under each series.</summary>
        Area,
        /// <summary>Points without lines.</summary>
        Scatter,
        /// <summary>Shares of the first series as a pie.</summary>
        Pie
    }

    /// <summary>One series: a name and one value per category.</summary>
    public sealed class ChartSeries {
        /// <summary>Name of the series (shown in the legend).</summary>
        public string Name { get; set; }
        /// <summary>One value per category, in the order of ChartData.Categories.</summary>
        public readonly List<double> Values = new List<double>();

        /// <summary>A series with its values.</summary>
        public ChartSeries(string name, params double[] values) {
            Name = name;
            Values.AddRange(values);
        }
    }

    /// <summary>Categories (x axis) and series.</summary>
    public sealed class ChartData {
        /// <summary>Title above the chart ("": none).</summary>
        public string Title { get; set; } = "";
        /// <summary>Category names along the x axis.</summary>
        public readonly List<string> Categories = new List<string>();
        /// <summary>The series of values.</summary>
        public readonly List<ChartSeries> Series = new List<ChartSeries>();

        /// <summary>The largest magnitude the axis takes: values beyond it stand at its end, so the ticks stay finite.</summary>
        internal const double Largest = 1e300;

        /// <summary>The largest and smallest value over all series (min is at most 0: columns start at zero).</summary>
        public void Range(out double min, out double max) {
            min = 0;
            max = 0;
            for (int i = 0; i < Series.Count; i++) {
                for (int k = 0; k < Series[i].Values.Count; k++) {
                    double v = Series[i].Values[k];
                    if (!double.IsFinite(v)) {
                        continue;               // NaN or infinity has no place on the axis
                    }
                    v = Math.Max(-Largest, Math.Min(Largest, v));
                    min = Math.Min(min, v);
                    max = Math.Max(max, v);
                }
            }
            if (max - min < 1 / Largest) {      // no range, or one too small to divide into ticks
                max = min + 1;
            }
        }
    }

    /// <summary>A chart control: column, line, area, scatter or pie chart of a ChartData, with a marker over the categories.</summary>
    public sealed class ChartView : Control {
        /// <summary>The data the chart shows.</summary>
        public ChartData Data { get; set; }
        /// <summary>The kind of chart.</summary>
        public ChartKind Kind { get; set; } = ChartKind.Column;
        /// <summary>The category under the marker</summary>
        public int Marker { get; set; }
        /// <summary>Show the legend with the series names.</summary>
        public bool Legend { get; set; } = true;
        /// <summary>Told the values under the marker</summary>
        public event Action<string> Info;

        static readonly int[] Palette = { Color.LightCyan, Color.LightGreen, Color.Yellow, Color.LightMagenta, Color.LightRed, Color.LightBlue, Color.White, Color.Brown };

        int[] _mask;                            // per cell: the dots set (bit row * _across + column)
        int[] _who;                             // per cell: the series that set a dot last
        int _cw, _ch;                           // plot size in cells
        int _across = 2, _down = 2;             // dots per cell: of the raster, or the cell's pixels with Sixel
        PixelRaster _raster;                    // how the dots are shown
        int[] _pix;                             // Sixel lines: per pixel 0 or the series + 1 (null: block characters)
        int[] _bar, _barWho;                    // columns: per cell column the bar height in eighths of a cell, and its series
        int[] _back;                            // pie: per cell the slice in the background (-1: the chart's background)

        /// <summary>A chart on data.</summary>
        public ChartView(int x, int y, int w, int h, ChartData data) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Data = data;
        }

        /// <summary>Sets a dot of the plot (dot coordinates) for a series.</summary>
        void Dot(int px, int py, int who) {
            if (px < 0 || py < 0 || px >= _cw * _across || py >= _ch * _down) {
                return;
            }
            if (_pix != null) {                                 // a pen of 2 x 2 pixels
                for (int y = py; y < Math.Min(py + 2, _ch * _down); y++) {
                    for (int x = px; x < Math.Min(px + 2, _cw * _across); x++) {
                        _pix[y * _cw * _across + x] = who + 1;
                    }
                }
                return;
            }
            int c = (py / _down) * _cw + px / _across;
            _mask[c] |= 1 << ((py % _down) * _across + px % _across);
            _who[c] = who;
        }

        /// <summary>A line of dots (Bresenham).</summary>
        void Stroke(int x0, int y0, int x1, int y1, int who) {
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            for (int n = 0; n < 40000; n++) {
                Dot(x0, y0, who);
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

        /// <summary>A round upper limit of the value axis and its step: 1, 2 or 5 times a power of ten.</summary>
        static double NiceStep(double span, int ticks) {
            double raw = span / Math.Max(1, ticks);
            double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double f = raw / p;
            return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p;
        }

        /// <summary>A number as short text.</summary>
        static string Num(double v) {
            if (Math.Abs(v) >= 1e12) {
                return v.ToString("0.##E+0", CultureInfo.InvariantCulture);
            }
            if (Math.Abs(v) >= 1e6) {
                return (v / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            }
            if (Math.Abs(v) >= 1e4) {
                return (v / 1e3).ToString("0.#", CultureInfo.InvariantCulture) + "k";
            }
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>Draws title, axes, the plot and the legend.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rect b = Bounds;
            byte body = t.Dialog;
            int bg = (body >> 4) & 15;
            s.Fill(b, ' ', body);
            if (Data == null || Data.Series.Count == 0) {
                return;
            }
            int top = Data.Title.Length > 0 ? 1 : 0;
            if (top == 1) {
                s.Text(b.X + Math.Max(0, (Width - Data.Title.Length) / 2), b.Y, Data.Title, t.DialogHot);
            }
            int legendW = 0;
            if (Legend) {
                for (int i = 0; i < Data.Series.Count; i++) {
                    legendW = Math.Max(legendW, Data.Series[i].Name.Length + 3);
                }
                if (Kind == ChartKind.Pie) {
                    for (int i = 0; i < Data.Categories.Count; i++) {
                        legendW = Math.Max(legendW, Data.Categories[i].Length + 3);
                    }
                }
                legendW = Math.Min(legendW + 1, Width / 3);
            }
            double min, max;
            Data.Range(out min, out max);
            double step = NiceStep(max - min, Math.Max(2, (Height - 3) / 3));
            double top2 = Math.Ceiling(max / step) * step;
            double bot2 = min < 0 ? Math.Floor(min / step) * step : 0;
            int labelW = Kind == ChartKind.Pie ? 0 : Math.Max(Num(top2).Length, Num(bot2).Length) + 1;
            int px0 = b.X + labelW;
            _cw = Math.Max(1, Width - labelW - legendW);
            _ch = Math.Max(1, Height - top - (Kind == ChartKind.Pie ? 0 : 1));
            _mask = new int[_cw * _ch];
            _who = new int[_cw * _ch];
            _bar = new int[_cw];
            _barWho = new int[_cw];
            _back = null;
            int py0 = b.Y + top;
            bool lines = Kind == ChartKind.Line || Kind == ChartKind.Area || Kind == ChartKind.Scatter;
            _raster = lines ? s.Resolve(SixelUse.Pictures) : PixelRaster.Quadrant;
            if (_raster == PixelRaster.Sixel && (s.Rgb == null || s.Rgb.Length < 16)) {
                _raster = PixelRaster.Quadrant;                 // no palette to paint pixels with
            }
            _across = BlockCells.Across(_raster);
            _down = BlockCells.Down(_raster);
            _pix = null;
            if (_raster == PixelRaster.Sixel) {
                _across = s.CellPixelW;
                _down = s.CellPixelH;
                _pix = new int[_cw * _across * _ch * _down];
            }
            int dw = _cw * _across, dh = _ch * _down;
            int cats = Math.Max(1, Data.Categories.Count);
            if (Kind == ChartKind.Pie) {
                DrawPie(dw, dh);
            } else {
                // grid lines at the ticks (dim dots on the cell rows, drawn first as text)
                int ticks = (int)Math.Min(1000, Math.Round((top2 - bot2) / step));
                for (int i = 0; i <= ticks; i++) {
                    double v = bot2 + i * step;
                    int row = (int)Math.Round((top2 - v) / (top2 - bot2) * (_ch - 1));
                    string lab = Num(v);
                    s.Text(b.X + labelW - 1 - lab.Length, py0 + row, lab, t.EditComment);
                    for (int x = 0; x < _cw; x++) {
                        s.Put(px0 + x, py0 + row, s.Ascii ? '.' : '┈', t.EditComment);
                    }
                }
                DrawSeries(dw, dh, cats, bot2, top2);
            }
            // the dots as characters; the quadrant characters need the grid's cell colour = series colour
            for (int y = 0; y < _ch; y++) {
                for (int x = 0; x < _cw; x++) {
                    int m = _mask[y * _cw + x];
                    if (m == 0) {
                        continue;
                    }
                    int col = Palette[_who[y * _cw + x] % Palette.Length];
                    int back = _back != null && _back[y * _cw + x] >= 0 ? Palette[_back[y * _cw + x] % Palette.Length] : bg;
                    int c = s.Ascii ? '#' : BlockCells.Cell(m, _raster);
                    s.Put(px0 + x, py0 + y, c, Color.Attr(col, back));
                }
            }
            if (_pix != null) {
                SixelPlot(s, px0, py0, bg);
            }
            if (Kind == ChartKind.Column) {
                string eighth = " ▁▂▃▄▅▆▇█";
                for (int x = 0; x < _cw; x++) {
                    if (_bar[x] <= 0) {
                        continue;
                    }
                    byte a = Color.Attr(Palette[_barWho[x] % Palette.Length], bg);
                    int h8 = _bar[x];
                    for (int y = 0; y < _ch && h8 > 0; y++) {
                        int part = Math.Min(8, h8);
                        s.Put(px0 + x, py0 + _ch - 1 - y, s.Ascii ? '#' : eighth[part], a);
                        h8 -= part;
                    }
                }
            }
            if (Kind != ChartKind.Pie) {
                // category names under the groups, the marker as an arrow
                int slotW = Math.Max(1, _cw / cats);
                for (int k = 0; k < Data.Categories.Count; k++) {
                    string name = Data.Categories[k];
                    int x = px0 + k * _cw / cats + Math.Max(0, (slotW - name.Length) / 2);
                    if (name.Length > slotW) {
                        name = name.Substring(0, Math.Max(1, slotW - 1)) + (s.Ascii ? "~" : "…");
                    }
                    s.Text(x, py0 + _ch, name, k == Marker ? t.DialogHot : t.EditComment);
                }
            }
            if (Legend) {
                int lx = b.X + Width - legendW + 1;
                if (Kind == ChartKind.Pie) {
                    for (int i = 0; i < Data.Categories.Count && top + i < Height; i++) {
                        s.Put(lx, b.Y + top + i, s.Ascii ? '#' : '█', Color.Attr(Palette[i % Palette.Length], bg));
                        s.Text(lx + 2, b.Y + top + i, Hot.Shorten(Data.Categories[i], legendW - 3), body);
                    }
                } else {
                    for (int i = 0; i < Data.Series.Count && top + i < Height; i++) {
                        s.Put(lx, b.Y + top + i, s.Ascii ? '#' : '█', Color.Attr(Palette[i % Palette.Length], bg));
                        s.Text(lx + 2, b.Y + top + i, Hot.Shorten(Data.Series[i].Name, legendW - 3), body);
                    }
                }
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>The line plot as one Sixel picture over its cells: background, dashed grid lines and the series.</summary>
        void SixelPlot(Screen s, int px0, int py0, int bg) {
            int w = _cw * _across, h = _ch * _down;
            int[] px = new int[w * h];
            Array.Fill(px, s.Rgb[bg]);
            int grid = s.Rgb[App.Theme.EditComment & 15];
            for (int row = 0; row < _ch; row++) {
                if (s.CodeAt(px0, py0 + row) != '┈') {
                    continue;
                }
                for (int x = 0; x < w; x += 4) {
                    px[(row * _down + _down / 2) * w + x] = grid;
                    px[(row * _down + _down / 2) * w + Math.Min(w - 1, x + 1)] = grid;
                }
            }
            long key = 17;
            for (int i = 0; i < w * h; i++) {
                if (_pix[i] != 0) {
                    px[i] = s.Rgb[Palette[(_pix[i] - 1) % Palette.Length]];
                }
                key = unchecked(key * 31 + px[i]);
            }
            for (int y = 0; y < _ch; y++) {
                s.Fill(new Rect(px0, py0 + y, _cw, 1), ' ', Color.Attr(15, bg));
            }
            s.AddGraphic(px0, py0, _cw, _ch, SixelCodec.Encode(px, w, h), key);
        }

        /// <summary>The series of a column, line, area or scatter chart into the dot grid.</summary>
        void DrawSeries(int dw, int dh, int cats, double bot, double top) {
            int n = Data.Series.Count;
            double span = top - bot;
            Func<double, int> yOf = delegate(double v) {
                double f = (top - v) / span * (dh - 1);
                return double.IsNaN(f) ? dh : (int)Math.Max(-1, Math.Min(dh, Math.Round(f)));     // off the grid by one at most: lines and fills stay short
            };
            int zero = yOf(0);
            for (int si = 0; si < n; si++) {
                ChartSeries se = Data.Series[si];
                int prevX = -1, prevY = -1;
                for (int k = 0; k < se.Values.Count && k < cats; k++) {
                    double v = se.Values[k];
                    int slot0 = k * dw / cats, slot1 = (k + 1) * dw / cats;
                    int cx = (slot0 + slot1) / 2;
                    int y = yOf(v);
                    if (Kind == ChartKind.Column) {
                        // one column of cells per bar, its height in eighths of a cell (▁▂▃▄▅▆▇█)
                        int cs0 = slot0 / 2, cs1 = Math.Max(cs0 + 1, slot1 / 2);
                        int pad = (cs1 - cs0) >= 4 ? 1 : 0;
                        int bw = Math.Max(1, (cs1 - cs0 - 2 * pad) / n);
                        int x0 = cs0 + pad + si * bw + Math.Max(0, (cs1 - cs0 - 2 * pad - bw * n) / 2);
                        double eighths = (v - bot) / span * _ch * 8;
                        for (int x = x0; x < x0 + bw && x < _cw; x++) {
                            _bar[x] = double.IsNaN(eighths) ? 0 : (int)Math.Round(Math.Max(0, Math.Min(_ch * 8, eighths)));
                            _barWho[x] = si;
                        }
                    } else if (Kind == ChartKind.Scatter) {
                        Dot(cx, y, si);
                        Dot(cx + (_pix != null ? 2 : 1), y, si);
                    } else {
                        if (prevX >= 0) {
                            Stroke(prevX, prevY, cx, y, si);
                        }
                        Dot(cx, y, si);
                        if (Kind == ChartKind.Area) {
                            int fromX = prevX >= 0 ? prevX : cx;
                            for (int x = fromX; x <= cx; x++) {
                                double f = cx == fromX ? 1 : (double)(x - fromX) / (cx - fromX);
                                int yy = prevX >= 0 ? (int)Math.Round(prevY + (y - prevY) * f) : y;
                                for (int q = yy; q <= zero; q++) {
                                    Dot(x, q, si);
                                }
                            }
                        }
                        prevX = cx;
                        prevY = y;
                    }
                }
            }
        }

        /// <summary>
        /// The first series as a pie: one slice per category. A terminal cell is about twice as high as wide, so the pie
        /// is measured in cell widths (a row counts two) to come out round. Each cell holds four quadrants and two colours
        /// (the quadrant character's colour and the cell's background), so a cell on the edge between two slices shows
        /// both slices instead of a stair step.
        /// </summary>
        void DrawPie(int dw, int dh) {
            ChartSeries se = Data.Series[0];
            double sum = 0;
            for (int k = 0; k < se.Values.Count; k++) {
                sum += Share(se.Values[k]);
            }
            if (sum <= 0) {
                return;
            }
            _back = new int[_cw * _ch];
            double r = Math.Min(_cw / 2.0, _ch) - 0.25;
            double cx = _cw / 2.0, cy = _ch / 2.0;
            int[] q = new int[4];
            for (int y = 0; y < _ch; y++) {
                for (int x = 0; x < _cw; x++) {
                    for (int k = 0; k < 4; k++) {
                        double fx = x + ((k & 1) == 0 ? 0.25 : 0.75);
                        double fy = y + ((k & 2) == 0 ? 0.25 : 0.75);
                        q[k] = SliceAt(se, sum, fx - cx, (fy - cy) * 2, r);
                    }
                    // the most frequent slice becomes the character's colour, the next one the background
                    int a = -1, an = 0, b = -1, bn = 0;
                    for (int k = 0; k < 4; k++) {
                        int n = 0;
                        for (int m = 0; m < 4; m++) {
                            if (q[m] == q[k]) {
                                n++;
                            }
                        }
                        if (q[k] == a || q[k] == b) {
                            continue;
                        }
                        if (n > an || (n == an && a < 0)) {
                            b = a;
                            bn = an;
                            a = q[k];
                            an = n;
                        } else if (n > bn || (n == bn && b < 0)) {
                            b = q[k];
                            bn = n;
                        }
                    }
                    int c = y * _cw + x;
                    if (a < 0) {        // mostly outside: the slice is the character, the chart background stays
                        a = b;
                        b = -1;
                    }
                    if (a < 0) {
                        _back[c] = -1;
                        continue;
                    }
                    int mask = 0;
                    for (int k = 0; k < 4; k++) {
                        if (q[k] == a) {
                            mask |= 1 << k;
                        }
                    }
                    _mask[c] = mask;
                    _who[c] = a;
                    _back[c] = b;
                }
            }
        }

        /// <summary>What a value counts in a pie: nothing when negative or not finite.</summary>
        static double Share(double v) {
            return double.IsFinite(v) ? Math.Max(0, Math.Min(ChartData.Largest, v)) : 0;
        }

        /// <summary>The slice under a point (dx, dy in cell widths from the middle), or -1 outside the pie of radius r.</summary>
        static int SliceAt(ChartSeries se, double sum, double dx, double dy, double r) {
            if (dx * dx + dy * dy > r * r) {
                return -1;
            }
            double ang = Math.Atan2(dx, -dy);
            if (ang < 0) {
                ang += 2 * Math.PI;
            }
            double acc = 0;
            int slice = 0;
            for (int k = 0; k < se.Values.Count; k++) {
                acc += Share(se.Values[k]) / sum * 2 * Math.PI;
                slice = k;
                if (ang <= acc) {
                    break;
                }
            }
            return slice;
        }

        /// <summary>The values under the marker as text.</summary>
        void Report() {
            if (Info == null || Data == null || Data.Categories.Count == 0) {
                return;
            }
            StringBuilder b = new StringBuilder(Data.Categories[Marker] + ":");
            for (int i = 0; i < Data.Series.Count; i++) {
                if (Marker < Data.Series[i].Values.Count) {
                    b.Append("  ").Append(Data.Series[i].Name).Append(" ").Append(Num(Data.Series[i].Values[Marker]));
                }
            }
            Info(b.ToString());
        }

        /// <summary>Left/Right move the marker over the categories, K changes the kind of chart, L the legend.</summary>
        public override bool OnKey(KeyEvent e) {
            int n = Data != null ? Data.Categories.Count : 0;
            if (e.Alt || e.Ctrl) {
                return false;
            }
            if (e.Code == KeyCode.Left && n > 0) {
                Marker = (Marker + n - 1) % n;
            } else if (e.Code == KeyCode.Right && n > 0) {
                Marker = (Marker + 1) % n;
            } else if (e.Code == KeyCode.Char && char.ToLowerInvariant(e.Ch) == 'k') {
                Kind = (ChartKind)(((int)Kind + 1) % 5);
            } else if (e.Code == KeyCode.Char && char.ToLowerInvariant(e.Ch) == 'l') {
                Legend = !Legend;
            } else {
                return false;
            }
            Report();
            return true;
        }

        /// <summary>A click puts the marker on the category under it.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse != MouseKind.Press || Data == null || Data.Categories.Count == 0 || _cw == 0) {
                return false;
            }
            int labelW = Kind == ChartKind.Pie ? 0 : 4;
            int k = (e.X - Bounds.X - labelW) * Data.Categories.Count / Math.Max(1, _cw);
            Marker = Math.Max(0, Math.Min(Data.Categories.Count - 1, k));
            Report();
            return true;
        }
    }
}
