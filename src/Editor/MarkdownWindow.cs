// A window around a MarkdownView (MarkdownView.cs): the view does the work, the window gives it a frame, a title and the
// scroll bars. HelpWindow (Help.cs) is this window over a help system.
using System;

namespace NjTui {

    /// <summary>A window that shows a Markdown page in a MarkdownView.</summary>
    public class MarkdownWindow : Window, ISplitView {
        /// <summary>The first view, laid into the window: where the program sets up what it shows and listens.</summary>
        public MarkdownView View {
            get { return (MarkdownView)Splitter.First; }
        }
        readonly MarkdownView _first = new MarkdownView(0, 0, 1, 1);
        /// <summary>The window title whatever page is shown (null: TitlePrefix and the page title).</summary>
        public string FixedTitle { get; set; }

        /// <summary>The window title is this and the page title</summary>
        public string TitlePrefix { get; set; } = "";

        /// <summary>An empty page; show a topic with Show or ShowLive.</summary>
        public MarkdownWindow(UiApp app) {
            App = app;
            VBar = true;
            HBar = true;
            Title = "Markdown";
            ColorRole = "tool";
            UseTheme(app.Theme);
            HelpContext = "help:using";
            _first.App = app;
            _first.Host = this;
            _first.TopicShown += delegate(HelpTopic topic) { Title = FixedTitle ?? TitlePrefix + topic.Title; };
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
        public MarkdownView Current {
            get { return (MarkdownView)Splitter.Current; }
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Current.VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void HScroll(out int total, out int left, out int visible) {
            Current.HScroll(out total, out left, out visible);
        }

        /// <inheritdoc/>
        public override void SetHLeft(int left) {
            Current.ScrollSideways(left);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Current.ScrollTo(top);
        }

        /// <summary>Scroll indicator.</summary>
        public override void DrawFrameExtras(Screen s) {
            int total, top, visible;
            Current.VScroll(out total, out top, out visible);
            if (total > visible) {
                string p = " " + (top + 1) + "/" + total + " ";
                s.Text(Bounds.X + Bounds.W - p.Length - 2, Bounds.Y + Bounds.H - 1, p, FrameAttr);
            }
        }

        /// <summary>The view takes the keys; Esc closes.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Esc) {
                App.CloseWindow(this);
                return true;
            }
            return Splitter.OnKey(e) || e.Code == KeyCode.Enter;
        }

        /// <summary>The view takes the wheel and clicks on its page, the window the rest.</summary>
        public override bool OnMouse(KeyEvent e) {
            bool wheel = e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown;
            if (wheel || e.Mouse == MouseKind.Press && Inner.Contains(e.X, e.Y) && !Dragging) {
                return Splitter.OnMouse(e);
            }
            return base.OnMouse(e);
        }
    }
}
