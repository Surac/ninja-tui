// Special characters: CharGrid, a control that shows characters in a grid to pick from, and CharMapDialog, the
// "Insert character" dialog around it (Unicode blocks on the left, a search line that takes a block name, a code point
// such as U+20AC or a character, the picked characters collected in a text line). Only characters that take one
// terminal cell are offered: no control, format, combining or unassigned code points, and none of the BMP symbols
// that terminals draw two cells wide (Emoji_Presentation=Yes in Unicode's emoji-data.txt).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>A grid of characters, one per two columns, with a scroll lane; Enter or a double click picks one.</summary>
    public sealed class CharGrid : Control, IChoiceControl {
        /// <summary>The characters shown (code points of the Basic Multilingual Plane).</summary>
        public List<int> Chars = new List<int>();
        /// <summary>The selected index in Chars (-1: none).</summary>
        public int SelectedIndex { get; set; } = -1;
        /// <summary>Enter or a double click.</summary>
        public event EventHandler ItemActivate;
        int _top;                       // first visible row
        bool _show = true;              // bring the selection into view at the next paint
        DateTime _lastClick;
        int _lastClickItem = -1;
        readonly LaneGrip _lane = new LaneGrip();

        /// <summary>Grid at a position.</summary>
        public CharGrid(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <summary>Characters in a row (two columns each, the last column is the scroll lane).</summary>
        public int Cols {
            get { return Math.Max(1, (Width - 2) / 2); }
        }

        /// <summary>Rows of the whole grid.</summary>
        int RowCount {
            get { return (Chars.Count + Cols - 1) / Cols; }
        }

        /// <summary>The selected character as a string ("" for none).</summary>
        public string SelectedText {
            get { return SelectedIndex >= 0 && SelectedIndex < Chars.Count ? ((char)Chars[SelectedIndex]).ToString() : ""; }
        }

        int IChoiceControl.Count {
            get { return Chars.Count; }
        }

        void IChoiceControl.Choose(int index) {
            Select(index);
        }

        /// <summary>The chosen item is another one.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises SelectedIndexChanged.</summary>
        internal void OnSelectedIndexChanged() {
            if (SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>Selects an index (clamped) and scrolls it into view.</summary>
        public void Select(int i) {
            int old = SelectedIndex;
            SelectedIndex = Chars.Count == 0 ? -1 : Math.Max(0, Math.Min(Chars.Count - 1, i));
            _show = true;
            if (old != SelectedIndex) {
                OnSelectedIndexChanged();
            }
        }

        /// <summary>Keeps the first row in range and, when asked, the selection in view.</summary>
        void Fit() {
            int c = Cols;
            if (_show && SelectedIndex >= 0) {
                int row = SelectedIndex / c;
                if (row < _top) {
                    _top = row;
                }
                if (row >= _top + Height) {
                    _top = row - Height + 1;
                }
            }
            _show = false;
            _top = Math.Max(0, Math.Min(_top, Math.Max(0, RowCount - Height)));
        }

        /// <summary>Draws the characters; the selected one in the selection colours.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            Fit();
            int c = Cols;
            for (int y = 0; y < Height; y++) {
                s.Fill(new Rect(Bounds.X, Bounds.Y + y, Width - 1, 1), ' ', t.List);
                for (int x = 0; x < c; x++) {
                    int k = (_top + y) * c + x;
                    if (k >= Chars.Count) {
                        break;
                    }
                    bool sel = k == SelectedIndex;
                    byte a = ListNav.RowAttr(t, sel, Focused, t.List);
                    int cx = Bounds.X + 1 + 2 * x;
                    if (sel) {
                        s.Put(cx - 1, Bounds.Y + y, ' ', a);
                        s.Put(cx + 1, Bounds.Y + y, ' ', a);
                    }
                    s.Put(cx, Bounds.Y + y, (char)Chars[k], a);
                }
            }
            ScrollLane.DrawV(s, t, Bounds.X + Width - 1, Bounds.Y, Height, (t.List >> 4) & 15, RowCount, _top, Height, true);
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>Arrows, Page Up/Down, Home/End move; Enter picks the character.</summary>
        public override bool OnKey(KeyEvent e) {
            int c = Cols;
            int from = Math.Max(0, SelectedIndex);
            switch (e.Code) {
                case KeyCode.Left: Select(from - 1); return true;
                case KeyCode.Right: Select(from + 1); return true;
                case KeyCode.Up: Select(from - c); return true;
                case KeyCode.Down: Select(from + c); return true;
                case KeyCode.PgUp: Select(from - c * Math.Max(1, Height - 1)); return true;
                case KeyCode.PgDn: Select(from + c * Math.Max(1, Height - 1)); return true;
                case KeyCode.Home: Select(e.Ctrl ? 0 : from - from % c); return true;
                case KeyCode.End: Select(e.Ctrl ? Chars.Count - 1 : from - from % c + c - 1); return true;
                case KeyCode.Enter:
                    if (ItemActivate != null && SelectedIndex >= 0) {
                        ItemActivate(this, EventArgs.Empty);
                        return true;
                    }
                    return false;
            }
            return false;
        }

        /// <summary>A click selects, a double click picks; the wheel and the lane scroll.</summary>
        public override bool OnMouse(KeyEvent e) {
            Fit();
            int top = _top;
            if (_lane.Mouse(e, this, e.X == Bounds.X + Width - 1, e.Y - Bounds.Y, Height, RowCount, Height, ref top)) {
                _top = top;
                return true;
            }
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                _top += e.Mouse == MouseKind.WheelUp ? -3 : 3;
                return true;
            }
            if (e.Mouse != MouseKind.Press) {
                return true;
            }
            int col = (e.X - Bounds.X) / 2;
            int k = (_top + e.Y - Bounds.Y) * Cols + col;
            if (col < 0 || col >= Cols || k < 0 || k >= Chars.Count) {
                return true;
            }
            bool dbl = k == _lastClickItem && (DateTime.Now - _lastClick).TotalMilliseconds < 400;
            Select(k);
            _lastClick = DateTime.Now;
            _lastClickItem = k;
            if (dbl && ItemActivate != null) {
                _lastClickItem = -1;
                ItemActivate(this, EventArgs.Empty);
            }
            return true;
        }
    }

    /// <summary>The "Insert character" dialog: Unicode blocks, a grid of their characters, search and a text to insert.</summary>
    public static class CharMapDialog {
        /// <summary>The characters inserted last (newest first, at most 32), shown as the first block.</summary>
        public static readonly List<int> Recent = new List<int>();

        /// <summary>The Unicode blocks offered: name, first and last code point (from Unicode's Blocks.txt).</summary>
        static readonly object[] Blocks = {
            "Basic Latin", 0x20, 0x7E,
            "Latin-1 Supplement", 0xA0, 0xFF,
            "Latin Extended-A", 0x100, 0x17F,
            "Latin Extended-B", 0x180, 0x24F,
            "IPA Extensions", 0x250, 0x2AF,
            "Spacing Modifier Letters", 0x2B0, 0x2FF,
            "Greek and Coptic", 0x370, 0x3FF,
            "Cyrillic", 0x400, 0x4FF,
            "Cyrillic Supplement", 0x500, 0x52F,
            "Armenian", 0x530, 0x58F,
            "Georgian", 0x10A0, 0x10FF,
            "Phonetic Extensions", 0x1D00, 0x1D7F,
            "Latin Extended Additional", 0x1E00, 0x1EFF,
            "Greek Extended", 0x1F00, 0x1FFF,
            "General Punctuation", 0x2000, 0x206F,
            "Superscripts and Subscripts", 0x2070, 0x209F,
            "Currency Symbols", 0x20A0, 0x20CF,
            "Letterlike Symbols", 0x2100, 0x214F,
            "Number Forms", 0x2150, 0x218F,
            "Arrows", 0x2190, 0x21FF,
            "Mathematical Operators", 0x2200, 0x22FF,
            "Miscellaneous Technical", 0x2300, 0x23FF,
            "Control Pictures", 0x2400, 0x243F,
            "Enclosed Alphanumerics", 0x2460, 0x24FF,
            "Box Drawing", 0x2500, 0x257F,
            "Block Elements", 0x2580, 0x259F,
            "Geometric Shapes", 0x25A0, 0x25FF,
            "Miscellaneous Symbols", 0x2600, 0x26FF,
            "Dingbats", 0x2700, 0x27BF,
            "Misc. Mathematical Symbols-A", 0x27C0, 0x27EF,
            "Supplemental Arrows-A", 0x27F0, 0x27FF,
            "Braille Patterns", 0x2800, 0x28FF,
            "Supplemental Arrows-B", 0x2900, 0x297F,
            "Misc. Mathematical Symbols-B", 0x2980, 0x29FF,
            "Supplemental Math Operators", 0x2A00, 0x2AFF,
            "Misc. Symbols and Arrows", 0x2B00, 0x2BFF,
            "Latin Extended-C", 0x2C60, 0x2C7F,
            "Supplemental Punctuation", 0x2E00, 0x2E7F,
            "Latin Extended-D", 0xA720, 0xA7FF,
            "Alphabetic Presentation Forms", 0xFB00, 0xFB4F,
            "Specials", 0xFFF0, 0xFFFD,
        };

        /// <summary>BMP code point ranges with Emoji_Presentation=Yes (emoji-data.txt): terminals draw them two cells wide.</summary>
        static readonly int[] Wide = {
            0x231A, 0x231B, 0x23E9, 0x23EC, 0x23F0, 0x23F0, 0x23F3, 0x23F3, 0x25FD, 0x25FE, 0x2614, 0x2615,
            0x2648, 0x2653, 0x267F, 0x267F, 0x2693, 0x2693, 0x26A1, 0x26A1, 0x26AA, 0x26AB, 0x26BD, 0x26BE,
            0x26C4, 0x26C5, 0x26CE, 0x26CE, 0x26D4, 0x26D4, 0x26EA, 0x26EA, 0x26F2, 0x26F3, 0x26F5, 0x26F5,
            0x26FA, 0x26FA, 0x26FD, 0x26FD, 0x2705, 0x2705, 0x270A, 0x270B, 0x2728, 0x2728, 0x274C, 0x274C,
            0x274E, 0x274E, 0x2753, 0x2755, 0x2757, 0x2757, 0x2795, 0x2797, 0x27B0, 0x27B0, 0x27BF, 0x27BF,
            0x2B1B, 0x2B1C, 0x2B50, 0x2B50, 0x2B55, 0x2B55,
        };

        /// <summary>True when a code point can stand in one grid cell (a visible character one cell wide).</summary>
        public static bool Offered(int cp) {
            if (cp < 0x20 || cp > 0xFFFD) {
                return false;
            }
            for (int i = 0; i < Wide.Length; i += 2) {
                if (cp >= Wide[i] && cp <= Wide[i + 1]) {
                    return false;
                }
            }
            switch (CharUnicodeInfo.GetUnicodeCategory((char)cp)) {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.Surrogate:
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.OtherNotAssigned:
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.EnclosingMark:
                case UnicodeCategory.SpacingCombiningMark:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                    return false;
            }
            return true;
        }

        /// <summary>The kind of a character in words ("Currency symbol", "Uppercase letter").</summary>
        public static string KindOf(int cp) {
            string n = CharUnicodeInfo.GetUnicodeCategory((char)cp).ToString();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < n.Length; i++) {
                if (i > 0 && char.IsUpper(n[i])) {
                    sb.Append(' ');
                    sb.Append(char.ToLowerInvariant(n[i]));
                } else {
                    sb.Append(n[i]);
                }
            }
            return sb.ToString();
        }

        /// <summary>The block a code point lies in (-1: none of Blocks).</summary>
        static int BlockOf(int cp) {
            for (int i = 0; i < Blocks.Length; i += 3) {
                if (cp >= (int)Blocks[i + 1] && cp <= (int)Blocks[i + 2]) {
                    return i / 3;
                }
            }
            return -1;
        }

        /// <summary>A code point from "U+20AC", "0x20AC", "20AC" (two to five hex digits) or one character; -1 for none.</summary>
        static int CodeOf(string s) {
            s = s.Trim();
            if (s.Length == 1) {
                return s[0];
            }
            string h = s;
            if (h.StartsWith("U+", StringComparison.OrdinalIgnoreCase) || h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                h = h.Substring(2);
            } else if (h.Length < 2 || h.Length > 5) {
                return -1;
            }
            int v;
            if (h.Length >= 1 && h.Length <= 5 && int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v <= 0xFFFD) {
                return v;
            }
            return -1;
        }

        /// <summary>Remembers inserted characters for the "Recently used" block.</summary>
        public static void Remember(string text) {
            for (int i = text.Length - 1; i >= 0; i--) {
                int cp = text[i];
                Recent.Remove(cp);
                Recent.Insert(0, cp);
            }
            while (Recent.Count > 32) {
                Recent.RemoveAt(Recent.Count - 1);
            }
        }

        /// <summary>Shows the dialog over all of Unicode (see Ask(app, encoding)).</summary>
        public static string Ask(UiApp app) {
            return Ask(app, null);
        }

        /// <summary>
        /// Shows the dialog; the text to insert (the collected characters, or the selected one when none were collected),
        /// null when cancelled. With an encoding that does not hold all of Unicode (TextEncoding.Repertoire) the dialog
        /// offers only its characters: first all of them, then the blocks that have some, and shows each one's bytes.
        /// </summary>
        public static string Ask(UiApp app, string encoding) {
            bool[] rep = encoding == null ? null : TextEncoding.Repertoire(encoding);
            Dialog d = new Dialog("Insert Character", 0, 0);
            int w = 68;                         // the design width (Dialog.Fit scales it to a narrow screen and back)
            int h = Math.Min(22, Math.Max(16, app.Screen.Height - 2));
            d.Center(w, h, app);
            int listW = Math.Max(16, w - 2 - 34 - 5);
            int gridX = 2 + listW + 2;
            int gridW = Math.Max(10, w - gridX - 2);
            InputLine search = new InputLine(12, 2, w - 15, "");
            d.Add(new Label(2, 2, "~S~earch", search));
            d.Add(search);
            int body = h - 11;
            ListBox blocks = new ListBox(2, 4, listW, body);
            CharGrid grid = new CharGrid(gridX, 4, gridW, body);
            Label info = new Label(2, 4 + body + 1, "", null);
            info.Width = w - 4;
            InputLine text = new InputLine(12, 4 + body + 3, w - 15, "");
            d.Add(new Label(2, 4 + body + 3, "~T~ext", text));
            List<int> shown = new List<int>();      // the block index of each list row (-1: Recently used, -3: the encoding)
            Func<int, bool> takes = delegate(int cp) { return Offered(cp) && (rep == null || rep[cp]); };
            Action showBlock = delegate() {
                grid.Chars.Clear();
                int b = blocks.SelectedIndex >= 0 && blocks.SelectedIndex < shown.Count ? shown[blocks.SelectedIndex] : -2;
                if (b == -1) {
                    for (int i = 0; i < Recent.Count; i++) {
                        if (takes(Recent[i])) {
                            grid.Chars.Add(Recent[i]);
                        }
                    }
                } else if (b == -3) {
                    for (int cp = 0x20; cp <= 0xFFFD; cp++) {
                        if (takes(cp)) {
                            grid.Chars.Add(cp);
                        }
                    }
                } else if (b >= 0) {
                    for (int cp = (int)Blocks[3 * b + 1]; cp <= (int)Blocks[3 * b + 2]; cp++) {
                        if (takes(cp)) {
                            grid.Chars.Add(cp);
                        }
                    }
                }
                grid.Select(0);
            };
            Action<string> fill = delegate(string f) {
                blocks.Items.Clear();
                shown.Clear();
                if (rep != null && f.Length == 0) {
                    shown.Add(-3);
                    blocks.Items.Add("All of " + TextEncoding.Label(encoding));
                }
                bool recent = false;
                for (int i = 0; i < Recent.Count; i++) {
                    recent = recent || takes(Recent[i]);
                }
                if (recent && f.Length == 0) {
                    shown.Add(-1);
                    blocks.Items.Add("Recently used");
                }
                for (int i = 0; i < Blocks.Length / 3; i++) {
                    bool some = rep == null;
                    for (int cp = (int)Blocks[3 * i + 1]; !some && cp <= (int)Blocks[3 * i + 2]; cp++) {
                        some = takes(cp);
                    }
                    if (some && (f.Length == 0 || ((string)Blocks[3 * i]).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)) {
                        shown.Add(i);
                        blocks.Items.Add((string)Blocks[3 * i]);
                    }
                }
                blocks.SelectedIndex = shown.Count > 0 ? 0 : -1;
                showBlock();
            };
            grid.SelectedIndexChanged += delegate(object sender, System.EventArgs args) {
                int i = ((NjTui.CharGrid)sender).SelectedIndex;
                int cp = i >= 0 && i < grid.Chars.Count ? grid.Chars[i] : -1;
                info.Text = cp < 0 ? "" : "U+" + cp.ToString("X4", CultureInfo.InvariantCulture) + "  " + (char)cp + "  " + KindOf(cp);
                if (cp >= 0 && rep != null) {
                    byte[] b = TextEncoding.EncodeBody(((char)cp).ToString(), encoding);
                    info.Text += "  " + TextEncoding.Label(encoding) + " " + BitConverter.ToString(b).Replace('-', ' ');
                }
            };
            blocks.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { showBlock(); grid.OnSelectedIndexChanged(); };
            search.TextChanged += delegate(object sender, System.EventArgs args) {
                int cp = CodeOf(search.Text);
                int b = cp >= 0 && takes(cp) ? BlockOf(cp) : -1;
                if (b < 0) {
                    fill(search.Text.Trim());
                    grid.OnSelectedIndexChanged();
                    return;
                }
                fill("");
                blocks.SelectedIndex = shown.IndexOf(b);
                showBlock();
                grid.Select(Math.Max(0, grid.Chars.IndexOf(cp)));
                grid.OnSelectedIndexChanged();
            };
            grid.ItemActivate += delegate(object sender, System.EventArgs args) {
                text.Text += grid.SelectedText;
                text.Pos = text.Text.Length;
            };
            search.Steers = blocks;
            fill("");
            grid.OnSelectedIndexChanged();
            d.Add(blocks);
            d.Add(grid);
            d.Add(info);
            d.Add(text);
            Button ok = new Button(w / 2 - 14, h - 3, "~I~nsert", 1);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(grid);
            app.Exec(d);
            if (d.Result != 1) {
                return null;
            }
            string r = text.Text.Length > 0 ? text.Text : grid.SelectedText;
            if (r.Length == 0) {
                return null;
            }
            Remember(r);
            return r;
        }
    }
}
