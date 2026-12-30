// The Markdown viewer as a control: the laid out page with scrolling, search, links and history, and a live preview of a
// text that is being edited. It works in a dialog or a pane; MarkdownWindow (MarkdownWindow.cs) is a window around it.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>
    /// A control that shows a Markdown page: it scrolls, searches, follows links to anchors and files and goes back; with
    /// ShowLive it follows a text while it is edited.
    /// </summary>
    public sealed class MarkdownView : Control, ISplittable {
        readonly MarkdownPage _page = new MarkdownPage();
        HelpTopic _topic;
        readonly List<Visit> _history = new List<Visit>();

        /// <summary>A page that was left: where Back returns to.</summary>
        struct Visit {
            public HelpTopic Topic;
            public int Top, Left, Link;
        }
        HelpTopic _liveTopic;           // the topic the live text goes to
        string _liveText;

        /// <summary>The help system links are resolved in and linked files are kept in (null: none).</summary>
        public HelpSystem Help { get; set; }
        /// <summary>Shows an external URL (status line)</summary>
        public Action<string> External { get; set; }
        /// <summary>Opens a linked non-Markdown file at a line (0 = top)</summary>
        public Action<string, int> OpenFile { get; set; }
        /// <summary>A page from a file is shown (after a link or Back): its path</summary>
        public event Action<string> PageShown;
        /// <summary>A topic was put on the page (a window takes its title)</summary>
        public event Action<HelpTopic> TopicShown;
        /// <summary>Ctrl+E: edits the Markdown file of the page</summary>
        public Action<string> EditSource { get; set; }
        /// <summary>Live preview: the current text of an edited Markdown file</summary>
        public Func<string> LiveSource { get; set; }
        /// <summary>The seal of a source line, shown in a margin (null: no seals).</summary>
        public Func<int, Seal> LineSeal { get; set; }
        /// <summary>The seals stand at the right edge instead of the left one.</summary>
        public bool SealsRight { get; set; }

        /// <summary>Shows [[Name]], [[Name#Heading]], [[Name|Text]] and #tag as links: following one raises LinkClicked with
        /// "wiki:Name#Heading" or "tag:name". Off unless a program sets it.</summary>
        public bool WikiLinks {
            get { return _page.WikiLinks; }
            set { _page.WikiLinks = value; }
        }

        /// <summary>Reads $source$ as a formula. Off unless a program sets it.</summary>
        public bool Formulas {
            get { return _page.Formulas; }
            set { _page.Formulas = value; }
        }

        /// <summary>What a formula's source is shown as, one line (null: the source).</summary>
        public Func<string, string> FormulaText {
            get { return _page.FormulaText; }
            set { _page.FormulaText = value; }
        }

        /// <summary>A wiki link or a tag was followed (WikiLinks).</summary>
        public event Action<string> LinkClicked;

        /// <summary>Scrolls to a heading, given by its text or its anchor ("#my-heading"); false when there is none.</summary>
        public bool GoToAnchor(string heading) {
            MarkdownPage p = Laid();
            return p.GoToAnchor(heading) || p.GoToAnchor(HelpSystem.Slug(heading.TrimStart('#')));
        }

        /// <summary>The page is online help: it takes the help's share of the window, not Markdown's.</summary>
        public bool HelpPage { get; set; }

        /// <summary>A viewer at a position with a size.</summary>
        public MarkdownView(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            _page.BigHeadings = true;
        }

        /// <inheritdoc/>
        public Control NewView() {
            MarkdownView second = new MarkdownView(0, 0, 1, 1);
            second.App = App;
            second.Host = Host;
            second.SyncView(this);
            second.LinkClicked += delegate(string target) {
                if (LinkClicked != null) {
                    LinkClicked(target);
                }
            };
            second.PageShown += delegate(string path) {
                if (PageShown != null) {
                    PageShown(path);
                }
            };
            if (_topic != null) {
                if (LiveSource != null) {
                    second.ShowLive(_liveTopic, LiveSource);
                }
                second.Show(_topic);
            } else {
                second.SetMarkdown(Markdown);
            }
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            MarkdownView f = (MarkdownView)first;
            Help = f.Help;
            External = f.External;
            OpenFile = f.OpenFile;
            EditSource = f.EditSource;
            LineSeal = f.LineSeal;
            SealsRight = f.SealsRight;
            HelpPage = f.HelpPage;
            WikiLinks = f.WikiLinks;
            Formulas = f.Formulas;
            FormulaText = f.FormulaText;
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <summary>The topic shown, or null.</summary>
        public HelpTopic Topic {
            get { return _topic; }
        }

        /// <summary>The file of the page shown, or null.</summary>
        public string PagePath {
            get { return _topic != null ? _topic.SourcePath : null; }
        }

        /// <summary>The page's area: without the column of its own scroll lane (a window has the lanes in its frame).</summary>
        Rect Area {
            get { return new Rect(Bounds.X, Bounds.Y, Math.Max(0, Bounds.W - (Host == null ? 1 : 0)), Bounds.H); }
        }

        /// <summary>The columns the seals take from the text (the left margin is free anyway).</summary>
        int SealRoom {
            get { return LineSeal != null && SealsRight ? 1 : 0; }
        }

        /// <summary>The columns of the page: the share of the control the TextWidths setting gives it.</summary>
        int PageWidth {
            get {
                int full = Math.Max(1, Bounds.W - 2 - SealRoom);
                int percent = HelpPage ? App.TextWidths.HelpPercent : App.TextWidths.MarkdownPercent;
                return percent >= 100 ? full : Math.Max(Math.Min(TextWidths.MinPercent, full), full * percent / 100);
            }
        }

        /// <summary>Where the page is drawn: in the middle of the control, with the room at its right for wider code.</summary>
        Rect PageRect {
            get {
                Rect area = Area;
                int off = (Math.Max(1, Bounds.W - 2 - SealRoom) - PageWidth) / 2;
                return new Rect(area.X + off, area.Y, Math.Max(0, area.W - SealRoom - off), area.H);
            }
        }

        /// <summary>The page laid out for the control as it is now.</summary>
        MarkdownPage Laid() {
            _page.Layout(App.Theme, PageWidth);
            return _page;
        }

        /// <summary>New lines for the page; the view stays.</summary>
        void ChangeSource(List<string> lines) {
            _page.Source = lines;
            _page.Changed = true;
        }

        /// <summary>Shows a topic; the one shown before goes to the history.</summary>
        public void Show(HelpTopic topic) {
            if (_topic != null && !string.Equals(_topic.Id, topic.Id, StringComparison.OrdinalIgnoreCase)) {
                Visit v = new Visit();
                v.Topic = _topic;
                v.Top = _page.Top;
                v.Left = _page.Left;
                v.Link = _page.Link;
                _history.Add(v);
            }
            Display(topic);
        }

        /// <summary>Puts a topic on the page and tells about it.</summary>
        void Display(HelpTopic topic) {
            topic.Realize();
            _topic = topic;
            _page.Reset();
            _page.TaskLinks = false;
            ChangeSource(topic.Source);
            if (TopicShown != null) {
                TopicShown(topic);
            }
            if (PageShown != null && topic.SourcePath != null) {
                PageShown(topic.SourcePath);
            }
        }

        /// <summary>Goes back to the previous topic (Alt+F1), scrolled as it was left and with the same link selected.</summary>
        public void Back() {
            if (_history.Count == 0) {
                return;
            }
            Visit v = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            Display(v.Topic);
            _page.Top = v.Top;
            _page.Left = v.Left;
            _page.Link = v.Link;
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

        /// <summary>The topic for a Markdown file that a link leads to (kept in Help when one is set).</summary>
        HelpTopic FilePage(string id, string title, string markdown) {
            return (Help ?? new HelpSystem()).AddText(id, title, markdown);
        }

        /// <summary>The topic of Help a link names that is neither a file nor on this page, or null.</summary>
        HelpTopic Resolve(string target, HelpTopic from) {
            string id = Help != null ? Help.Resolve(target, from) : null;
            return id != null ? Help.Topics[id] : null;
        }

        /// <summary>Shows a topic of Help; false when there is none of that name.</summary>
        public bool Show(string id) {
            HelpTopic t;
            if (Help == null || !Help.Topics.TryGetValue(id, out t)) {
                return false;
            }
            Show(t);
            return true;
        }

        /// <summary>Shows a Markdown text; its task boxes can be ticked by a click.</summary>
        public void SetMarkdown(string markdown) {
            _topic = null;
            LiveSource = null;
            _history.Clear();
            _page.Source = new List<string>((markdown ?? "").Replace("\r", "").Split('\n'));
            _page.TaskLinks = true;
            _page.Changed = true;
        }

        /// <summary>The Markdown text shown, with the boxes as they are ticked.</summary>
        public string Markdown {
            get { return string.Join("\n", _page.Source); }
        }

        /// <summary>Ticks or unticks the task box in a line of the page's source.</summary>
        void TickTask(int line) {
            if (line < 0 || line >= _page.Source.Count) {
                return;
            }
            string s = _page.Source[line];
            int at = s.IndexOf('[');           // the box is the first bracket of the item; later ones are its text
            if (at < 0 || at + 3 > s.Length) {
                return;
            }
            _page.Source[line] = s.Substring(0, at) + (s[at + 1] == ' ' ? "[x]" : "[ ]") + s.Substring(at + 3);
            _page.Width = -1;
            OnTextChanged();
        }

        /// <summary>Draws the page, the seals of its lines and, outside a window, its scroll lane.</summary>
        public override void Draw(Screen s) {
            if (LiveSource != null && _topic == _liveTopic) {
                string txt = LiveSource();
                if (txt != null && txt != _liveText) {
                    _liveText = txt;
                    _topic.Source.Clear();
                    _topic.Source.AddRange(txt.Replace("\r\n", "\n").Split('\n'));
                    ChangeSource(_topic.Source);
                }
            }
            MarkdownPage p = Laid();
            Rect area = Area;
            Rect page = PageRect;
            s.Fill(new Rect(area.X, area.Y, page.X - area.X, area.H), ' ', App.Theme.Tool);
            p.Draw(s, page);
            if (LineSeal != null && area.W >= 2) {
                int x = SealsRight ? area.X + area.W - 1 : area.X;
                if (SealsRight) {
                    s.Fill(new Rect(x, area.Y, 1, area.H), ' ', App.Theme.Tool);
                }
                for (int y = 0; y < area.H; y++) {
                    int source = p.SourceAt(p.Top + y);
                    if (source >= 0) {
                        s.PutSeal(x, area.Y + y, LineSeal(source));
                    }
                }
            }
            if (Host == null && Bounds.W > 2) {
                Theme t = App.Theme;
                s.Fill(new Rect(Bounds.X + Bounds.W - 1, Bounds.Y, 1, Bounds.H), ' ', t.Tool);
                if (p.LineCount > Bounds.H) {
                    ScrollLane.DrawV(s, t, Bounds.X + Bounds.W - 1, Bounds.Y, Bounds.H, (t.Tool >> 4) & 15, p.LineCount, p.Top, Bounds.H);
                }
            }
        }

        static readonly SearchOptions HelpSearch = new SearchOptions();
        static readonly List<string> HelpHistory = new List<string>();

        /// <summary>Ctrl+F: asks for a text (Find dialog of the library) and finds it on the page.</summary>
        public void Find() {
            HelpSearch.FromCursor = true;
            if (FindDialog.Ask(App, HelpSearch, false, "", HelpHistory, true, null) == DialogResult.Cancelled) {
                return;
            }
            FindNext(!HelpSearch.FromCursor);
        }

        /// <summary>F3: the next match on the page (from the top when top); a message when there is none.</summary>
        public void FindNext(bool top) {
            MarkdownPage p = Laid();
            if (HelpSearch.Find.Length > 0 && p.LineCount > 0 && !p.FindNext(HelpSearch, top, PageRect)) {
                App.MessageBox("Find", "Not found: " + HelpSearch.Find, "O~K~");
            }
        }

        /// <summary>The lines of the page, the first one shown and how many fit (a vertical scroll bar).</summary>
        public void VScroll(out int total, out int top, out int visible) {
            MarkdownPage p = Laid();
            total = p.LineCount;
            top = p.Top;
            visible = Bounds.H;
        }

        /// <summary>The columns of the page (code blocks and tables do not wrap), the first one shown and how many fit.</summary>
        public void HScroll(out int total, out int left, out int visible) {
            MarkdownPage p = Laid();
            total = p.WidestLine();
            left = p.Left;
            visible = Math.Max(PageRect.W - 1, p.Width + 1);     // text wrapped to the page never needs the bar, only wider code
        }

        /// <summary>Scrolls to a line.</summary>
        public void ScrollTo(int top) {
            Laid().ScrollTo(PageRect, top);
        }

        /// <summary>Scrolls sideways to a column.</summary>
        public void ScrollSideways(int left) {
            Laid().ScrollSideways(PageRect, left);
        }

        /// <summary>Follows a link target.</summary>
        void Follow(string target) {
            if (WikiLinks && (target.StartsWith("wiki:", StringComparison.Ordinal) || target.StartsWith("tag:", StringComparison.Ordinal))) {
                if (LinkClicked != null) {
                    LinkClicked(target);
                }
                return;
            }
            if (target.StartsWith("task:", StringComparison.Ordinal)) {
                TickTask(int.Parse(target.Substring(5)));
                return;
            }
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
                _page.PendingAnchor = anchor;
                return true;
            }
            if (OpenFile != null) {
                OpenFile(full, line);
            } else {
                App.Message = full;
            }
            return true;
        }

        /// <summary>Keys: scrolling, Tab/Shift+Tab between links, Enter follows, Ctrl+F finds, Alt+F1/Backspace goes back.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'F' || e.Ch == 'f')) {
                Find();
                return true;
            }
            if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt && e.Ch == '/') {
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
            MarkdownPage p = Laid();
            if (e.Code == KeyCode.Tab && p.Links.Count == 0) {
                return false;                   // the dialog's next field
            }
            if (p.Key(e, PageRect)) {
                return true;
            }
            switch (e.Code) {
                case KeyCode.Enter:
                    if (p.SelectedTarget != null) {
                        Follow(p.SelectedTarget);
                        return true;
                    }
                    return false;
                case KeyCode.Backspace:
                    Back();
                    return true;
                case KeyCode.Char:
                    if (e.Ctrl && char.ToUpperInvariant(e.Ch) == 'E' && _topic != null && _topic.SourcePath != null && EditSource != null) {
                        EditSource(_topic.SourcePath);
                        return true;
                    }
                    if (e.Ctrl && !e.Alt && char.ToUpperInvariant(e.Ch) == 'C') {
                        TextClipboard.Set(p.Text());        // the whole page as plain text
                        return true;
                    }
                    break;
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
            Rect r = PageRect;
            MarkdownPage p = Laid();
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                p.ScrollTo(r, p.Top + (e.Mouse == MouseKind.WheelDown ? 3 : -3));
                return true;
            }
            if (e.Mouse == MouseKind.Press && r.Contains(e.X, e.Y)) {
                string target = p.TargetAt(r, e.X, e.Y);
                if (target != null) {
                    Follow(target);
                }
                return true;
            }
            return false;
        }

        /// <summary>Plain text of the rendered page (tests).</summary>
        public string RenderedText() {
            _page.Layout(App.Theme, Math.Max(20, Bounds.W - 2));
            return _page.Text();
        }
    }
}
