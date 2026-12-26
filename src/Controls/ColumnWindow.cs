// A window around a ColumnBox (ColumnBox.cs): title, status line and the right-click menu. The trace window builds on it.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window with a table of text: a shell around a ColumnBox.</summary>
    public class ColumnWindow : Window {
        /// <summary>The table that fills the window.</summary>
        public ColumnBox Box {
            get { return Fit(); }
        }
        readonly ColumnBox _box;

        /// <summary>A viewer under a title with columns; set Count and Rows before it is drawn.</summary>
        public ColumnWindow(UiApp app, string title, params TextColumn[] columns) {
            App = app;
            _box = new ColumnBox(0, 0, 1, 1, columns);
            _box.App = app;
            _box.Host = this;
            Title = title;
            ColorRole = "tool";
            UseTheme(app.Theme);
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        ColumnBox Fit() {
            _box.App = App;
            _box.Bounds = Inner;
            return _box;
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Fit().OnKeyFirst(e);
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return Fit().MenuAt(x, y);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Box.StatusText();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Fit().DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Fit().OnKey(e) || base.OnKey(e);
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
