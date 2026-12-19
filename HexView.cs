// The hex view and editor of the library: a file's (or a text's) bytes as offset, hex and character columns, units
// of 1, 2, 4 or 8 bytes in either byte order. Typing overwrites (hex digits in the hex column, characters in the
// character column), Ins inserts a zero byte, Del removes the byte, Tab changes the column, Ctrl+G goes to an offset,
// Ctrl+F finds bytes or "text" (F3 again), Ctrl+Z/Ctrl+Y undo and redo, Shift+keys and dragging select.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One change of the hex editor (for undo and redo).</summary>
    public struct HexEdit {
        /// <summary>0 set, 1 insert, 2 delete</summary>
        public int Kind;
        /// <summary>Byte offset of the edit.</summary>
        public int Pos;
        /// <summary>The byte before the edit.</summary>
        public byte Old;
        /// <summary>The byte after the edit.</summary>
        public byte New;
    }

    /// <summary>The hex editor window.</summary>
    public sealed class HexView : Window {
        /// <summary>The bytes shown and edited.</summary>
        public List<byte> Data = new List<byte>();
        /// <summary>The file the bytes came from (null: none).</summary>
        public string FileName;
        /// <summary>The bytes changed since loading or saving.</summary>
        public bool Modified;
        /// <summary>the edit window this view stands for (its text as UTF-8), or null</summary>
        public EditorWindow Source;
        /// <summary>cursor byte</summary>
        public int Pos;
        /// <summary>cursor on the low nibble</summary>
        public bool Low;
        /// <summary>cursor in the character column</summary>
        public bool InText;
        /// <summary>first row shown</summary>
        public int Top;
        /// <summary>the other end of the selection (Shift+keys, mouse drag), -1: none</summary>
        public int Anchor = -1;
        /// <summary>the unit new hex windows start with</summary>
        public static int DefaultUnit = 1;
        /// <summary>New hex windows show values big-endian (most significant byte first).</summary>
        public static bool DefaultBig;
        /// <summary>bytes shown as one value: 1, 2, 4 or 8 (8, 16, 32, 64 bit)</summary>
        public int Unit = DefaultUnit;
        /// <summary>values of 2+ bytes: most significant byte first</summary>
        public bool BigEndian = DefaultBig;
        readonly List<HexEdit> _undo = new List<HexEdit>();
        readonly List<HexEdit> _redo = new List<HexEdit>();

        /// <summary>Hex window on an app.</summary>
        public HexView(UiApp app) {
            App = app;
            Title = "Hex";
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:hex";
            VBar = true;
        }

        /// <summary>Loads a file's bytes.</summary>
        public void Load(string path) {
            FileName = path;
            Data = new List<byte>(File.ReadAllBytes(path));
            Modified = false;
            Pos = 0;
            Top = 0;
            UpdateTitle();
        }

        /// <summary>Shows the text of an edit window as UTF-8 bytes.</summary>
        public void LoadText(EditorWindow e) {
            Source = e;
            FileName = e.FileName;
            Data = new List<byte>(Encoding.UTF8.GetBytes(e.GetText()));
            Modified = false;
            UpdateTitle();
        }

        /// <summary>The title: "Hex - name", with the edit window's name when it stands for one.</summary>
        public void UpdateTitle() {
            Title = "Hex - " + (FileName != null ? Path.GetFileName(FileName) : Source != null ? Source.Title : "untitled");
        }

        /// <summary>Saves the bytes into the file; false (with a message box) when that fails.</summary>
        public bool Save() {
            try {
                File.WriteAllBytes(FileName, Data.ToArray());
                Modified = false;
                return true;
            } catch (Exception ex) {
                App.MessageBox("Error", ex.Message, "O~K~");
                return false;
            }
        }

        /// <summary>Asks to save changed bytes before closing (not when the view stands for an edit window: they go back to it).</summary>
        public override bool CanClose() {
            if (!Modified || Source != null) {
                return true;
            }
            int r = App.MessageBox("Unsaved changes", "Save the changes to " + (FileName != null ? System.IO.Path.GetFileName(FileName) : Title) + "?", "~S~ave", "~D~on't save", "Cancel");
            if (r == 0) {
                return FileName != null && Save();
            }
            return r == 1;
        }

        /// <summary>Bytes per row: 16 when the window is wide enough, else 8 or 4 (never less than one value).</summary>
        public int PerRow {
            get {
                int w = Inner.W;
                if (w >= 10 + HexWidth(16) + 2 + 16) {
                    return 16;
                }
                return Math.Max(Unit, w >= 10 + HexWidth(8) + 2 + 8 ? 8 : 4);
            }
        }

        /// <summary>Columns of the hex part for per bytes: each value takes two digits per byte and a blank.</summary>
        int HexWidth(int per) {
            return per / Unit * (Unit * 2 + 1);
        }

        /// <summary>
        /// Column (from the hex part's start) of byte i of a row: inside a value of several bytes the bytes stand in
        /// the order of the value (little endian: the last byte first).
        /// </summary>
        int HexCol(int i) {
            int g = i / Unit;
            int k = i % Unit;
            int slot = BigEndian || Unit == 1 ? k : Unit - 1 - k;
            return g * (Unit * 2 + 1) + slot * 2;
        }

        /// <summary>Sets the unit (1, 2, 4, 8 bytes) and the byte order; new windows take them over.</summary>
        public void SetUnit(int unit, bool big) {
            Unit = unit;
            BigEndian = big;
            DefaultUnit = unit;
            DefaultBig = big;
            ScrollToCursor();
        }

        /// <summary>The value of Unit bytes at p in the chosen byte order (fewer at the end of the data).</summary>
        ulong ValueAt(int p, out int n) {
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

        /// <summary>Vertical scroll bar: the rows.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            total = Rows;
            top = Top;
            visible = Inner.H;
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetVTop(int top) {
            Top = Math.Max(0, Math.Min(Math.Max(0, Rows - Inner.H), top));
        }

        /// <summary>Keeps the cursor row on the screen.</summary>
        void ScrollToCursor() {
            int row = Pos / PerRow;
            int h = Math.Max(1, Inner.H);
            if (row < Top) {
                Top = row;
            } else if (row >= Top + h) {
                Top = row - h + 1;
            }
        }

        /// <summary>Moves the cursor to a byte (0..Count) and keeps it visible.</summary>
        public int SelStart {
            get { return Anchor < 0 ? Pos : Math.Min(Anchor, Pos); }
        }

        /// <summary>The byte behind the selection (the cursor byte belongs to it).</summary>
        public int SelEnd {
            get { return Anchor < 0 ? Pos : Math.Min(Data.Count, Math.Max(Anchor, Pos) + 1); }
        }

        /// <summary>True while bytes are selected.</summary>
        public bool HasSelection {
            get { return Anchor >= 0 && Data.Count > 0; }
        }

        /// <summary>Moves the cursor; with select the selection reaches from where it started to the new place.</summary>
        void MoveSel(int p, bool select) {
            if (select && Anchor < 0) {
                Anchor = Math.Min(Pos, Math.Max(0, Data.Count - 1));
            } else if (!select) {
                Anchor = -1;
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

        /// <summary>Draws offset, hex bytes and characters; the cursor byte is marked in both columns.</summary>
        public override void DrawContent(Screen s) {
            Theme t = App.Theme;
            Rect r = Inner;
            int per = PerRow;
            s.Fill(r, ' ', t.EditText);
            int hexX = r.X + 10;
            int txtX = hexX + HexWidth(per) + 1;
            for (int y = 0; y < r.H; y++) {
                int row = Top + y;
                int start = row * per;
                if (start > Data.Count) {
                    break;
                }
                s.Text(r.X, r.Y + y, start.ToString("X8"), t.EditComment);
                for (int i = 0; i < per; i++) {
                    int p = start + i;
                    if (p >= Data.Count) {
                        break;
                    }
                    byte b = Data[p];
                    bool cur = p == Pos || Anchor >= 0 && p >= SelStart && p < SelEnd;
                    byte ha = cur && !InText ? t.EditSel : b == 0 ? t.EditComment : t.EditNumber;
                    byte ca = cur && InText ? t.EditSel : t.EditText;
                    s.Text(hexX + HexCol(i), r.Y + y, b.ToString("X2"), ha);
                    char c = b >= 32 && b < 127 ? (char)b : '.';
                    s.Put(txtX + i, r.Y + y, c, cur && !InText ? t.EditSel : ca);
                }
            }
            if (Active && App.Modal.Count == 0 && !App.MenuActive) {
                int row = Pos / per - Top;
                int col = Pos % per;
                s.CursorX = InText ? txtX + col : hexX + HexCol(col) + (Low ? 1 : 0);
                s.CursorY = r.Y + row;
                s.CursorBlock = true;
            }
        }

        /// <summary>Status bar: offset, the value at the cursor (in the chosen unit) and size.</summary>
        public override string StatusInfo() {
            string v = "  end";
            if (Pos < Data.Count) {
                int start = Pos - Pos % Unit;
                int n;
                ulong val = ValueAt(start, out n);
                v = "  " + (Unit == 1 ? "" : (n * 8) + "-bit " + (BigEndian ? "BE " : "LE ")) + val.ToString("X" + (n * 2)) + " = " + val;
            }
            string sel = HasSelection ? "  sel 0x" + SelStart.ToString("X") + "-0x" + (SelEnd - 1).ToString("X") + " (" + (SelEnd - SelStart) + ")" : "";
            return "0x" + Pos.ToString("X") + " (" + Pos + ")" + v + sel + "  " + Data.Count + " bytes" + (Modified ? "  *" : "");
        }

        /// <summary>Footer keys of the hex editor.</summary>
        public override List<StatusItem> FooterKeys() {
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
            } else {
                Data.Insert(h.Pos, h.Old);
            }
            Modified = true;
        }

        /// <summary>Overwrites the cursor byte (appends at the end) with a new value.</summary>
        void SetByte(byte v) {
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
            string word = HasSelection ? HexOf(Math.Min(Anchor, Pos), Math.Abs(Pos - Anchor) + 1) : "";
            if (FindDialog.Ask(App, HexSearch, false, word, HexHistory, false, "~B~ytes (hex: 4E 49 4E) or \"text\"") < 1) {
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
                start = Math.Min(Pos, Anchor >= 0 ? Anchor : Pos) - 1;
            } else {
                start = Anchor >= 0 ? Math.Min(Pos, Anchor) + 1 : Pos;
            }
            bool text = IsText(HexSearch.Find);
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
                    Anchor = -1;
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
        /// The bytes of a search string: "text" as UTF-8, else hex digit pairs (blanks allowed); a string that is not
        /// hex counts as text.
        /// </summary>
        static byte[] Pattern(string f) {
            string t = f.Trim();
            if (IsText(t)) {
                return Encoding.UTF8.GetBytes(t.Substring(1, t.Length - 2));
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
            return Encoding.UTF8.GetBytes(t);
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
            int page = Math.Max(1, Inner.H - 1) * per;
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
                Anchor = -1;
            }
            if ((e.Code == KeyCode.Del || e.Code == KeyCode.Backspace) && HasSelection) {
                int a = SelStart, n = SelEnd - SelStart;
                for (int i = 0; i < n; i++) {
                    HexEdit h = new HexEdit();
                    h.Kind = 2;
                    h.Pos = a;
                    h.Old = Data[a];
                    Apply(h, true);
                }
                Anchor = -1;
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
                    if (!InText && !Low && Pos < Data.Count) {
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
            if (e.Code != KeyCode.Char) {
                return base.OnKey(e);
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
                if (u == 'Z' && _undo.Count > 0) {
                    HexEdit h = _undo[_undo.Count - 1];
                    _undo.RemoveAt(_undo.Count - 1);
                    Revert(h);
                    _redo.Add(h);
                    MoveTo(h.Pos);
                    return true;
                }
                if (u == 'Y' && _redo.Count > 0) {
                    HexEdit h = _redo[_redo.Count - 1];
                    _redo.RemoveAt(_redo.Count - 1);
                    Apply(h, false);
                    _undo.Add(h);
                    MoveTo(h.Pos);
                    return true;
                }
                return base.OnKey(e);
            }
            if (e.Alt) {
                return base.OnKey(e);
            }
            if (InText) {
                if (c >= 32 && c < 127) {
                    SetByte((byte)c);
                    MoveTo(Pos + 1);
                }
                return true;
            }
            int d = Uri.IsHexDigit(c) ? Convert.ToInt32(c.ToString(), 16) : -1;
            if (d < 0) {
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
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            if (e.Mouse == MouseKind.WheelUp) {
                SetVTop(Top - 3);
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                SetVTop(Top + 3);
                return true;
            }
            if ((e.Mouse == MouseKind.Press || e.Mouse == MouseKind.Drag) && e.Button == 0 && r.Contains(e.X, e.Y) && !Dragging) {
                int before = Pos;
                bool drag = e.Mouse == MouseKind.Drag || e.Shift;
                int per = PerRow;
                int hexX = r.X + 10;
                int txtX = hexX + HexWidth(per) + 1;
                int row = Top + e.Y - r.Y;
                int col;
                if (e.X >= txtX && e.X < txtX + per) {
                    InText = true;
                    col = e.X - txtX;
                    Low = false;
                } else if (e.X >= hexX && e.X < hexX + HexWidth(per)) {
                    InText = false;
                    int rel = e.X - hexX;
                    int gw = Unit * 2 + 1;
                    int off = Math.Min(rel % gw, Unit * 2 - 1);
                    int slot = off / 2;
                    col = rel / gw * Unit + (BigEndian || Unit == 1 ? slot : Unit - 1 - slot);
                    Low = off % 2 == 1;
                } else {
                    return true;
                }
                int p = row * per + col;
                if (p <= Data.Count) {
                    if (drag && Anchor < 0) {
                        Anchor = Math.Min(before, Math.Max(0, Data.Count - 1));
                    } else if (!drag) {
                        Anchor = -1;
                    }
                    Pos = drag && p == Data.Count && p > 0 ? p - 1 : p;
                    if (p == Data.Count) {
                        Low = false;
                    }
                }
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
