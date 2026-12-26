// A window around a LineList (LineList.cs): frame, scroll bar and the right-click menu. The IDE's registers, CPU, call
// stack, locals, watches, console, messages and Start page build on it.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window that shows text lines produced by a function (registers, CPU, call stack, locals, watches, console).</summary>
    public class TextWindow : Window {
        /// <summary>The text box that fills the window.</summary>
        public LineList Box {
            get { return Fit(); }
        }
        readonly LineList _box;
        /// <summary>Where the workbench docks the pane</summary>
        public DockSite Site { get; set; } = DockSite.Right;

        /// <summary>Pane with a title and a text source.</summary>
        public TextWindow(UiApp app, string title, Func<List<string>> source) {
            App = app;
            Title = title;
            _box = new LineList(0, 0, 1, 1, source);
            _box.App = app;
            _box.Host = this;
            Theme t = app.Theme;
            ColorRole = "tool";
            UseTheme(t);
            HelpContext = "window:" + title.ToLowerInvariant();
            VBar = true;
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        LineList Fit() {
            _box.App = App;
            _box.Bounds = new Rect(Inner.X, Inner.Y, Inner.W, TextRows);
            return _box;
        }

        /// <summary>Brings the list's numbers up to date.</summary>
        protected void Sync() {
            Fit().Sync();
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
