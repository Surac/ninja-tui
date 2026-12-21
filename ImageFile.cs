// Picture files (PNG, BMP, GIF) without any package: reading to full colour, writing, and resampling. The codecs are
// art's. PNG: all colour types and depths, interlaced too; BMP: 1, 4, 8, 24 and 32 bits without compression; GIF: the
// first image, written with the 256 xterm colours.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace NjTui {

    /// <summary>A decoded picture of full colour: 0xAARRGGBB per pixel, row by row, straight (not premultiplied) alpha.</summary>
    public sealed class ImageData {
        /// <summary>Width in pixels.</summary>
        public int W;
        /// <summary>Height in pixels.</summary>
        public int H;
        /// <summary>The pixels, row by row.</summary>
        public int[] Argb;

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

    /// <summary>Reading and writing picture files.</summary>
    public static class ImageFile {
        /// <summary>Most pixels a decoded picture may have (memory guard).</summary>
        public const long MaxPixels = 36000000;
        /// <summary>The masks of the formats, for file dialogs.</summary>
        public const string Masks = "*.png;*.bmp;*.gif";

        /// <summary>The format of file bytes: "png", "bmp", "gif", or null when it is none of them.</summary>
        public static string Detect(byte[] data) {
            if (PngCodec.Is(data)) {
                return "png";
            }
            if (GifCodec.Is(data)) {
                return "gif";
            }
            return BmpCodec.Is(data) ? "bmp" : null;
        }

        /// <summary>Decodes a picture file of any of the formats; null and a message when it cannot.</summary>
        public static ImageData Decode(byte[] data, out string error) {
            string f = Detect(data);
            if (f == "png") {
                return PngCodec.Read(data, out error);
            }
            if (f == "gif") {
                return GifCodec.Read(data, out error);
            }
            if (f == "bmp") {
                return BmpCodec.Read(data, out error);
            }
            error = "not a PNG, BMP or GIF file";
            return null;
        }

        /// <summary>A picture as file bytes of a format ("png", "bmp" or "gif"; GIF takes the nearest xterm colours and shows pixels below half opacity through).</summary>
        public static byte[] Encode(ImageData image, string format) {
            if (format == "png") {
                return PngCodec.Write(image);
            }
            if (format == "bmp") {
                return BmpCodec.Write(image);
            }
            if (format != "gif") {
                throw new ArgumentException("unknown picture format " + format);
            }
            if (image.W > 65535 || image.H > 65535) {
                throw new ArgumentException("a GIF file is at most 65535 pixels a side");
            }
            byte[] index = new byte[image.W * image.H];
            bool[] used = new bool[256];
            Dictionary<int, byte> near = new Dictionary<int, byte>();
            for (int i = 0; i < index.Length; i++) {
                int rgb = image.Argb[i] & 0xFFFFFF;
                byte k;
                if (((image.Argb[i] >> 24) & 255) < 128) {
                    continue;
                }
                if (!near.TryGetValue(rgb, out k)) {
                    k = (byte)ColorModels.Nearest(rgb);
                    near[rgb] = k;
                }
                index[i] = k;
                used[k] = true;
            }
            int clear = -1;
            for (int i = 0; i < 256 && clear < 0; i++) {
                if (!used[i]) {
                    clear = i;
                }
            }
            for (int i = 0; clear >= 0 && i < index.Length; i++) {
                if (((image.Argb[i] >> 24) & 255) < 128) {
                    index[i] = (byte)clear;
                }
            }
            return GifCodec.Write(image.W, image.H, index, clear);
        }

        /// <summary>A picture at another size: boxes are averaged when it gets smaller, pixels repeated when it gets larger.</summary>
        public static ImageData Resample(ImageData r, int w, int h) {
            if (w == r.W && h == r.H) {
                return r;
            }
            ImageData o = new ImageData(w, h);
            for (int y = 0; y < h; y++) {
                int y0 = (int)((long)y * r.H / h);
                int y1 = Math.Max(y0 + 1, (int)((long)(y + 1) * r.H / h));
                for (int x = 0; x < w; x++) {
                    int x0 = (int)((long)x * r.W / w);
                    int x1 = Math.Max(x0 + 1, (int)((long)(x + 1) * r.W / w));
                    long sa = 0;
                    long sr = 0;
                    long sg = 0;
                    long sb = 0;
                    int n = 0;
                    for (int yy = y0; yy < y1 && yy < r.H; yy++) {
                        for (int xx = x0; xx < x1 && xx < r.W; xx++) {
                            int c = r.Argb[yy * r.W + xx];
                            long a = (c >> 24) & 255;
                            sa += a;
                            sr += a * ((c >> 16) & 255);
                            sg += a * ((c >> 8) & 255);
                            sb += a * (c & 255);
                            n++;
                        }
                    }
                    if (sa == 0) {
                        o.Argb[y * w + x] = 0;
                    } else {
                        o.Argb[y * w + x] = (int)(((sa / n) << 24) | ((sr / sa) << 16) | ((sg / sa) << 8) | (sb / sa));
                    }
                }
            }
            return o;
        }
    }

    /// <summary>The PNG codec.</summary>
    static class PngCodec {
        static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <summary>True when the bytes start like a PNG file.</summary>
        public static bool Is(byte[] d) {
            if (d.Length < 8) {
                return false;
            }
            for (int i = 0; i < 8; i++) {
                if (d[i] != Signature[i]) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Reads a big endian 32 bit number.</summary>
        static uint U32(byte[] d, int p) {
            return ((uint)d[p] << 24) | ((uint)d[p + 1] << 16) | ((uint)d[p + 2] << 8) | d[p + 3];
        }

        /// <summary>Decodes a PNG file; null and a message when it is damaged or too big.</summary>
        public static ImageData Read(byte[] d, out string error) {
            error = null;
            if (!Is(d)) {
                error = "not a PNG file";
                return null;
            }
            int p = 8;
            int w = 0;
            int h = 0;
            int depth = 0;
            int type = 0;
            int interlace = 0;
            bool header = false;
            int[] palette = new int[256];
            int palCount = 0;
            int[] alphaOf = null;
            int keyA = -1;
            int keyR = -1;
            int keyG = -1;
            int keyB = -1;
            MemoryStream idat = new MemoryStream();
            while (p + 12 <= d.Length) {
                long len = U32(d, p);
                string code = "" + (char)d[p + 4] + (char)d[p + 5] + (char)d[p + 6] + (char)d[p + 7];
                if (len > d.Length - p - 12) {
                    error = "damaged PNG file (chunk)";
                    return null;
                }
                int q = p + 8;
                int n = (int)len;
                if (code == "IHDR" && n >= 13) {
                    w = (int)U32(d, q);
                    h = (int)U32(d, q + 4);
                    depth = d[q + 8];
                    type = d[q + 9];
                    interlace = d[q + 12];
                    header = true;
                } else if (code == "PLTE") {
                    palCount = Math.Min(256, n / 3);
                    for (int i = 0; i < palCount; i++) {
                        palette[i] = unchecked((int)0xFF000000) | (d[q + i * 3] << 16) | (d[q + i * 3 + 1] << 8) | d[q + i * 3 + 2];
                    }
                } else if (code == "tRNS") {
                    if (type == 3) {
                        alphaOf = new int[256];
                        for (int i = 0; i < 256; i++) {
                            alphaOf[i] = i < n ? d[q + i] : 255;
                        }
                    } else if (type == 0 && n >= 2) {
                        keyA = (d[q] << 8) | d[q + 1];
                    } else if (type == 2 && n >= 6) {
                        keyR = (d[q] << 8) | d[q + 1];
                        keyG = (d[q + 2] << 8) | d[q + 3];
                        keyB = (d[q + 4] << 8) | d[q + 5];
                    }
                } else if (code == "IDAT") {
                    idat.Write(d, q, n);
                } else if (code == "IEND") {
                    break;
                }
                p += 12 + n;
            }
            int channels = type == 0 ? 1 : type == 2 ? 3 : type == 3 ? 1 : type == 4 ? 2 : type == 6 ? 4 : 0;
            bool depthOk = depth == 1 || depth == 2 || depth == 4 || depth == 8 || depth == 16;
            if (!header || w < 1 || h < 1 || channels == 0 || !depthOk || interlace > 1 || (long)w * h > ImageFile.MaxPixels) {
                error = "unsupported or damaged PNG file (header)";
                return null;
            }
            if ((type == 2 || type == 4 || type == 6) && depth < 8 || (type == 3 && depth > 8)) {
                error = "unsupported or damaged PNG file (colour type and depth)";
                return null;
            }
            byte[] raw;
            try {
                idat.Position = 0;
                using (ZLibStream z = new ZLibStream(idat, CompressionMode.Decompress)) {
                    // no more than a picture of this size can need: a small file cannot blow up the memory
                    long most = (long)w * h * 8 + (long)h * 16 + 64;
                    MemoryStream o = new MemoryStream();
                    byte[] part = new byte[65536];
                    int got;
                    while (o.Length < most && (got = z.Read(part, 0, part.Length)) > 0) {
                        o.Write(part, 0, got);
                    }
                    raw = o.ToArray();
                }
            } catch (Exception) {
                error = "damaged PNG file (compressed data)";
                return null;
            }
            ImageData r = new ImageData();
            r.W = w;
            r.H = h;
            r.Argb = new int[w * h];
            int bpp = channels * depth;
            int pos = 0;
            int[][] passes = interlace == 1
                ? new int[][] { new int[] { 0, 0, 8, 8 }, new int[] { 4, 0, 8, 8 }, new int[] { 0, 4, 4, 8 }, new int[] { 2, 0, 4, 4 }, new int[] { 0, 2, 2, 4 }, new int[] { 1, 0, 2, 2 }, new int[] { 0, 1, 1, 2 } }
                : new int[][] { new int[] { 0, 0, 1, 1 } };
            for (int k = 0; k < passes.Length; k++) {
                int xs = passes[k][0];
                int ys = passes[k][1];
                int dx = passes[k][2];
                int dy = passes[k][3];
                int pw = w > xs ? (w - xs + dx - 1) / dx : 0;
                int ph = h > ys ? (h - ys + dy - 1) / dy : 0;
                if (pw == 0 || ph == 0) {
                    continue;
                }
                int stride = (pw * bpp + 7) / 8;
                if (pos + (long)(stride + 1) * ph > raw.Length) {
                    error = "damaged PNG file (too little data)";
                    return null;
                }
                byte[] rows = Unfilter(raw, ref pos, stride, ph, Math.Max(1, bpp / 8));
                if (rows == null) {
                    error = "damaged PNG file (filter)";
                    return null;
                }
                for (int y = 0; y < ph; y++) {
                    for (int x = 0; x < pw; x++) {
                        r.Argb[(ys + y * dy) * w + xs + x * dx] = Pixel(rows, y * stride, x, type, depth, palette, palCount, alphaOf, keyA, keyR, keyG, keyB);
                    }
                }
            }
            return r;
        }

        /// <summary>Undoes the row filters of ph rows after pos; returns the rows without the filter bytes (null: bad filter).</summary>
        static byte[] Unfilter(byte[] raw, ref int pos, int stride, int ph, int bytesPerPixel) {
            byte[] o = new byte[stride * ph];
            for (int y = 0; y < ph; y++) {
                int f = raw[pos++];
                int row = y * stride;
                for (int i = 0; i < stride; i++) {
                    int a = i >= bytesPerPixel ? o[row + i - bytesPerPixel] : 0;
                    int b = y > 0 ? o[row - stride + i] : 0;
                    int c = (y > 0 && i >= bytesPerPixel) ? o[row - stride + i - bytesPerPixel] : 0;
                    int x = raw[pos + i];
                    int v;
                    if (f == 0) {
                        v = x;
                    } else if (f == 1) {
                        v = x + a;
                    } else if (f == 2) {
                        v = x + b;
                    } else if (f == 3) {
                        v = x + ((a + b) >> 1);
                    } else if (f == 4) {
                        int pa = Math.Abs(b - c);
                        int pb = Math.Abs(a - c);
                        int pc = Math.Abs(a + b - 2 * c);
                        v = x + (pa <= pb && pa <= pc ? a : (pb <= pc ? b : c));
                    } else {
                        return null;
                    }
                    o[row + i] = (byte)v;
                }
                pos += stride;
            }
            return o;
        }

        /// <summary>One sample of the given bit depth from a row (16 bit samples give their high byte scaled to 0..255 by the caller).</summary>
        static int Sample(byte[] row, int rowStart, int index, int depth) {
            if (depth == 8) {
                return row[rowStart + index];
            }
            if (depth == 16) {
                return (row[rowStart + index * 2] << 8) | row[rowStart + index * 2 + 1];
            }
            int bit = index * depth;
            return (row[rowStart + bit / 8] >> (8 - depth - bit % 8)) & ((1 << depth) - 1);
        }

        /// <summary>Scales a sample of any depth to 0..255.</summary>
        static int To8(int v, int depth) {
            if (depth == 8) {
                return v;
            }
            if (depth == 16) {
                return v >> 8;
            }
            return v * 255 / ((1 << depth) - 1);
        }

        /// <summary>The 0xAARRGGBB colour of pixel x of a row.</summary>
        static int Pixel(byte[] rows, int rs, int x, int type, int depth, int[] palette, int palCount, int[] alphaOf, int keyA, int keyR, int keyG, int keyB) {
            if (type == 3) {
                int i = Sample(rows, rs, x, depth);
                int c = i < palCount ? palette[i] : unchecked((int)0xFF000000);
                int al = alphaOf != null ? alphaOf[i] : 255;
                return (c & 0xFFFFFF) | (al << 24);
            }
            if (type == 0 || type == 4) {
                int ch = type == 0 ? 1 : 2;
                int g = Sample(rows, rs, x * ch, depth);
                int g8 = To8(g, depth);
                int a = 255;
                if (type == 4) {
                    a = To8(Sample(rows, rs, x * ch + 1, depth), depth);
                } else if (keyA >= 0 && g == keyA) {
                    a = 0;
                }
                return (a << 24) | (g8 << 16) | (g8 << 8) | g8;
            }
            int ch2 = type == 2 ? 3 : 4;
            int r = Sample(rows, rs, x * ch2, depth);
            int gg = Sample(rows, rs, x * ch2 + 1, depth);
            int b = Sample(rows, rs, x * ch2 + 2, depth);
            int al2 = 255;
            if (type == 6) {
                al2 = To8(Sample(rows, rs, x * ch2 + 3, depth), depth);
            } else if (keyR >= 0 && r == keyR && gg == keyG && b == keyB) {
                al2 = 0;
            }
            return (al2 << 24) | (To8(r, depth) << 16) | (To8(gg, depth) << 8) | To8(b, depth);
        }

        /// <summary>The CRC-32 of PNG (ISO 3309).</summary>
        static uint Crc32(byte[] d) {
            uint c = 0xFFFFFFFFu;
            for (int i = 0; i < d.Length; i++) {
                c ^= d[i];
                for (int k = 0; k < 8; k++) {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }
            }
            return ~c;
        }

        /// <summary>Writes a 32 bit number big endian.</summary>
        static void Put32(Stream o, uint v) {
            o.WriteByte((byte)(v >> 24));
            o.WriteByte((byte)(v >> 16));
            o.WriteByte((byte)(v >> 8));
            o.WriteByte((byte)v);
        }

        /// <summary>Writes one chunk with its CRC.</summary>
        static void Chunk(Stream o, string code, byte[] data) {
            byte[] body = new byte[4 + data.Length];
            for (int i = 0; i < 4; i++) {
                body[i] = (byte)code[i];
            }
            Array.Copy(data, 0, body, 4, data.Length);
            Put32(o, (uint)data.Length);
            o.Write(body, 0, body.Length);
            Put32(o, Crc32(body));
        }

        /// <summary>Encodes a picture as an 8 bit RGBA PNG file.</summary>
        public static byte[] Write(ImageData r) {
            MemoryStream o = new MemoryStream();
            o.Write(Signature, 0, 8);
            MemoryStream ih = new MemoryStream();
            Put32(ih, (uint)r.W);
            Put32(ih, (uint)r.H);
            ih.WriteByte(8);
            ih.WriteByte(6);
            ih.WriteByte(0);
            ih.WriteByte(0);
            ih.WriteByte(0);
            Chunk(o, "IHDR", ih.ToArray());
            int stride = r.W * 4;
            byte[] raw = new byte[(stride + 1) * r.H];
            for (int y = 0; y < r.H; y++) {
                int row = y * (stride + 1);
                raw[row] = 1;                                       // filter 1: Sub
                for (int x = 0; x < r.W; x++) {
                    int c = r.Argb[y * r.W + x];
                    raw[row + 1 + x * 4] = (byte)(c >> 16);
                    raw[row + 2 + x * 4] = (byte)(c >> 8);
                    raw[row + 3 + x * 4] = (byte)c;
                    raw[row + 4 + x * 4] = (byte)(c >> 24);
                }
                for (int i = stride - 1; i >= 4; i--) {
                    raw[row + 1 + i] = (byte)(raw[row + 1 + i] - raw[row + 1 + i - 4]);
                }
            }
            MemoryStream z = new MemoryStream();
            using (ZLibStream zs = new ZLibStream(z, CompressionLevel.Optimal, true)) {
                zs.Write(raw, 0, raw.Length);
            }
            Chunk(o, "IDAT", z.ToArray());
            Chunk(o, "IEND", new byte[0]);
            return o.ToArray();
        }
    }

    /// <summary>The BMP codec.</summary>
    static class BmpCodec {
        /// <summary>True when the bytes start like a BMP file.</summary>
        public static bool Is(byte[] d) {
            return d.Length >= 26 && d[0] == (byte)'B' && d[1] == (byte)'M';
        }

        /// <summary>A little endian 32 bit number.</summary>
        static int I32(byte[] d, int p) {
            return d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24);
        }

        /// <summary>Decodes a BMP file; null and a message when it is damaged or of a kind not supported.</summary>
        public static ImageData Read(byte[] d, out string error) {
            error = null;
            if (!Is(d)) {
                error = "not a BMP file";
                return null;
            }
            int dataAt = I32(d, 10);
            int hs = I32(d, 14);
            if (hs < 40 || hs > d.Length - 14) {
                error = "unsupported BMP header";
                return null;
            }
            int w = I32(d, 18);
            int h = I32(d, 22);
            int bits = d[28] | (d[29] << 8);
            int comp = I32(d, 30);
            int colours = I32(d, 46);
            bool top = h < 0;
            h = h == int.MinValue ? 0 : Math.Abs(h);
            if (w < 1 || h < 1 || w > ImageFile.MaxPixels || (long)w * h > ImageFile.MaxPixels || (comp != 0 && !(comp == 3 && bits == 32))) {
                error = "unsupported BMP file (size or compression)";
                return null;
            }
            if (bits != 1 && bits != 4 && bits != 8 && bits != 24 && bits != 32) {
                error = "unsupported BMP file (" + bits + " bits)";
                return null;
            }
            int[] pal = new int[256];
            if (bits <= 8) {
                int n = colours == 0 ? (1 << bits) : Math.Min(colours, 256);
                int at = 14 + hs;
                for (int i = 0; i < n && at + i * 4 + 3 < d.Length; i++) {
                    pal[i] = unchecked((int)0xFF000000) | (d[at + i * 4 + 2] << 16) | (d[at + i * 4 + 1] << 8) | d[at + i * 4];
                }
            }
            int stride = ((w * bits + 31) / 32) * 4;
            if (dataAt < 0 || (long)dataAt + (long)stride * h > d.Length) {
                error = "damaged BMP file (too little data)";
                return null;
            }
            ImageData r = new ImageData();
            r.W = w;
            r.H = h;
            r.Argb = new int[w * h];
            bool anyAlpha = false;
            for (int y = 0; y < h; y++) {
                int row = dataAt + (top ? y : h - 1 - y) * stride;
                for (int x = 0; x < w; x++) {
                    int c;
                    if (bits == 24) {
                        c = unchecked((int)0xFF000000) | (d[row + x * 3 + 2] << 16) | (d[row + x * 3 + 1] << 8) | d[row + x * 3];
                    } else if (bits == 32) {
                        int a = d[row + x * 4 + 3];
                        anyAlpha |= a != 0;
                        c = (a << 24) | (d[row + x * 4 + 2] << 16) | (d[row + x * 4 + 1] << 8) | d[row + x * 4];
                    } else {
                        int bit = x * bits;
                        int i = (d[row + bit / 8] >> (8 - bits - bit % 8)) & ((1 << bits) - 1);
                        c = pal[i];
                    }
                    r.Argb[y * w + x] = c;
                }
            }
            if (bits == 32 && !anyAlpha) {
                for (int i = 0; i < r.Argb.Length; i++) {
                    r.Argb[i] |= unchecked((int)0xFF000000);
                }
            }
            return r;
        }

        /// <summary>Encodes a picture as a 32 bit BMP file (bottom-up rows, with alpha).</summary>
        public static byte[] Write(ImageData r) {
            int size = 54 + r.W * r.H * 4;
            byte[] o = new byte[size];
            o[0] = (byte)'B';
            o[1] = (byte)'M';
            Put(o, 2, size);
            Put(o, 10, 54);
            Put(o, 14, 40);
            Put(o, 18, r.W);
            Put(o, 22, r.H);
            o[26] = 1;
            o[28] = 32;
            Put(o, 34, r.W * r.H * 4);
            Put(o, 38, 2835);
            Put(o, 42, 2835);
            for (int y = 0; y < r.H; y++) {
                for (int x = 0; x < r.W; x++) {
                    int c = r.Argb[(r.H - 1 - y) * r.W + x];
                    int at = 54 + (y * r.W + x) * 4;
                    o[at] = (byte)c;
                    o[at + 1] = (byte)(c >> 8);
                    o[at + 2] = (byte)(c >> 16);
                    o[at + 3] = (byte)(c >> 24);
                }
            }
            return o;
        }

        /// <summary>Writes a little endian 32 bit number.</summary>
        static void Put(byte[] o, int p, int v) {
            o[p] = (byte)v;
            o[p + 1] = (byte)(v >> 8);
            o[p + 2] = (byte)(v >> 16);
            o[p + 3] = (byte)(v >> 24);
        }
    }

    /// <summary>The GIF codec.</summary>
    static class GifCodec {
        /// <summary>True when the bytes start like a GIF file.</summary>
        public static bool Is(byte[] d) {
            return d.Length >= 13 && d[0] == (byte)'G' && d[1] == (byte)'I' && d[2] == (byte)'F';
        }

        /// <summary>Decodes the first image of a GIF file onto its logical screen; null and a message when it is damaged.</summary>
        public static ImageData Read(byte[] d, out string error) {
            error = null;
            if (!Is(d)) {
                error = "not a GIF file";
                return null;
            }
            int sw = d[6] | (d[7] << 8);
            int sh = d[8] | (d[9] << 8);
            int flags = d[10];
            int p = 13;
            int[] global = null;
            if ((flags & 0x80) != 0) {
                int n = 2 << (flags & 7);
                global = Palette(d, ref p, n);
            }
            int transparent = -1;
            if (sw < 1 || sh < 1 || (long)sw * sh > ImageFile.MaxPixels) {
                error = "unsupported GIF file (size)";
                return null;
            }
            while (p < d.Length) {
                int b = d[p++];
                if (b == 0x21) {
                    if (p >= d.Length) {
                        break;
                    }
                    int label = d[p++];
                    if (label == 0xF9 && p + 5 < d.Length && d[p] == 4) {
                        if ((d[p + 1] & 1) != 0) {
                            transparent = d[p + 4];
                        }
                    }
                    while (p < d.Length && d[p] != 0) {
                        p += d[p] + 1;
                    }
                    p++;
                } else if (b == 0x2C) {
                    if (p + 9 > d.Length) {
                        break;
                    }
                    int ix = d[p] | (d[p + 1] << 8);
                    int iy = d[p + 2] | (d[p + 3] << 8);
                    int iw = d[p + 4] | (d[p + 5] << 8);
                    int ih = d[p + 6] | (d[p + 7] << 8);
                    int f = d[p + 8];
                    p += 9;
                    int[] pal = global;
                    if ((f & 0x80) != 0) {
                        pal = Palette(d, ref p, 2 << (f & 7));
                    }
                    if (pal == null || p >= d.Length) {
                        error = "damaged GIF file (palette)";
                        return null;
                    }
                    int minCode = d[p++];
                    MemoryStream data = new MemoryStream();
                    while (p < d.Length && d[p] != 0) {
                        int n = d[p];
                        if (p + 1 + n > d.Length) {
                            error = "damaged GIF file (data)";
                            return null;
                        }
                        data.Write(d, p + 1, n);
                        p += n + 1;
                    }
                    if (iw < 1 || ih < 1 || (long)iw * ih > ImageFile.MaxPixels) {
                        error = "unsupported GIF file (image size)";
                        return null;
                    }
                    byte[] idx = LzwCodec.Decode(data.ToArray(), minCode, iw * ih);
                    if (idx == null) {
                        error = "damaged GIF file (LZW data)";
                        return null;
                    }
                    ImageData r = new ImageData();
                    r.W = sw;
                    r.H = sh;
                    r.Argb = new int[sw * sh];
                    bool interlaced = (f & 0x40) != 0;
                    int[] order = RowOrder(ih, interlaced);
                    for (int y = 0; y < ih; y++) {
                        int ty = iy + order[y];
                        if (ty >= sh) {
                            continue;
                        }
                        for (int x = 0; x < iw; x++) {
                            int tx = ix + x;
                            int i = idx[y * iw + x];
                            if (tx < sw && i != transparent) {
                                r.Argb[ty * sw + tx] = i < pal.Length ? pal[i] : unchecked((int)0xFF000000);
                            }
                        }
                    }
                    return r;
                } else if (b == 0x3B) {
                    break;
                } else {
                    break;
                }
            }
            error = "GIF file without an image";
            return null;
        }

        /// <summary>Reads n palette entries (3 bytes each) as 0xFFRRGGBB.</summary>
        static int[] Palette(byte[] d, ref int p, int n) {
            int[] pal = new int[Math.Max(n, 256)];
            for (int i = 0; i < n && p + 2 < d.Length; i++) {
                pal[i] = unchecked((int)0xFF000000) | (d[p] << 16) | (d[p + 1] << 8) | d[p + 2];
                p += 3;
            }
            return pal;
        }

        /// <summary>The output row of each stored row (interlaced files store rows in four passes).</summary>
        static int[] RowOrder(int h, bool interlaced) {
            int[] o = new int[h];
            if (!interlaced) {
                for (int i = 0; i < h; i++) {
                    o[i] = i;
                }
                return o;
            }
            int k = 0;
            int[] start = { 0, 4, 2, 1 };
            int[] step = { 8, 8, 4, 2 };
            for (int pass = 0; pass < 4; pass++) {
                for (int y = start[pass]; y < h; y += step[pass]) {
                    o[k++] = y;
                }
            }
            return o;
        }

        /// <summary>Encodes a picture as a GIF file of the 256 xterm colours; index is the xterm index per pixel, transparent is the index to show through (-1: none).</summary>
        public static byte[] Write(int w, int h, byte[] index, int transparent) {
            MemoryStream o = new MemoryStream();
            byte[] head = { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' };
            o.Write(head, 0, 6);
            o.WriteByte((byte)w);
            o.WriteByte((byte)(w >> 8));
            o.WriteByte((byte)h);
            o.WriteByte((byte)(h >> 8));
            o.WriteByte(0xF7);                      // global palette of 256 entries, 8 bits of colour
            o.WriteByte(0);
            o.WriteByte(0);
            for (int i = 0; i < 256; i++) {
                int c = ColorModels.Xterm(i);
                o.WriteByte((byte)(c >> 16));
                o.WriteByte((byte)(c >> 8));
                o.WriteByte((byte)c);
            }
            if (transparent >= 0) {
                byte[] gce = { 0x21, 0xF9, 4, 1, 0, 0, (byte)transparent, 0 };
                o.Write(gce, 0, gce.Length);
            }
            o.WriteByte(0x2C);
            o.WriteByte(0);
            o.WriteByte(0);
            o.WriteByte(0);
            o.WriteByte(0);
            o.WriteByte((byte)w);
            o.WriteByte((byte)(w >> 8));
            o.WriteByte((byte)h);
            o.WriteByte((byte)(h >> 8));
            o.WriteByte(0);
            o.WriteByte(8);
            byte[] lzw = LzwCodec.Encode(index, 8);
            for (int i = 0; i < lzw.Length; i += 255) {
                int n = Math.Min(255, lzw.Length - i);
                o.WriteByte((byte)n);
                o.Write(lzw, i, n);
            }
            o.WriteByte(0);
            o.WriteByte(0x3B);
            return o.ToArray();
        }
    }

    /// <summary>The variable length LZW coding of GIF (codes of 3 to 12 bits, least significant bit first).</summary>
    static class LzwCodec {
        /// <summary>Decodes data into at most count bytes; null when the data is damaged.</summary>
        public static byte[] Decode(byte[] data, int minCode, int count) {
            if (minCode < 1 || minCode > 8) {
                return null;
            }
            int clear = 1 << minCode;
            int end = clear + 1;
            int[] prefix = new int[4096];
            byte[] suffix = new byte[4096];
            int[] length = new int[4096];
            for (int i = 0; i < clear; i++) {
                suffix[i] = (byte)i;
                length[i] = 1;
                prefix[i] = -1;
            }
            byte[] o = new byte[count];
            int n = 0;
            int size = minCode + 1;
            int next = end + 1;
            int old = -1;
            int bits = 0;
            int acc = 0;
            int pos = 0;
            while (n < count) {
                while (bits < size && pos < data.Length) {
                    acc |= data[pos++] << bits;
                    bits += 8;
                }
                if (bits < size) {
                    break;
                }
                int code = acc & ((1 << size) - 1);
                acc >>= size;
                bits -= size;
                if (code == clear) {
                    size = minCode + 1;
                    next = end + 1;
                    old = -1;
                    continue;
                }
                if (code == end) {
                    break;
                }
                int cur = code;
                if (code >= next) {
                    if (code > next || old < 0) {
                        return null;
                    }
                    cur = old;                           // the KwKwK case: old string plus its first byte
                }
                int len = length[cur] + (code >= next ? 1 : 0);
                int first = 0;
                int t = cur;
                int at = n + length[cur] - 1;
                while (t >= 0) {
                    if (at < count) {
                        o[at] = suffix[t];
                    }
                    first = suffix[t];
                    t = prefix[t];
                    at--;
                }
                if (code >= next && n + len - 1 < count) {
                    o[n + len - 1] = (byte)first;
                }
                if (old >= 0 && next < 4096) {
                    prefix[next] = old;
                    suffix[next] = (byte)first;
                    length[next] = length[old] + 1;
                    next++;
                    if (next == (1 << size) && size < 12) {
                        size++;
                    }
                }
                n += len;
                old = code;
            }
            return n >= count ? o : null;
        }

        /// <summary>Encodes bytes of minCode bit symbols.</summary>
        public static byte[] Encode(byte[] input, int minCode) {
            int clear = 1 << minCode;
            int end = clear + 1;
            MemoryStream o = new MemoryStream();
            int acc = 0;
            int bits = 0;
            int size = minCode + 1;
            int next = end + 1;
            Dictionary<int, int> dict = new Dictionary<int, int>();
            Emit(o, ref acc, ref bits, clear, size);
            int cur = -1;
            for (int i = 0; i < input.Length; i++) {
                int b = input[i];
                if (cur < 0) {
                    cur = b;
                    continue;
                }
                int key = (cur << 8) | b;
                int found;
                if (dict.TryGetValue(key, out found)) {
                    cur = found;
                    continue;
                }
                Emit(o, ref acc, ref bits, cur, size);
                if (next < 4096) {
                    dict[key] = next++;
                    if (next - 1 == (1 << size) && size < 12) {
                        size++;
                    }
                } else {
                    Emit(o, ref acc, ref bits, clear, size);
                    dict.Clear();
                    size = minCode + 1;
                    next = end + 1;
                }
                cur = b;
            }
            if (cur >= 0) {
                Emit(o, ref acc, ref bits, cur, size);
            }
            Emit(o, ref acc, ref bits, end, size);
            if (bits > 0) {
                o.WriteByte((byte)acc);
            }
            return o.ToArray();
        }

        /// <summary>Appends a code of size bits to the bit buffer.</summary>
        static void Emit(Stream o, ref int acc, ref int bits, int code, int size) {
            acc |= code << bits;
            bits += size;
            while (bits >= 8) {
                o.WriteByte((byte)acc);
                acc >>= 8;
                bits -= 8;
            }
        }
    }
}
