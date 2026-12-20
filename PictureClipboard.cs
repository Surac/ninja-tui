// A clipboard for pictures (art's copy and paste of a selection, between its own windows and between programs of the
// family): the pixels stay in the program (exact, with transparency) and the system clipboard gets a text form
// "nj-tui-picture:WxH:base64", the pixels as deflated ARGB bytes, so another nj-tui program can paste it; the text
// form is dropped for pictures above MaxTextPixels (the clipboard of a terminal is small).
using System;
using System.IO;
using System.IO.Compression;

namespace NjTui {

    /// <summary>Copies and pastes pictures of 0xAARRGGBB pixels.</summary>
    public static class PictureClipboard {
        /// <summary>The prefix of the text form.</summary>
        public const string Prefix = "nj-tui-picture:";
        /// <summary>Pictures with more pixels than this go to the program's own clipboard only.</summary>
        public static int MaxTextPixels = 40000;
        static int _w, _h;
        static int[] _argb;
        static string _text = "";

        /// <summary>Puts a picture on the clipboard (the pixels are copied).</summary>
        public static void Set(int width, int height, int[] argb) {
            if (width <= 0 || height <= 0 || argb == null || argb.Length < width * height) {
                return;
            }
            _w = width;
            _h = height;
            _argb = new int[width * height];
            Array.Copy(argb, _argb, _argb.Length);
            _text = "";
            if (_argb.Length <= MaxTextPixels) {
                byte[] raw = new byte[_argb.Length * 4];
                Buffer.BlockCopy(_argb, 0, raw, 0, raw.Length);
                MemoryStream ms = new MemoryStream();
                using (DeflateStream z = new DeflateStream(ms, CompressionLevel.Fastest, true)) {
                    z.Write(raw, 0, raw.Length);
                }
                _text = Prefix + width + "x" + height + ":" + Convert.ToBase64String(ms.ToArray());
                EditorWindow.SetClipboard(_text);
            }
        }

        /// <summary>True when a picture can be pasted (the program's own, or one in the text of the system clipboard).</summary>
        public static bool HasPicture() {
            int w, h;
            int[] p;
            return TryGet(out w, out h, out p);
        }

        /// <summary>The picture on the clipboard: the program's own while the text clipboard still holds its text form (or no picture text), else the one written there by another program; false when there is none.</summary>
        public static bool TryGet(out int width, out int height, out int[] argb) {
            width = 0;
            height = 0;
            argb = null;
            string t = EditorWindow.ClipboardText();
            if (_argb != null && (t == _text || !t.StartsWith(Prefix, StringComparison.Ordinal))) {
                width = _w;
                height = _h;
                argb = (int[])_argb.Clone();
                return true;
            }
            if (!t.StartsWith(Prefix, StringComparison.Ordinal)) {
                return false;
            }
            try {
                int c1 = t.IndexOf(':', Prefix.Length);
                string dim = t.Substring(Prefix.Length, c1 - Prefix.Length);
                int x = dim.IndexOf('x');
                int w = int.Parse(dim.Substring(0, x)), h = int.Parse(dim.Substring(x + 1));
                if (w <= 0 || h <= 0 || (long)w * h > 4000000) {
                    return false;
                }
                byte[] z = Convert.FromBase64String(t.Substring(c1 + 1).Trim());
                byte[] raw = new byte[w * h * 4];
                using (DeflateStream d = new DeflateStream(new MemoryStream(z), CompressionMode.Decompress)) {
                    int got = 0;
                    while (got < raw.Length) {
                        int n = d.Read(raw, got, raw.Length - got);
                        if (n <= 0) {
                            return false;
                        }
                        got += n;
                    }
                }
                int[] px = new int[w * h];
                Buffer.BlockCopy(raw, 0, px, 0, raw.Length);
                width = w;
                height = h;
                argb = px;
                return true;
            } catch (Exception) {
                return false;                   // a text that only looks like a picture
            }
        }
    }
}
