// Online help: topics from the manuals next to the program (docs/manual/*.md and docs/design/*.md, every heading is a topic) plus generated topics,
// an index from headings and the first column of tables, full-text search, and the help window with links.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace NjTui {

    /// <summary>One help page: Markdown source lines.</summary>
    public sealed class HelpTopic {
        /// <summary>"dbg.md#5a-c-variables-and-types", "keys", "menu:Open"</summary>
        public string Id;
        /// <summary>The topic's title (its heading).</summary>
        public string Title;
        /// <summary>The Markdown lines of the topic.</summary>
        public List<string> Source = new List<string>();
        /// <summary>manual file name, or null for generated topics</summary>
        public string File;
        /// <summary>directory that relative file links start from (README pages), or null</summary>
        public string BaseDir;
        /// <summary>the Markdown file the page was read from (Ctrl+E edits it), or null</summary>
        public string SourcePath;
        /// <summary>makes the Markdown text when the page is first needed (slow generated pages)</summary>
        public Func<string> Lazy;

        /// <summary>Fills the page from its generator if it has one that has not run yet.</summary>
        public void Realize() {
            if (Lazy == null) {
                return;
            }
            Func<string> make = Lazy;
            Lazy = null;
            string markdown = "";
            try {
                markdown = make();
            } catch (Exception e) {
                markdown = "# " + Title + "\n\n(could not be generated: " + e.Message + ")\n";
            }
            Source.Clear();
            if (!markdown.StartsWith("# ", StringComparison.Ordinal)) {
                Source.Add("# " + Title);
                Source.Add("");
            }
            Source.AddRange(markdown.Replace("\r\n", "\n").Split('\n'));
        }
    }

    /// <summary>One index entry.</summary>
    public sealed class HelpIndexEntry {
        /// <summary>The index word.</summary>
        public string Key;
        /// <summary>The id of the topic it leads to.</summary>
        public string Topic;
    }

    /// <summary>All topics and the index.</summary>
    public sealed class HelpSystem {
        /// <summary>All topics by id.</summary>
        public Dictionary<string, HelpTopic> Topics = new Dictionary<string, HelpTopic>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The topics in reading order.</summary>
        public List<HelpTopic> Order = new List<HelpTopic>();
        /// <summary>The index entries.</summary>
        public List<HelpIndexEntry> Index = new List<HelpIndexEntry>();
        /// <summary>topic ids of the manuals' first headings</summary>
        public List<string> Manuals = new List<string>();
        readonly Dictionary<string, string> _fileStart = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Loads the manuals (*.md) of the given folders; a file name found in a later folder replaces the earlier one.</summary>
        public void LoadManuals(List<string> folders) {
            Dictionary<string, string> byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < folders.Count; i++) {
                if (!Directory.Exists(folders[i])) {
                    continue;
                }
                string[] files = Directory.GetFiles(folders[i], "*.md");
                for (int k = 0; k < files.Length; k++) {
                    byName[Path.GetFileName(files[k])] = files[k];
                }
            }
            List<string> names = new List<string>(byName.Keys);
            names.Sort(StringComparer.Ordinal);
            for (int i = 0; i < names.Count; i++) {
                AddManual(names[i], File.ReadAllText(byName[names[i]]));
            }
        }

        /// <summary>Splits a manual into topics at its headings.</summary>
        public void AddManual(string file, string text) {
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            HelpTopic cur = null;
            HelpTopic first = null;
            List<HelpTopic> subs = new List<HelpTopic>();
            bool fence = false;
            for (int i = 0; i < lines.Length; i++) {
                string l = lines[i];
                if (l.StartsWith("```", StringComparison.Ordinal)) {
                    fence = !fence;
                }
                if (!fence && l.StartsWith("#", StringComparison.Ordinal)) {
                    int level = 0;
                    while (level < l.Length && l[level] == '#') {
                        level++;
                    }
                    string title = l.Substring(level).Trim();
                    cur = new HelpTopic();
                    cur.File = file;
                    cur.Title = title;
                    cur.Id = first == null ? file : file + "#" + Slug(title);
                    cur.Source.Add(new string('#', Math.Min(level, 3)) + " " + title);
                    Add(cur);
                    AddKey(StripMarks(title), cur.Id);
                    if (first == null) {
                        first = cur;
                        _fileStart[file] = cur.Id;
                        Manuals.Add(cur.Id);
                    } else {
                        subs.Add(cur);
                    }
                    continue;
                }
                if (cur == null) {
                    continue;
                }
                cur.Source.Add(l);
                // first table column: commands, options, directives
                if (!fence && l.StartsWith("|", StringComparison.Ordinal) && !l.StartsWith("|---", StringComparison.Ordinal) && !l.StartsWith("| ---", StringComparison.Ordinal)) {
                    string[] cells = l.Split('|');
                    if (cells.Length > 2) {
                        string k = StripMarks(cells[1]).Trim();
                        if (k.Length > 0 && k.Length < 60 && i + 1 < lines.Length) {
                            AddKey(k, cur.Id);
                        }
                    }
                }
            }
            if (first != null && subs.Count > 0) {
                first.Source.Add("");
                first.Source.Add("**Abschnitte**");
                first.Source.Add("");
                for (int i = 0; i < subs.Count; i++) {
                    first.Source.Add("- [" + subs[i].Title + "](" + subs[i].Id + ")");
                }
            }
        }

        /// <summary>Adds a generated or manual topic.</summary>
        public void Add(HelpTopic t) {
            if (!Topics.ContainsKey(t.Id)) {
                Order.Add(t);
            }
            Topics[t.Id] = t;
        }

        /// <summary>Adds a generated topic from Markdown text.</summary>
        public HelpTopic AddText(string id, string title, string markdown) {
            HelpTopic t = new HelpTopic();
            t.Id = id;
            t.Title = title;
            if (!markdown.StartsWith("# ", StringComparison.Ordinal)) {
                t.Source.Add("# " + title);
                t.Source.Add("");
            }
            string[] lines = markdown.Replace("\r\n", "\n").Split('\n');
            t.Source.AddRange(lines);
            Add(t);
            return t;
        }

        /// <summary>Adds a page whose text is made only when it is first shown or searched (keeps the start fast).</summary>
        public HelpTopic AddLazy(string id, string title, Func<string> markdown) {
            HelpTopic t = AddText(id, title, "");
            t.Lazy = markdown;
            return t;
        }

        /// <summary>Adds an index key.</summary>
        public void AddKey(string key, string topic) {
            if (key.Length == 0) {
                return;
            }
            HelpIndexEntry e = new HelpIndexEntry();
            e.Key = key;
            e.Topic = topic;
            Index.Add(e);
        }

        /// <summary>Sorts the index (call after loading).</summary>
        public void SortIndex() {
            Index.Sort(delegate(HelpIndexEntry a, HelpIndexEntry b) {
                int c = string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : string.CompareOrdinal(a.Topic, b.Topic);
            });
        }

        /// <summary>Removes Markdown marks from a heading or cell.</summary>
        public static string StripMarks(string s) {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (c == '`' || c == '*') {
                    continue;
                }
                if (c == '[') {
                    int close = s.IndexOf("](", i, StringComparison.Ordinal);
                    int end = close < 0 ? -1 : s.IndexOf(')', close);
                    if (close > 0 && end > 0) {
                        sb.Append(s, i + 1, close - i - 1);
                        i = end;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>GitHub-style anchor of a heading.</summary>
        public static string Slug(string title) {
            StringBuilder sb = new StringBuilder();
            string t = StripMarks(title).ToLowerInvariant();
            for (int i = 0; i < t.Length; i++) {
                char c = t[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') {
                    sb.Append(c);
                } else if (c == ' ') {
                    sb.Append('-');
                }
            }
            return sb.ToString();
        }

        /// <summary>Resolves a link target relative to a topic: "file.md", "file.md#anchor", "#anchor", topic ids.</summary>
        public string Resolve(string target, HelpTopic from) {
            if (Topics.ContainsKey(target)) {
                return target;
            }
            string file = from != null ? from.File : null;
            string anchor = null;
            int hash = target.IndexOf('#');
            if (hash >= 0) {
                anchor = target.Substring(hash + 1);
                if (hash > 0) {
                    file = target.Substring(0, hash);
                }
            } else {
                file = target;
            }
            if (file != null) {
                int slash = file.LastIndexOf('/');
                if (slash >= 0) {
                    file = file.Substring(slash + 1);
                }
            }
            if (file == null) {
                return null;
            }
            if (anchor == null) {
                string start;
                return _fileStart.TryGetValue(file, out start) ? start : null;
            }
            string id = file + "#" + anchor;
            if (Topics.ContainsKey(id)) {
                return id;
            }
            string s0;
            if (_fileStart.TryGetValue(file, out s0) && Slug(Topics[s0].Title) == anchor) {
                return s0;
            }
            return null;
        }

        /// <summary>Topics for a word: exact index keys first, then keys that start with the word.</summary>
        public List<HelpIndexEntry> Lookup(string word) {
            List<HelpIndexEntry> r = new List<HelpIndexEntry>();
            if (word.Length == 0) {
                return r;
            }
            HashSet<string> seen = new HashSet<string>();
            for (int pass = 0; pass < 3; pass++) {
                for (int i = 0; i < Index.Count; i++) {
                    HelpIndexEntry e = Index[i];
                    string k = e.Key;
                    bool hit;
                    if (pass == 0) {
                        hit = string.Equals(k, word, StringComparison.OrdinalIgnoreCase);
                    } else if (pass == 1) {
                        hit = FirstWord(k).Equals(word, StringComparison.OrdinalIgnoreCase);
                    } else {
                        hit = k.StartsWith(word, StringComparison.OrdinalIgnoreCase);
                    }
                    if (hit && seen.Add(e.Key + "\u0001" + e.Topic)) {
                        r.Add(e);
                    }
                }
                if (r.Count > 0) {
                    return r;
                }
            }
            return r;
        }

        /// <summary>The first word of a key ("info locals" -&gt; "info", "-f &lt;format&gt;" -&gt; "-f").</summary>
        static string FirstWord(string k) {
            int i = k.IndexOfAny(new char[] { ' ', ',', '/', '(' });
            return i < 0 ? k : k.Substring(0, i);
        }

        /// <summary>Topics whose text contains a phrase (case-insensitive), with the number of hits.</summary>
        public List<KeyValuePair<HelpTopic, int>> Search(string phrase) {
            List<KeyValuePair<HelpTopic, int>> r = new List<KeyValuePair<HelpTopic, int>>();
            if (phrase.Trim().Length == 0) {
                return r;
            }
            for (int i = 0; i < Order.Count; i++) {
                int n = 0;
                Order[i].Realize();
                List<string> src = Order[i].Source;
                for (int k = 0; k < src.Count; k++) {
                    int at = 0;
                    for (;;) {
                        at = src[k].IndexOf(phrase, at, StringComparison.OrdinalIgnoreCase);
                        if (at < 0) {
                            break;
                        }
                        n++;
                        at += phrase.Length;
                    }
                }
                if (n > 0) {
                    r.Add(new KeyValuePair<HelpTopic, int>(Order[i], n));
                }
            }
            r.Sort(delegate(KeyValuePair<HelpTopic, int> a, KeyValuePair<HelpTopic, int> b) {
                return b.Value.CompareTo(a.Value);
            });
            return r;
        }
    }

    /// <summary>The help window: shows a topic, follows links, keeps a history.</summary>
    public sealed class HelpWindow : Window {
        readonly HelpSystem _help;
        HelpTopic _topic;
        readonly List<string> _history = new List<string>();
        /// <summary>The text control that shows the topic (read-only).</summary>
        public readonly RichMemo Page = new RichMemo(0, 0, 1, 1);
        /// <summary>shows an external URL (status line)</summary>
        public Action<string> External;
        /// <summary>opens a linked non-Markdown file at a line (0 = top)</summary>
        public Action<string, int> OpenFile;
        /// <summary>a page from a file is shown (after a link or Back): its path</summary>
        public Action<string> PageShown;
        /// <summary>the window title is this and the page title</summary>
        public string TitlePrefix = "Help - ";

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

        /// <summary>Help window on the help system.</summary>
        public HelpWindow(UiApp app, HelpSystem help) {
            App = app;
            VBar = true;
            HBar = true;
            _help = help;
            Title = "Help";
            Theme t = app.Theme;
            ColorRole = "tool";
            UseTheme(t);
            HelpContext = "help:using";
            Page.ReadOnly = true;
        }

        /// <summary>Current topic id.</summary>
        public string TopicId {
            get { return _topic != null ? _topic.Id : ""; }
        }

        /// <summary>Shows a topic; false when it does not exist.</summary>
        public bool Show(string id) {
            HelpTopic t;
            if (!_help.Topics.TryGetValue(id, out t)) {
                return false;
            }
            if (_topic != null && _topic != t) {
                _history.Add(_topic.Id);
            }
            t.Realize();
            _topic = t;
            Title = TitlePrefix + t.Title;
            Page.ShowSource(t.Source);
            if (PageShown != null && t.SourcePath != null) {
                PageShown(t.SourcePath);
            }
            return true;
        }

        /// <summary>Goes back to the previous topic (Alt+F1).</summary>
        public void Back() {
            if (_history.Count == 0) {
                return;
            }
            string id = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            _topic = _help.Topics[id];
            Title = TitlePrefix + _topic.Title;
            _topic.Realize();
            Page.ShowSource(_topic.Source);
            if (PageShown != null && _topic.SourcePath != null) {
                PageShown(_topic.SourcePath);
            }
        }

        /// <summary>Makes this window a live preview of an edited Markdown text: the topic follows the text as it changes.</summary>
        public void Preview(HelpTopic topic, Func<string> source) {
            LiveSource = source;
            _liveTopic = topic;
            _liveText = null;
            if (_topic != topic) {
                Show(topic.Id);
            }
        }

        /// <summary>The page laid out for the window as it is now.</summary>
        MarkdownPage Laid() {
            Page.App = App;
            return Page.LayPage(Math.Max(1, Inner.W - 2));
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
            Laid().Draw(s, Inner);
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
            string id = _help.Resolve(target, _topic);
            if (id != null) {
                Show(id);
            } else {
                App.Message = "No help for " + target;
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
                HelpTopic pt = _help.AddText(id, Path.GetFileName(full), text);
                pt.BaseDir = Path.GetDirectoryName(full);
                pt.SourcePath = full;
                Show(id);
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
