// A window around a HexBox (HexBox.cs): title, scroll bar, status line, footer keys, saving on close and the way back
// to the edit window whose text it shows. HexInspector shows what the bytes at the cursor mean.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>The hex editor window: a shell around a HexBox.</summary>
    public sealed class HexWindow : Window, ISplitView {
        /// <summary>The first view, laid into the window: where the program sets up what it shows and listens.</summary>
        public HexBox Box {
            get { return (HexBox)Splitter.First; }
        }
        readonly HexBox _first = new HexBox(0, 0, 1, 1);
        /// <summary>The edit window this view stands for (its text as the bytes of its file), or null</summary>
        public EditorWindow Source { get; set; }

        /// <summary>Hex window on an app.</summary>
        public HexWindow(UiApp app) {
            App = app;
            _first.App = app;
            _first.Host = this;
            Title = "Hex";
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:hex";
            VBar = true;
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
        public HexBox Current {
            get { return (HexBox)Splitter.Current; }
        }

        /// <summary>Loads a file's bytes.</summary>
        public void Load(string path) {
            _first.Load(path);
            UpdateTitle();
        }

        /// <summary>Shows the text of an edit window as the bytes Save would write (its encoding and line ends).</summary>
        public void LoadText(EditorWindow e) {
            Source = e;
            _first.SetData(e.Current.FileBytes(), e.Current.FileName, e.Current.Format.Encoding);
            UpdateTitle();
        }

        /// <summary>The title: "Hex - name", with the edit window's name when it stands for one.</summary>
        public void UpdateTitle() {
            Title = "Hex - " + (_first.FileName != null ? Path.GetFileName(_first.FileName) : Source != null ? Source.Title : "untitled");
        }

        /// <summary>Asks to save changed bytes before closing, also when the view stands for an edit window.</summary>
        public override bool CanClose() {
            if (!_first.Modified) {
                return true;
            }
            int r = App.MessageBox("Unsaved Changes", "Save the changes to " + (_first.FileName != null ? System.IO.Path.GetFileName(_first.FileName) : Title) + "?", "~S~ave", "~D~on't Save", "Cancel");
            if (r != 0) {
                if (r == 1) {
                    _first.Modified = false;        // a second question would follow when the window is removed
                }
                return r == 1;
            }
            bool open = Source != null && App.Windows.Contains(Source);
            if (_first.FileName == null) {
                if (open) {                         // a text without a file: the bytes go back to it, which asks for a name
                    Source.Current.SetText(_first.BytesText());
                    Source.Current.Modified = true;
                    _first.Modified = false;
                }
                return open;
            }
            if (!Current.Save()) {
                return false;
            }
            if (open && Source.Current.FileName == _first.FileName) {
                Source.Current.SetText(_first.BytesText());
                Source.Current.Modified = false;
            }
            return true;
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
        public override string StatusInfo() {
            return Current.StatusText();
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            return Current.FooterItems();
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
