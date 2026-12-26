// A list of text lines produced by a function, as a control: the lines come from Source (again before each paint with
// AutoRefresh), a list with a selection (ListNav: keys, type-ahead, mouse, Enter, Del) or, with Pick off, an output
// pane that only scrolls (Follow keeps the end in view); MarkChanges marks lines that changed since the last fetch,
// LineRgb colours a line, LineMenu opens a menu on a right click. TextWindow (TextWindow.cs) is a window around it.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Text lines with a selection, or scrolling output, for a dialog or a window.</summary>
    public sealed class LineList : Control {
        /// <summary>Gives the lines; called by Refresh (null: Lines are set directly).</summary>
        public Func<List<string>> Source { get; set; }
        /// <summary>The lines shown.</summary>
        public List<string> Lines { get; set; } = new List<string>();
        /// <summary>The program's one list behaviour</summary>
        public readonly ListNav Nav = new ListNav();
        /// <summary>A list with a selection; false: an output pane that only scrolls (console)</summary>
        public bool Pick { get; set; } = true;
        /// <summary>Keep the end visible (console)</summary>
        public bool Follow { get; set; }
        /// <summary>Lines that differ from the last fetch get a "•" and bold text (registers, watches)</summary>
        public bool MarkChanges { get; set; }
        /// <summary>RGB text color of line k (-1: the control's), e.g. errors red</summary>
        public Func<int, int> LineRgb { get; set; }
        /// <summary>The seal of line k at the right edge (null: no seals); it keeps its colors when the line is selected.</summary>
        public Func<int, Seal> LineSeal { get; set; }
        /// <summary>Right click on a line (the line is selected first)</summary>
        public Func<int, Menu> LineMenu { get; set; }
        /// <summary>Sees a key before the box does; true when it took it.</summary>
        public Func<KeyEvent, bool> KeyHook { get; set; }
        /// <summary>True when one click on line k activates it at once (a link); null: a double click does.</summary>
        public Func<int, bool> ClickActivates { get; set; }
        /// <summary>Fetch the lines again before each paint</summary>
        public bool AutoRefresh { get; set; }
        HashSet<int> _changed = new HashSet<int>();

        /// <summary>A text box at a position with a size in cells.</summary>
        public LineList(int x, int y, int w, int h, Func<List<string>> source) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Source = source;
            Nav.Label = delegate(int k) { return k < Lines.Count ? Lines[k] : null; };
        }

        /// <summary>The first visible line.</summary>
        public int FirstLine {
            get { return Nav.Top; }
            set { Nav.Top = value; }
        }

        /// <summary>The highlighted line (-1: none).</summary>
        public int Selected {
            get { return Nav.Selected; }
            set { Nav.Selected = value; }
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect Area {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
        }

        /// <summary>Lines that fit.</summary>
        public int Rows {
            get { return Math.Max(0, Area.H); }
        }

        /// <summary>Brings the list's numbers up to date.</summary>
        public void Sync() {
            Nav.Count = Lines.Count;
            Nav.Rows = Math.Max(1, Rows);
        }

        /// <summary>Selects a line and scrolls it into view (without taking the focus).</summary>
        public void ShowLine(int line) {
            Sync();
            Nav.Selected = line;
            Nav.Fit(true);
        }

        /// <summary>Vertical scroll range: the lines.</summary>
        public void VScroll(out int total, out int top, out int visible) {
            total = Lines.Count;
            top = FirstLine;
            visible = Rows;
        }

        /// <summary>Scrolls by a bar.</summary>
        public void SetVTop(int top) {
            Sync();
            FirstLine = top;
            Nav.Fit(false);
        }

        /// <summary>Adds a line at the end (no Source: a log that grows); with Follow the view stays at the end.</summary>
        public void Append(string line) {
            Lines.Add(line ?? "");
            if (Follow) {
                FirstLine = Math.Max(0, Lines.Count - Rows);
            }
        }

        /// <summary>Fetches the lines again; with MarkChanges the lines that changed are remembered.</summary>
        public void Refresh() {
            if (Source != null) {
                List<string> old = Lines;
                Lines = Source();
                if (MarkChanges) {
                    _changed.Clear();
                    for (int i = 0; i < Lines.Count && old.Count > 0; i++) {
                        if (i >= old.Count || old[i] != Lines[i]) {
                            _changed.Add(i);
                        }
                    }
                }
            }
            if (Follow) {
                FirstLine = Math.Max(0, Lines.Count - Rows);
            }
            if (Selected >= Lines.Count) {
                Selected = Lines.Count - 1;
            }
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            if (!Area.Contains(x, y)) {
                return null;
            }
            int k = FirstLine + y - Area.Y;
            if (k >= Lines.Count) {
                k = -1;
            }
            Selected = k;
            if (LineMenu != null) {
                return LineMenu(k);
            }
            Menu m = new Menu("Lines");
            m.Add("~C~opy", "Ctrl+C", null, "the selected line to the clipboard").Do(Copy).When(delegate() { return Selected >= 0; });
            m.Separator();
            m.Add("~F~ind...", "Ctrl+F", null, "search for text").Do(AskFind);
            return m;
        }

        string _find = "";              // the text asked for last

        /// <summary>Copies the selected line.</summary>
        public void Copy() {
            if (Selected >= 0 && Selected < Lines.Count) {
                TextClipboard.Set(Lines[Selected]);
            }
        }

        /// <summary>Asks for a text and selects the next line that has it.</summary>
        public void AskFind() {
            string x = App.InputBox("Find", "~T~ext", _find);
            if (x == null || x.Length == 0) {
                return;
            }
            _find = x;
            FindNext(false);
        }

        /// <summary>Selects the next (or previous) line with the text asked for, around the end; without one it asks.</summary>
        public void FindNext(bool back) {
            if (_find.Length == 0) {
                AskFind();
                return;
            }
            Sync();
            for (int i = 1; i <= Lines.Count; i++) {
                int k = ((Math.Max(Selected, 0) + (back ? -i : i)) % Lines.Count + Lines.Count) % Lines.Count;
                if (Lines[k].IndexOf(_find, StringComparison.OrdinalIgnoreCase) >= 0) {
                    ShowLine(k);
                    return;
                }
            }
            App.Message = "Not found: " + _find;
        }

        /// <summary>Draws the lines; the selected one in the list selection colours.</summary>
        public override void Draw(Screen s) {
            if (AutoRefresh) {
                Refresh();
            }
            Sync();
            Nav.Fit(false);
            Rect r = Area;
            Theme t = App.Theme;
            for (int y = 0; y < Rows; y++) {
                int k = FirstLine + y;
                byte a = ListNav.RowAttr(t, Pick && k == Selected && k < Lines.Count, Focused, t.Tool);
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', a);
                if (k < Lines.Count) {
                    string txt = Lines[k].Replace('\t', ' ');
                    s.Text(r.X + 1, r.Y + y, txt, a);
                    int rgb = LineRgb != null && !(Pick && k == Selected && Focused) ? LineRgb(k) : -1;
                    for (int i = 0; rgb >= 0 && i < txt.Length && i + 1 < r.W; i++) {
                        s.SetFgRgb(r.X + 1 + i, r.Y + y, rgb);
                    }
                    if (_changed.Contains(k)) {
                        s.Put(r.X, r.Y + y, '•', a);
                        for (int i = 0; i < txt.Length && i + 1 < r.W; i++) {
                            s.SetStyle(r.X + 1 + i, r.Y + y, Screen.StyleBold);
                        }
                    }
                    if (LineSeal != null && r.W > 1) {
                        s.PutSeal(r.X + r.W - 1, r.Y + y, LineSeal(k));
                    }
                }
            }
        }

        /// <summary>The list keys (see ListNav); an output pane only scrolls.</summary>
        public override bool OnKey(KeyEvent e) {
            if (KeyHook != null && KeyHook(e)) {
                return true;
            }
            Sync();
            if (e.Code == KeyCode.F3 && !e.Ctrl && !e.Alt) {
                FindNext(e.Shift);
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && char.ToUpperInvariant(e.Ch) == 'F') {
                AskFind();
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && char.ToUpperInvariant(e.Ch) == 'C' && Pick) {
                Copy();
                return true;
            }
            if (Pick) {
                return Nav.Key(e);
            }
            int h = Nav.Rows;
            switch (e.Code) {
                case KeyCode.Up: Nav.Scroll(-1); return true;
                case KeyCode.Down: Nav.Scroll(1); return true;
                case KeyCode.PgUp: Nav.Scroll(-Math.Max(1, h - 1)); return true;
                case KeyCode.PgDn: Nav.Scroll(Math.Max(1, h - 1)); return true;
                case KeyCode.Home: Nav.Scroll(-Lines.Count); return true;
                case KeyCode.End: Nav.Scroll(Lines.Count); return true;
            }
            return false;
        }

        /// <summary>The list mouse (see ListNav): the wheel scrolls, a click selects, a double click opens.</summary>
        public override bool OnMouse(KeyEvent e) {
            Sync();
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                return Nav.Mouse(e, -1);
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Area.Contains(e.X, e.Y) && ClickActivates != null && Nav.Activate != null) {
                int k = FirstLine + e.Y - Area.Y;
                if (k < Lines.Count && ClickActivates(k)) {
                    Selected = k;
                    Nav.Activate(k);
                    return true;
                }
            }
            if (Pick && e.Mouse == MouseKind.Press && e.Button == 0 && Area.Contains(e.X, e.Y)) {
                return Nav.Mouse(e, e.Y - Area.Y);
            }
            return false;
        }
    }
}
