// A window around a TextBox (TextBox.cs): frame, scroll bar and the right-click menu. The IDE's registers, CPU, call
// stack, locals, watches, console, messages and Start page build on it.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window that shows text lines produced by a function (registers, CPU, call stack, locals, watches, console).</summary>
    public class TextView : Window {
        /// <summary>The text box that fills the window.</summary>
        public readonly TextBox Box;
        /// <summary>Where the workbench docks the pane</summary>
        public DockSite Site { get; set; } = DockSite.Right;

        /// <summary>Pane with a title and a text source.</summary>
        public TextView(UiApp app, string title, Func<List<string>> source) {
            App = app;
            Title = title;
            Box = new TextBox(0, 0, 1, 1, source);
            Box.App = app;
            Box.Host = this;
            Theme t = app.Theme;
            ColorRole = "tool";
            UseTheme(t);
            HelpContext = "window:" + title.ToLowerInvariant();
            VBar = true;
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        TextBox Fit() {
            Box.App = App;
            Box.Bounds = new Rect(Inner.X, Inner.Y, Inner.W, TextRows);
            return Box;
        }

        /// <summary>Gives the lines; called by Refresh (null: Lines are set directly).</summary>
        public Func<List<string>> Source {
            get { return Box.Source; }
            set { Box.Source = value; }
        }

        /// <summary>The lines shown.</summary>
        public List<string> Lines {
            get { return Box.Lines; }
            set { Box.Lines = value; }
        }

        /// <summary>The program's one list behaviour</summary>
        public ListNav Nav {
            get { return Box.Nav; }
        }

        /// <summary>A list with a selection; false: an output pane that only scrolls (console)</summary>
        public bool Pick {
            get { return Box.Pick; }
            set { Box.Pick = value; }
        }

        /// <summary>Keep the end visible (console)</summary>
        public bool Follow {
            get { return Box.Follow; }
            set { Box.Follow = value; }
        }

        /// <summary>Lines that differ from the last fetch get a "•" and bold text (registers, watches)</summary>
        public bool MarkChanges {
            get { return Box.MarkChanges; }
            set { Box.MarkChanges = value; }
        }

        /// <summary>RGB text color of line k (-1: the pane's), e.g. errors red in Messages</summary>
        public Func<int, int> LineRgb {
            get { return Box.LineRgb; }
            set { Box.LineRgb = value; }
        }

        /// <summary>The seal of line k at the right edge (null: no seals).</summary>
        public Func<int, Seal> LineSeal {
            get { return Box.LineSeal; }
            set { Box.LineSeal = value; }
        }

        /// <summary>Right click on a line (the line is selected first)</summary>
        public Func<int, Menu> LineMenu {
            get { return Box.LineMenu; }
            set { Box.LineMenu = value; }
        }

        /// <summary>Fetch the lines again before each paint</summary>
        public bool AutoRefresh {
            get { return Box.AutoRefresh; }
            set { Box.AutoRefresh = value; }
        }

        /// <summary>The first visible line.</summary>
        public int Top {
            get { return Box.FirstLine; }
            set { Box.FirstLine = value; }
        }

        /// <summary>The highlighted line (-1: none).</summary>
        public int Selected {
            get { return Box.Selected; }
            set { Box.Selected = value; }
        }

        /// <summary>Enter or double click on a line.</summary>
        public Action<int> Activate {
            get { return Box.Nav.Activate; }
            set { Box.Nav.Activate = value; }
        }

        /// <summary>Del on a line.</summary>
        public Action<int> DeleteLine {
            get { return Box.Nav.Delete; }
            set { Box.Nav.Delete = value; }
        }

        /// <summary>Selects a line and scrolls it into view (without taking the focus).</summary>
        public void ShowLine(int line) {
            Fit().ShowLine(line);
        }

        /// <summary>Brings the list's numbers up to date.</summary>
        protected void Sync() {
            Fit().Sync();
        }

        /// <summary>Adds a line at the end (a view without Source: a log that grows); with Follow the view stays at the end.</summary>
        public void Append(string line) {
            Fit().Append(line);
        }

        /// <summary>Fetches the lines again; with MarkChanges the lines that changed are remembered.</summary>
        public void Refresh() {
            Fit().Refresh();
        }

        /// <summary>Rows available for text (a view that adds rows of its own gives fewer).</summary>
        protected virtual int TextRows {
            get { return Inner.H; }
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Fit().VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Fit().SetVTop(top);
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>(App.Status);     // the program's keys, then the window's
            k.Add(new StatusItem("~Ctrl+F~ Find", "key:Ctrl+F"));
            k.Add(new StatusItem("~F3~ Next", "key:F3"));
            return k;
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return Fit().MenuAt(x, y);
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Fit().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Fit().OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Fit().OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
