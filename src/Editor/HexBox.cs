// The hex editor as a control: a file's (or a text's) bytes as offset, value and character columns. The values are
// units of 1, 2, 4 or 8 bytes in either byte order, written in hex, decimal, octal or binary; rows hold 4 to 64 bytes
// (or as many as fit), with a wider gap every 8 bytes; offsets in hex or decimal; the character column in ASCII,
// Latin-1, code page 437 or EBCDIC; bytes colored by kind (zero, printable, blank, control, high). Typing overwrites
// (hex digits in the value column, characters in the character column), Ins inserts a zero byte, Del removes the byte,
// Tab changes the column, Ctrl+G goes to an offset, Ctrl+F finds bytes or "text" (F3 again), Ctrl+Z/Ctrl+Y undo and
// redo, Shift+keys and dragging select, Ctrl+A selects all, Ctrl+C copies the bytes as hex (in the character column as
// text). OptionsMenu gives all display switches and the copy formats. HexWindow (HexWindow.cs) is a window around it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One change of the hex editor (for undo and redo).</summary>
    public struct HexEdit {
        /// <summary>0 set, 1 insert, 2 delete, 3 delete a range (Bytes)</summary>
        public int Kind;
        /// <summary>Byte offset of the edit.</summary>
        public int Pos;
        /// <summary>The byte before the edit.</summary>
        public byte Old;
        /// <summary>The byte after the edit.</summary>
        public byte New;
        /// <summary>Kind 3 (a selection deleted at once): the bytes that were there.</summary>
        public byte[] Bytes;
    }

    /// <summary>The hex editor: bytes as offset, values and characters, for a dialog or a window.</summary>
    public sealed class HexBox : Control, ISplittable {
        /// <summary>The bytes shown and edited.</summary>
        public List<byte> Data { get; set; } = new List<byte>();
        /// <summary>The file the bytes came from (null: none).</summary>
        public string FileName { get; set; }
        /// <summary>The bytes changed since loading or saving.</summary>
        public bool Modified {
            get { return _modified[0]; }
            set { _modified[0] = value; }
        }
        bool[] _modified = new bool[1];       // shared by the views of the bytes
        /// <summary>The bytes can be looked at and copied, not changed (every view of them).</summary>
        public bool ReadOnly {
            get { return _readOnly[0]; }
            set { _readOnly[0] = value; }
        }
        bool[] _readOnly = new bool[1];       // shared by the views of the bytes
        /// <summary>Encoding of the text the bytes stand for (a TextEncoding name): "text" searches and the way back to an edit window use it.</summary>
        public string SourceEncoding { get; set; } = "utf-8";
        /// <summary>Cursor byte</summary>
        public int Pos { get; set; }
        /// <summary>Cursor on the low nibble</summary>
        public bool Low { get; set; }
        /// <summary>Cursor in the character column</summary>
        public bool InText { get; set; }
        /// <summary>First row shown</summary>
        public int FirstRow { get; set; }
        /// <summary>The other end of the selection (Shift+keys, mouse drag), -1: none</summary>
        public int SelAnchor { get; set; } = -1;
        /// <summary>The unit new hex windows start with</summary>
        public static int DefaultUnit = 1;
        /// <summary>New hex windows show values big-endian (most significant byte first).</summary>
        public static bool DefaultBig;
        /// <summary>Bytes shown as one value: 1, 2, 4 or 8 (8, 16, 32, 64 bit)</summary>
        public int Unit { get; set; } = DefaultUnit;
        /// <summary>Values of 2+ bytes: most significant byte first</summary>
        public bool BigEndian { get; set; } = DefaultBig;
        /// <summary>Bytes per row: 0 picks 16, 8, 4, 2 or 1 by the window's width, else this many (rounded down to a multiple of Unit)</summary>
        public int RowBytes { get; set; }
        /// <summary>A wider gap after every 8 bytes of a row</summary>
        public bool GroupGap { get; set; } = true;
        /// <summary>Offsets in decimal instead of hex</summary>
        public bool DecimalOffsets { get; set; }
        /// <summary>How the value column writes a value: "hex", "dec" (unsigned), "oct" or "bin"; typing needs "hex"</summary>
        public string Format { get; set; } = "hex";
        /// <summary>Code page of the character column: "ascii", "latin1", "cp437" or "ebcdic" (IBM 037)</summary>
        public string Charset { get; set; } = "ascii";
        /// <summary>Bytes colored by kind: zero, printable, blank, other control, high (0x80 and above)</summary>
        public bool ClassColors { get; set; } = true;
        List<HexEdit> _undo = new List<HexEdit>();
        List<HexEdit> _redo = new List<HexEdit>();

        /// <summary>A hex editor at a position with a size in cells.</summary>
        public HexBox(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <inheritdoc/>
        public Control NewView() {
            HexBox second = new HexBox(0, 0, 1, 1);
            second.App = App;
            second.Host = Host;
            second._modified = _modified;
            second._readOnly = _readOnly;
            second._undo = _undo;
            second._redo = _redo;
            second.Unit = Unit;
            second.BigEndian = BigEndian;
            second.RowBytes = RowBytes;
            second.GroupGap = GroupGap;
            second.DecimalOffsets = DecimalOffsets;
            second.Format = Format;
            second.Charset = Charset;
            second.ClassColors = ClassColors;
            second.Data = Data;
            second.Pos = Pos;
            second.FirstRow = FirstRow;
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            HexBox f = (HexBox)first;
            Data = f.Data;
            FileName = f.FileName;
            SourceEncoding = f.SourceEncoding;
            Pos = Math.Max(0, Math.Min(Pos, Data.Count));
            if (SelAnchor >= Data.Count) {
                SelAnchor = -1;
            }
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect Area {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>Loads a file's bytes.</summary>
        public void Load(string path) {
            FileName = path;
            Data = new List<byte>(FileSystem.Of(path).ReadAll(path));
            Forget();
        }

        /// <summary>Shows bytes that stand for a text in an encoding (null name: no file).</summary>
        public void SetData(byte[] bytes, string fileName, string encoding) {
            FileName = fileName;
            SourceEncoding = encoding;
            Data = new List<byte>(bytes);
            Forget();
        }

        /// <summary>New bytes: the cursor goes to the start, the selection and the undo steps of the old bytes go.</summary>
        void Forget() {
            Modified = false;
            Pos = 0;
            FirstRow = 0;
            Low = false;
            SelAnchor = -1;
            _undo.Clear();
            _redo.Clear();
        }

        /// <summary>Saves the bytes into the file; false (with a message box) when that fails.</summary>
        public bool Save() {
            if (ReadOnly) {
                App.MessageBox("Error", "Cannot write " + FileName + ":\nIt is read only.", "O~K~");
                return false;
            }
            try {
                FileSystem.Of(FileName).WriteAll(FileName, Data.ToArray());
                Modified = false;
                App.OnFileSaved(FileName);
                return true;
            } catch (Exception ex) {
                App.MessageBox("Error", ex.Message, "O~K~");
                return false;
            }
        }

        /// <summary>Bytes per row: RowBytes, else 16 when the window is wide enough, then 8, 4, 2 (never less than one value).</summary>
        public int PerRow {
            get {
                if (RowBytes > 0) {
                    return Math.Max(Unit, RowBytes - RowBytes % Unit);
                }
                int w = Area.W;
                for (int per = 16; per > Unit; per /= 2) {
                    if (w >= RowWidth(per)) {
                        return per;
                    }
                }
                return Unit;
            }
        }

        /// <summary>Columns a row of per bytes takes: offset, value column, character column.</summary>
        int RowWidth(int per) {
            return OffsetWidth + 2 + HexWidth(per) + 1 + per;
        }

        /// <summary>Columns of the offset: 8 hex digits or 10 decimal ones.</summary>
        int OffsetWidth {
            get { return DecimalOffsets ? 10 : 8; }
        }

        /// <summary>Columns of one value in the value column (the widest value of the unit in the format).</summary>
        int CellWidth {
            get {
                int u = Unit == 1 ? 0 : Unit == 2 ? 1 : Unit == 4 ? 2 : 3;
                switch (Format) {
                    case "dec": return new int[] { 3, 5, 10, 20 }[u];
                    case "oct": return new int[] { 3, 6, 11, 22 }[u];
                    case "bin": return Unit * 8;
                }
                return Unit * 2;
            }
        }

        /// <summary>Column (from the value column's start) of value g of a row: a blank after each value, one more every 8 bytes.</summary>
        int ValueX(int g) {
            return g * (CellWidth + 1) + (GroupGap ? g * Unit / 8 : 0);
        }

        /// <summary>Columns of the value column for per bytes.</summary>
        int HexWidth(int per) {
            return ValueX(per / Unit);
        }

        /// <summary>
        /// Column (from the value column's start) of byte i of a row: in hex, inside a value of several bytes the
        /// bytes stand in the order of the value (little endian: the last byte first); other formats: the value's start.
        /// </summary>
        int HexCol(int i) {
            int g = i / Unit;
            if (Format != "hex") {
                return ValueX(g);
            }
            int k = i % Unit;
            int slot = BigEndian || Unit == 1 ? k : Unit - 1 - k;
            return ValueX(g) + slot * 2;
        }

        /// <summary>A value written in the view's format, CellWidth wide (right-aligned).</summary>
        string FormatValue(ulong v, int n) {
            string s;
            switch (Format) {
                case "dec": s = v.ToString(System.Globalization.CultureInfo.InvariantCulture); break;
                case "oct": s = System.Convert.ToString((long)v, 8); break;
                case "bin": s = System.Convert.ToString((long)v, 2).PadLeft(n * 8, '0'); break;
                default: s = v.ToString("X" + (n * 2)); break;
            }
            return s.PadLeft(CellWidth);
        }

        static readonly string Cp437 = "\u00B7\u263A\u263B\u2665\u2666\u2663\u2660\u2022\u25D8\u25CB\u25D9\u2642\u2640\u266A\u266B\u263C\u25BA\u25C4\u2195\u203C\u00B6\u00A7\u25AC\u21A8\u2191\u2193\u2192\u2190\u221F\u2194\u25B2\u25BC !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~\u2302\u00C7\u00FC\u00E9\u00E2\u00E4\u00E0\u00E5\u00E7\u00EA\u00EB\u00E8\u00EF\u00EE\u00EC\u00C4\u00C5\u00C9\u00E6\u00C6\u00F4\u00F6\u00F2\u00FB\u00F9\u00FF\u00D6\u00DC\u00A2\u00A3\u00A5\u20A7\u0192\u00E1\u00ED\u00F3\u00FA\u00F1\u00D1\u00AA\u00BA\u00BF\u2310\u00AC\u00BD\u00BC\u00A1\u00AB\u00BB\u2591\u2592\u2593\u2502\u2524\u2561\u2562\u2556\u2555\u2563\u2551\u2557\u255D\u255C\u255B\u2510\u2514\u2534\u252C\u251C\u2500\u253C\u255E\u255F\u255A\u2554\u2569\u2566\u2560\u2550\u256C\u2567\u2568\u2564\u2565\u2559\u2558\u2552\u2553\u256B\u256A\u2518\u250C\u2588\u2584\u258C\u2590\u2580\u03B1\u00DF\u0393\u03C0\u03A3\u03C3\u00B5\u03C4\u03A6\u0398\u03A9\u03B4\u221E\u03C6\u03B5\u2229\u2261\u00B1\u2265\u2264\u2320\u2321\u00F7\u2248\u00B0\u2219\u00B7\u221A\u207F\u00B2\u25A0\u25A0";
        static readonly string Ebcdic037 = "................................................................ .\u00E2\u00E4\u00E0\u00E1\u00E3\u00E5\u00E7\u00F1\u00A2.<(+|&\u00E9\u00EA\u00EB\u00E8\u00ED\u00EE\u00EF\u00EC\u00DF!$*);\u00AC-/\u00C2\u00C4\u00C0\u00C1\u00C3\u00C5\u00C7\u00D1\u00A6,%_>?\u00F8\u00C9\u00CA\u00CB\u00C8\u00CD\u00CE\u00CF\u00CC`:#@'=\"\u00D8abcdefghi\u00AB\u00BB\u00F0\u00FD\u00FE\u00B1\u00B0jklmnopqr\u00AA\u00BA\u00E6\u00B8\u00C6\u00A4\u00B5~stuvwxyz\u00A1\u00BF\u00D0\u00DD\u00DE\u00AE^\u00A3\u00A5\u00B7\u00A9\u00A7\u00B6\u00BC\u00BD\u00BE[]\u00AF\u00A8\u00B4\u00D7{ABCDEFGHI.\u00F4\u00F6\u00F2\u00F3\u00F5}JKLMNOPQR\u00B9\u00FB\u00FC\u00F9\u00FA\u00FF\\\u00F7STUVWXYZ\u00B2\u00D4\u00D6\u00D2\u00D3\u00D50123456789\u00B3\u00DB\u00DC\u00D9\u00DA.";

        /// <summary>The character a byte shows as in the character column ('.' where the code page has none).</summary>
        public char CharOf(byte b) {
            switch (Charset) {
                case "latin1":
                    return b >= 32 && b < 127 || b > 0xA0 ? (char)b : '.';
                case "cp437":
                    return b == 0 || b == 0xFF ? '.' : Cp437[b];
                case "ebcdic":
                    return Ebcdic037[b];
            }
            return b >= 32 && b < 127 ? (char)b : '.';
        }

        /// <summary>The color of a byte by its kind (zero, printable, blank, other control, high), or by zero / not zero.</summary>
        byte ClassAttr(byte b, Theme t) {
            if (b == 0) {
                return t.EditComment;
            }
            if (!ClassColors) {
                return t.EditNumber;
            }
            if (b == 9 || b == 10 || b == 13 || b == 32) {
                return t.EditString;
            }
            if (b < 32 || b == 127) {
                return t.EditKeyword;
            }
            return b < 127 ? t.EditNumber : t.EditDirective;
        }

        /// <summary>Sets the unit (1, 2, 4, 8 bytes) and the byte order; new windows take them over.</summary>
        public void SetUnit(int unit, bool big) {
            Unit = unit;
            BigEndian = big;
            DefaultUnit = unit;
            DefaultBig = big;
            ScrollToCursor();
        }

        /// <summary>The value of Unit bytes at p in the chosen byte order (fewer at the end of the data); n: the bytes it took.</summary>
        public ulong ValueAt(int p, out int n) {
            ulong v = 0;
            n = Math.Min(Unit, Data.Count - p);
            for (int k = 0; k < n; k++) {
                ulong b = Data[p + k];
                v |= BigEndian ? b << (8 * (n - 1 - k)) : b << (8 * k);
            }
            return v;
        }

        /// <summary>Rows of the whole file (one more for the end position).</summary>
        int Rows {
            get { return Data.Count / PerRow + 1; }
        }

        /// <summary>Vertical scroll range: the rows.</summary>
        public void VScroll(out int total, out int top, out int visible) {
            total = Rows;
            top = FirstRow;
            visible = Area.H;
        }

        /// <summary>Scrolls by a bar.</summary>
        public void SetVTop(int top) {
            FirstRow = Math.Max(0, Math.Min(Math.Max(0, Rows - Area.H), top));
        }

        /// <summary>Keeps the cursor row on the screen.</summary>
        void ScrollToCursor() {
            int row = Pos / PerRow;
            int h = Math.Max(1, Area.H);
            if (row < FirstRow) {
                FirstRow = row;
            } else if (row >= FirstRow + h) {
                FirstRow = row - h + 1;
            }
        }

        /// <summary>The first selected byte (the cursor without a selection).</summary>
        public int SelStart {
            get { return SelAnchor < 0 ? Pos : Math.Min(SelAnchor, Pos); }
        }

        /// <summary>The byte behind the selection (the cursor byte belongs to it).</summary>
        public int SelEnd {
            get { return SelAnchor < 0 ? Pos : Math.Min(Data.Count, Math.Max(SelAnchor, Pos) + 1); }
        }

        /// <summary>True while bytes are selected.</summary>
        public bool HasSelection {
            get { return SelAnchor >= 0 && Data.Count > 0; }
        }

        /// <summary>Moves the cursor; with select the selection reaches from where it started to the new place.</summary>
        void MoveSel(int p, bool select) {
            if (select && SelAnchor < 0) {
                SelAnchor = Math.Min(Pos, Math.Max(0, Data.Count - 1));
            } else if (!select) {
                SelAnchor = -1;
            }
            MoveTo(p);
            if (select && Pos >= Data.Count && Data.Count > 0) {
                Pos = Data.Count - 1;           // the selection ends on the last byte
            }
        }

        /// <summary>Moves the cursor to a byte (the start of the selection, for the first of the keys above).</summary>
        public void MoveTo(int p) {
            Pos = Math.Max(0, Math.Min(Data.Count, p));
            Low = false;
            ScrollToCursor();
        }

        /// <summary>Draws offset, values and characters; the cursor byte (or the selection) is marked in both columns.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Rect r = Area;
            int per = PerRow;
            s.Fill(r, ' ', t.EditText);
            int hexX = r.X + OffsetWidth + 2;
            int txtX = hexX + HexWidth(per) + 1;
            bool hex = Format == "hex";
            for (int y = 0; y < r.H; y++) {
                int row = FirstRow + y;
                int start = row * per;
                if (start > Data.Count) {
                    break;
                }
                s.Text(r.X, r.Y + y, DecimalOffsets ? start.ToString("D10") : start.ToString("X8"), t.EditComment);
                for (int i = 0; i < per; i++) {
                    int p = start + i;
                    if (p >= Data.Count) {
                        break;
                    }
                    byte b = Data[p];
                    bool cur = Marked(p);
                    if (hex) {
                        s.Text(hexX + HexCol(i), r.Y + y, b.ToString("X2"), cur && !InText ? t.EditSel : ClassAttr(b, t));
                    } else if (i % Unit == 0) {
                        int n;
                        ulong v = ValueAt(p, out n);
                        bool any = false;
                        for (int k = 0; k < n; k++) {
                            any |= Marked(p + k);
                        }
                        s.Text(hexX + ValueX(i / Unit), r.Y + y, FormatValue(v, n), any && !InText ? t.EditSel : v == 0 ? t.EditComment : t.EditNumber);
                    }
                    s.Put(txtX + i, r.Y + y, CharOf(b), cur ? t.EditSel : ClassColors ? ClassAttr(b, t) : t.EditText);
                }
            }
            if (Focused && (Parent != null || App.Modal.Count == 0) && !App.MenuActive) {
                int row = Pos / per - FirstRow;
                int col = Pos % per;
                s.CursorX = InText ? txtX + col : hexX + HexCol(col) + (Low && hex ? 1 : 0);
                s.CursorY = r.Y + row;
                s.CursorBlock = true;
            }
        }

        /// <summary>True when byte p is the cursor byte or selected.</summary>
        bool Marked(int p) {
            return p == Pos || SelAnchor >= 0 && p >= SelStart && p < SelEnd;
        }

        /// <summary>
        /// The display switches and copy formats as a menu (its entries run directly): unit, byte order, format,
        /// row length, gap, offsets, code page, colors, copy as hex, C array, Base64 or text. The workbench's
        /// right-click menu of a hex view is this one.
        /// </summary>
        public Menu OptionsMenu() {
            Menu m = new Menu("Hex");
            int[] units = { 1, 2, 4, 8 };
            string[] unitNames = { "~1~ Byte Values", "~2~ 16-Bit Values", "~4~ 32-Bit Values", "~8~ 64-Bit Values" };
            for (int i = 0; i < units.Length; i++) {
                int u = units[i];
                Opt(m, unitNames[i], "values of " + (u * 8) + " bits", delegate() { return Unit == u; }, delegate() { SetUnit(u, BigEndian); });
            }
            Opt(m, "~B~ig Endian", "most significant byte first in values of 2 and more bytes", delegate() { return BigEndian; }, delegate() { SetUnit(Unit, !BigEndian); });
            m.Separator();
            string[] formats = { "hex", "dec", "oct", "bin" };
            string[] formatNames = { "~H~ex", "~D~ecimal", "~O~ctal", "Bi~n~ary" };
            for (int i = 0; i < formats.Length; i++) {
                string f = formats[i];
                Opt(m, formatNames[i], "write the values in " + formatNames[i].Replace("~", "").ToLowerInvariant() + (f == "hex" ? "" : " (typing bytes needs hex)"), delegate() { return Format == f; }, delegate() { SetFormat(f); });
            }
            m.Separator();
            int[] rows = { 0, 8, 16, 32, 64 };
            for (int i = 0; i < rows.Length; i++) {
                int n = rows[i];
                Opt(m, n == 0 ? "Row ~F~its the Window" : n + " bytes per row", n == 0 ? "16, 8 or 4 bytes per row, as many as fit" : n + " bytes in every row", delegate() { return RowBytes == n; }, delegate() { RowBytes = n; ScrollToCursor(); });
            }
            Opt(m, "~G~ap Every 8 Bytes", "a wider gap after every 8 bytes", delegate() { return GroupGap; }, delegate() { GroupGap = !GroupGap; });
            Opt(m, "Dec~i~mal Offsets", "offsets in decimal instead of hex", delegate() { return DecimalOffsets; }, delegate() { DecimalOffsets = !DecimalOffsets; });
            Opt(m, "~C~olors by Kind", "zero, printable, blank, control and high bytes in their own colors", delegate() { return ClassColors; }, delegate() { ClassColors = !ClassColors; });
            m.Separator();
            string[] sets = { "ascii", "latin1", "cp437", "ebcdic" };
            string[] setNames = { "~A~SCII", "~L~atin-1", "Code Page 4~3~7", "~E~BCDIC (037)" };
            for (int i = 0; i < sets.Length; i++) {
                string c = sets[i];
                Opt(m, "Characters " + setNames[i], "the character column in " + setNames[i].Replace("~", ""), delegate() { return Charset == c; }, delegate() { Charset = c; });
            }
            m.Separator();
            Opt(m, "Copy as He~x~", "the selected bytes (or the cursor byte) as \"4E 49 4E\"", null, delegate() { Copy("hex"); });
            Opt(m, "Copy as C A~r~ray", "the selected bytes as { 0x4E, 0x49 }", null, delegate() { Copy("c"); });
            Opt(m, "Copy as Base~6~4", "the selected bytes in Base64", null, delegate() { Copy("base64"); });
            Opt(m, "Copy as ~T~ext", "the selected bytes as characters of the code page", null, delegate() { Copy("text"); });
            return m;
        }

        /// <summary>Adds a menu entry that runs an action; on gives the check mark of a switch (null: none).</summary>
        static void Opt(Menu m, string text, string hint, Func<bool> on, Action run) {
            MenuItem it = new MenuItem(text, "", null, hint);
            it.Checked = on;
            it.Run = run;
            m.Add(it);
        }

        /// <summary>Sets the format of the value column ("hex", "dec", "oct", "bin").</summary>
        public void SetFormat(string format) {
            Format = format;
            Low = false;
            ScrollToCursor();
        }

        /// <summary>
        /// Copies the selected bytes (or the cursor byte) to the clipboard: "hex" as "4E 49 4E", "c" as a C array,
        /// "base64", or "text" as characters of the code page.
        /// </summary>
        public void Copy(string kind) {
            int a = HasSelection ? SelStart : Pos;
            int n = HasSelection ? SelEnd - SelStart : Pos < Data.Count ? 1 : 0;
            if (n <= 0) {
                return;
            }
            byte[] bytes = Data.GetRange(a, n).ToArray();
            StringBuilder b = new StringBuilder();
            if (kind == "base64") {
                b.Append(System.Convert.ToBase64String(bytes));
            } else if (kind == "text") {
                for (int i = 0; i < bytes.Length; i++) {
                    b.Append(CharOf(bytes[i]));
                }
            } else if (kind == "c") {
                b.Append("{ ");
                for (int i = 0; i < bytes.Length; i++) {
                    b.Append(i > 0 ? (i % 12 == 0 ? ",\n  " : ", ") : "").Append("0x").Append(bytes[i].ToString("X2"));
                }
                b.Append(" }");
            } else {
                for (int i = 0; i < bytes.Length; i++) {
                    b.Append(i > 0 ? " " : "").Append(bytes[i].ToString("X2"));
                }
            }
            TextClipboard.Set(b.ToString());
            App.Message = "Copied " + n + " byte" + (n == 1 ? "" : "s") + (kind == "hex" ? " as hex" : kind == "c" ? " as a C array" : kind == "base64" ? " as Base64" : " as text");
        }

        /// <summary>
        /// True when a file looks binary: a zero byte, or many control characters, in its first 8 KiB (programs open
        /// such files in a hex view).
        /// </summary>
        public static bool LooksBinary(string path) {
            try {
                using (Stream f = FileSystem.Of(path).OpenRead(path)) {
                    byte[] b = new byte[8192];
                    int n = f.ReadAtLeast(b, b.Length, false);
                    int ctl = 0;
                    for (int i = 0; i < n; i++) {
                        if (b[i] == 0) {
                            return true;
                        }
                        if (b[i] < 32 && b[i] != 9 && b[i] != 10 && b[i] != 13 && b[i] != 12 && b[i] != 27) {
                            ctl++;
                        }
                    }
                    return n > 0 && ctl * 10 > n;
                }
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>Status bar: offset, the value at the cursor (in the chosen unit) and size.</summary>
        public string StatusText() {
            string v = "  end";
            if (Pos < Data.Count) {
                int start = Pos - Pos % Unit;
                int n;
                ulong val = ValueAt(start, out n);
                v = "  " + (Unit == 1 ? "" : (n * 8) + "-bit " + (BigEndian ? "BE " : "LE ")) + val.ToString("X" + (n * 2)) + " = " + val;
            }
            string sel = HasSelection ? "  sel 0x" + SelStart.ToString("X") + "-0x" + (SelEnd - 1).ToString("X") + " (" + (SelEnd - SelStart) + ")" : "";
            if (Format != "hex") {
                v += "  " + Format;
            }
            return "0x" + Pos.ToString("X") + " (" + Pos + ")" + v + sel + "  " + Data.Count + " bytes" + (Modified ? "  *" : "");
        }

        /// <summary>Footer keys of the hex editor.</summary>
        public List<StatusItem> FooterItems() {
            List<StatusItem> k = new List<StatusItem>();
            k.Add(new StatusItem("~F1~ Help", "help.context"));
            k.Add(new StatusItem("~Ctrl+S~ Save", "file.save"));
            k.Add(new StatusItem("~Tab~ Hex/Text", ""));
            k.Add(new StatusItem("~Ctrl+G~ Offset", ""));
            k.Add(new StatusItem("~Ctrl+F~ Find", "search.find"));
            k.Add(new StatusItem("~Ins~ Insert", ""));
            k.Add(new StatusItem("~Del~ Delete", ""));
            return k;
        }

        /// <summary>Applies one change (forward) and records it for undo.</summary>
        void Apply(HexEdit h, bool record) {
            if (h.Kind == 0) {
                Data[h.Pos] = h.New;
            } else if (h.Kind == 1) {
                Data.Insert(h.Pos, h.New);
            } else if (h.Kind == 3) {
                Data.RemoveRange(h.Pos, h.Bytes.Length);
            } else {
                Data.RemoveAt(h.Pos);
            }
            Modified = true;
            if (record) {
                _undo.Add(h);
                _redo.Clear();
            }
        }

        /// <summary>Takes back one change.</summary>
        void Revert(HexEdit h) {
            if (h.Kind == 0) {
                Data[h.Pos] = h.Old;
            } else if (h.Kind == 1) {
                Data.RemoveAt(h.Pos);
            } else if (h.Kind == 3) {
                Data.InsertRange(h.Pos, h.Bytes);
            } else {
                Data.Insert(h.Pos, h.Old);
            }
            Modified = true;
        }

        /// <summary>Overwrites the cursor byte (appends at the end) with a new value.</summary>
        void SetByte(byte v) {
            SelAnchor = -1;                     // typing ends a selection
            HexEdit h = new HexEdit();
            h.Pos = Pos;
            h.New = v;
            if (Pos < Data.Count) {
                h.Kind = 0;
                h.Old = Data[Pos];
            } else {
                h.Kind = 1;
            }
            Apply(h, true);
        }

        static readonly SearchOptions HexSearch = new SearchOptions();
        static readonly List<string> HexHistory = new List<string>();

        /// <summary>Ctrl+F (Search → Find in a hex view): asks for bytes or text (Find dialog of the library) and finds them.</summary>
        public void Find() {
            string word = HasSelection ? HexOf(Math.Min(SelAnchor, Pos), Math.Abs(Pos - SelAnchor) + 1) : "";
            if (FindDialog.Ask(App, HexSearch, false, word, HexHistory, false, "By~t~es (Hex: 4E 49 4E) or \"Text\"") == DialogResult.Cancelled) {
                return;
            }
            FindNext(!HexSearch.FromCursor);
        }

        /// <summary>F3: finds the last bytes again (from the start when top); a message when they are not there.</summary>
        public void FindNext(bool top) {
            byte[] pat = Pattern(HexSearch.Find);
            if (pat == null || pat.Length == 0 || Data.Count == 0) {
                return;
            }
            bool back = HexSearch.Backward;
            int start;                          // after a hit (selection) one byte on, else from the cursor itself
            if (top) {
                start = back ? Data.Count - pat.Length : 0;
            } else if (back) {
                start = Math.Min(Pos, SelAnchor >= 0 ? SelAnchor : Pos) - 1;
            } else {
                start = SelAnchor >= 0 ? Math.Min(Pos, SelAnchor) + 1 : Pos;
            }
            bool text = IsText(HexSearch.Find);
            if (!text || HexSearch.CaseSensitive) {
                // exact bytes: the vectorised search of the runtime (a file of many megabytes in a blink)
                System.Span<byte> all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data);
                int found = -1;
                if (back) {
                    int high = Math.Min(start, Data.Count - pat.Length);
                    if (high >= 0) {
                        found = all.Slice(0, high + pat.Length).LastIndexOf(pat);
                    }
                } else {
                    int low = Math.Max(0, start);
                    if (low + pat.Length <= Data.Count) {
                        int at = all.Slice(low).IndexOf(pat);
                        found = at < 0 ? -1 : at + low;
                    }
                }
                if (found >= 0) {
                    SelAnchor = -1;
                    MoveTo(found);
                    MoveSel(found + pat.Length - 1, true);
                    return;
                }
                App.MessageBox("Find", "Not found: " + HexSearch.Find, "O~K~");
                return;
            }
            for (int i = start; back ? i >= 0 : i + pat.Length <= Data.Count; i += back ? -1 : 1) {
                if (i < 0 || i + pat.Length > Data.Count) {
                    continue;
                }
                bool hit = true;
                for (int k = 0; k < pat.Length && hit; k++) {
                    byte b = Data[i + k];
                    hit = b == pat[k] || (text && !HexSearch.CaseSensitive && char.ToLowerInvariant((char)b) == char.ToLowerInvariant((char)pat[k]));
                }
                if (hit) {
                    SelAnchor = -1;
                    MoveTo(i);
                    MoveSel(i + pat.Length - 1, true);
                    return;
                }
            }
            App.MessageBox("Find", "Not found: " + HexSearch.Find, "O~K~");
        }

        /// <summary>True when a search string is text in quotes.</summary>
        static bool IsText(string f) {
            string t = f.Trim();
            return t.Length >= 2 && t[0] == '"' && t[t.Length - 1] == '"';
        }

        /// <summary>
        /// The bytes of a search string: "text" in SourceEncoding (no byte order mark), else hex digit pairs (blanks
        /// allowed); a string that is not hex counts as text.
        /// </summary>
        byte[] Pattern(string f) {
            string t = f.Trim();
            if (IsText(t)) {
                return TextBytes(t.Substring(1, t.Length - 2));
            }
            string h = t.Replace(" ", "").Replace(",", "");
            if (h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                h = h.Substring(2);
            }
            if (h.Length > 0 && h.Length % 2 == 0) {
                byte[] r = new byte[h.Length / 2];
                bool ok = true;
                for (int i = 0; i < r.Length && ok; i++) {
                    ok = byte.TryParse(h.Substring(i * 2, 2), System.Globalization.NumberStyles.HexNumber, null, out r[i]);
                }
                if (ok) {
                    return r;
                }
            }
            return TextBytes(t);
        }

        /// <summary>A text as bytes in SourceEncoding, without a byte order mark.</summary>
        byte[] TextBytes(string s) {
            return TextEncoding.EncodeBody(s, SourceEncoding);
        }

        /// <summary>True when the bytes are no whole text in SourceEncoding: saving that text would change them.</summary>
        public bool LosesBytes() {
            byte[] bytes = Data.ToArray();
            string text = BytesText();
            return !bytes.AsSpan().SequenceEqual(TextEncoding.Encode(text, SourceEncoding))
                && !bytes.AsSpan().SequenceEqual(TextEncoding.EncodeBody(text, SourceEncoding));
        }

        /// <summary>The bytes as text in SourceEncoding (for the edit window the view stands for).</summary>
        public string BytesText() {
            return TextEncoding.DecodeAs(Data.ToArray(), SourceEncoding);
        }

        /// <summary>Bytes as "4E 49 4E" (at most 16).</summary>
        string HexOf(int from, int n) {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Math.Min(16, n) && from + i < Data.Count; i++) {
                if (i > 0) {
                    sb.Append(' ');
                }
                sb.Append(Data[from + i].ToString("X2"));
            }
            return sb.ToString();
        }

        /// <summary>Ctrl+G: asks for an offset (hex with 0x or $, else decimal) and goes there.</summary>
        void GoToOffset() {
            string v = App.InputBox("Go to Offset", "~O~ffset (0x1F, $1F or 31)", "0x" + Pos.ToString("X"));
            if (v == null) {
                return;
            }
            v = v.Trim();
            long n;
            bool ok;
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                ok = long.TryParse(v.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out n);
            } else if (v.StartsWith("$", StringComparison.Ordinal)) {
                ok = long.TryParse(v.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out n);
            } else {
                ok = long.TryParse(v, out n);
            }
            if (ok) {
                MoveTo((int)Math.Min(Data.Count, Math.Max(0, n)));
            }
        }

        /// <summary>Keys: moving, typing over bytes, Ins/Del, Tab, Ctrl+G, undo and redo.</summary>
        public override bool OnKey(KeyEvent e) {
            int per = PerRow;
            int page = Math.Max(1, Area.H - 1) * per;
            bool changes = e.Code == KeyCode.Ins || e.Code == KeyCode.Del || e.Code == KeyCode.Backspace
                || e.Code == KeyCode.Char && (!e.Ctrl && !e.Alt || e.Ctrl && (char.ToUpperInvariant(e.Ch) == 'Z' || char.ToUpperInvariant(e.Ch) == 'Y'));
            if (ReadOnly && changes) {
                App.Message = "The bytes are read only";
                return true;
            }
            if (e.Shift && !e.Ctrl && !e.Alt) {
                switch (e.Code) {
                    case KeyCode.Left: MoveSel(Pos - 1, true); return true;
                    case KeyCode.Right: MoveSel(Pos + 1, true); return true;
                    case KeyCode.Up: MoveSel(Pos - per, true); return true;
                    case KeyCode.Down: MoveSel(Pos + per, true); return true;
                    case KeyCode.PgUp: MoveSel(Pos - page, true); return true;
                    case KeyCode.PgDn: MoveSel(Pos + page, true); return true;
                    case KeyCode.Home: MoveSel(Pos - Pos % per, true); return true;
                    case KeyCode.End: MoveSel(Pos - Pos % per + per - 1, true); return true;
                }
            }
            if (e.Code == KeyCode.Left || e.Code == KeyCode.Right || e.Code == KeyCode.Up || e.Code == KeyCode.Down
                || e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn || e.Code == KeyCode.Home || e.Code == KeyCode.End || e.Code == KeyCode.Tab) {
                SelAnchor = -1;
            }
            if ((e.Code == KeyCode.Del || e.Code == KeyCode.Backspace) && HasSelection) {
                int a = SelStart, n = Math.Min(SelEnd, Data.Count) - SelStart;
                if (n > 0) {
                    HexEdit h = new HexEdit();
                    h.Kind = 3;
                    h.Pos = a;
                    h.Bytes = Data.GetRange(a, n).ToArray();        // one change: a big selection must not take one step per byte
                    Apply(h, true);
                }
                SelAnchor = -1;
                MoveTo(a);
                return true;
            }
            switch (e.Code) {
                case KeyCode.Left:
                    if (!InText && Low) {
                        Low = false;
                    } else {
                        MoveTo(Pos - 1);
                        if (!InText && Pos >= 0) {
                            Low = false;
                        }
                    }
                    return true;
                case KeyCode.Right:
                    if (!InText && !Low && Pos < Data.Count && Format == "hex") {
                        Low = true;
                    } else {
                        MoveTo(Pos + 1);
                    }
                    return true;
                case KeyCode.Up:
                    MoveTo(Pos - per);
                    return true;
                case KeyCode.Down:
                    MoveTo(Pos + per > Data.Count ? Pos : Pos + per);
                    return true;
                case KeyCode.PgUp:
                    MoveTo(Pos - page);
                    return true;
                case KeyCode.PgDn:
                    MoveTo(Pos + page);
                    return true;
                case KeyCode.Home:
                    MoveTo(e.Ctrl ? 0 : Pos - Pos % per);
                    return true;
                case KeyCode.End:
                    MoveTo(e.Ctrl ? Data.Count : Math.Min(Data.Count, Pos - Pos % per + per - 1));
                    return true;
                case KeyCode.Tab:
                    InText = !InText;
                    Low = false;
                    return true;
                case KeyCode.Ins: {
                    SelAnchor = -1;
                    HexEdit h = new HexEdit();
                    h.Kind = 1;
                    h.Pos = Pos;
                    Apply(h, true);
                    Low = false;
                    return true;
                }
                case KeyCode.Del:
                    if (Pos < Data.Count) {
                        HexEdit h = new HexEdit();
                        h.Kind = 2;
                        h.Pos = Pos;
                        h.Old = Data[Pos];
                        Apply(h, true);
                    }
                    return true;
                case KeyCode.Backspace:
                    if (Pos > 0) {
                        MoveTo(Pos - 1);
                        HexEdit h = new HexEdit();
                        h.Kind = 2;
                        h.Pos = Pos;
                        h.Old = Data[Pos];
                        Apply(h, true);
                    }
                    return true;
            }
            if (e.Code == KeyCode.F3 && !e.Ctrl && !e.Alt) {
                bool back = HexSearch.Backward;
                HexSearch.Backward = e.Shift ? !back : back;        // Shift+F3 goes the other way
                FindNext(false);
                HexSearch.Backward = back;
                return true;
            }
            if (e.Code != KeyCode.Char) {
                return false;
            }
            char c = e.Ch;
            if (e.Ctrl) {
                char u = char.ToUpperInvariant(c);
                if (u == 'G') {
                    GoToOffset();
                    return true;
                }
                if (u == 'F') {
                    Find();
                    return true;
                }
                if (u == 'A' && Data.Count > 0) {
                    SelAnchor = 0;
                    MoveTo(Data.Count - 1);
                    return true;
                }
                if (u == 'C') {
                    Copy(InText ? "text" : "hex");
                    return true;
                }
                if (u == 'Z' && _undo.Count > 0) {
                    HexEdit h = _undo[_undo.Count - 1];
                    _undo.RemoveAt(_undo.Count - 1);
                    Revert(h);
                    _redo.Add(h);
                    SelAnchor = -1;             // it points at bytes that may have moved
                    MoveTo(h.Pos);
                    return true;
                }
                if (u == 'Y' && _redo.Count > 0) {
                    HexEdit h = _redo[_redo.Count - 1];
                    _redo.RemoveAt(_redo.Count - 1);
                    Apply(h, false);
                    _undo.Add(h);
                    SelAnchor = -1;
                    MoveTo(h.Pos);
                    return true;
                }
                return false;
            }
            if (e.Alt) {
                return false;
            }
            if (InText) {
                if (c >= 32 && c < 127) {
                    SetByte((byte)c);
                    MoveTo(Pos + 1);
                }
                return true;
            }
            int d = Uri.IsHexDigit(c) ? System.Convert.ToInt32(c.ToString(), 16) : -1;
            if (d < 0) {
                return true;
            }
            if (Format != "hex") {
                App.Message = "Typing bytes needs the hex format (or type characters in the character column: Tab)";
                return true;
            }
            byte old = Pos < Data.Count ? Data[Pos] : (byte)0;
            byte v = Low ? (byte)((old & 0xF0) | d) : (byte)((d << 4) | (old & 0x0F));
            SetByte(v);
            if (Low) {
                MoveTo(Pos + 1);
            } else {
                Low = true;
            }
            return true;
        }

        /// <summary>Mouse: a click puts the cursor on a byte (hex or character column), the wheel scrolls.</summary>
        public override Menu MenuAt(int x, int y) {
            return Bounds.Contains(x, y) ? OptionsMenu() : null;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Area;
            if (e.Mouse == MouseKind.WheelUp) {
                SetVTop(FirstRow - 3);
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                SetVTop(FirstRow + 3);
                return true;
            }
            if ((e.Mouse == MouseKind.Press || e.Mouse == MouseKind.Drag) && e.Button == 0 && r.Contains(e.X, e.Y)) {
                int before = Pos;
                bool drag = e.Mouse == MouseKind.Drag || e.Shift;
                int per = PerRow;
                int hexX = r.X + OffsetWidth + 2;
                int txtX = hexX + HexWidth(per) + 1;
                int row = FirstRow + e.Y - r.Y;
                int col;
                if (e.X >= txtX && e.X < txtX + per) {
                    InText = true;
                    col = e.X - txtX;
                    Low = false;
                } else if (e.X >= hexX && e.X < hexX + HexWidth(per)) {
                    InText = false;
                    int rel = e.X - hexX;
                    int g = 0;
                    while (g + 1 < per / Unit && ValueX(g + 1) <= rel) {
                        g++;
                    }
                    int off = Math.Min(Math.Max(0, rel - ValueX(g)), CellWidth - 1);
                    if (Format == "hex") {
                        int slot = off / 2;
                        col = g * Unit + (BigEndian || Unit == 1 ? slot : Unit - 1 - slot);
                        Low = off % 2 == 1;
                    } else {
                        col = g * Unit;
                        Low = false;
                    }
                } else {
                    return true;
                }
                int p = row * per + col;
                if (p <= Data.Count) {
                    if (drag && SelAnchor < 0) {
                        SelAnchor = Math.Min(before, Math.Max(0, Data.Count - 1));
                    } else if (!drag) {
                        SelAnchor = -1;
                    }
                    Pos = drag && p == Data.Count && p > 0 ? p - 1 : p;
                    if (p == Data.Count) {
                        Low = false;
                    }
                }
                return true;
            }
            return false;
        }
    }
}
