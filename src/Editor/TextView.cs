// A pane of text lines produced by a function (the IDE's registers, CPU, call stack, locals, watches, console,
// messages, Solution Explorer and Start page build on it): the lines come from Source (again before each paint with
// AutoRefresh), a list with a selection (ListNav: keys, type-ahead, mouse, Enter, Del) or, with Pick off, an output
// pane that only scrolls (Follow keeps the end in view); MarkChanges marks lines that changed since the last fetch,
// LineRgb colours a line, LineMenu opens a menu on a right click.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window that shows text lines produced by a function (registers, CPU, call stack, locals, watches, console).</summary>
    public class TextView : Window {
        /// <summary>Gives the lines; called by Refresh (null: Lines are set directly).</summary>
        public Func<List<string>> Source;
        /// <summary>The lines shown.</summary>
        public List<string> Lines = new List<string>();
        /// <summary>the program's one list behaviour</summary>
        public readonly ListNav Nav = new ListNav();
        /// <summary>a list with a selection; false: an output pane that only scrolls (console)</summary>
        public bool Pick = true;
        /// <summary>keep the end visible (console)</summary>
        public bool Follow;
        /// <summary>lines that differ from the last fetch get a "•" and bold text (registers, watches)</summary>
        public bool MarkChanges;
        /// <summary>RGB text color of line k (-1: the pane's), e.g. errors red in Messages</summary>
        public Func<int, int> LineRgb;
        /// <summary>The seal of line k at the right edge (null: no seals); it keeps its colors when the line is selected.</summary>
        public Func<int, Seal> LineSeal;
        HashSet<int> _changed = new HashSet<int>();

        /// <summary>The first visible line.</summary>
        public int Top {
            get { return Nav.Top; }
            set { Nav.Top = value; }
        }

        /// <summary>The highlighted line (-1: none).</summary>
        public int Selected {
            get { return Nav.Selected; }
            set { Nav.Selected = value; }
        }

        /// <summary>Enter or double click on a line.</summary>
        public Action<int> Activate {
            get { return Nav.Activate; }
            set { Nav.Activate = value; }
        }

        /// <summary>Del on a line.</summary>
        public Action<int> DeleteLine {
            get { return Nav.Delete; }
            set { Nav.Delete = value; }
        }

        /// <summary>Selects a line and scrolls it into view (without taking the focus).</summary>
        public void ShowLine(int line) {
            Sync();
            Nav.Selected = line;
            Nav.Fit(true);
        }
        /// <summary>right click on a line (the line is selected first)</summary>
        public Func<int, Menu> LineMenu;
        /// <summary>fetch the lines again before each paint</summary>
        public bool AutoRefresh;
        /// <summary>where the workbench docks the pane</summary>
        public DockSite Site = DockSite.Right;

        /// <summary>Pane with a title and a text source.</summary>
        public TextView(UiApp app, string title, Func<List<string>> source) {
            App = app;
            Title = title;
            Source = source;
            Theme t = app.Theme;
            ColorRole = "tool";
            UseTheme(t);
            HelpContext = "window:" + title.ToLowerInvariant();
            VBar = true;
            Nav.Label = delegate(int k) { return k < Lines.Count ? Lines[k] : null; };
        }

        /// <summary>Brings the list's numbers up to date.</summary>
        protected void Sync() {
            Nav.Count = Lines.Count;
            Nav.Rows = Math.Max(1, TextRows);
        }

        /// <summary>Vertical scroll bar: the lines of the pane.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            total = Lines.Count;
            top = Top;
            visible = TextRows;
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetVTop(int top) {
            Sync();
            Top = top;
            Nav.Fit(false);
        }

        /// <summary>Adds a line at the end (a view without Source: a log that grows); with Follow the view stays at the end.</summary>
        public void Append(string line) {
            Lines.Add(line ?? "");
            if (Follow) {
                Top = Math.Max(0, Lines.Count - TextRows);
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
                Top = Math.Max(0, Lines.Count - TextRows);
            }
            if (Selected >= Lines.Count) {
                Selected = Lines.Count - 1;
            }
        }

        /// <summary>Rows available for text.</summary>
        protected virtual int TextRows {
            get { return Inner.H; }
        }

        /// <summary>Right click: the line under the pointer gets selected, its menu opens.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (LineMenu == null || !Inner.Contains(x, y)) {
                return null;
            }
            int k = Top + y - Inner.Y;
            if (k >= Lines.Count) {
                k = -1;
            }
            Selected = k;
            return LineMenu(k);
        }

        /// <summary>Draws the lines; the selected one in the list selection colours.</summary>
        public override void DrawContent(Screen s) {
            if (AutoRefresh) {
                Refresh();
            }
            Sync();
            Nav.Fit(false);
            Rect r = Inner;
            Theme t = App.Theme;
            for (int y = 0; y < TextRows; y++) {
                int k = Top + y;
                byte a = ListNav.RowAttr(t, Pick && k == Selected && k < Lines.Count, Active, t.Tool);
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', a);
                if (k < Lines.Count) {
                    string txt = Lines[k].Replace('\t', ' ');
                    s.Text(r.X + 1, r.Y + y, txt, a);
                    int rgb = LineRgb != null && !(Pick && k == Selected && Active) ? LineRgb(k) : -1;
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
            Sync();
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
            if (Pick && e.Mouse == MouseKind.Press && e.Button == 0 && Inner.Contains(e.X, e.Y) && !Dragging) {
                return Nav.Mouse(e, e.Y - Inner.Y);
            }
            return base.OnMouse(e);
        }
    }
}
