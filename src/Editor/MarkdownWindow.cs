// A window for a Markdown page: the laid out page with scrolling, search, links and history, and a live preview of a
// text that is being edited. HelpWindow (Help.cs) is this window over a help system.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>
    /// A window that shows a Markdown page: it scrolls, searches, follows links to anchors and files and goes back; with
    /// ShowLive it follows a text while it is edited.
    /// </summary>
    public class MarkdownWindow : Window {
        HelpTopic _topic;
        readonly List<HelpTopic> _history = new List<HelpTopic>();
        /// <summary>The text control that shows the topic (read-only).</summary>
        public readonly RichMemo Page = new RichMemo(0, 0, 1, 1);
        /// <summary>shows an external URL (status line)</summary>
        public Action<string> External;
        /// <summary>opens a linked non-Markdown file at a line (0 = top)</summary>
        public Action<string, int> OpenFile;
        /// <summary>a page from a file is shown (after a link or Back): its path</summary>
        public Action<string> PageShown;
        /// <summary>the window title is this and the page title</summary>
        public string TitlePrefix = "";

        /// <summary>The file of the page shown, or null.</summary>
        public string PagePath {
            get { return _topic != null ? _topic.SourcePath : null; }
        }
        /// <summary>Ctrl+E: edits the Markdown file of the page</summary>
        public Action<string> EditSource;
        /// <summary>live preview: the current text of an edited Markdown file</summary>
        public Func<string> LiveSource;
        HelpTopic _liveTopic;           // the topic the live text goes to
        string _liveText;

        /// <summary>An empty page; show a topic with Show or ShowLive.</summary>
        public MarkdownWindow(UiApp app) {
            App = app;
            VBar = true;
            HBar = true;
            Title = "Markdown";
            Theme t = app.Theme;
            ColorRole = "tool";
            UseTheme(t);
            HelpContext = "help:using";
            Page.ReadOnly = true;
            Page.BigHeadings = true;
        }

        /// <summary>The topic shown, or null.</summary>
        public HelpTopic Topic {
            get { return _topic; }
        }

        /// <summary>Shows a topic; the one shown before goes to the history.</summary>
        public void Show(HelpTopic topic) {
            if (_topic != null && !string.Equals(_topic.Id, topic.Id, StringComparison.OrdinalIgnoreCase)) {
                _history.Add(_topic);
            }
            Display(topic);
        }

        /// <summary>Puts a topic on the page and tells about it.</summary>
        void Display(HelpTopic topic) {
            topic.Realize();
            _topic = topic;
            Title = TitlePrefix + topic.Title;
            Page.ShowSource(topic.Source);
            if (PageShown != null && topic.SourcePath != null) {
                PageShown(topic.SourcePath);
            }
        }

        /// <summary>Goes back to the previous topic (Alt+F1).</summary>
        public void Back() {
            if (_history.Count == 0) {
                return;
            }
            HelpTopic topic = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            Display(topic);
        }

        /// <summary>Makes this window a live preview of an edited Markdown text: the topic follows the text as it changes.</summary>
        public void ShowLive(HelpTopic topic, Func<string> source) {
            LiveSource = source;
            _liveTopic = topic;
            _liveText = null;
            if (_topic != topic) {
                Show(topic);
            }
        }

        /// <summary>The topic for a Markdown file that a link leads to.</summary>
        protected virtual HelpTopic FilePage(string id, string title, string markdown) {
            return new HelpSystem().AddText(id, title, markdown);
        }

        /// <summary>The topic a link names that is neither a file nor on this page, or null.</summary>
        protected virtual HelpTopic Resolve(string target, HelpTopic from) {
            return null;
        }

        /// <summary>The page laid out for the window as it is now.</summary>
        MarkdownPage Laid() {
            Page.App = App;
            return Page.LayPage(Math.Max(1, Inner.W - 2 - Page.SealRoom));
        }

        /// <summary>Draws the visible part; the selected link is highlighted.</summary>
        public override void DrawContent(Screen s) {
            if (LiveSource != null && _topic == _liveTopic) {
                string txt = LiveSource();
                if (txt != null && txt != _liveText) {
                    _liveText = txt;
                    _topic.Source.Clear();
                    _topic.Source.AddRange(txt.Replace("\r\n", "\n").Split('\n'));
                    Page.ChangeSource(_topic.Source);
                }
            }
            MarkdownPage page = Laid();
            Page.DrawPage(s, page, Inner);
        }

        static readonly SearchOptions HelpSearch = new SearchOptions();
        static readonly List<string> HelpHistory = new List<string>();

        /// <summary>Ctrl+F: asks for a text (Find dialog of the library) and finds it on the page.</summary>
        public void Find() {
            HelpSearch.FromCursor = true;
            if (FindDialog.Ask(App, HelpSearch, false, "", HelpHistory, true, null) < 1) {
                return;
            }
            FindNext(!HelpSearch.FromCursor);
        }

        /// <summary>F3: the next match on the page (from the top when top); a message when there is none.</summary>
        public void FindNext(bool top) {
            MarkdownPage p = Laid();
            if (HelpSearch.Find.Length > 0 && p.LineCount > 0 && !p.FindNext(HelpSearch, top, Inner)) {
                App.MessageBox("Find", "Not found: " + HelpSearch.Find, "O~K~");
            }
        }

        /// <summary>Vertical scroll bar: the lines of the page.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            MarkdownPage p = Laid();
            total = p.LineCount;
            top = p.Top;
            visible = Inner.H;
        }

        /// <summary>Horizontal scroll bar: the columns of the page (code blocks and tables do not wrap).</summary>
        public override void HScroll(out int total, out int left, out int visible) {
            MarkdownPage p = Laid();
            total = p.WidestLine();
            left = p.Left;
            visible = Math.Max(Inner.W - 1, p.Width + 1);     // text wrapped to the page never needs the bar, only wider code
        }

        /// <summary>Scrolls sideways by the bar.</summary>
        public override void SetHLeft(int left) {
            Laid().ScrollSideways(Inner, left);
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetVTop(int top) {
            Laid().ScrollTo(Inner, top);
        }

        /// <summary>Scroll indicator.</summary>
        public override void DrawFrameExtras(Screen s) {
            MarkdownPage page = Laid();
            if (page.LineCount > Inner.H) {
                string p = " " + (page.Top + 1) + "/" + page.LineCount + " ";
                s.Text(Bounds.X + Bounds.W - p.Length - 2, Bounds.Y + Bounds.H - 1, p, FrameAttr);
            }
        }

        /// <summary>Follows a link target.</summary>
        void Follow(string target) {
            if (target.StartsWith("http", StringComparison.Ordinal)) {
                if (External != null) {
                    External(target);
                }
                return;
            }
            if (target.StartsWith("#", StringComparison.Ordinal)) {
                if (Laid().GoToAnchor(target)) {
                    return;
                }
            }
            if (_topic != null && _topic.BaseDir != null && FollowFile(target)) {
                return;
            }
            HelpTopic linked = Resolve(target, _topic);
            if (linked != null) {
                Show(linked);
            } else {
                App.Message = "No page for " + target;
            }
        }

        /// <summary>
        /// Follows a link to a file next to the page: Markdown opens as a page, other files in the editor
        /// ("file.asm#L12" or "file.asm:12" go to a line, "page.md#heading" to a heading).
        /// </summary>
        bool FollowFile(string target) {
            string path = target;
            string anchor = null;
            int hash = target.IndexOf('#');
            if (hash >= 0) {
                path = target.Substring(0, hash);
                anchor = target.Substring(hash + 1);
            }
            int line = 0;
            int colon = path.LastIndexOf(':');
            if (colon > 1 && int.TryParse(path.Substring(colon + 1), out line)) {
                path = path.Substring(0, colon);
            } else {
                line = 0;
            }
            if (anchor != null && anchor.Length > 1 && (anchor[0] == 'L' || anchor[0] == 'l')) {
                int n;
                if (int.TryParse(anchor.Substring(1), out n)) {
                    line = n;
                    anchor = null;
                }
            }
            if (path.Length == 0) {
                return false;
            }
            string full;
            try {
                full = Path.GetFullPath(Path.Combine(_topic.BaseDir, path.Replace('/', Path.DirectorySeparatorChar)));
            } catch (Exception) {
                return false;
            }
            if (!System.IO.File.Exists(full)) {
                App.Message = "File not found: " + path;
                return true;
            }
            if (full.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) {
                string text;
                try {
                    text = System.IO.File.ReadAllText(full);
                } catch (Exception ex) {
                    App.Message = ex.Message;
                    return true;
                }
                string id = "file:" + full;
                HelpTopic pt = FilePage(id, Path.GetFileName(full), text);
                pt.BaseDir = Path.GetDirectoryName(full);
                pt.SourcePath = full;
                Show(pt);
                Page.PageView.PendingAnchor = anchor;
                return true;
            }
            if (OpenFile != null) {
                OpenFile(full, line);
            } else {
                App.Message = full;
            }
            return true;
        }

        /// <summary>Keys: scrolling, Tab/Shift+Tab between links, Enter follows, Alt+F1/Backspace back, Esc closes.</summary>
        public override bool OnKey(KeyEvent e) {
            int h = Inner.H;
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'F' || e.Ch == 'f')) {
                Find();
                return true;
            }
            if (e.Code == KeyCode.F3 && !e.Ctrl && !e.Alt) {
                bool back = HelpSearch.Backward;
                HelpSearch.Backward = e.Shift ? !back : back;
                FindNext(false);
                HelpSearch.Backward = back;
                return true;
            }
            if (Laid().Key(e, Inner)) {
                return true;
            }
            switch (e.Code) {
                case KeyCode.Enter:
                    if (Laid().SelectedTarget != null) {
                        Follow(Laid().SelectedTarget);
                    }
                    return true;
                case KeyCode.Backspace:
                    Back();
                    return true;
                case KeyCode.Char:
                    if (e.Ctrl && char.ToUpperInvariant(e.Ch) == 'E' && _topic != null && _topic.SourcePath != null && EditSource != null) {
                        EditSource(_topic.SourcePath);
                        return true;
                    }
                    break;
                case KeyCode.Esc:
                    App.CloseWindow(this);
                    return true;
                case KeyCode.F1:
                    if (e.Alt) {
                        Back();
                        return true;
                    }
                    break;
            }
            return false;
        }

        /// <summary>Click on a link follows it; the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            MarkdownPage p = Laid();
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                p.ScrollTo(r, p.Top + (e.Mouse == MouseKind.WheelDown ? 3 : -3));
                return true;
            }
            if (e.Mouse == MouseKind.Press && r.Contains(e.X, e.Y) && !Dragging) {
                string target = p.TargetAt(r, e.X, e.Y);
                if (target != null) {
                    Follow(target);
                }
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>Plain text of the rendered page (tests).</summary>
        public string RenderedText() {
            Page.App = App;
            return Page.LayPage(Math.Max(20, Inner.W - 2)).Text();
        }
    }
}
