// Reading the pictures of art's ```njart blocks: a .njart file as Z85 text (RFC 32). Only what a viewer needs: the head,
// the alt text and the first layer's bitmap (art's docs/njart.md). A broken or too large file gives no picture.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace NjTui {

    /// <summary>The flat picture of a .njart file: xterm colour indices and coverage.</summary>
    sealed class NjArtPicture {
        public int W, H;
        public byte[] Index;            // per pixel, row by row: a colour of the xterm 256-colour palette
        public byte[] Cover;            // 0 transparent .. 255 opaque
        public string Alt = "";

        const string Chars = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.-:+=^!/*?&<>()[]{}@%$#";
        const int MaxSide = 4096, MaxPixels = 4194304, MaxText = 1 << 23, MaxBody = 32 << 20;

        /// <summary>The picture of the lines of a njart block; null when they are not one.</summary>
        public static NjArtPicture Decode(string text) {
            try {
                byte[] file = Z85(text);
                return file == null ? null : Read(file);
            } catch (Exception) {
                return null;            // damaged data: the block shows as code
            }
        }

        /// <summary>The bytes of Z85 text (blanks and line ends skipped), padding included.</summary>
        static byte[] Z85(string text) {
            if (text.Length > MaxText) {
                return null;
            }
            List<byte> r = new List<byte>(text.Length * 4 / 5 + 4);
            ulong v = 0;
            int n = 0;
            for (int i = 0; i < text.Length; i++) {
                if (char.IsWhiteSpace(text[i])) {
                    continue;
                }
                int d = Chars.IndexOf(text[i]);
                if (d < 0) {
                    return null;
                }
                v = v * 85 + (ulong)d;
                if (++n == 5) {
                    for (int k = 24; k >= 0; k -= 8) {
                        r.Add((byte)(v >> k));
                    }
                    v = 0;
                    n = 0;
                }
            }
            return n == 0 ? r.ToArray() : null;
        }

        /// <summary>"NJA" 1, length, head section, Brotli body, CRC-32.</summary>
        internal static NjArtPicture Read(byte[] f) {
            if (f.Length < 13 || f[0] != 'N' || f[1] != 'J' || f[2] != 'A' || f[3] != 1) {
                return null;
            }
            long length = Big(f, 4);
            if (length < 13 || length > f.Length || Crc(f, (int)length - 4) != (uint)Big(f, (int)length - 4)) {
                return null;
            }
            int at = 8, end = (int)length - 4;
            int head = Varint(f, ref at, end);
            if (head < 0 || head > end - at) {
                return null;
            }
            NjArtPicture p = new NjArtPicture();
            int headEnd = at + head;
            string code;
            int from, len;
            while (Chunk(f, ref at, headEnd, out code, out from, out len)) {
                if (code == "HEAD") {
                    int k = from;
                    int kind = Varint(f, ref k, from + len);
                    p.W = Varint(f, ref k, from + len);
                    p.H = Varint(f, ref k, from + len);
                    if (kind != 0) {
                        return null;
                    }
                } else if (code == "META") {
                    string[] lines = Encoding.UTF8.GetString(f, from, len).Split('\n');
                    for (int i = 0; i < lines.Length; i++) {
                        if (lines[i].StartsWith("alt=", StringComparison.Ordinal)) {
                            p.Alt = lines[i].Substring(4).Trim();
                        }
                    }
                }
            }
            if (p.W < 1 || p.H < 1 || p.W > MaxSide || p.H > MaxSide || (long)p.W * p.H > MaxPixels) {
                return null;
            }
            byte[] body = Unpack(f, headEnd, end - headEnd);
            if (body == null) {
                return null;
            }
            at = 0;
            while (Chunk(body, ref at, body.Length, out code, out from, out len)) {
                if (code == "PIXL") {
                    return p.Bitmap(body, from, from + len) ? p : null;
                }
            }
            return null;
        }

        /// <summary>The packed bitmap: flags, box, colour table, mask, coverage, pixels.</summary>
        bool Bitmap(byte[] b, int at, int end) {
            Index = new byte[W * H];
            Cover = new byte[W * H];
            if (at >= end) {
                return false;
            }
            int mode = b[at++];
            int x = Varint(b, ref at, end), y = Varint(b, ref at, end), w = Varint(b, ref at, end), h = Varint(b, ref at, end);
            if (mode > 2 || x < 0 || y < 0 || w < 0 || h < 0 || x + w > W || y + h > H) {
                return false;
            }
            if (w == 0 && h == 0) {
                return at == end;
            }
            if (w == 0 || h == 0 || at >= end) {
                return false;
            }
            int colors = b[at++] + 1;
            if (colors > end - at) {
                return false;
            }
            int table = at;
            at += colors;
            int count = w * h;
            byte[] cover = new byte[count];
            int covered = count;
            if (mode == 0) {
                Array.Fill(cover, (byte)255);
            } else {
                if ((count + 7) / 8 > end - at) {
                    return false;
                }
                covered = 0;
                for (int i = 0; i < count; i++) {
                    if ((b[at + i / 8] & (0x80 >> (i % 8))) != 0) {
                        cover[i] = 255;
                        covered++;
                    }
                }
                at += (count + 7) / 8;
                if (mode == 2) {
                    if (covered > end - at) {
                        return false;
                    }
                    for (int i = 0; i < count; i++) {
                        if (cover[i] != 0) {
                            cover[i] = b[at++];
                        }
                    }
                }
            }
            if ((colors > 1 ? covered : 0) != end - at) {
                return false;
            }
            for (int i = 0; i < count; i++) {
                if (cover[i] == 0) {
                    continue;
                }
                int c = colors > 1 ? b[at++] : 0;
                if (c >= colors) {
                    return false;
                }
                int k = (y + i / w) * W + x + i % w;
                Index[k] = b[table + c];
                Cover[k] = cover[i];
            }
            return true;
        }

        /// <summary>The next chunk (4 letters, length, payload) before end; false when there is none.</summary>
        static bool Chunk(byte[] b, ref int at, int end, out string code, out int from, out int len) {
            code = "";
            from = 0;
            len = 0;
            if (end - at < 5) {
                return false;
            }
            code = Encoding.ASCII.GetString(b, at, 4);
            int k = at + 4;
            int n = Varint(b, ref k, end);
            if (n < 0 || n > end - k) {
                return false;
            }
            from = k;
            len = n;
            at = k + n;
            return true;
        }

        /// <summary>Unsigned LEB128 of at most 4 bytes; -1 when it is cut or longer.</summary>
        static int Varint(byte[] b, ref int at, int end) {
            int v = 0;
            for (int s = 0; s < 28 && at < end; s += 7) {
                byte c = b[at++];
                v |= (c & 127) << s;
                if (c < 128) {
                    return v;
                }
            }
            return -1;
        }

        /// <summary>The Brotli stream, at most MaxBody bytes.</summary>
        static byte[] Unpack(byte[] f, int from, int len) {
            using (BrotliStream z = new BrotliStream(new MemoryStream(f, from, len), CompressionMode.Decompress)) {
                MemoryStream r = new MemoryStream();
                byte[] part = new byte[65536];
                int n;
                while ((n = z.Read(part, 0, part.Length)) > 0) {
                    if (r.Length + n > MaxBody) {
                        return null;
                    }
                    r.Write(part, 0, n);
                }
                return r.ToArray();
            }
        }

        /// <summary>A big-endian 32-bit number.</summary>
        static long Big(byte[] b, int at) {
            return ((long)b[at] << 24) | ((long)b[at + 1] << 16) | ((long)b[at + 2] << 8) | b[at + 3];
        }

        /// <summary>CRC-32 (IEEE, as in zip and PNG) of the first n bytes.</summary>
        static uint Crc(byte[] b, int n) {
            uint c = 0xFFFFFFFF;
            for (int i = 0; i < n; i++) {
                c ^= b[i];
                for (int k = 0; k < 8; k++) {
                    c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                }
            }
            return ~c;
        }
    }
}
