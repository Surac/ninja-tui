// A pane of text lines produced by a function (the IDE's registers, CPU, call stack, locals, watches, console,
// messages, Solution Explorer and Start page build on it): the lines come from Source (again before each paint with
// AutoRefresh), a list with a selection (ListNav: keys, type-ahead, mouse, Enter, Del) or, with Pick off, an output
// pane that only scrolls (Follow keeps the end in view); MarkChanges marks lines that changed since the last fetch,
// LineRgb colours a line, LineMenu opens a menu on a right click.
using System;
using System.Collections.Generic;

namespace NjTui {

    // A window that shows text lines produced by a function (registers, CPU, call stack, locals, watches, console).
    public class TextView : Window {
        public Func<List<string>> Source;
        public List<string> Lines = new List<string>();
        public readonly ListNav Nav = new ListNav();     // the program's one list behaviour
        public bool Pick = true;        // a list with a selection; false: an output pane that only scrolls (console)
        public bool Follow;             // keep the end visible (console)
        public bool MarkChanges;        // lines that differ from the last fetch get a "•" and bold text (registers, watches)
        public Func<int, int> LineRgb;  // RGB text color of line k (-1: the pane's), e.g. errors red in Messages
        HashSet<int> _changed = new HashSet<int>();

        // The first visible line.
        public int Top {
            get { return Nav.Top; }
            set { Nav.Top = value; }
        }

        // The highlighted line (-1: none).
        public int Selected {
            get { return Nav.Selected; }
            set { Nav.Selected = value; }
        }

        // Enter or double click on a line.
        public Action<int> Activate {
            get { return Nav.Activate; }
            set { Nav.Activate = value; }
        }

        // Del on a line.
        public Action<int> DeleteLine {
            get { return Nav.Delete; }
            set { Nav.Delete = value; }
        }

        // Selects a line and scrolls it into view (without taking the focus).
        public void ShowLine(int line) {
            Sync();
            Nav.Selected = line;
            Nav.Fit(true);
        }
        public Func<int, Menu> LineMenu;    // right click on a line (the line is selected first)
        public bool AutoRefresh;        // fetch the lines again before each paint
        public DockSite Site = DockSite.Right;  // where the workbench docks the pane

        // Pane with a title and a text source.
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

        // Brings the list's numbers up to date.
        protected void Sync() {
            Nav.Count = Lines.Count;
            Nav.Rows = Math.Max(1, TextRows);
        }

        // Vertical scroll bar: the lines of the pane.
        public override void VScroll(out int total, out int top, out int visible) {
            total = Lines.Count;
            top = Top;
            visible = TextRows;
        }

        // Scrolls by the bar.
        public override void SetVTop(int top) {
            Sync();
            Top = top;
            Nav.Fit(false);
        }

        // Fetches the lines again; with MarkChanges the lines that changed are remembered.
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

        // Rows available for text.
        protected virtual int TextRows {
            get { return Inner.H; }
        }

        // Right click: the line under the pointer gets selected, its menu opens.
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

        // Draws the lines; the selected one in the list selection colours.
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
                }
            }
        }

        // The list keys (see ListNav); an output pane only scrolls.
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

        // The list mouse (see ListNav): the wheel scrolls, a click selects, a double click opens.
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
