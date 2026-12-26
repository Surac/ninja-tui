// A window around a TermBox (TermBox.cs): the box does the work, the window gives it a frame, a title, the scroll bar
// and the right-click menu, and passes the keys on before the program's bindings.
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A terminal emulator window.</summary>
    public sealed class TermWindow : Window {
        /// <summary>The terminal that fills the window.</summary>
        public readonly TermBox Box = new TermBox(0, 0, 80, 24);

        /// <summary>A terminal window, not connected yet.</summary>
        public TermWindow(UiApp app) {
            App = app;
            Title = "Terminal";
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "window:termwindow";
            VBar = true;
            Box.App = app;
            Box.Host = this;
            Box.BackspaceDel = true;
            Box.TitleChanged += delegate(string title) { Title = title; };
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        TermBox Fit() {
            Box.App = App;
            Box.Bounds = Inner;
            Box.Width = Inner.W;
            Box.Height = Inner.H;
            return Box;
        }

        /// <summary>Connects the terminal as a profile says; false (with a message box) when the link fails.</summary>
        public bool Connect(TermProfile p) {
            return Fit().Connect(p);
        }

        /// <inheritdoc/>
        public override void Resized() {
            Fit().Update();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Fit().DrawState(s);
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
        public override bool OwnsRightClick(int x, int y) {
            return Fit().OwnsMouse();
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return App.Modal.Count == 0 && Fit().KeyFirst(e);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Box.LineMode && Fit().OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            return Fit().OnMouse(e) || base.OnMouse(e);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Box.StatusText();
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Box.FooterItems();
        }

        /// <inheritdoc/>
        public override bool CanClose() {
            Box.Close();
            return true;
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return Box.OptionsMenu();
        }
    }
}
