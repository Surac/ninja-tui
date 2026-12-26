// A picture box: a picture of RGB pixels (a simulator's screen, an image) drawn into the control's cells.
// Modes: Blocks (half-block or quadrant characters with a colour per cell: every terminal, also under menus),
// Sixel (the screen's graphics layer: real pixels where the terminal has Sixel; while a menu or dialog lies over
// the screen it falls back to blocks), Auto (half blocks). The picture keeps
// its aspect (PixelAspect = width / height of one pixel; a cell is taken as 1:2) unless Stretch is set; it is
// centred in the control. SetPicture may be called from any thread; PixelAt maps a cell to a picture pixel.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace NjTui {

    /// <summary>A decoded picture of full colour: 0xAARRGGBB per pixel, row by row, straight (not premultiplied) alpha.</summary>
    public sealed class ImageData {
        /// <summary>Width in pixels.</summary>
        public int W { get; set; }
        /// <summary>Height in pixels.</summary>
        public int H { get; set; }
        /// <summary>The pixels, row by row.</summary>
        public int[] Argb { get; set; }

        /// <summary>An empty picture without pixels.</summary>
        public ImageData() {
        }

        /// <summary>A transparent picture of w x h pixels.</summary>
        public ImageData(int w, int h) {
            W = w;
            H = h;
            Argb = new int[w * h];
        }
    }


    /// <summary>How a picture box draws.</summary>
    public enum PictureMode {
        /// <summary>The default: Sixel where picture views are switched to it (SixelUse.Pictures), else half blocks.</summary>
        Auto,
        /// <summary>Block characters with colors.</summary>
        Blocks,
        /// <summary>Sixel graphics.</summary>
        Sixel,
        /// <summary>The kitty graphics protocol (PictureBox only; kitty, Ghostty and others that know it).</summary>
        Kitty
    }

    /// <summary>The characters of block mode.</summary>
    public enum PictureCells {
        /// <summary>Half blocks: two pixels per cell, one above the other.</summary>
        Half,
        /// <summary>Quadrant blocks: four pixels per cell.</summary>
        Quadrant
    }

    /// <summary>A grid of pixels drawn with block characters: 1 x 2 or 2 x 2 pixels per cell.</summary>
    public static class BlockCells {
        static readonly string QuadChars = " ▘▝▀▖▌▞▛▗▚▐▜▄▙▟█";

        /// <summary>The block character of a 2 x 2 pattern: bit 0 top left, 1 top right, 2 bottom left, 3 bottom right.</summary>
        public static char Quadrant(int bits) {
            return QuadChars[bits & 15];
        }

        static readonly string[] Texts = { "~A~utomatic", "~H~alf Blocks", "~Q~uadrants (2 x 2)", "~S~ixel" };

        /// <summary>The kind of a mode and its blocks: 0 Auto, 1 half, 2 quadrant, 3 Sixel.</summary>
        public static int Kind(PictureMode mode, PictureCells cells) {
            return mode == PictureMode.Auto ? 0 : mode == PictureMode.Sixel ? 3 : 1 + (int)cells;
        }

        /// <summary>Sets mode and blocks of a kind (Auto is half blocks; the blocks stay for Sixel).</summary>
        public static void SetKind(int kind, ref PictureMode mode, ref PictureCells cells) {
            mode = kind == 0 ? PictureMode.Auto : kind == 3 ? PictureMode.Sixel : PictureMode.Blocks;
            if (kind < 3) {
                cells = (PictureCells)Math.Max(0, kind - 1);
            }
        }

        /// <summary>A menu with one checked entry per kind.</summary>
        public static Menu KindMenu(string title, Func<int> get, Action<int> set) {
            Menu m = new Menu(title);
            for (int i = 0; i < Texts.Length; i++) {
                int kind = i;
                m.Add(Texts[i], "", null, "");
                MenuItem it = m.All[m.All.Count - 1];
                it.Run = delegate() { set(kind); };
                it.Checked = delegate() { return get() == kind; };
            }
            return m;
        }

        /// <summary>Pixels per cell, side by side.</summary>
        public static int Across(PictureCells kind) {
            return kind == PictureCells.Half ? 1 : 2;
        }

        /// <summary>Pixels per cell, one above the other.</summary>
        public static int Down(PictureCells kind) {
            return 2;
        }

        /// <summary>Draws one cell from its pixels (row by row); a cell has two colours, the two farthest apart.</summary>
        public static void Draw(Screen s, int x, int y, int[] q, PictureCells kind, byte attr) {
            if (kind == PictureCells.Half) {
                s.Put(x, y, s.Ascii ? ' ' : '▀', attr);
                s.SetFgRgb(x, y, q[0]);
                s.SetBgRgb(x, y, s.Ascii ? q[0] : q[1]);
                return;
            }
            int n = 2 * Down(kind);
            int a = q[0], b = q[0], best = -1;
            for (int i = 0; i < n; i++) {
                for (int j = i + 1; j < n; j++) {
                    int d = Distance(q[i], q[j]);
                    if (d > best) {
                        best = d;
                        a = q[i];
                        b = q[j];
                    }
                }
            }
            int bits = 0;
            for (int k = 0; k < n; k++) {
                if (Distance(q[k], a) <= Distance(q[k], b)) {
                    bits |= 1 << k;
                }
            }
            if (s.Ascii) {
                s.Put(x, y, ' ', attr);
                b = a;
            } else {
                s.Put(x, y, QuadChars[bits], attr);
            }
            s.SetFgRgb(x, y, a);
            s.SetBgRgb(x, y, b);
        }

        /// <summary>Squared distance of two colours.</summary>
        static int Distance(int a, int b) {
            int dr = ((a >> 16) & 255) - ((b >> 16) & 255);
            int dg = ((a >> 8) & 255) - ((b >> 8) & 255);
            int db = (a & 255) - (b & 255);
            return dr * dr + dg * dg + db * db;
        }
    }

    /// <summary>A control that shows a picture.</summary>
    public sealed class PictureBox : Control {
        /// <summary>How the picture is drawn.</summary>
        public PictureMode Mode { get; set; } = PictureMode.Auto;
        /// <summary>Shown while there is no picture</summary>
        public string EmptyText { get; set; } = "";
        /// <summary>The block characters in block mode.</summary>
        public PictureCells Cells { get; set; } = PictureCells.Half;
        /// <summary>Fill the control, aspect ignored</summary>
        public bool Stretch { get; set; }
        /// <summary>The colour around the picture</summary>
        public int Background { get; set; } = 0x000000;
        /// <summary>Every picture pixel becomes a block of whole size (screen pixels in Sixel and kitty, half cells in half
        /// blocks); a picture too big for that is fitted as usual.</summary>
        public bool WholeScale { get; set; }
        /// <summary>For line drawings and dot screens: where the picture shrinks, a cell or pixel takes the brightest of the
        /// pixels it covers instead of one of them, so that thin lines stay whole.</summary>
        public bool KeepLit { get; set; }
        /// <summary>A mouse event on the picture: its pixel</summary>
        public event Action<int, int, KeyEvent> PictureMouse;

        /// <summary>For machines with a mouse: a click on the picture captures the pointer, then every movement and button
        /// comes here as dx, dy in screen pixels (cells times CellPixelW/H) with the event, until ReleaseKey.</summary>
        public Action<int, int, KeyEvent> MouseMoved {
            get { return _moved; }
            set {
                _moved = value;
                Focusable = value != null;
            }
        }
        /// <summary>The key that lets a captured pointer go.</summary>
        public KeyCode ReleaseKey { get; set; } = KeyCode.F12;
        /// <summary>The pointer is captured (MouseMoved).</summary>
        public bool Captured {
            get { return App != null && App.Capture == this; }
        }
        Action<int, int, KeyEvent> _moved;
        int _lastX, _lastY;                 // the pointer's cell, while captured

        /// <summary>True once a picture was set.</summary>
        public bool HasPicture {
            get { return _px.Length > 0; }
        }
        int[] _px = new int[0];
        int _w, _h;
        double _aspect = 1.0;
        long _version;
        volatile bool _woken;               // a redraw is asked for and not yet run
        readonly object _lock = new object();
        Rect _drawn;                        // the cells the picture took when last drawn
        readonly List<Strip> _strips = new List<Strip>();   // the Sixel or kitty data by rows of cells
        (long, int, int, bool) _stripsOf;                   // picture version, pixel size and protocol of the strips
        int[] _work = new int[0];                           // the pixels of one strip
        static int _lastImage = 0x4E4A00;                  // kitty image ids of this program's strips

        /// <summary>One strip of the graphics picture: what it shows and its data.</summary>
        sealed class Strip {
            public long Key;
            public string Data;
            public int Image;
            public string Gone;
        }

        /// <summary>Picture box at a position with a size in cells.</summary>
        public PictureBox(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Focusable = false;
        }

        /// <summary>Sets the picture (any thread): w x h pixels 0xRRGGBB, row by row; aspect = width / height of one pixel.</summary>
        public void SetPicture(int[] px, int w, int h, double aspect) {
            lock (_lock) {
                _px = px ?? new int[0];
                _w = Math.Max(0, w);
                _h = Math.Max(0, h);
                _aspect = aspect > 0 ? aspect : 1.0;
                _version++;
            }
            UiApp app = App;
            if (app != null && !_woken) {
                _woken = true;
                app.Post(delegate() { _woken = false; });     // draws now, not at the next idle turn
            }
        }

        /// <summary>Sets a decoded picture file (any thread); transparent pixels take Background.</summary>
        public void SetImage(ImageData image) {
            int[] px = new int[image.W * image.H];
            for (int i = 0; i < px.Length; i++) {
                int c = image.Argb[i], a = (c >> 24) & 255, mixed = 0;
                for (int sh = 0; sh <= 16; sh += 8) {
                    mixed |= ((((c >> sh) & 255) * a + ((Background >> sh) & 255) * (255 - a)) / 255) << sh;
                }
                px[i] = mixed;
            }
            SetPicture(px, image.W, image.H, 1.0);
        }

        /// <summary>True when the picture is drawn with Sixel: Mode Sixel, or Mode Auto where the control or the program's
        /// switch asks for it and the terminal has Sixel.</summary>
        public bool UsesSixel(Screen s) {
            if (!s.GraphicsAllowed) {
                return false;
            }
            return Mode == PictureMode.Sixel || Mode == PictureMode.Auto && s.HasSixel && s.Uses(SixelUse.Pictures);
        }

        /// <summary>The cells the picture takes inside the bounds (centred, aspect kept unless Stretch).</summary>
        Rect Fit(int w, int h, double aspect, bool sixel) {
            Rect b = Bounds;
            if (w <= 0 || h <= 0 || b.W <= 0 || b.H <= 0) {
                return new Rect(b.X, b.Y, 0, 0);
            }
            if (Stretch) {
                return b;
            }
            if (WholeScale && !sixel && Mode != PictureMode.Kitty) {
                int k = Factor(b.W, b.H * 2, w, h, aspect);
                if (k > 0) {
                    int cw2 = Math.Min(b.W, (int)Math.Round(w * k * aspect)), ch2 = Math.Min(b.H, (h * k + 1) / 2);
                    return new Rect(b.X + (b.W - cw2) / 2, b.Y + (b.H - ch2) / 2, cw2, ch2);
                }
            }
            double picW = w * aspect;           // in square pixel units
            double picH = h;
            double cellsW = b.W;                // a cell is 1 wide and 2 high
            double cellsH = b.H * 2.0;
            double f = Math.Min(cellsW / picW, cellsH / picH);
            int cw = Math.Max(1, Math.Min(b.W, (int)Math.Round(picW * f)));
            int ch = Math.Max(1, Math.Min(b.H, (int)Math.Round(picH * f / 2.0)));
            return new Rect(b.X + (b.W - cw) / 2, b.Y + (b.H - ch) / 2, cw, ch);
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            if (!Bounds.Contains(x, y)) {
                return null;
            }
            Menu m = new Menu("Picture");
            Entry(m, "~A~utomatic", delegate() { Mode = PictureMode.Auto; }, delegate() { return Mode == PictureMode.Auto; });
            Entry(m, "~B~lock Graphics", delegate() { Mode = PictureMode.Blocks; }, delegate() { return Mode == PictureMode.Blocks; });
            Entry(m, "~S~ixel", delegate() { Mode = PictureMode.Sixel; }, delegate() { return Mode == PictureMode.Sixel; });
            Entry(m, "~K~itty Graphics", delegate() { Mode = PictureMode.Kitty; }, delegate() { return Mode == PictureMode.Kitty; });
            m.Separator();
            Entry(m, "~H~alf Blocks", delegate() { Cells = PictureCells.Half; }, delegate() { return Cells == PictureCells.Half; });
            Entry(m, "~Q~uadrants", delegate() { Cells = PictureCells.Quadrant; }, delegate() { return Cells == PictureCells.Quadrant; });
            m.Separator();
            Entry(m, "~W~hole-Number Scaling", delegate() { WholeScale = !WholeScale; }, delegate() { return WholeScale; });
            return m;
        }

        /// <summary>Adds a switch to the menu: its text, what it does, when it is on.</summary>
        static void Entry(Menu m, string text, Action run, Func<bool> on) {
            m.Add(text, "", null, "");
            MenuItem it = m.All[m.All.Count - 1];
            it.Run = run;
            it.Checked = on;
        }

        /// <summary>Draws the picture.</summary>
        public override void Draw(Screen s) {
            int[] px;
            int w, h;
            double aspect;
            long version;
            lock (_lock) {
                px = _px;
                w = _w;
                h = _h;
                aspect = _aspect;
                version = _version;
            }
            Rect b = Bounds;
            for (int y = 0; y < b.H; y++) {
                for (int x = 0; x < b.W; x++) {
                    s.Put(b.X + x, b.Y + y, ' ', App.Theme.Dialog);
                    s.SetBgRgb(b.X + x, b.Y + y, Background);
                }
            }
            if (!HasPicture && EmptyText.Length > 0) {
                string text = EmptyText.Length > b.W - 2 ? Hot.Shorten(EmptyText, Math.Max(0, b.W - 2)) : EmptyText;
                s.Text(b.X + 1, b.Y + Math.Max(0, b.H / 2 - 1), text, App.Theme.List);
            }
            Rect r = Fit(w, h, aspect, UsesSixel(s));
            _drawn = r;
            if (r.W <= 0 || r.H <= 0 || px.Length < w * h) {
                return;
            }
            if (UsesSixel(s)) {
                DrawGraphics(s, r, px, w, h, version, false);
            } else if (Mode == PictureMode.Kitty && s.GraphicsAllowed) {
                DrawGraphics(s, r, px, w, h, version, true);
            } else {
                DrawBlocks(s, r, px, w, h);
            }
        }

        /// <summary>The pixel at a position of a cols x rows grid laid over the picture (nearest pixel).</summary>
        static int Sample(int[] px, int w, int h, int gx, int gy, int cols, int rows) {
            int sx = (int)((long)gx * w / cols);
            int sy = (int)((long)gy * h / rows);
            return px[Math.Min(h - 1, sy) * w + Math.Min(w - 1, sx)];
        }

        /// <summary>The brightest of the picture pixels that a position of a cols x rows grid covers.</summary>
        static int Brightest(int[] px, int w, int h, int gx, int gy, int cols, int rows) {
            int x0 = (int)((long)gx * w / cols), y0 = (int)((long)gy * h / rows);
            int x1 = Math.Min(w, Math.Max(x0 + 1, (int)((long)(gx + 1) * w / cols)));
            int y1 = Math.Min(h, Math.Max(y0 + 1, (int)((long)(gy + 1) * h / rows)));
            int best = px[Math.Min(h - 1, y0) * w + Math.Min(w - 1, x0)], light = -1;
            for (int y = y0; y < y1; y++) {
                for (int x = x0; x < x1; x++) {
                    int c = px[y * w + x];
                    int l = 3 * ((c >> 16) & 255) + 6 * ((c >> 8) & 255) + (c & 255);
                    if (l > light) {
                        light = l;
                        best = c;
                    }
                }
            }
            return best;
        }

        /// <summary>Block characters as Cells says, each pixel part the nearest picture pixel.</summary>
        void DrawBlocks(Screen s, Rect r, int[] px, int w, int h) {
            int nx = BlockCells.Across(Cells), ny = BlockCells.Down(Cells);
            // an odd number of pixel rows in whole scaling: the last half cell keeps the background
            int whole = WholeScale && Cells == PictureCells.Half && !Stretch ? Factor(Bounds.W, Bounds.H * 2, w, h, _aspect) : 0;
            int[] q = new int[6];
            for (int y = 0; y < r.H; y++) {
                for (int x = 0; x < r.W; x++) {
                    for (int k = 0; k < nx * ny; k++) {
                        int gy = ny * y + k / nx;
                        q[k] = whole > 0 ? (gy < h * whole ? Sample(px, w, h, x, gy, r.W, h * whole) : Background)
                            : KeepLit ? Brightest(px, w, h, nx * x + k % nx, gy, nx * r.W, ny * r.H)
                            : Sample(px, w, h, nx * x + k % nx, gy, nx * r.W, ny * r.H);
                    }
                    BlockCells.Draw(s, r.X + x, r.Y + y, q, Cells, App.Theme.Dialog);
                }
            }
        }

        /// <summary>The largest whole factor at which w x h pixels of an aspect fit into areaW x areaH (0: none).</summary>
        static int Factor(int areaW, int areaH, int w, int h, double aspect) {
            return Math.Max(0, (int)Math.Min(areaW / (w * aspect), (double)areaH / h));
        }

        /// <summary>
        /// Sixel or kitty: the picture in screen pixels (CellPixelW x CellPixelH each cell), sent in strips of cell rows so
        /// that only the strips that changed go to the terminal again.
        /// </summary>
        void DrawGraphics(Screen s, Rect r, int[] px, int w, int h, long version, bool kitty) {
            int cellW = Math.Max(1, App.CellPixelW), cellH = Math.Max(1, App.CellPixelH);
            int areaW = r.W * cellW, areaH = r.H * cellH;
            int pw = areaW, ph = areaH;
            int k = WholeScale ? Factor(Bounds.W * cellW, Bounds.H * cellH, w, h, _aspect) : 0;
            if (k > 0 && !Stretch) {
                pw = Math.Max(1, (int)Math.Round(w * k * _aspect));
                ph = h * k;
                int cols = Math.Min(Bounds.W, (pw + cellW - 1) / cellW), rows = Math.Min(Bounds.H, (ph + cellH - 1) / cellH);
                r = new Rect(Bounds.X + (Bounds.W - cols) / 2, Bounds.Y + (Bounds.H - rows) / 2, cols, rows);
                _drawn = r;
            }
            int step = 1;                       // cell rows of a strip: Sixel bands are 6 pixels high
            while (!kitty && step < 6 && step * cellH % 6 != 0) {
                step++;
            }
            // the same picture at the same size as the last time: the strips are still right
            (long, int, int, bool) shape = (version, pw, ph, kitty);
            bool same = shape == _stripsOf;
            _stripsOf = shape;
            int count = 0;
            for (int row = 0; row < r.H && row * cellH < ph; row += step, count++) {
                int rows = Math.Min(step, r.H - row);
                int high = Math.Min(rows * cellH, ph - row * cellH);
                if (same && count < _strips.Count) {
                    Strip kept = _strips[count];
                    if (!kitty) {
                        s.Spend(SixelUse.Pictures, kept.Data.Length);
                    }
                    s.AddGraphic(r.X, r.Y + row, r.W, rows, kept.Data, kept.Key, kept.Gone);
                    continue;
                }
                if (_work.Length != pw * high) {
                    _work = new int[pw * high];
                }
                int[] q = _work;
                long key = unchecked(pw * 31L + high * 7919L + (kitty ? 1 : 0));
                for (int y = 0; y < high; y++) {
                    for (int x = 0; x < pw; x++) {
                        int c = KeepLit ? Brightest(px, w, h, x, row * cellH + y, pw, ph) : Sample(px, w, h, x, row * cellH + y, pw, ph);
                        q[y * pw + x] = c;
                        key = unchecked(key * 1099511628211L ^ c);
                    }
                }
                if (count == _strips.Count) {
                    _strips.Add(new Strip());
                }
                Strip st = _strips[count];
                if (st.Data == null || st.Key != key) {
                    if (kitty && st.Image == 0) {
                        st.Image = ++_lastImage;
                    }
                    st.Data = kitty ? KittyCodec.Encode(q, pw, high, st.Image) : SixelCodec.Encode(q, pw, high);
                    st.Key = key;
                    st.Gone = kitty ? KittyCodec.Delete(st.Image) : null;
                }
                if (!kitty) {
                    s.Spend(SixelUse.Pictures, st.Data.Length);
                }
                s.AddGraphic(r.X, r.Y + row, r.W, rows, st.Data, st.Key, st.Gone);
            }
        }

        /// <summary>The picture pixel under a cell; false outside the picture.</summary>
        public bool PixelAt(int col, int row, out int x, out int y) {
            x = -1;
            y = -1;
            Rect r = _drawn;
            if (r.W <= 0 || r.H <= 0 || col < r.X || row < r.Y || col >= r.X + r.W || row >= r.Y + r.H) {
                return false;
            }
            lock (_lock) {
                x = (int)((long)(col - r.X) * _w / r.W + _w / Math.Max(1, 2 * r.W));
                y = (int)((long)(row - r.Y) * _h / r.H + _h / Math.Max(1, 2 * r.H));
                x = Math.Min(_w - 1, x);
                y = Math.Min(_h - 1, y);
            }
            return true;
        }

        /// <summary>ReleaseKey lets a captured pointer go; Tab and Esc stay with the captured box.</summary>
        public override bool OnKey(KeyEvent e) {
            if (Captured && e.Code == ReleaseKey) {
                App.Capture = null;
                return true;
            }
            return Captured && (e.Code == KeyCode.Tab || e.Code == KeyCode.Esc);
        }

        /// <summary>Mouse events on the picture go to PictureMouse with the pixel.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (_moved != null) {
                if (Captured) {
                    int dx = (e.X - _lastX) * App.CellPixelW, dy = (e.Y - _lastY) * App.CellPixelH;
                    _lastX = e.X;
                    _lastY = e.Y;
                    _moved(dx, dy, e);
                    return true;
                }
                if (e.Mouse == MouseKind.Press && e.Button == 0 && Bounds.Contains(e.X, e.Y)) {
                    App.Capture = this;
                    _lastX = e.X;
                    _lastY = e.Y;
                    if (Parent != null) {
                        Parent.Focus = this;
                    }
                    return true;
                }
            }
            int x, y;
            if (PictureMouse != null && PixelAt(e.X, e.Y, out x, out y)) {
                PictureMouse(x, y, e);
                return true;
            }
            return false;
        }
    }

    /// <summary>The kitty graphics protocol (https://sw.kovidgoyal.net/kitty/graphics-protocol/): RGB data, zlib compressed.</summary>
    public static class KittyCodec {

        /// <summary>The APC sequences that show w x h pixels (0xRRGGBB, row by row) at the cursor under an image id; the
        /// cursor stays (C=1), the terminal does not answer (q=2). An image of the same id is replaced.</summary>
        public static string Encode(int[] px, int w, int h, int image) {
            byte[] rgb = new byte[w * h * 3];
            for (int i = 0; i < w * h; i++) {
                rgb[3 * i] = (byte)(px[i] >> 16);
                rgb[3 * i + 1] = (byte)(px[i] >> 8);
                rgb[3 * i + 2] = (byte)px[i];
            }
            MemoryStream packed = new MemoryStream();
            using (ZLibStream z = new ZLibStream(packed, CompressionLevel.Fastest, true)) {
                z.Write(rgb, 0, rgb.Length);
            }
            string data = Convert.ToBase64String(packed.ToArray());
            StringBuilder s = new StringBuilder();
            for (int at = 0; at < data.Length; at += 4096) {
                bool more = at + 4096 < data.Length;
                s.Append("\u001b_G");
                if (at == 0) {
                    s.Append("a=T,f=24,o=z,C=1,q=2,i=").Append(image).Append(",s=").Append(w).Append(",v=").Append(h).Append(',');
                }
                s.Append("m=").Append(more ? '1' : '0').Append(';').Append(data, at, Math.Min(4096, data.Length - at)).Append("\u001b\\");
            }
            return s.ToString();
        }

        /// <summary>The sequence that removes an image and frees its data.</summary>
        public static string Delete(int image) {
            return "\u001b_Ga=d,d=I,q=2,i=" + image + "\u001b\\";
        }
    }

    /// <summary>Sixel graphics: a picture as a DCS q sequence (palette of up to 256 colours; more are reduced to a 6x7x6 cube).</summary>
    public static class SixelCodec {

        /// <summary>The Sixel sequence of w x h pixels (0xRRGGBB, row by row) at the cursor. transparent leaves what the
        /// picture does not set as it is (a height that is no multiple of 6 then damages nothing below).</summary>
        public static string Encode(int[] px, int w, int h, bool transparent = false) {
            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < px.Length && seen.Count <= 256; i++) {
                seen.Add(px[i]);
            }
            if (seen.Count > 256) {
                int[] q = new int[px.Length];
                for (int i = 0; i < px.Length; i++) {
                    int r = ((((px[i] >> 16) & 0xFF) * 5 + 127) / 255) * 255 / 5;
                    int g = ((((px[i] >> 8) & 0xFF) * 6 + 127) / 255) * 255 / 6;
                    int b = (((px[i] & 0xFF) * 5 + 127) / 255) * 255 / 5;
                    q[i] = (r << 16) | (g << 8) | b;
                }
                px = q;
            }
            List<int> pal = new List<int>();
            Dictionary<int, int> index = new Dictionary<int, int>();
            for (int i = 0; i < px.Length; i++) {
                if (!index.ContainsKey(px[i]) && pal.Count < 256) {
                    index[px[i]] = pal.Count;
                    pal.Add(px[i]);
                }
            }
            StringBuilder s = new StringBuilder(transparent ? "\u001bP0;1q" : "\u001bPq");
            s.Append("\"1;1;").Append(w).Append(';').Append(h);
            for (int i = 0; i < pal.Count; i++) {
                int c = pal[i];
                s.Append('#').Append(i).Append(";2;").Append(((c >> 16) & 0xFF) * 100 / 255).Append(';')
                 .Append(((c >> 8) & 0xFF) * 100 / 255).Append(';').Append((c & 0xFF) * 100 / 255);
            }
            int[] cell = new int[w * 6];
            bool[] used = new bool[pal.Count];
            for (int band = 0; band < h; band += 6) {
                Array.Clear(used, 0, used.Length);
                for (int k = 0; k < 6; k++) {
                    for (int x = 0; x < w; x++) {
                        int ci = -1;
                        if (band + k < h) {
                            index.TryGetValue(px[(band + k) * w + x], out ci);
                            used[ci] = true;
                        }
                        cell[k * w + x] = ci;
                    }
                }
                for (int ci = 0; ci < pal.Count; ci++) {
                    if (!used[ci]) {
                        continue;
                    }
                    s.Append('#').Append(ci);
                    int run = 0;
                    int last = -1;
                    int blank = 0;
                    for (int x = 0; x < w; x++) {
                        int bits = 0;
                        for (int k = 0; k < 6; k++) {
                            if (cell[k * w + x] == ci) {
                                bits |= 1 << k;
                            }
                        }
                        if (bits == last) {
                            run++;
                            continue;
                        }
                        Run(s, last, run, ref blank);
                        last = bits;
                        run = 1;
                    }
                    Run(s, last, run, ref blank);
                    s.Append('$');
                }
                s.Append('-');
            }
            s.Append("\u001b\\");
            return s.ToString();
        }

        /// <summary>Writes run columns of sixel value bits (0 = empty); empty columns wait until something follows them.</summary>
        static void Run(StringBuilder s, int bits, int run, ref int blank) {
            if (run <= 0 || bits < 0) {
                return;
            }
            if (bits == 0) {
                blank += run;
                return;
            }
            if (blank > 0) {
                Repeat(s, '?', blank);
                blank = 0;
            }
            Repeat(s, (char)(63 + bits), run);
        }

        /// <summary>One sixel character count times (!count from 4 on).</summary>
        static void Repeat(StringBuilder s, char c, int count) {
            if (count >= 4) {
                s.Append('!').Append(count).Append(c);
            } else {
                s.Append(c, count);
            }
        }
    }
}
