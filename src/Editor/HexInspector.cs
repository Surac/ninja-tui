// A side panel around a HexInspectorBox (HexInspectorBox.cs), like the outline; it follows the hex view active last.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The data inspector as a side panel: a shell around a HexInspectorBox that follows the hex views.</summary>
    public sealed class HexInspector : Window {
        /// <summary>The inspector that fills the window.</summary>
        public readonly HexInspectorBox Box;
        HexWindow _view;                  // the hex view shown, or null

        /// <summary>An inspector on an app; it shows the last active hex view.</summary>
        public HexInspector(UiApp app) {
            App = app;
            Box = new HexInspectorBox(0, 0, 1, 1, delegate() {
                HexWindow h = View;
                return h != null ? h.Box : null;
            });
            Box.App = app;
            Box.Host = this;
            Title = "Inspector";
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "window:hexinspector";
            VBar = true;
        }

        /// <summary>The hex view the inspector reads: the active window if it is one, else the hex view active last.</summary>
        public HexWindow View {
            get {
                HexWindow h = App.ActiveWindow as HexWindow;
                if (h != null) {
                    _view = h;
                } else if (_view == null || !App.Windows.Contains(_view)) {
                    _view = null;
                    for (int i = App.Windows.Count - 1; i >= 0 && _view == null; i--) {
                        _view = App.Windows[i] as HexWindow;
                    }
                }
                return _view;
            }
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        HexInspectorBox Fit() {
            Box.App = App;
            Box.Bounds = Inner;
            return Box;
        }

        /// <summary>What the bytes from pos mean (name and value per line), read little or big endian.</summary>
        public static List<KeyValuePair<string, string>> Interpret(IList<byte> data, int pos, int selEnd, bool bigEndian) {
            return HexInspectorBox.Interpret(data, pos, selEnd, bigEndian);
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
