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

    /// <summary>A rendered line of a help page: text, attributes and links.</summary>
    sealed class HelpLine {
        public StringBuilder Text = new StringBuilder();
        public List<byte> Attr = new List<byte>();
        /// <summary>text style bits per column (art pictures), null when plain</summary>
        public List<byte> Style;
    }

    /// <summary>A link on a rendered page.</summary>
    sealed class HelpLink {
        public int Line;
        public int X;
        public int Len;
        public string Target;
    }

    /// <summary>The help window: shows a topic, follows links, keeps a history.</summary>
    public sealed class HelpWindow : Window {
        readonly HelpSystem _help;
        HelpTopic _topic;
        readonly List<string> _history = new List<string>();
        List<HelpLine> _lines = new List<HelpLine>();
        List<HelpLink> _links = new List<HelpLink>();
        int _top;
        int _left;                      // first shown column (wide code blocks and tables)
        int _link = -1;
        int _width = -1;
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
        Dictionary<string, int> _anchors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string _pendingAnchor;          // heading to scroll to once the page is laid out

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
            _top = 0;
            _link = -1;
            _width = -1;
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
            _top = 0;
            _link = -1;
            _width = -1;
            if (PageShown != null && _topic.SourcePath != null) {
                PageShown(_topic.SourcePath);
            }
        }

        /// <summary>Renders the topic for a width: headings, paragraphs wrapped, lists, tables, code blocks, links.</summary>
        void Render(int width) {
            Theme t = App.Theme;
            _lines = new List<HelpLine>();
            _hitLine = -1;                  // a new page: no match shown
            _links = new List<HelpLink>();
            _anchors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            _width = width;
            if (_topic == null) {
                return;
            }
            RenderLines(width);
            if (_pendingAnchor != null) {
                int at;
                if (_anchors.TryGetValue(_pendingAnchor, out at)) {
                    _top = at;
                }
                _pendingAnchor = null;
            }
        }

        /// <summary>Lays out the Markdown source of the current topic into lines.</summary>
        void RenderLines(int width) {
            width = Math.Max(1, width);         // a window squeezed to nothing still renders (one column)
            Theme t = App.Theme;
            List<string> src = _topic.Source;
            bool fence = false;
            SourceKind codeLang = SourceKinds.Plain;
            int codeState = 0;
            int i = 0;
            while (i < src.Count) {
                string l = src[i];
                if (!fence && l.StartsWith("```", StringComparison.Ordinal) && l.Substring(3).Trim().ToLowerInvariant() == "art") {
                    List<string> art = new List<string>();
                    i++;
                    while (i < src.Count && !src[i].StartsWith("```", StringComparison.Ordinal)) {
                        art.Add(src[i]);
                        i++;
                    }
                    i++;
                    Picture(AsciiArt.Parse(art).Render(), width);
                    continue;
                }
                if (l.StartsWith("```", StringComparison.Ordinal)) {
                    fence = !fence;
                    if (fence) {
                        codeLang = SourceKinds.Named(l.Substring(3).Trim());
                        codeState = codeLang.Lang == Lang.Asm ? AsmDialects.StateOf(codeLang.Arch) : 0;    // ```z80: Z80 registers
                    }
                    i++;
                    continue;
                }
                if (fence) {
                    _lines.Add(CodeLine(l, codeLang, ref codeState, width));
                    i++;
                    continue;
                }
                if (l.StartsWith("#", StringComparison.Ordinal)) {
                    int level = 0;
                    while (level < l.Length && l[level] == '#') {
                        level++;
                    }
                    string title = l.TrimStart('#').Trim();
                    string slug = HelpSystem.Slug(HelpSystem.StripMarks(title));
                    if (!_anchors.ContainsKey(slug)) {
                        _anchors[slug] = _lines.Count;
                    }
                    HelpLine hl = new HelpLine();
                    if (level >= 3) {
                        Append(hl, "▸ ", t.HelpHeading);
                    }
                    Inline(hl, title, t.HelpHeading, width, false);
                    _lines.Add(hl);
                    if (level <= 2) {
                        HelpLine ul = new HelpLine();
                        Append(ul, new string(level == 1 ? '═' : '─', Math.Min(width, HelpSystem.StripMarks(title).Length)), t.HelpHeading);
                        _lines.Add(ul);
                    }
                    i++;
                    continue;
                }
                string tl = l.Trim();
                if (tl.Length >= 3 && (tl.Replace("-", "").Length == 0 || tl.Replace("*", "").Length == 0 || tl.Replace("_", "").Length == 0)) {
                    HelpLine hr = new HelpLine();
                    Append(hr, new string('─', Math.Max(1, width)), t.HelpQuote);
                    _lines.Add(hr);
                    i++;
                    continue;
                }
                if (l.StartsWith(">", StringComparison.Ordinal)) {
                    i = Quote(src, i, width);
                    continue;
                }
                if (l.TrimStart().StartsWith("|", StringComparison.Ordinal)) {
                    // a table (also indented, for example inside a list item)
                    List<string[]> rows = new List<string[]>();
                    string[] align = null;
                    while (i < src.Count && src[i].TrimStart().StartsWith("|", StringComparison.Ordinal)) {
                        string r = src[i].Trim();
                        string inner = r.Substring(1, Math.Max(0, r.Length - (r.EndsWith("|", StringComparison.Ordinal) && r.Length > 1 ? 2 : 1)));
                        string[] cells = SplitCells(inner);
                        if (IsAlignRow(cells)) {
                            align = cells;
                        } else {
                            rows.Add(cells);
                        }
                        i++;
                    }
                    Table(rows, align, align != null, width);
                    continue;
                }
                if (l.Trim().Length == 0) {
                    _lines.Add(new HelpLine());
                    i++;
                    continue;
                }
                // paragraph or list item (continuation lines join)
                string indent = "";
                string text = l.Trim();
                string bullet = "";
                if (text.StartsWith("- ", StringComparison.Ordinal) || text.StartsWith("* ", StringComparison.Ordinal)) {
                    int lead = l.Length - l.TrimStart().Length;
                    string mark = lead >= 4 ? "▪ " : lead >= 2 ? "◦ " : "• ";
                    text = text.Substring(2);
                    if (text.StartsWith("[ ] ", StringComparison.Ordinal)) {
                        mark = "☐ ";
                        text = text.Substring(4);
                    } else if (text.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase)) {
                        mark = "☑ ";
                        text = text.Substring(4);
                    }
                    bullet = new string(' ', lead) + mark;
                    indent = new string(' ', lead + 2);
                } else if (text.Length > 2 && char.IsDigit(text[0]) && (text.IndexOf(". ", StringComparison.Ordinal) > 0 && text.IndexOf(". ", StringComparison.Ordinal) < 4)) {
                    int dot = text.IndexOf(". ", StringComparison.Ordinal);
                    int lead = l.Length - l.TrimStart().Length;
                    bullet = new string(' ', lead) + text.Substring(0, dot + 2);
                    indent = new string(' ', bullet.Length);
                    text = text.Substring(dot + 2);
                }
                i++;
                while (i < src.Count && src[i].Trim().Length > 0 && !src[i].StartsWith("#", StringComparison.Ordinal) && !src[i].StartsWith("|", StringComparison.Ordinal)
                       && !src[i].TrimStart().StartsWith("- ", StringComparison.Ordinal) && !src[i].TrimStart().StartsWith("* ", StringComparison.Ordinal)
                       && !src[i].StartsWith("```", StringComparison.Ordinal) && !src[i].StartsWith(">", StringComparison.Ordinal) && !(src[i].Length > 2 && char.IsDigit(src[i].TrimStart()[0]) && src[i].TrimStart().IndexOf(". ", StringComparison.Ordinal) > 0 && src[i].TrimStart().IndexOf(". ", StringComparison.Ordinal) < 4)) {
                    text += " " + src[i].Trim();
                    i++;
                }
                Paragraph(bullet, indent, text, width);
            }
        }

        /// <summary>Draws an ASCII art picture into the page (cut at the page width).</summary>
        void Picture(AsciiArt a, int width) {
            byte page = App.Theme.Tool;
            for (int y = 0; y < a.H; y++) {
                HelpLine hl = NewLine();
                int n = Math.Min(a.W, Math.Max(0, width - hl.Text.Length));
                for (int x = 0; x < n; x++) {
                    hl.Text.Append(a.Char(x, y));
                    hl.Attr.Add(a.Attr(x, y, page));
                    if (a.Style(x, y) != 0) {
                        if (hl.Style == null) {
                            hl.Style = new List<byte>();
                        }
                        while (hl.Style.Count < hl.Text.Length - 1) {
                            hl.Style.Add(0);
                        }
                        hl.Style.Add((byte)a.Style(x, y));
                    }
                }
                _lines.Add(hl);
            }
        }

        /// <summary>One line of a code block in the editor's colors, syntax colored when the block names a language.</summary>
        HelpLine CodeLine(string code, SourceKind lang, ref int state, int width) {
            Theme t = App.Theme;
            string s = code.Replace("\t", "    ");
            HelpLine hl = new HelpLine();
            Append(hl, " ", t.Tool);
            byte[] attrs = new byte[s.Length + 1];
            if (lang.Paint != null) {
                lang.Paint(s, attrs, t, ref state);
            } else {
                for (int k = 0; k < s.Length; k++) {
                    attrs[k] = t.EditText;
                }
            }
            Append(hl, " ", t.EditText);
            for (int k = 0; k < s.Length; k++) {
                hl.Text.Append(s[k]);
                hl.Attr.Add(attrs[k]);
            }
            int pad = width - 1 - hl.Text.Length;
            if (pad > 0) {
                Append(hl, new string(' ', pad), t.EditText);
            }
            return hl;
        }

        /// <summary>
        /// A block quote ("&gt; " lines); "&gt; [!NOTE]", "[!TIP]", "[!IMPORTANT]", "[!WARNING]" and "[!CAUTION]" make a
        /// labelled call-out. Returns the index after the quote.
        /// </summary>
        int Quote(List<string> src, int i, int width) {
            Theme t = App.Theme;
            List<string> body = new List<string>();
            while (i < src.Count && src[i].StartsWith(">", StringComparison.Ordinal)) {
                string q = src[i].Substring(1);
                body.Add(q.StartsWith(" ", StringComparison.Ordinal) ? q.Substring(1) : q);
                i++;
            }
            byte bar = t.HelpQuoteBar;
            byte text = t.HelpQuote;
            if (body.Count > 0 && body[0].StartsWith("[!", StringComparison.Ordinal) && body[0].TrimEnd().EndsWith("]", StringComparison.Ordinal)) {
                string kind = body[0].Trim().Substring(2).TrimEnd(']').ToUpperInvariant();
                string label = kind == "TIP" ? " ★ Tip " : kind == "IMPORTANT" ? " ! Important " : kind == "WARNING" ? " ⚠ Warning "
                    : kind == "CAUTION" ? " ⚠ Caution " : " ⓘ Note ";
                bar = kind == "TIP" ? t.HelpTip : kind == "WARNING" || kind == "CAUTION" ? t.HelpWarning : t.HelpNote;
                text = t.Tool;
                body.RemoveAt(0);
                HelpLine head = new HelpLine();
                Append(head, label, bar);
                _lines.Add(head);
            }
            // paragraphs of the quote: consecutive lines join, empty lines separate
            string para = "";
            for (int k = 0; k <= body.Count; k++) {
                string b = k < body.Count ? body[k].Trim() : "";
                if (b.Length > 0) {
                    para = para.Length > 0 ? para + " " + b : b;
                    continue;
                }
                if (para.Length > 0) {
                    _quoteBar = bar;
                    _quoteOn = true;
                    Paragraph("", "", para, width - 2, text);
                    _quoteOn = false;
                    para = "";
                }
            }
            return i;
        }

        /// <summary>Splits table cells at '|' outside code spans.</summary>
        static string[] SplitCells(string s) {
            List<string> cells = new List<string>();
            StringBuilder sb = new StringBuilder();
            bool code = false;
            for (int i = 0; i < s.Length; i++) {
                if (s[i] == '`') {
                    code = !code;
                }
                if (s[i] == '|' && !code) {
                    cells.Add(sb.ToString().Trim());
                    sb.Clear();
                    continue;
                }
                if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '|') {
                    sb.Append('|');
                    i++;
                    continue;
                }
                sb.Append(s[i]);
            }
            cells.Add(sb.ToString().Trim());
            return cells.ToArray();
        }

        /// <summary>Appends plain text with one attribute.</summary>
        static void Append(HelpLine hl, string s, byte a) {
            hl.Text.Append(s);
            for (int i = 0; i < s.Length; i++) {
                hl.Attr.Add(a);
            }
        }

        /// <summary>Appends plain text with one attribute and a text style (Screen.StyleBold ...).</summary>
        static void Append(HelpLine hl, string s, byte a, int style) {
            if (style != 0) {
                if (hl.Style == null) {
                    hl.Style = new List<byte>();
                }
                while (hl.Style.Count < hl.Text.Length) {
                    hl.Style.Add(0);
                }
                for (int i = 0; i < s.Length; i++) {
                    hl.Style.Add((byte)style);
                }
            }
            Append(hl, s, a);
        }

        /// <summary>Tokens of inline Markdown: text runs with their attribute, text style and link target.</summary>
        void Tokens(string s, byte normal, List<string> words, List<byte> attrs, List<string> targets, List<int> styles) {
            Theme t = App.Theme;
            int i = 0;
            StringBuilder cur = new StringBuilder();
            byte curA = normal;
            int curS = 0;
            string curT = null;
            Action flush = delegate() {
                if (cur.Length > 0) {
                    words.Add(cur.ToString());
                    attrs.Add(curA);
                    targets.Add(curT);
                    styles.Add(curS);
                    cur.Clear();
                }
            };
            while (i < s.Length) {
                char c = s[i];
                if (c == '`') {
                    int e = s.IndexOf('`', i + 1);
                    if (e > i) {
                        flush();
                        cur.Append(s, i + 1, e - i - 1);
                        curA = t.HelpCode;
                        curT = null;
                        flush();
                        curA = normal;
                        i = e + 1;
                        continue;
                    }
                }
                if (c == '*' && i + 1 < s.Length && s[i + 1] == '*') {
                    int e = s.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (e > i) {
                        flush();
                        cur.Append(s, i + 2, e - i - 2);
                        curA = t.HelpHeading;
                        curS = Screen.StyleBold;
                        flush();
                        curA = normal;
                        curS = 0;
                        i = e + 2;
                        continue;
                    }
                }
                if ((c == '*' || c == '_') && i + 1 < s.Length && s[i + 1] != ' ' && s[i + 1] != c && (c == '*' || i == 0 || !char.IsLetterOrDigit(s[i - 1]))) {
                    int e = s.IndexOf(c, i + 1);
                    if (e > i + 1 && s[e - 1] != ' ' && (c == '*' || e + 1 >= s.Length || !char.IsLetterOrDigit(s[e + 1]))) {
                        flush();
                        cur.Append(s, i + 1, e - i - 1);
                        curA = t.HelpEmph;
                        curS = Screen.StyleItalic;
                        flush();
                        curA = normal;
                        curS = 0;
                        i = e + 1;
                        continue;
                    }
                }
                if (c == '~' && i + 1 < s.Length && s[i + 1] == '~') {
                    int e = s.IndexOf("~~", i + 2, StringComparison.Ordinal);
                    if (e > i) {
                        flush();
                        cur.Append(s, i + 2, e - i - 2);
                        curA = t.HelpQuote;
                        curS = Screen.StyleStrike;
                        flush();
                        curA = normal;
                        curS = 0;
                        i = e + 2;
                        continue;
                    }
                }
                if (c == '[') {
                    int close = s.IndexOf("](", i, StringComparison.Ordinal);
                    int end = close < 0 ? -1 : s.IndexOf(')', close + 2);
                    if (close > i && end > close) {
                        flush();
                        cur.Append(HelpSystem.StripMarks(s.Substring(i + 1, close - i - 1)));
                        curA = t.HelpLink;
                        curT = s.Substring(close + 2, end - close - 2);
                        flush();
                        curA = normal;
                        curT = null;
                        i = end + 1;
                        continue;
                    }
                }
                cur.Append(c);
                i++;
            }
            flush();
        }

        /// <summary>Adds formatted text to one line without wrapping (headings, table cells); records links.</summary>
        void Inline(HelpLine hl, string s, byte normal, int width, bool unused) {
            List<string> w = new List<string>();
            List<byte> a = new List<byte>();
            List<string> tg = new List<string>();
            List<int> st = new List<int>();
            Tokens(s, normal, w, a, tg, st);
            for (int i = 0; i < w.Count; i++) {
                if (tg[i] != null) {
                    AddLink(_lines.Count, hl.Text.Length, w[i].Length, tg[i]);
                }
                Append(hl, w[i], a[i], st[i]);
            }
        }

        /// <summary>Records a link.</summary>
        void AddLink(int line, int x, int len, string target) {
            HelpLink k = new HelpLink();
            k.Line = line;
            k.X = x;
            k.Len = len;
            k.Target = target;
            _links.Add(k);
        }

        /// <summary>Wraps a paragraph into lines.</summary>
        void Paragraph(string bullet, string indent, string text, int width) {
            Paragraph(bullet, indent, text, width, App.Theme.Tool);
        }

        bool _quoteOn;                  // paragraph lines start with a quote bar
        byte _quoteBar;

        /// <summary>A new output line: the quote bar first when a quote is being laid out.</summary>
        HelpLine NewLine() {
            HelpLine hl = new HelpLine();
            if (_quoteOn) {
                Append(hl, "▌", _quoteBar);
                Append(hl, " ", App.Theme.Tool);
            }
            return hl;
        }

        /// <summary>A wrapped paragraph (list items with their bullet) in a text color.</summary>
        void Paragraph(string bullet, string indent, string text, int width, byte normal) {
            Theme t = App.Theme;
            List<string> w = new List<string>();
            List<byte> a = new List<byte>();
            List<string> tg = new List<string>();
            List<int> st = new List<int>();
            Tokens(text, normal, w, a, tg, st);
            HelpLine hl = NewLine();
            int start = hl.Text.Length;
            width += start;
            Append(hl, bullet, t.Tool);
            for (int k = 0; k < w.Count; k++) {
                // split runs into words so wrapping can happen inside them
                string run = w[k];
                int p = 0;
                bool linkStart = true;
                while (p < run.Length) {
                    int sp = run.IndexOf(' ', p);
                    string piece = sp < 0 ? run.Substring(p) : run.Substring(p, sp - p + 1);
                    p += piece.Length;
                    string trimmed = piece.TrimEnd(' ');
                    if (hl.Text.Length + trimmed.Length > width && hl.Text.Length > start + indent.Length) {
                        _lines.Add(hl);
                        hl = NewLine();
                        Append(hl, indent, t.Tool);
                    }
                    if (tg[k] != null) {
                        if (linkStart || _links.Count == 0 || _links[_links.Count - 1].Line != _lines.Count) {
                            AddLink(_lines.Count, hl.Text.Length, trimmed.Length, tg[k]);
                        } else {
                            HelpLink last = _links[_links.Count - 1];
                            last.Len = hl.Text.Length + trimmed.Length - last.X;
                        }
                        linkStart = false;
                    }
                    Append(hl, piece, a[k], st[k]);
                }
            }
            _lines.Add(hl);
        }

        /// <summary>True for the separator row under a table header ("---", ":--", "--:", ":-:").</summary>
        static bool IsAlignRow(string[] cells) {
            if (cells.Length == 0) {
                return false;
            }
            for (int c = 0; c < cells.Length; c++) {
                string x = cells[c].Trim();
                if (x.Length == 0 || x.Trim(':').Trim('-').Length != 0 || x.IndexOf('-') < 0) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Column alignment from the separator row: 'l', 'c' or 'r'.</summary>
        static char AlignOf(string[] align, int c) {
            if (align == null || c >= align.Length) {
                return 'l';
            }
            string x = align[c].Trim();
            bool left = x.StartsWith(":", StringComparison.Ordinal);
            bool right = x.EndsWith(":", StringComparison.Ordinal);
            return left && right ? 'c' : right ? 'r' : 'l';
        }

        /// <summary>
        /// Lays out a table with column rules: columns as wide as their content, the last column wraps; with a
        /// header row (separator row present) the first row is emphasized and underlined.
        /// </summary>
        void Table(List<string[]> rows, string[] align, bool header, int width) {
            Theme t = App.Theme;
            if (rows.Count == 0) {
                return;
            }
            int cols = 0;
            for (int r = 0; r < rows.Count; r++) {
                cols = Math.Max(cols, rows[r].Length);
            }
            int[] w = new int[cols];
            for (int r = 0; r < rows.Count; r++) {
                for (int c = 0; c < rows[r].Length; c++) {
                    w[c] = Math.Max(w[c], CellWidth(rows[r][c]));
                }
            }
            int fixedW = 0;
            for (int c = 0; c < cols - 1; c++) {
                w[c] = Math.Min(w[c], Math.Max(8, width / 3));
                fixedW += w[c] + 3;
            }
            int last = Math.Max(10, width - fixedW);
            if (w[cols - 1] < last) {
                last = Math.Max(1, w[cols - 1]);
            }
            for (int r = 0; r < rows.Count; r++) {
                bool head = header && r == 0;
                byte normal = head ? t.HelpHeading : t.Tool;
                HelpLine hl = NewLine();
                for (int c = 0; c < cols; c++) {
                    string cell = c < rows[r].Length ? rows[r][c] : "";
                    if (c == cols - 1) {
                        int startLines = _lines.Count;
                        // last column: wrap with a hanging indent that repeats the column rules
                        Paragraph("", "", cell, Math.Max(1, last), normal);
                        if (_lines.Count == startLines) {
                            _lines.Add(new HelpLine());
                        }
                        for (int k = startLines; k < _lines.Count; k++) {
                            HelpLine part = _lines[k];
                            HelpLine row = k == startLines ? hl : RuleIndent(w, cols, t);
                            int shift = row.Text.Length;
                            int skip = RowStart();
                            for (int q = 0; q < _links.Count; q++) {
                                if (_links[q].Line == k) {
                                    _links[q].X += shift - skip;
                                }
                            }
                            if (k == startLines) {
                                // the cell's first line may be shorter than the column: alignment
                                int len = part.Text.Length - skip;
                                char al = AlignOf(align, c);
                                int pad = al == 'r' ? Math.Max(0, last - len) : al == 'c' ? Math.Max(0, (last - len) / 2) : 0;
                                if (pad > 0 && _lines.Count == startLines + 1) {
                                    Append(row, new string(' ', pad), t.Tool);
                                    for (int q = 0; q < _links.Count; q++) {
                                        if (_links[q].Line == k) {
                                            _links[q].X += pad;
                                        }
                                    }
                                }
                            }
                            row.Text.Append(part.Text.ToString(skip, part.Text.Length - skip));
                            row.Attr.AddRange(part.Attr.GetRange(skip, part.Attr.Count - skip));
                            _lines[k] = row;
                        }
                        break;
                    }
                    int before = hl.Text.Length;
                    Inline(hl, cell, normal, width, false);
                    int clen = hl.Text.Length - before;
                    if (clen > w[c]) {
                        hl.Text.Length = before + w[c];
                        hl.Attr.RemoveRange(before + w[c], hl.Attr.Count - before - w[c]);
                        for (int q = 0; q < _links.Count; q++) {
                            if (_links[q].Line == _lines.Count && _links[q].X + _links[q].Len > before + w[c]) {
                                _links[q].Len = Math.Max(0, before + w[c] - _links[q].X);
                            }
                        }
                        clen = w[c];
                    }
                    char a = AlignOf(align, c);
                    int lead = a == 'r' ? w[c] - clen : a == 'c' ? (w[c] - clen) / 2 : 0;
                    if (lead > 0) {
                        // move the cell right: insert spaces before it
                        hl.Text.Insert(before, new string(' ', lead));
                        hl.Attr.InsertRange(before, new List<byte>(new byte[lead]));
                        for (int q = before; q < before + lead; q++) {
                            hl.Attr[q] = t.Tool;
                        }
                        for (int q = 0; q < _links.Count; q++) {
                            if (_links[q].Line == _lines.Count && _links[q].X >= before) {
                                _links[q].X += lead;
                            }
                        }
                    }
                    Append(hl, new string(' ', w[c] - clen - lead) + " ", t.Tool);
                    Append(hl, "│", t.HelpQuote);
                    Append(hl, " ", t.Tool);
                }
                if (head) {
                    HelpLine ul = NewLine();
                    for (int c = 0; c < cols; c++) {
                        int cw = c == cols - 1 ? last : w[c];
                        Append(ul, new string('─', cw + (c == 0 ? 1 : 2)), t.HelpQuote);
                        if (c < cols - 1) {
                            Append(ul, "┼", t.HelpQuote);
                        }
                    }
                    _lines.Add(ul);
                }
            }
        }

        /// <summary>Number of columns in front of the table text on a line (the quote bar).</summary>
        int RowStart() {
            return _quoteOn ? 2 : 0;
        }

        /// <summary>Start of a continuation line of a table row: blank cells with their column rules.</summary>
        HelpLine RuleIndent(int[] w, int cols, Theme t) {
            HelpLine hl = NewLine();
            for (int c = 0; c < cols - 1; c++) {
                Append(hl, new string(' ', w[c] + 1), t.Tool);
                Append(hl, "│", t.HelpQuote);
                Append(hl, " ", t.Tool);
            }
            return hl;
        }

        /// <summary>Visible width of a table cell (Markdown marks and link targets removed).</summary>
        int CellWidth(string cell) {
            List<string> ws = new List<string>();
            List<byte> a = new List<byte>();
            List<string> tg = new List<string>();
            Tokens(cell, App.Theme.Tool, ws, a, tg, new List<int>());
            int n = 0;
            for (int i = 0; i < ws.Count; i++) {
                n += ws[i].Length;
            }
            return n;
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

        /// <summary>Draws the visible part; the selected link is highlighted.</summary>
        public override void DrawContent(Screen s) {
            Rect r = Inner;
            if (LiveSource != null && _topic == _liveTopic) {
                string txt = LiveSource();
                if (txt != null && txt != _liveText) {
                    _liveText = txt;
                    _topic.Source.Clear();
                    _topic.Source.AddRange(txt.Replace("\r\n", "\n").Split('\n'));
                    _width = -1;
                }
            }
            if (_width != r.W - 2) {
                Render(r.W - 2);
            }
            Theme t = App.Theme;
            if (_top > Math.Max(0, _lines.Count - r.H)) {
                _top = Math.Max(0, _lines.Count - r.H);
            }
            _left = Math.Max(0, Math.Min(_left, WidestLine() - (r.W - 1)));
            for (int y = 0; y < r.H; y++) {
                int k = _top + y;
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', t.Tool);
                if (k >= _lines.Count) {
                    continue;
                }
                HelpLine hl = _lines[k];
                for (int x = _left; x < hl.Text.Length && x - _left < r.W - 1; x++) {
                    s.Put(r.X + 1 + x - _left, r.Y + y, hl.Text[x], hl.Attr[x]);
                    if (hl.Style != null && x < hl.Style.Count) {
                        s.SetStyle(r.X + 1 + x - _left, r.Y + y, hl.Style[x]);
                    }
                }
            }
            if (_hitLine >= _top && _hitLine < _top + r.H) {
                for (int x = 0; x < _hitLen; x++) {
                    int sx = _hitX + x - _left;
                    if (sx >= 0 && sx < r.W - 1) {
                        s.SetAttr(r.X + 1 + sx, r.Y + _hitLine - _top, t.InputSel);
                    }
                }
            }
            if (_link >= 0 && _link < _links.Count) {
                HelpLink k = _links[_link];
                int y = k.Line - _top;
                if (y >= 0 && y < r.H) {
                    for (int x = 0; x < k.Len; x++) {
                        int sx = k.X + x - _left;
                        if (sx >= 0 && sx < r.W - 1) {
                            s.SetAttr(r.X + 1 + sx, r.Y + y, t.HelpLinkSel);
                        }
                    }
                }
            }
        }

        static readonly SearchOptions HelpSearch = new SearchOptions();
        static readonly List<string> HelpHistory = new List<string>();
        int _hitLine = -1, _hitX, _hitLen;      // the last match on the page (shown selected)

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
            if (HelpSearch.Find.Length == 0 || _lines.Count == 0) {
                return;
            }
            bool back = HelpSearch.Backward;
            int line = top ? (back ? _lines.Count - 1 : 0) : (_hitLine >= 0 ? _hitLine : (back ? _top + Inner.H - 1 : _top));
            int col = top || _hitLine < 0 ? (back ? int.MaxValue : 0) : (back ? _hitX - 1 : _hitX + 1);
            for (int n = 0; n < _lines.Count; n++) {
                int k = back ? line - n : line + n;
                if (k < 0 || k >= _lines.Count) {
                    break;
                }
                string text = _lines[k].Text.ToString();
                int from = n == 0 ? col : (back ? int.MaxValue : 0);
                int len;
                int x = FindIn(text, from, back, out len);
                if (x >= 0) {
                    _hitLine = k;
                    _hitX = x;
                    _hitLen = len;
                    if (k < _top || k >= _top + Inner.H) {
                        _top = Math.Max(0, Math.Min(Math.Max(0, _lines.Count - Inner.H), k - Inner.H / 3));
                    }
                    return;
                }
            }
            _hitLine = -1;
            App.MessageBox("Find", "Not found: " + HelpSearch.Find, "O~K~");
        }

        /// <summary>Position of the search text in a line at or after from (back: at or before), -1 if none; len its length.</summary>
        static int FindIn(string text, int from, bool back, out int len) {
            len = 0;
            List<int> starts = new List<int>();
            List<int> lens = new List<int>();
            if (HelpSearch.Regex) {
                try {
                    System.Text.RegularExpressions.Regex re = new System.Text.RegularExpressions.Regex(HelpSearch.Find, HelpSearch.CaseSensitive ? System.Text.RegularExpressions.RegexOptions.None : System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    System.Text.RegularExpressions.MatchCollection ms = re.Matches(text);
                    for (int i = 0; i < ms.Count; i++) {
                        if (ms[i].Length > 0) {
                            starts.Add(ms[i].Index);
                            lens.Add(ms[i].Length);
                        }
                    }
                } catch (ArgumentException) {
                    return -1;
                }
            } else {
                StringComparison c = HelpSearch.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                int i = text.IndexOf(HelpSearch.Find, 0, c);
                while (i >= 0) {
                    starts.Add(i);
                    lens.Add(HelpSearch.Find.Length);
                    i = text.IndexOf(HelpSearch.Find, i + 1, c);
                }
            }
            int best = -1;
            for (int i = 0; i < starts.Count; i++) {
                int a = starts[i];
                if (HelpSearch.WholeWords && ((a > 0 && char.IsLetterOrDigit(text[a - 1])) || (a + lens[i] < text.Length && char.IsLetterOrDigit(text[a + lens[i]])))) {
                    continue;
                }
                if (back ? a <= from : a >= from) {
                    if (best < 0 || (back ? a > starts[best] : a < starts[best])) {
                        best = i;
                    }
                }
            }
            if (best < 0) {
                return -1;
            }
            len = lens[best];
            return starts[best];
        }

        /// <summary>Vertical scroll bar: the lines of the page.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            total = _lines.Count;
            top = _top;
            visible = Inner.H;
        }

        /// <summary>The width of the widest rendered line.</summary>
        int WidestLine() {
            int w = 0;
            for (int i = 0; i < _lines.Count; i++) {
                w = Math.Max(w, _lines[i].Text.Length);
            }
            return w + 1;
        }

        /// <summary>Horizontal scroll bar: the columns of the page (code blocks and tables do not wrap).</summary>
        public override void HScroll(out int total, out int left, out int visible) {
            total = WidestLine();
            left = _left;
            visible = Math.Max(Inner.W - 1, _width + 1);     // text wrapped to the page never needs the bar, only wider code
        }

        /// <summary>Scrolls sideways by the bar.</summary>
        public override void SetHLeft(int left) {
            _left = Math.Max(0, Math.Min(Math.Max(0, WidestLine() - Math.Max(Inner.W - 1, _width + 1)), left));
        }

        /// <summary>Scrolls by the bar.</summary>
        public override void SetVTop(int top) {
            _top = Math.Max(0, Math.Min(Math.Max(0, _lines.Count - Inner.H), top));
        }

        /// <summary>Scroll indicator.</summary>
        public override void DrawFrameExtras(Screen s) {
            if (_lines.Count > Inner.H) {
                string p = " " + (_top + 1) + "/" + _lines.Count + " ";
                s.Text(Bounds.X + Bounds.W - p.Length - 2, Bounds.Y + Bounds.H - 1, p, FrameAttr);
            }
        }

        /// <summary>Makes the selected link visible.</summary>
        void ShowLink() {
            if (_link < 0 || _link >= _links.Count) {
                return;
            }
            int l = _links[_link].Line;
            if (l < _top) {
                _top = l;
            }
            if (l >= _top + Inner.H) {
                _top = l - Inner.H + 1;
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
                int at;
                if (_anchors.TryGetValue(target.Substring(1), out at)) {
                    _top = at;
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
                _pendingAnchor = anchor;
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
            switch (e.Code) {
                case KeyCode.Left: SetHLeft(_left - 4); return true;
                case KeyCode.Right: SetHLeft(_left + 4); return true;
                case KeyCode.Up: _top = Math.Max(0, _top - 1); return true;
                case KeyCode.Down: _top = Math.Min(Math.Max(0, _lines.Count - h), _top + 1); return true;
                case KeyCode.PgUp: _top = Math.Max(0, _top - h); return true;
                case KeyCode.PgDn: _top = Math.Min(Math.Max(0, _lines.Count - h), _top + h); return true;
                case KeyCode.Home: _top = 0; return true;
                case KeyCode.End: _top = Math.Max(0, _lines.Count - h); return true;
                case KeyCode.Tab:
                    if (_links.Count > 0) {
                        if (_link < 0) {
                            // first link on or after the top line
                            _link = e.Shift ? _links.Count - 1 : 0;
                            for (int i = 0; i < _links.Count && !e.Shift; i++) {
                                if (_links[i].Line >= _top) {
                                    _link = i;
                                    break;
                                }
                            }
                        } else {
                            _link = (_link + (e.Shift ? _links.Count - 1 : 1)) % _links.Count;
                        }
                        ShowLink();
                    }
                    return true;
                case KeyCode.Enter:
                    if (_link >= 0 && _link < _links.Count) {
                        Follow(_links[_link].Target);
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
            if (e.Mouse == MouseKind.WheelUp) {
                _top = Math.Max(0, _top - 3);
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                _top = Math.Min(Math.Max(0, _lines.Count - r.H), _top + 3);
                return true;
            }
            if (e.Mouse == MouseKind.Press && r.Contains(e.X, e.Y) && !Dragging) {
                int line = _top + e.Y - r.Y;
                int x = e.X - r.X - 1 + _left;
                for (int i = 0; i < _links.Count; i++) {
                    if (_links[i].Line == line && x >= _links[i].X && x < _links[i].X + _links[i].Len) {
                        _link = i;
                        Follow(_links[i].Target);
                        return true;
                    }
                }
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>Plain text of the rendered page (tests).</summary>
        public string RenderedText() {
            if (_width < 0) {
                Render(Math.Max(20, Inner.W - 2));
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _lines.Count; i++) {
                sb.Append(_lines[i].Text.ToString()).Append('\n');
            }
            return sb.ToString();
        }
    }
}
