// A window around a MarkdownView (MarkdownView.cs): the view does the work, the window gives it a frame, a title and the
// scroll bars. HelpWindow (Help.cs) is this window over a help system.
using System;

namespace NjTui {

    /// <summary>A window that shows a Markdown page in a MarkdownView.</summary>
    public class MarkdownWindow : Window, ISplitView {
        /// <summary>The viewer that fills the window.</summary>
        public readonly MarkdownView View = new MarkdownView(0, 0, 1, 1);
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
            View.App = app;
            View.Host = this;
            View.TopicShown += delegate(HelpTopic topic) { Title = TitlePrefix + topic.Title; };
        }

        /// <summary>The box that holds the view or views, laid into the window as it is now.</summary>
        public SplitBox Splitter {
            get {
                if (_split == null) {
                    _split = new SplitBox(View);
                }
                _split.App = App;
                _split.Host = this;
                View.App = App;
                _split.Bounds = Inner;
                _split.Arrange();
                return _split;
            }
        }
        SplitBox _split;

        /// <summary>The view with the keys, laid into the window as it is now.</summary>
        protected MarkdownView Fit() {
            return (MarkdownView)Splitter.Current;
        }

        /// <summary>The topic shown, or null.</summary>
        public HelpTopic Topic {
            get { return Fit().Topic; }
        }

        /// <summary>The file of the page shown, or null.</summary>
        public string PagePath {
            get { return Fit().PagePath; }
        }

        /// <summary>Shows an external URL (status line)</summary>
        public Action<string> External {
            get { return View.External; }
            set { View.External = value; }
        }

        /// <summary>Opens a linked non-Markdown file at a line (0 = top)</summary>
        public Action<string, int> OpenFile {
            get { return View.OpenFile; }
            set { View.OpenFile = value; }
        }

        /// <summary>A page from a file is shown (after a link or Back): its path</summary>
        public event Action<string> PageShown {
            add { View.PageShown += value; }
            remove { View.PageShown -= value; }
        }

        /// <summary>Ctrl+E: edits the Markdown file of the page</summary>
        public Action<string> EditSource {
            get { return View.EditSource; }
            set { View.EditSource = value; }
        }

        /// <summary>Shows a topic; the one shown before goes to the history.</summary>
        public void Show(HelpTopic topic) {
            Fit().Show(topic);
        }

        /// <summary>Makes this window a live preview of an edited Markdown text.</summary>
        public void ShowLive(HelpTopic topic, Func<string> source) {
            Fit().ShowLive(topic, source);
        }

        /// <summary>Goes back to the previous topic (Alt+F1).</summary>
        public void Back() {
            Fit().Back();
        }

        /// <summary>Ctrl+F: asks for a text and finds it on the page.</summary>
        public void Find() {
            Fit().Find();
        }

        /// <summary>F3: the next match on the page (from the top when top).</summary>
        public void FindNext(bool top) {
            Fit().FindNext(top);
        }

        /// <summary>Plain text of the rendered page (tests).</summary>
        public string RenderedText() {
            return Fit().RenderedText();
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override void VScroll(out int total, out int top, out int visible) {
            Fit().VScroll(out total, out top, out visible);
        }

        /// <inheritdoc/>
        public override void HScroll(out int total, out int left, out int visible) {
            Fit().HScroll(out total, out left, out visible);
        }

        /// <inheritdoc/>
        public override void SetHLeft(int left) {
            Fit().ScrollSideways(left);
        }

        /// <inheritdoc/>
        public override void SetVTop(int top) {
            Fit().ScrollTo(top);
        }

        /// <summary>Scroll indicator.</summary>
        public override void DrawFrameExtras(Screen s) {
            int total, top, visible;
            Fit().VScroll(out total, out top, out visible);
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
