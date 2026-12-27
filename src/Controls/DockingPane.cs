// A docked pane that behaves like a dialog: any number of controls with focus, Tab order, hot keys and anchors, in a
// window of the dock system (left, right, bottom, editor area, floating, tabbed). The Solution Explorer, Breakpoints and
// Watches panes are single-control panes of this kind; a pane with several controls is built the same way as a dialog.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window of the workbench whose content is a list of controls.</summary>
    public class DockingPane : ControlSurface {
        /// <summary>Where the workbench docks the pane</summary>
        public DockSite Site { get; set; } = DockSite.Right;
        /// <summary>What Refresh does: fetch the data again (called before each paint when AutoRefresh is set)</summary>
        public Action Refreshing { get; set; }
        /// <summary>Calls Refreshing before each paint.</summary>
        public bool AutoRefresh { get; set; }
        /// <summary>Tab on the last control wraps to the first; false: the key goes on to the next window</summary>
        public bool TabCycles { get; set; } = true;
        int _designW = -1;                              // the inner size the controls were placed for (the size at the first paint when not set)
        int _designH = -1;

        /// <summary>Pane with a title; the controls are added like those of a dialog, placed for an inner size of w by h columns and rows.</summary>
        public DockingPane(UiApp app, string title, int w, int h) {
            App = app;
            Title = title;
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "window:" + title.ToLowerInvariant();
            _designW = w;
            _designH = h;
        }

        /// <summary>The pane shows the focus of its control only while it is the active window.</summary>
        public override bool FocusShown {
            get { return Active; }
        }

        /// <summary>Brings the pane's data up to date (a subclass overrides it); the default runs Refreshing.</summary>
        public virtual void Refresh() {
            if (Refreshing != null) {
                Refreshing();
            }
        }

        /// <summary>Adds a control; its position and size are those it has now (control coordinates: 1,1 is the first inner cell).</summary>
        public override Control Add(Control c) {
            Place(c);
            return base.Add(c);
        }

        /// <inheritdoc/>
        internal override void Place(Control c) {
            c.DesignRX = c.Left;
            c.DesignRY = c.Top;
            c.DesignW = c.Width;
            c.DesignH = c.Height;
        }

        /// <summary>
        /// Places the controls by their anchors for the current inner size and gives them their screen positions (also done
        /// before each paint; keys and mouse use it first, so they work before the first paint).
        /// </summary>
        public void Arrange() {
            if (Controls.Count > 0) {
                VBar = ContentRows() > Bounds.H - 2;       // a window that draws itself decides about its bar
            }
            LayoutControls();
            for (int i = 0; i < Controls.Count; i++) {
                Controls[i].Layout();
            }
        }

        /// <summary>Places the controls by their anchors for the current inner size.</summary>
        void LayoutControls() {
            Rect r = Inner;
            int dx = _designW > 0 ? r.W - _designW : 0;
            int dy = _designH > 0 ? r.H - _designH : 0;
            for (int i = 0; i < Controls.Count; i++) {
                Control c = Controls[i];
                bool l = (c.Anchor & Anchor.Left) != 0, rt = (c.Anchor & Anchor.Right) != 0;
                bool t = (c.Anchor & Anchor.Top) != 0, b = (c.Anchor & Anchor.Bottom) != 0;
                int x = c.DesignRX, y = c.DesignRY, w = c.DesignW, h = c.DesignH;
                if (rt && l) {
                    w = Math.Max(1, w + dx);
                } else if (rt) {
                    x += dx;
                }
                if (b && t) {
                    h = Math.Max(1, h + dy);
                } else if (b) {
                    y += dy;
                }
                c.Left = x;
                c.Top = y;
                c.Width = w;
                c.Height = h;
            }
        }

        /// <summary>Scroll bar state: the content taller than the pane scrolls.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            total = ContentRows();
            top = ScrollY;
            visible = Math.Max(1, Inner.H);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            ScrollY = Math.Max(0, Math.Min(top, Math.Max(0, ContentRows() - Inner.H)));
        }

        /// <summary>Lays the controls out and draws them, the focused one last.</summary>
        public override void DrawContent(Screen s) {
            if (AutoRefresh) {
                Refresh();
            }
            Arrange();
            ScrollToFocus();
            for (int i = 0; i < Controls.Count; i++) {
                Controls[i].Layout();
                if (Controls[i] != Focus) {
                    Controls[i].DrawState(s);
                }
            }
            if (Focus != null) {
                Focus.DrawState(s);
            }
        }

        /// <summary>Keys: Tab leaves the pane at its last control when TabCycles is off; everything else as in a dialog.</summary>
        public override bool OnKey(KeyEvent e) {
            Arrange();
            if (!TabCycles && e.Code == KeyCode.Tab && Controls.Count > 0) {
                int at = ControlList.IndexOf(Focus);
                int last = -1, first = -1;
                for (int i = 0; i < Controls.Count; i++) {
                    if (Controls[i].Focusable) {
                        first = first < 0 ? i : first;
                        last = i;
                    }
                }
                if (!e.Shift && at == last || e.Shift && at == first) {
                    return false;
                }
            }
            return base.OnKey(e);
        }

        /// <summary>Mouse inside the content goes to the controls; the frame keeps its own mouse (move, size, close, scroll bar).</summary>
        public override bool OnMouse(KeyEvent e) {
            Arrange();
            if (Inner.Contains(e.X, e.Y) && !Dragging && RouteMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
