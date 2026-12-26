// A window around a SheetBox (SheetBox.cs): title, scroll bars, status line and the right-click menu.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A window with a sheet of cells: a shell around a SheetBox.</summary>
    public class SheetWindow : Window, ISplitView {
        /// <summary>The first view, laid into the window: where the program sets up what it shows and listens.</summary>
        public SheetBox Box {
            get { return (SheetBox)Splitter.First; }
        }
        readonly SheetBox _first = new SheetBox(0, 0, 1, 1);

        /// <summary>A sheet with a title; set Model before it is drawn.</summary>
        public SheetWindow(UiApp app, string title) {
            App = app;
            _first.App = app;
            _first.Host = this;
            Title = title;
            ColorRole = "tool";
            UseTheme(app.Theme);
            VBar = true;
            HBar = true;
            BarsAlways = true;
        }

        /// <summary>The box that holds the view or views, laid into the window as it is now.</summary>
        public SplitBox Splitter {
            get {
                if (_split == null) {
                    _split = new SplitBox(_first);
                }
                _split.App = App;
                _split.Host = this;
                _first.App = App;
                _split.Bounds = Inner;
                _split.Arrange();
                return _split;
            }
        }
        SplitBox _split;

        /// <summary>The view with the keys, laid into the window as it is now.</summary>
        public SheetBox Current {
            get { return (SheetBox)Splitter.Current; }
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Current.VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Current.SetVTop(top);
        }

        /// <inheritdoc/>
        public override void HScroll(out int total, out int left, out int visible) {
            Current.HScroll(out total, out left, out visible);
        }

        /// <inheritdoc/>
        public override void SetHLeft(int left) {
            Current.SetHLeft(left);
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Current.OnKeyFirst(e);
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
            return Current.MenuAt(x, y);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return _first.StatusText();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Splitter.OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Splitter.OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }
    }
}
