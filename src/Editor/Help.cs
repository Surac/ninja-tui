// Online help: topics from manual pages (Markdown, every heading is a topic) plus generated topics,
// an index from headings and the first column of tables, full-text search, and the help window (a MarkdownWindow) with links.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace NjTui {

    /// <summary>One help page: Markdown source lines.</summary>
    public sealed class HelpTopic {
        /// <summary>"dbg.md#5a-c-variables-and-types", "keys", "menu:Open"</summary>
        public string Id { get; set; }
        /// <summary>The topic's title (its heading).</summary>
        public string Title { get; set; }
        /// <summary>The Markdown lines of the topic.</summary>
        public List<string> Source { get; } = new List<string>();
        /// <summary>Manual file name, or null for generated topics</summary>
        public string File { get; set; }
        /// <summary>Directory that relative file links start from (README pages), or null</summary>
        public string BaseDir { get; set; }
        /// <summary>The Markdown file the page was read from (Ctrl+E edits it), or null</summary>
        public string SourcePath { get; set; }
        /// <summary>Makes the Markdown text when the page is first needed (slow generated pages)</summary>
        public Func<string> Lazy { get; set; }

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
        public string Key { get; set; }
        /// <summary>The id of the topic it leads to.</summary>
        public string Topic { get; set; }
    }

    /// <summary>All topics and the index.</summary>
    public sealed class HelpSystem {
        /// <summary>All topics by id.</summary>
        public Dictionary<string, HelpTopic> Topics { get; set; } = new Dictionary<string, HelpTopic>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The topics in reading order.</summary>
        public List<HelpTopic> Order { get; } = new List<HelpTopic>();
        /// <summary>The index entries.</summary>
        public List<HelpIndexEntry> Index { get; } = new List<HelpIndexEntry>();
        /// <summary>Topic ids of the manuals' first headings</summary>
        public List<string> Manuals { get; } = new List<string>();
        readonly Dictionary<string, string> _fileStart = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Loads the manuals (*.md) of the given folders; a file name found in a later folder replaces the earlier one.</summary>
        public void LoadManuals(List<string> folders) {
            Dictionary<string, string> byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < folders.Count; i++) {
                if (!FileSystem.Of(folders[i]).FolderExists(folders[i])) {
                    continue;
                }
                List<string> files = FileSystem.Of(folders[i]).Files(folders[i], "*.md");
                for (int k = 0; k < files.Count; k++) {
                    byName[Path.GetFileName(files[k])] = files[k];
                }
            }
            List<string> names = new List<string>(byName.Keys);
            names.Sort(StringComparer.Ordinal);
            for (int i = 0; i < names.Count; i++) {
                AddManual(names[i], TextStore.Current.ReadText(byName[names[i]]));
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
                first.Source.Add("**Sections**");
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

    /// <summary>The help window: a Markdown page from a help system; links also lead to its topics.</summary>
    public sealed class HelpWindow : MarkdownWindow {
        /// <summary>Help window on the help system.</summary>
        public HelpWindow(UiApp app, HelpSystem help) : base(app) {
            View.Help = help;
            View.HelpPage = true;
            BarFrame = true;
            Title = "Help";
            TitlePrefix = "Help - ";
        }

        /// <summary>Current topic id.</summary>
        public string TopicId {
            get { return Current.Topic != null ? Current.Topic.Id : ""; }
        }

        /// <summary>The topic of the Contents button.</summary>
        public string HomeTopic { get; set; } = "contents";

        /// <summary>The user docked the window at the right or let it float again (true: docked).</summary>
        public event Action<bool> DockChanged;

        /// <summary>The top row holds the buttons.</summary>
        public override int InnerTop {
            get { return 1; }
        }

        /// <summary>The buttons of the top row, one column between them.</summary>
        string[] Buttons() {
            return new string[] { "[ Back ]", "[ Contents ]", Dock == DockSite.Float ? "[ Dock Right ]" : "[ Float ]" };
        }

        /// <summary>The buttons Back, Contents and Dock Right or Float above the page.</summary>
        public override void DrawFrameExtras(Screen s) {
            base.DrawFrameExtras(s);
            Rect inner = Inner;
            int y = inner.Y - 1, x = inner.X;
            s.Fill(new Rect(inner.X, y, inner.W, 1), ' ', BodyAttr);
            string[] texts = Buttons();
            for (int i = 0; i < texts.Length && x + texts[i].Length <= inner.X + inner.W; i++) {
                s.Text(x, y, texts[i], BodyAttr);
                x += texts[i].Length + 1;
            }
        }

        /// <summary>A click on a button of the top row; else as in every Markdown window.</summary>
        public override bool OnMouse(KeyEvent e) {
            Rect inner = Inner;
            if (e.Mouse == MouseKind.Press && e.Button == 0 && e.Y == inner.Y - 1 && e.X >= inner.X && e.X < inner.X + inner.W) {
                int x = inner.X;
                string[] texts = Buttons();
                for (int i = 0; i < texts.Length; i++) {
                    if (e.X >= x && e.X < x + texts[i].Length) {
                        Press(i);
                        return true;
                    }
                    x += texts[i].Length + 1;
                }
            }
            return base.OnMouse(e);
        }

        /// <summary>Does what a button of the top row says.</summary>
        void Press(int button) {
            if (button == 0) {
                Current.Back();
            } else if (button == 1) {
                Show(HomeTopic);
            } else {
                bool dock = Dock == DockSite.Float;
                App.DockWindow(this, dock ? DockSite.Right : DockSite.Float, 0);
                App.Activate(this);
                DockChanged?.Invoke(dock);
            }
        }

        /// <summary>Shows a topic of the help system; false when it does not exist.</summary>
        public bool Show(string id) {
            return Current.Show(id);
        }
    }
}
