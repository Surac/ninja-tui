// ASCII art images (".nart"): a grid of characters with a foreground and background color per cell. Two text
// forms are read:
//
// Compressed form (what files are saved as):
//
//   ::nart 39x23 br
//   G3Q3AB4JNo7UVwa30tXC...   Base64 (76 columns) of the Brotli-compressed cell planes: the characters as UTF-16,
//                             then one foreground byte and one background byte per cell (code + 1, 0 = page color)
//
// Readable form (for pictures written by hand, for example in a Markdown "```art" block):
//
//   ::art                 optional first line
//    /\_/\                the picture: any characters, one line per row
//   ::fg                  optional: one color code per cell of the picture
//    .cc.cc
//   ::bg                  optional: background codes, same layout
//
// Color codes: '.' or ' ' = the page's own color, 0-9 a-f = the 16 colors of the text palette (0 black, 1 blue,
// 2 green, 3 cyan, 4 red, 5 magenta, 6 brown, 7 light gray, 8 dark gray, 9 light blue, a light green, b light cyan,
// c light red, d light magenta, e yellow, f white). Rows or cells missing in a color layer keep the page color.
//
// Both forms may end with a "::shapes" section: boxes, lines and texts kept as objects (see ArtShapes.cs). They are
// drawn over the cells when the picture is shown (Render); the cells are the layer painted by hand.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace NjTui {

    /// <summary>An ASCII art picture: characters plus two color layers (-1 = page color).</summary>
    public sealed class AsciiArt {
        /// <summary>Width of the picture in cells.</summary>
        public int W;
        /// <summary>Height of the picture in rows.</summary>
        public int H;
        char[] _ch = new char[0];
        sbyte[] _fg = new sbyte[0];
        sbyte[] _bg = new sbyte[0];
        byte[] _st = new byte[0];       // text style bits per cell (Screen.StyleBold ...)
        /// <summary>vector objects over the cells</summary>
        public List<ArtShape> Shapes = new List<ArtShape>();

        /// <summary>Characters that stand for the colors 0 to 15 in the text form of a picture.</summary>
        public const string CodeChars = "0123456789abcdef";

        /// <summary>Largest width or height a read picture gets (a file asking for more is cut).</summary>
        public const int MaxSide = 4096;
        /// <summary>Most cells a read picture gets (width times height; a stream asking for more is read as empty).</summary>
        public const int MaxCells = 1 << 22;

        /// <summary>Empty picture of a size (spaces, page colors).</summary>
        public AsciiArt(int w, int h) {
            Resize(Math.Max(1, w), Math.Max(1, h));
        }

        /// <summary>Character of a cell (space outside).</summary>
        public char Char(int x, int y) {
            return Inside(x, y) ? _ch[y * W + x] : ' ';
        }

        /// <summary>Foreground color of a cell (-1: page color).</summary>
        public int Fg(int x, int y) {
            return Inside(x, y) ? _fg[y * W + x] : -1;
        }

        /// <summary>Background color of a cell (-1: page color).</summary>
        public int Bg(int x, int y) {
            return Inside(x, y) ? _bg[y * W + x] : -1;
        }

        /// <summary>Text style bits of a cell (Screen.StyleBold ...; 0 outside).</summary>
        public int Style(int x, int y) {
            return Inside(x, y) ? _st[y * W + x] : 0;
        }

        /// <summary>Sets the text style bits of a cell inside the picture.</summary>
        public void SetStyle(int x, int y, int bits) {
            if (Inside(x, y)) {
                _st[y * W + x] = (byte)bits;
            }
        }

        /// <summary>True when the cell lies in the picture.</summary>
        public bool Inside(int x, int y) {
            return x >= 0 && y >= 0 && x < W && y < H;
        }

        /// <summary>Sets a cell; the picture grows when the cell lies right of or below it.</summary>
        public void Set(int x, int y, char c, int fg, int bg) {
            if (x < 0 || y < 0) {
                return;
            }
            if (x >= W || y >= H) {
                Resize(Math.Max(W, x + 1), Math.Max(H, y + 1));
            }
            int i = y * W + x;
            _ch[i] = c;
            _fg[i] = (sbyte)fg;
            _bg[i] = (sbyte)bg;
            _st[i] = 0;
        }

        /// <summary>Changes the size; the content stays at the top left, new cells are blank.</summary>
        public void Resize(int w, int h) {
            w = Math.Max(1, w);
            h = Math.Max(1, h);
            char[] ch = new char[w * h];
            sbyte[] fg = new sbyte[w * h];
            sbyte[] bg = new sbyte[w * h];
            byte[] st = new byte[w * h];
            for (int i = 0; i < ch.Length; i++) {
                ch[i] = ' ';
                fg[i] = -1;
                bg[i] = -1;
            }
            for (int y = 0; y < Math.Min(h, H); y++) {
                for (int x = 0; x < Math.Min(w, W); x++) {
                    ch[y * w + x] = _ch[y * W + x];
                    fg[y * w + x] = _fg[y * W + x];
                    bg[y * w + x] = _bg[y * W + x];
                    st[y * w + x] = _st[y * W + x];
                }
            }
            _ch = ch;
            _fg = fg;
            _bg = bg;
            _st = st;
            W = w;
            H = h;
        }

        /// <summary>Copy of the picture (undo).</summary>
        public AsciiArt Clone() {
            AsciiArt a = new AsciiArt(W, H);
            Array.Copy(_ch, a._ch, _ch.Length);
            Array.Copy(_fg, a._fg, _fg.Length);
            Array.Copy(_bg, a._bg, _bg.Length);
            Array.Copy(_st, a._st, _st.Length);
            for (int i = 0; i < Shapes.Count; i++) {
                a.Shapes.Add(Shapes[i].Clone());
            }
            return a;
        }

        /// <summary>The picture as it is shown: the cells with the shapes drawn over them, large enough for every shape.</summary>
        public AsciiArt Render() {
            if (Shapes.Count == 0) {
                return this;
            }
            int w;
            int h;
            ArtShapes.Extent(Shapes, out w, out h);
            AsciiArt a = new AsciiArt(Math.Max(W, w), Math.Max(H, h));
            for (int y = 0; y < H; y++) {
                for (int x = 0; x < W; x++) {
                    int i = y * W + x;
                    int j = y * a.W + x;
                    a._ch[j] = _ch[i];
                    a._fg[j] = _fg[i];
                    a._bg[j] = _bg[i];
                    a._st[j] = _st[i];
                }
            }
            ArtShapes.Draw(a, Shapes);
            return a;
        }

        /// <summary>Color code character for a color (-1: '.').</summary>
        public static char CodeOf(int color) {
            return color < 0 || color > 15 ? '.' : CodeChars[color];
        }

        /// <summary>Color of a code character (-1 for '.', ' ' and unknown characters).</summary>
        public static int ColorOf(char c) {
            int i = CodeChars.IndexOf(char.ToLowerInvariant(c));
            return i;
        }

        /// <summary>True when the text starts like an ASCII art file.</summary>
        public static bool LooksLikeArt(string text) {
            return text.StartsWith("::art", StringComparison.Ordinal) || text.StartsWith("::nart", StringComparison.Ordinal);
        }

        /// <summary>Reads a picture from its text form (file content or the lines of a fenced block).</summary>
        public static AsciiArt Parse(string text) {
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            return Parse(new List<string>(lines));
        }

        /// <summary>Reads a picture from lines.</summary>
        public static AsciiArt Parse(List<string> lines) {
            List<ArtShape> shapes = new List<ArtShape>();
            for (int i = 0; i < lines.Count; i++) {
                if (lines[i].Trim() == "::shapes") {
                    for (int k = i + 1; k < lines.Count; k++) {
                        ArtShape sh = ArtShapes.Parse(lines[k]);
                        if (sh != null) {
                            shapes.Add(sh);
                        }
                    }
                    lines = lines.GetRange(0, i);
                    break;
                }
            }
            AsciiArt art = ParseCells(lines);
            art.Shapes = shapes;
            return art;
        }

        /// <summary>Reads the cells of a picture (lines without the shapes section).</summary>
        static AsciiArt ParseCells(List<string> lines) {
            List<string> pic = new List<string>();
            List<string> fg = new List<string>();
            List<string> bg = new List<string>();
            for (int i = 0; i < lines.Count; i++) {
                if (lines[i].Trim().Length == 0) {
                    continue;
                }
                if (lines[i].StartsWith("::nart", StringComparison.Ordinal)) {
                    return ParseStream(lines, i);
                }
                break;
            }
            List<string> cur = pic;
            for (int i = 0; i < lines.Count; i++) {
                string l = lines[i];
                if (l.StartsWith("::", StringComparison.Ordinal)) {
                    string k = l.Substring(2).Trim().ToLowerInvariant();
                    if (k == "art") {
                        cur = pic;
                        continue;
                    }
                    if (k == "fg") {
                        cur = fg;
                        continue;
                    }
                    if (k == "bg") {
                        cur = bg;
                        continue;
                    }
                }
                cur.Add(l);
            }
            // trailing empty rows of the picture are not part of it
            while (pic.Count > 0 && pic[pic.Count - 1].Length == 0) {
                pic.RemoveAt(pic.Count - 1);
            }
            // the size covers the picture and the color layers (blank cells may carry a background)
            while (fg.Count > 0 && fg[fg.Count - 1].Trim('.').Length == 0) {
                fg.RemoveAt(fg.Count - 1);
            }
            while (bg.Count > 0 && bg[bg.Count - 1].Trim('.').Length == 0) {
                bg.RemoveAt(bg.Count - 1);
            }
            int w = 1;
            for (int i = 0; i < pic.Count; i++) {
                w = Math.Max(w, pic[i].Length);
            }
            for (int i = 0; i < fg.Count; i++) {
                w = Math.Max(w, fg[i].TrimEnd('.').Length);
            }
            for (int i = 0; i < bg.Count; i++) {
                w = Math.Max(w, bg[i].TrimEnd('.').Length);
            }
            int h = Math.Max(pic.Count, Math.Max(fg.Count, bg.Count));
            w = Math.Min(w, MaxSide);
            h = Math.Min(h, Math.Min(MaxSide, MaxCells / w));
            AsciiArt a = new AsciiArt(w, Math.Max(1, h));
            for (int y = 0; y < Math.Min(pic.Count, a.H); y++) {
                for (int x = 0; x < Math.Min(pic[y].Length, a.W); x++) {
                    char c = pic[y][x];
                    a._ch[y * a.W + x] = c == '\t' ? ' ' : c;
                }
            }
            for (int y = 0; y < Math.Min(fg.Count, a.H); y++) {
                for (int x = 0; x < Math.Min(fg[y].Length, a.W); x++) {
                    a._fg[y * a.W + x] = (sbyte)ColorOf(fg[y][x]);
                }
            }
            for (int y = 0; y < Math.Min(bg.Count, a.H); y++) {
                for (int x = 0; x < Math.Min(bg[y].Length, a.W); x++) {
                    a._bg[y * a.W + x] = (sbyte)ColorOf(bg[y][x]);
                }
            }
            return a;
        }

        /// <summary>Reads the compressed form; header is the index of the "::nart WxH br" line.</summary>
        static AsciiArt ParseStream(List<string> lines, int header) {
            string spec = lines[header].Substring(6).Trim();
            if (spec.EndsWith(" br", StringComparison.Ordinal)) {
                spec = spec.Substring(0, spec.Length - 3).Trim();
            }
            string[] head = spec.Split('x', 'X');
            int w;
            int h;
            if (head.Length != 2 || !int.TryParse(head[0], out w) || !int.TryParse(head[1], out h) || !Fits(w, h)) {
                w = 1;
                h = 1;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = header + 1; i < lines.Count; i++) {
                sb.Append(lines[i]);
            }
            string t = sb.ToString();
            AsciiArt a = new AsciiArt(w, h);
            a.Unpack(t);
            return a;
        }

        /// <summary>The cells as one Base64 string of the compressed planes (no line breaks; images inside shapes).</summary>
        public string PackCells() {
            string t = Serialize();
            int nl = t.IndexOf('\n');
            string body = t.Substring(nl + 1);
            int sh = body.IndexOf("::shapes", StringComparison.Ordinal);
            if (sh >= 0) {
                body = body.Substring(0, sh);
            }
            return body.Replace("\n", "");
        }

        /// <summary>A picture of a size from the Base64 string of PackCells.</summary>
        public static AsciiArt FromPacked(int w, int h, string b64) {
            if (!Fits(w, h)) {
                return new AsciiArt(1, 1);
            }
            AsciiArt a = new AsciiArt(w, h);
            a.Unpack(b64);
            return a;
        }

        /// <summary>
        /// Compressed form: "::nart WxH br", then Base64 (76 columns) of the Brotli-compressed cell planes: the
        /// characters as UTF-16 (little endian), then one byte per cell for the foreground and one for the background (code + 1,
        /// 0 = page color), then, only when a cell has one, one byte per cell of text style bits (bold 1, italic 2,
        /// underline 4, strike 8). Planes compress better than mixed cells because each plane repeats on its own.
        /// </summary>
        public string Serialize() {
            MemoryStream raw = new MemoryStream();
            for (int i = 0; i < _ch.Length; i++) {
                raw.WriteByte((byte)(_ch[i] & 255));
                raw.WriteByte((byte)(_ch[i] >> 8));
            }
            for (int i = 0; i < _fg.Length; i++) {
                raw.WriteByte((byte)(_fg[i] + 1));
            }
            for (int i = 0; i < _bg.Length; i++) {
                raw.WriteByte((byte)(_bg[i] + 1));
            }
            bool styled = false;
            for (int i = 0; i < _st.Length; i++) {
                if (_st[i] != 0) {
                    styled = true;
                }
            }
            if (styled) {
                raw.Write(_st, 0, _st.Length);
            }
            MemoryStream packed = new MemoryStream();
            using (BrotliStream z = new BrotliStream(packed, CompressionLevel.SmallestSize, true)) {
                raw.Position = 0;
                raw.CopyTo(z);
            }
            string b64 = Convert.ToBase64String(packed.ToArray());
            StringBuilder sb = new StringBuilder();
            sb.Append("::nart ").Append(W).Append('x').Append(H).Append(" br\n");
            for (int i = 0; i < b64.Length; i += 76) {
                sb.Append(b64, i, Math.Min(76, b64.Length - i)).Append('\n');
            }
            if (Shapes.Count > 0) {
                sb.Append("::shapes\n");
                for (int i = 0; i < Shapes.Count; i++) {
                    sb.Append(ArtShapes.Format(Shapes[i])).Append('\n');
                }
            }
            return sb.ToString();
        }

        /// <summary>True when a size read from a file is one a picture may have (1 to MaxSide, at most MaxCells).</summary>
        static bool Fits(int w, int h) {
            return w >= 1 && h >= 1 && w <= MaxSide && h <= MaxSide && (long)w * h <= MaxCells;
        }

        /// <summary>Fills the cells from the Base64 text of the compressed form (a damaged stream leaves blanks).</summary>
        void Unpack(string b64) {
            byte[] data;
            try {
                MemoryStream outp = new MemoryStream();
                long most = 5L * W * H;
                using (BrotliStream z = new BrotliStream(new MemoryStream(Convert.FromBase64String(b64.Trim())), CompressionMode.Decompress)) {
                    byte[] chunk = new byte[65536];
                    int got;
                    while ((got = z.Read(chunk, 0, chunk.Length)) > 0) {
                        outp.Write(chunk, 0, got);
                        if (outp.Length > most) {
                            return;             // more than the planes of this size: damaged, and no unpacking without end
                        }
                    }
                }
                data = outp.ToArray();
            } catch (Exception) {
                return;
            }
            int n = W * H;
            if (data.Length != 4 * n && data.Length != 5 * n) {
                return;
            }
            for (int i = 0; i < n; i++) {
                _ch[i] = (char)(data[2 * i] | (data[2 * i + 1] << 8));
                _fg[i] = (sbyte)(data[2 * n + i] - 1);
                _bg[i] = (sbyte)(data[3 * n + i] - 1);
                _st[i] = data.Length == 5 * n ? data[4 * n + i] : (byte)0;
            }
        }

        /// <summary>Screen attribute of a cell on a page whose own attribute is pageAttr.</summary>
        public byte Attr(int x, int y, byte pageAttr) {
            int f = Fg(x, y);
            int b = Bg(x, y);
            int pf = pageAttr & 15;
            int pb = (pageAttr >> 4) & 15;
            return Color.Attr(f >= 0 ? f : pf, b >= 0 ? b : pb);
        }

        /// <summary>The picture as text with 256-color or 16-color escape sequences (command line output); rgb = palette or null.</summary>
        public string ToAnsi(int[] rgb) {
            StringBuilder sb = new StringBuilder();
            for (int y = 0; y < H; y++) {
                int lastF = -2;
                int lastB = -2;
                int lastS = -1;
                int end = W;
                while (end > 0 && _ch[y * W + end - 1] == ' ' && _bg[y * W + end - 1] < 0) {
                    end--;
                }
                for (int x = 0; x < end; x++) {
                    int f = _fg[y * W + x];
                    int b = _bg[y * W + x];
                    int st = _st[y * W + x];
                    if (f != lastF || b != lastB || st != lastS) {
                        sb.Append("\u001b[0");
                        if (f >= 0) {
                            sb.Append(Sgr(f, rgb, false));
                        }
                        if (b >= 0) {
                            sb.Append(Sgr(b, rgb, true));
                        }
                        Screen.AppendStyle(sb, st);
                        sb.Append('m');
                        lastF = f;
                        lastB = b;
                        lastS = st;
                    }
                    sb.Append(_ch[y * W + x]);
                }
                sb.Append("\u001b[0m\n");
            }
            return sb.ToString();
        }

        /// <summary>SGR parameters for one palette color.</summary>
        static string Sgr(int c, int[] rgb, bool back) {
            if (rgb != null && c < rgb.Length) {
                int v = rgb[c];
                return (back ? ";48;5;" : ";38;5;") + Screen.Index256(v);
            }
            // VGA order to ANSI order: blue and red swap places
            int[] ansi = { 0, 4, 2, 6, 1, 5, 3, 7 };
            int baseCode = (back ? 40 : 30) + ansi[c & 7];
            if (c >= 8) {
                baseCode += 60;
            }
            return ";" + baseCode;
        }
    }
}
