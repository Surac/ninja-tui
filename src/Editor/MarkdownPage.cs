// The layout of a Markdown text as a page: headings, wrapped paragraphs, lists with task boxes, quotes and call-outs,
// code blocks coloured by their language, tables in a box, links. A read-only RichMemo shows such a page; it is the
// one Markdown renderer of the library (the help window and the Markdown preview use it through RichMemo).
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>A rendered line of a page: text, attributes and text styles.</summary>
    sealed class PageLine {
        public StringBuilder Text = new StringBuilder();
        public List<byte> Attr = new List<byte>();
        /// <summary>Per column: style bits, text colour and background (see MarkdownPage), null when plain</summary>
        public List<int> Style;
        /// <summary>A row of a big heading: its font (else null), text and row; Text holds the same row in half blocks</summary>
        public BigFont Font;
        public string Heading;
        public int Row;
        /// <summary>A heading line: its color (0xRRGGBB, else -1) for the columns with this attribute.</summary>
        public int HeadingRgb = -1;
        public byte HeadingAttr;
    }

    /// <summary>A link on a rendered page.</summary>
    sealed class PageLink {
        public int Line;
        public int X;
        public int Len;
        public string Target;
    }

    /// <summary>What one block of the source rendered to: its lines, what it took for it and what it starts with.</summary>
    sealed class PageBlock {
        public int Source;              // its first source line
        public int Next;                // the source line after it
        public int Line;                // its first page line
        public int Link;                // its first link
        public int Widest;              // its longest page line
        public string Heading;          // "level text" of a heading (else null)
        public string Anchor;           // and the name links reach it by
        public bool Fence;              // inside a code block before it
        public SourceKind Language;     // the code block's language
        public int State;               // and the colouring state before it
    }

    /// <summary>A laid out Markdown page with its view: scroll position, selected link, last search match.</summary>
    sealed class MarkdownPage {
        public const int FgShift = 8, BgShift = 17;    // a style value: 8 style bits, the xterm colour + 1, the background + 1
        public List<string> Source = new List<string>();
        public bool WikiLinks;          // [[Name]] and #tag are links (WikiText)
        bool _laidWiki;
        public bool TaskLinks;          // the task boxes are links "task:<source line>"
        public bool BigHeadings;        // headings "#" to "####" in the big fonts, all six in their own colors
        public Theme Th;
        public int Top;
        public int Left;                // first shown column (wide code blocks and tables)
        public int Link = -1;           // the selected link
        public int Width = -1;          // the width of the layout (-1: not laid out)
        public bool Changed;            // Source has another text than the layout: only what differs is rendered
        List<PageBlock> _blocks = new List<PageBlock>();
        string[] _laid = new string[0];         // the source lines of the layout
        internal bool ShortHeadings;    // a narrow help page: big headings of 2 rows at most, so that text stays in view
        bool _laidTasks, _laidBig, _laidShort;
        bool _fence;                            // the state the next block starts in
        SourceKind _language = SourceKinds.Plain;
        int _state;
        RichDocument _inline;                   // reads the inline marks of one paragraph after the other
        public string PendingAnchor;    // heading to scroll to once the page is laid out
        public int HitLine = -1, HitX, HitLen;      // the last match on the page (shown selected)
        List<PageLine> _lines = new List<PageLine>();
        int _widest;                    // the length of the longest rendered line
        List<PageLink> _links = new List<PageLink>();
        Dictionary<string, int> _anchors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> _headings = new List<string>();

        readonly Dictionary<int, int> _sources = new Dictionary<int, int>();   // rendered line -> source line that starts there

        /// <summary>The source line whose rendering starts at a page line, or -1.</summary>
        public int SourceAt(int line) {
            int source;
            return line < _lines.Count && _sources.TryGetValue(line, out source) ? source : -1;
        }

        /// <summary>The links of the page.</summary>
        public List<PageLink> Links {
            get { return _links; }
        }

        /// <summary>The number of rendered lines.</summary>
        public int LineCount {
            get { return _lines.Count; }
        }

        /// <summary>"level text" of every heading, in order.</summary>
        public List<string> Headings {
            get { return _headings; }
        }

        /// <summary>A new text: the view starts at the top.</summary>
        public void Reset() {
            Top = 0;
            Left = 0;
            Link = -1;
            Width = -1;
            HitLine = -1;
        }

        /// <summary>Lays the page out when the width, the theme or the text (Width -1) changed.</summary>
        public void Layout(Theme theme, int width) {
            width = Math.Max(1, width);
            bool same = Width == width && Th == theme && _laidTasks == TaskLinks && _laidBig == BigHeadings && _laidShort == ShortHeadings && _laidWiki == WikiLinks;
            if (same && !Changed) {
                return;
            }
            Th = theme;
            Width = width;
            _laidTasks = TaskLinks;
            _laidWiki = WikiLinks;
            _laidBig = BigHeadings;
            _laidShort = ShortHeadings;
            Changed = false;
            HitLine = -1;
            Render(width, same);
            Index();
            if (PendingAnchor != null) {
                int at;
                if (_anchors.TryGetValue(PendingAnchor, out at)) {
                    Top = at;
                }
                PendingAnchor = null;
            }
            if (Link >= _links.Count) {
                Link = -1;
            }
        }

        /// <summary>
        /// Renders the source block by block. With keep the blocks of the layout before stay where their lines and the
        /// state they start in are unchanged, so that typing renders only the block around the change.
        /// </summary>
        void Render(int width, bool keep) {
            string[] now = Source.ToArray();
            List<PageLine> oldLines = _lines;
            List<PageLink> oldLinks = _links;
            List<PageBlock> oldBlocks = _blocks;
            string[] old = _laid;
            _laid = now;
            _lines = new List<PageLine>(keep ? oldLines.Count + 16 : 16);
            _links = new List<PageLink>();
            _blocks = new List<PageBlock>(keep ? oldBlocks.Count + 16 : 16);
            _fence = false;
            _language = SourceKinds.Plain;
            _state = 0;
            int same = 0, tail = 0;             // equal lines at the start and at the end
            if (keep) {
                for (int k = 0; k < now.Length; k++) {
                    keep = keep && !now[k].StartsWith("```njart", StringComparison.Ordinal);    // a picture reads far ahead
                }
            }
            if (keep) {
                int most = Math.Min(now.Length, old.Length);
                while (same < most && now[same] == old[same]) {
                    same++;
                }
                while (tail < most - same && now[now.Length - 1 - tail] == old[old.Length - 1 - tail]) {
                    tail++;
                }
            }
            int i = 0, first = 0;
            while (first < oldBlocks.Count && oldBlocks[first].Next < same) {   // the line after a block ends it: it has to be the same too
                first++;
            }
            if (keep && first > 0) {
                PageBlock stop = first < oldBlocks.Count ? oldBlocks[first] : null;
                int lines = stop != null ? stop.Line : oldLines.Count;
                int links = stop != null ? stop.Link : oldLinks.Count;
                for (int k = 0; k < lines; k++) {
                    _lines.Add(oldLines[k]);
                }
                for (int k = 0; k < links; k++) {
                    _links.Add(oldLinks[k]);
                }
                for (int k = 0; k < first; k++) {
                    _blocks.Add(oldBlocks[k]);
                }
                i = oldBlocks[first - 1].Next;
                if (stop != null) {
                    _fence = stop.Fence;
                    _language = stop.Language;
                    _state = stop.State;
                }
            }
            int moved = now.Length - old.Length, other = first;
            while (i < now.Length) {
                if (keep && i >= now.Length - tail) {
                    while (other < oldBlocks.Count && oldBlocks[other].Source < i - moved) {
                        other++;
                    }
                    PageBlock b = other < oldBlocks.Count ? oldBlocks[other] : null;
                    if (b != null && b.Source == i - moved && b.Fence == _fence && (!_fence || b.Language == _language && b.State == _state)) {
                        Splice(oldLines, oldLinks, oldBlocks, other, moved);
                        break;
                    }
                }
                PageBlock block = new PageBlock();
                block.Source = i;
                block.Line = _lines.Count;
                block.Link = _links.Count;
                block.Fence = _fence;
                block.Language = _language;
                block.State = _state;
                _blocks.Add(block);
                i = RenderBlock(Source, i, width, block);
                block.Next = i;
                for (int k = block.Line; k < _lines.Count; k++) {
                    block.Widest = Math.Max(block.Widest, _lines[k].Text.Length);
                }
            }
        }

        /// <summary>Takes over the blocks behind a change, from block from on, moved by moved source lines.</summary>
        void Splice(List<PageLine> lines, List<PageLink> links, List<PageBlock> blocks, int from, int moved) {
            PageBlock start = blocks[from];
            int down = _lines.Count - start.Line, more = _links.Count - start.Link;
            for (int k = start.Line; k < lines.Count; k++) {
                _lines.Add(lines[k]);
            }
            for (int k = start.Link; k < links.Count; k++) {
                PageLink link = links[k];
                link.Line += down;
                if (moved != 0 && TaskLinks && link.Target.StartsWith("task:", StringComparison.Ordinal)) {
                    link.Target = "task:" + (int.Parse(link.Target.Substring(5)) + moved);
                }
                _links.Add(link);
            }
            for (int k = from; k < blocks.Count; k++) {
                PageBlock b = blocks[k];
                b.Source += moved;
                b.Next += moved;
                b.Line += down;
                b.Link += more;
                _blocks.Add(b);
            }
        }

        /// <summary>The headings, anchors, source lines and widest line of the blocks.</summary>
        void Index() {
            _anchors.Clear();
            _headings.Clear();
            _sources.Clear();
            _widest = 0;
            for (int i = 0; i < _blocks.Count; i++) {
                PageBlock b = _blocks[i];
                _sources[b.Line] = b.Source;        // a line that renders nothing leaves the place to the next one
                _widest = Math.Max(_widest, b.Widest);
                if (b.Heading != null) {
                    _headings.Add(b.Heading);
                    if (!_anchors.ContainsKey(b.Anchor)) {
                        _anchors[b.Anchor] = b.Line;
                    }
                }
            }
        }

        /// <summary>Scrolls to a heading ("#my-heading" or "my-heading"); false when there is none.</summary>
        public bool GoToAnchor(string anchor) {
            int at;
            if (_anchors.TryGetValue(anchor.TrimStart('#'), out at)) {
                Top = at;
                return true;
            }
            return false;
        }

        /// <summary>The width of the widest rendered line, plus one.</summary>
        public int WidestLine() {
            return _widest + 1;
        }

        /// <summary>Draws the visible part; the selected link and the search match are highlighted.</summary>
        public void Draw(Screen s, Rect r) {
            Theme t = Th;
            Top = Math.Max(0, Math.Min(Top, _lines.Count - r.H));
            Left = Math.Max(0, Math.Min(Left, WidestLine() - (r.W - 1)));
            for (int y = 0; y < r.H; y++) {
                int k = Top + y;
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', t.Tool);
                if (k >= _lines.Count) {
                    continue;
                }
                PageLine hl = _lines[k];
                if (hl.Font != null && Left == 0) {
                    // headings are wrapped to the page, so a row never passes its right edge
                    s.BigRow(r.X + 1, r.Y + y, hl.Heading, hl.Font, hl.Row, hl.Attr.Count > 0 ? hl.Attr[0] : t.Tool, s.SmoothHeadings, hl.HeadingRgb);
                    continue;
                }
                for (int x = Left; x < hl.Text.Length && x - Left < r.W - 1; x++) {
                    int sx = r.X + 1 + x - Left;
                    s.Put(sx, r.Y + y, hl.Text[x], hl.Attr[x]);
                    if (hl.HeadingRgb >= 0 && hl.Attr[x] == hl.HeadingAttr && hl.Text[x] != ' ') {
                        s.SetFgRgb(sx, r.Y + y, hl.HeadingRgb);
                    }
                    if (hl.Style != null && x < hl.Style.Count) {
                        int st = hl.Style[x];
                        s.SetStyle(sx, r.Y + y, st & 0xFF);
                        int fg = (st >> FgShift) & 0x1FF, bg = (st >> BgShift) & 0x1FF;
                        if (fg > 0) {
                            s.SetFgRgb(sx, r.Y + y, ColorModels.Xterm(fg - 1));
                        }
                        if (bg > 0) {
                            s.SetBgRgb(sx, r.Y + y, ColorModels.Xterm(bg - 1));
                        }
                    }
                }
            }
            if (HitLine >= Top && HitLine < Top + r.H) {
                for (int x = 0; x < HitLen; x++) {
                    int sx = HitX + x - Left;
                    if (sx >= 0 && sx < r.W - 1) {
                        s.SetAttr(r.X + 1 + sx, r.Y + HitLine - Top, t.InputSel);
                    }
                }
            }
            if (Link >= 0 && Link < _links.Count) {
                PageLink k = _links[Link];
                int y = k.Line - Top;
                if (y >= 0 && y < r.H) {
                    for (int x = 0; x < k.Len; x++) {
                        int sx = k.X + x - Left;
                        if (sx >= 0 && sx < r.W - 1) {
                            s.SetAttr(r.X + 1 + sx, r.Y + y, t.HelpLinkSel);
                        }
                    }
                }
            }
        }

        /// <summary>Scrolls to a first line, inside the page.</summary>
        public void ScrollTo(Rect r, int top) {
            Top = Math.Max(0, Math.Min(Math.Max(0, _lines.Count - r.H), top));
        }

        /// <summary>Scrolls sideways; text wrapped to the page never needs it, only wider code and tables.</summary>
        public void ScrollSideways(Rect r, int left) {
            Left = Math.Max(0, Math.Min(Math.Max(0, WidestLine() - Math.Max(r.W - 1, Width + 1)), left));
        }

        /// <summary>Scroll keys and the choice of a link with Tab; true when used.</summary>
        public bool Key(KeyEvent e, Rect r) {
            switch (e.Code) {
                case KeyCode.Left: ScrollSideways(r, Left - 4); return true;
                case KeyCode.Right: ScrollSideways(r, Left + 4); return true;
                case KeyCode.Up: ScrollTo(r, Top - 1); return true;
                case KeyCode.Down: ScrollTo(r, Top + 1); return true;
                case KeyCode.PgUp: ScrollTo(r, Top - r.H); return true;
                case KeyCode.PgDn: ScrollTo(r, Top + r.H); return true;
                case KeyCode.Home: Top = 0; return true;
                case KeyCode.End: ScrollTo(r, _lines.Count); return true;
                case KeyCode.Tab:
                    if (_links.Count > 0) {
                        if (Link < 0) {
                            // first link on or after the top line
                            Link = e.Shift ? _links.Count - 1 : 0;
                            for (int i = 0; i < _links.Count && !e.Shift; i++) {
                                if (_links[i].Line >= Top) {
                                    Link = i;
                                    break;
                                }
                            }
                        } else {
                            Link = (Link + (e.Shift ? _links.Count - 1 : 1)) % _links.Count;
                        }
                        int l = _links[Link].Line;
                        if (l < Top) {
                            Top = l;
                        }
                        if (l >= Top + Math.Max(1, r.H)) {
                            Top = l - Math.Max(1, r.H) + 1;
                        }
                    }
                    return true;
            }
            return false;
        }

        /// <summary>The target of the selected link, or null.</summary>
        public string SelectedTarget {
            get { return Link >= 0 && Link < _links.Count ? _links[Link].Target : null; }
        }

        /// <summary>The link at a screen position (it becomes the selected one), or null.</summary>
        public string TargetAt(Rect r, int sx, int sy) {
            int line = Top + sy - r.Y;
            int x = sx - r.X - 1 + Left;
            for (int i = 0; i < _links.Count; i++) {
                if (_links[i].Line == line && x >= _links[i].X && x < _links[i].X + _links[i].Len) {
                    Link = i;
                    return _links[i].Target;
                }
            }
            return null;
        }

        /// <summary>The next match of a search on the page (from the top when top); false when there is none.</summary>
        public bool FindNext(SearchOptions o, bool top, Rect r) {
            if (o.Find.Length == 0 || _lines.Count == 0) {
                return false;
            }
            bool back = o.Backward;
            int line = top ? (back ? _lines.Count - 1 : 0) : (HitLine >= 0 ? HitLine : (back ? Top + r.H - 1 : Top));
            int col = top || HitLine < 0 ? (back ? int.MaxValue : 0) : (back ? HitX - 1 : HitX + 1);
            for (int n = 0; n < _lines.Count; n++) {
                int k = back ? line - n : line + n;
                if (k < 0 || k >= _lines.Count) {
                    break;
                }
                string text = _lines[k].Text.ToString();
                int from = n == 0 ? col : (back ? int.MaxValue : 0);
                int len;
                int x = FindIn(o, text, from, back, out len);
                if (x >= 0) {
                    HitLine = k;
                    HitX = x;
                    HitLen = len;
                    if (k < Top || k >= Top + r.H) {
                        ScrollTo(r, k - r.H / 3);
                    }
                    return true;
                }
            }
            HitLine = -1;
            return false;
        }

        /// <summary>The plain text of the laid out page.</summary>
        public string Text() {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _lines.Count; i++) {
                sb.Append(_lines[i].Text.ToString()).Append('\n');
            }
            return sb.ToString();
        }

        static System.Text.RegularExpressions.Regex _findRx;      // the search expression of the last search, and its text
        static string _findRxText;

        /// <summary>Position of the search text in a line at or after from (back: at or before), -1 if none; len its length.</summary>
        static int FindIn(SearchOptions o, string text, int from, bool back, out int len) {
            len = 0;
            List<int> starts = new List<int>();
            List<int> lens = new List<int>();
            if (o.Regex) {
                try {
                    System.Text.RegularExpressions.RegexOptions ro = o.CaseSensitive ? System.Text.RegularExpressions.RegexOptions.None : System.Text.RegularExpressions.RegexOptions.IgnoreCase;
                    if (_findRx == null || _findRxText != o.Find || _findRx.Options != ro) {
                        _findRx = new System.Text.RegularExpressions.Regex(o.Find, ro);   // once, not once per line
                        _findRxText = o.Find;
                    }
                    System.Text.RegularExpressions.Regex re = _findRx;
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
                StringComparison c = o.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                int i = text.IndexOf(o.Find, 0, c);
                while (i >= 0) {
                    starts.Add(i);
                    lens.Add(o.Find.Length);
                    i = text.IndexOf(o.Find, i + 1, c);
                }
            }
            int best = -1;
            for (int i = 0; i < starts.Count; i++) {
                int a = starts[i];
                if (o.WholeWords && ((a > 0 && char.IsLetterOrDigit(text[a - 1])) || (a + lens[i] < text.Length && char.IsLetterOrDigit(text[a + lens[i]])))) {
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

        /// <summary>Renders the block that starts at source line i; returns the line after it.</summary>
        int RenderBlock(List<string> src, int i, int width, PageBlock block) {
            width = Math.Max(1, width);         // a window squeezed to nothing still renders (one column)
            Theme t = Th;
            string l = src[i];
            if (!_fence && l.StartsWith("```", StringComparison.Ordinal) && l.Substring(3).Trim() == "njart") {
                int after = Picture(src, i, width);
                if (after > i) {
                    return after;
                }
            }
            int full = _fence ? -1 : ArtText.End(src, i);
            if (full >= 0) {
                return full + 1;                // an object's full part is not part of the page
            }
            if (l.StartsWith("```", StringComparison.Ordinal)) {
                _fence = !_fence;
                if (_fence) {
                    _language = SourceKinds.Named(l.Substring(3).Trim());
                    _state = LanguageServices.For(_language).StartState(null);   // a program's own start state (an assembler's CPU)
                }
                return i + 1;
            }
            if (_fence) {
                _lines.Add(CodeLine(l, _language, ref _state, width));
                return i + 1;
            }
            if (FormulaLine(l)) {
                string line = l.Trim();
                string source = line.Substring(2, line.LastIndexOf("$$", StringComparison.Ordinal) - 2).Trim();
                foreach (string row in MathFormula.Lines(source)) {     // a formula in the middle of the page
                    PageLine made = new PageLine();
                    Append(made, new string(' ', Math.Max(0, (width - row.Length) / 2)), t.EditText);
                    Append(made, row, t.EditText);
                    _lines.Add(made);
                }
                return i + 1;
            }
            if (l.StartsWith("#", StringComparison.Ordinal)) {
                int level = 0;
                while (level < l.Length && l[level] == '#') {
                    level++;
                }
                string title = l.TrimStart('#').Trim();
                string slug = HelpSystem.Slug(HelpSystem.StripMarks(title));
                block.Heading = level + " " + HelpSystem.StripMarks(title);
                block.Anchor = slug;
                if (BigHeadings) {
                    BigHeading(HelpSystem.StripMarks(title), level, width);
                    return i + 1;
                }
                PageLine hl = new PageLine();
                hl.HeadingRgb = t.HeadingRgb[Math.Min(level, 6) - 1];
                hl.HeadingAttr = t.HelpHeading;
                if (level >= 3) {
                    Append(hl, "▸ ", t.HelpHeading);
                }
                Inline(hl, title, t.HelpHeading, width, false);
                _lines.Add(hl);
                if (level <= 2) {
                    PageLine ul = new PageLine();
                    ul.HeadingRgb = hl.HeadingRgb;
                    ul.HeadingAttr = t.HelpHeading;
                    Append(ul, new string(level == 1 ? '═' : '─', Math.Min(width, HelpSystem.StripMarks(title).Length)), t.HelpHeading);
                    _lines.Add(ul);
                }
                return i + 1;
            }
            string tl = l.Trim();
            if (tl.Length >= 3 && (tl.Replace("-", "").Length == 0 || tl.Replace("*", "").Length == 0 || tl.Replace("_", "").Length == 0)) {
                PageLine hr = new PageLine();
                Append(hr, new string('─', Math.Max(1, width)), t.HelpQuote);
                _lines.Add(hr);
                return i + 1;
            }
            if (l.StartsWith(">", StringComparison.Ordinal)) {
                return Quote(src, i, width);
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
                return i;
            }
            if (l.Trim().Length == 0) {
                _lines.Add(new PageLine());
                return i + 1;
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
                if (TaskLinks && (mark == "☐ " || mark == "☑ ")) {
                    AddLink(_lines.Count, lead, 1, "task:" + i);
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
            StringBuilder joined = new StringBuilder(text);    // a paragraph of thousands of lines joins in one pass
            while (i < src.Count && !HardBreak(src[i - 1]) && ArtText.End(src, i) < 0 && src[i].Trim().Length > 0 && !src[i].StartsWith("#", StringComparison.Ordinal) && !src[i].StartsWith("|", StringComparison.Ordinal)
                   && !src[i].TrimStart().StartsWith("- ", StringComparison.Ordinal) && !src[i].TrimStart().StartsWith("* ", StringComparison.Ordinal)
                   && !src[i].StartsWith("```", StringComparison.Ordinal) && !FormulaLine(src[i]) && !src[i].StartsWith(">", StringComparison.Ordinal) && !(src[i].Length > 2 && char.IsDigit(src[i].TrimStart()[0]) && src[i].TrimStart().IndexOf(". ", StringComparison.Ordinal) > 0 && src[i].TrimStart().IndexOf(". ", StringComparison.Ordinal) < 4)) {
                joined.Append(' ').Append(src[i].Trim());
                i++;
            }
            if (HardBreak(src[i - 1]) && joined.Length > 0) {
                joined.Length--;                // the backslash that ends the line is its mark, not text
            }
            Paragraph(bullet, indent, joined.ToString(), width);
            return i;
        }

        /// <summary>True for a line that ends in an odd number of backslashes: a hard line break.</summary>
        static bool HardBreak(string l) {
            return (l.Length - l.TrimEnd('\\').Length) % 2 == 1;
        }

        /// <summary>True for a line that is a formula and nothing else, $$source$$ (an attribute block may follow).</summary>
        static bool FormulaLine(string l) {
            string line = l.Trim();
            int close = line.Length > 4 && line.StartsWith("$$", StringComparison.Ordinal) ? line.LastIndexOf("$$", StringComparison.Ordinal) : -1;
            return close > 2 && (close + 2 == line.Length || line[close + 2] == '{' && line.EndsWith("}", StringComparison.Ordinal));
        }

        /// <summary>One line of a code block in the editor's colors, syntax colored when the block names a language.</summary>
        /// <summary>
        /// A njart block from line at: its picture in half blocks (two pixels per cell, transparent ones show the page),
        /// an empty line around it; a picture wider than the page is reduced to its width. Returns the line after the block, or at when it holds no picture (shown as code).
        /// </summary>
        int Picture(List<string> src, int at, int width) {
            StringBuilder data = new StringBuilder();
            int i = at + 1;
            while (i < src.Count && !src[i].StartsWith("```", StringComparison.Ordinal)) {
                data.Append(src[i]).Append('\n');
                i++;
            }
            if (i >= src.Count) {
                return at;
            }
            NjArtPicture p = NjArtPicture.Decode(data.ToString());
            if (p == null) {
                return at;
            }
            _lines.Add(new PageLine());
            // half blocks make square pixels: width and height are reduced alike
            int w = Math.Min(Math.Min(p.W, MaxPicture), width);
            int h = Math.Min(Math.Max(1, (int)((long)p.H * w / p.W)), 2 * MaxPicture);
            if (p.W > MaxPicture && width >= MaxPicture) {
                h = Math.Min(p.H, 2 * MaxPicture);         // cut, not reduced, as large as a page shows
            }
            bool reduced = w < Math.Min(p.W, MaxPicture);
            for (int y = 0; y < h; y += 2) {
                PageLine line = new PageLine();
                for (int x = 0; x < w; x++) {
                    int sx = reduced ? (int)((long)(2 * x + 1) * p.W / (2 * w)) : x;
                    int sy = reduced ? (int)((long)(2 * y + 1) * p.H / (2 * h)) : y;
                    int next = reduced ? (int)((long)(2 * y + 3) * p.H / (2 * h)) : y + 1;
                    bool below = y + 1 < h && next < p.H;
                    int top = sy * p.W + sx, low = below ? next * p.W + sx : top;
                    bool up = p.Cover[top] >= 128, down = below && p.Cover[low] >= 128;
                    int style = up ? (p.Index[top] + 1) << FgShift : down ? (p.Index[low] + 1) << FgShift : 0;
                    if (up && down) {
                        style |= (p.Index[low] + 1) << BgShift;
                    }
                    Append(line, up ? "▀" : down ? "▄" : " ", Th.Tool, style);
                }
                _lines.Add(line);
            }
            _lines.Add(new PageLine());
            return i + 1;
        }

        const int MaxPicture = 512;     // columns and rows of a shown picture

        /// <summary>A line of a code block.</summary>
        PageLine CodeLine(string code, SourceKind lang, ref int state, int width) {
            Theme t = Th;
            string s = code.Replace("\t", "    ");
            PageLine hl = new PageLine();
            Append(hl, " ", t.Tool);
            byte[] attrs = new byte[s.Length + 1];
            LanguageServices.For(lang).Paint(s, attrs, t, ref state);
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
            Theme t = Th;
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
                PageLine head = new PageLine();
                Append(head, label, bar);
                _lines.Add(head);
            }
            // paragraphs of the quote: consecutive lines join, empty lines separate
            StringBuilder para = new StringBuilder();
            for (int k = 0; k <= body.Count; k++) {
                string b = k < body.Count ? body[k].Trim() : "";
                if (b.Length > 0) {
                    if (para.Length > 0) {
                        para.Append(' ');
                    }
                    para.Append(b);
                    continue;
                }
                if (para.Length > 0) {
                    _quoteBar = bar;
                    _quoteOn = true;
                    Paragraph("", "", para.ToString(), width - 2, text);
                    _quoteOn = false;
                    para.Clear();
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

        /// <summary>Sets each $source$ outside code spans as a one-line formula (in the look of code). The dollar signs hug the
        /// source and no digit follows the closing one, so prices stay text.</summary>
        static string InlineFormulas(string s) {
            if (s.IndexOf('$') < 0) {
                return s;
            }
            StringBuilder made = new StringBuilder();
            bool code = false;
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (c == '`') {
                    code = !code;
                }
                if (c == '\\' && i + 1 < s.Length) {
                    made.Append(c).Append(s[++i]);
                    continue;
                }
                if (c == '$' && !code && i + 1 < s.Length && s[i + 1] != ' ' && s[i + 1] != '$') {
                    int end = s.IndexOf('$', i + 1);
                    if (end > i + 1 && s[end - 1] != ' ' && (end + 1 >= s.Length || !char.IsDigit(s[end + 1]))) {
                        made.Append('`').Append(MathFormula.Inline(s.Substring(i + 1, end - i - 1)).Replace('`', '\'')).Append('`');
                        i = end;
                        continue;
                    }
                }
                made.Append(c);
            }
            return made.ToString();
        }

        /// <summary>Appends plain text with one attribute.</summary>
        static void Append(PageLine hl, string s, byte a) {
            hl.Text.Append(s);
            for (int i = 0; i < s.Length; i++) {
                hl.Attr.Add(a);
            }
        }

        /// <summary>Appends plain text with one attribute and a text style (Screen.StyleBold ...).</summary>
        static void Append(PageLine hl, string s, byte a, int style) {
            if (style != 0) {
                if (hl.Style == null) {
                    hl.Style = new List<int>();
                }
                while (hl.Style.Count < hl.Text.Length) {
                    hl.Style.Add(0);
                }
                for (int i = 0; i < s.Length; i++) {
                    hl.Style.Add(style);
                }
            }
            Append(hl, s, a);
        }

        /// <summary>The runs of inline Markdown (read as rich text does): their text, colour attribute, link and style
        /// bits.</summary>
        void Tokens(string s, byte normal, List<string> words, List<byte> attrs, List<string> targets, List<int> styles) {
            if (_inline == null) {
                _inline = new RichDocument();
                _inline.Features = (RichFeatures)~0;
            }
            RichDocument d = _inline;
            d.Pars[0] = new RichPar();
            d.Inline(d.Pars[0], InlineFormulas(s), 0, null, -1, ' ', ' ');
            Theme t = Th;
            List<RichRun> runs = d.Runs(0);
            for (int i = 0; i < runs.Count; i++) {
                RichRun r = runs[i];
                int style = (r.Bold ? Screen.StyleBold : 0) | (r.Italic ? Screen.StyleItalic : 0) | (r.Strike ? Screen.StyleStrike : 0) | (r.Underline ? Screen.StyleUnderline : 0);
                if (r.Color >= 0) {
                    style |= (ColorModels.Nearest(r.Color) + 1) << FgShift;
                }
                if (r.Back >= 0) {
                    style |= (ColorModels.Nearest(r.Back) + 1) << BgShift;
                }
                byte a = r.Link != null ? t.HelpLink : r.Code ? t.HelpCode : r.Strike ? t.HelpQuote : normal;     // bold and italic show by their form
                string text = r.Text;
                if (WikiLinks && r.Link == null && !r.Code) {
                    int from = 0, done = 0;
                    WikiSpan span;
                    while (WikiText.Next(text, ref from, out span)) {
                        if (span.Start > done) {
                            words.Add(text.Substring(done, span.Start - done));
                            attrs.Add(a);
                            targets.Add(null);
                            styles.Add(style);
                        }
                        words.Add(text.Substring(span.LabelStart, span.LabelLength));
                        attrs.Add(t.HelpLink);
                        targets.Add(span.Target);
                        styles.Add(style);
                        done = span.Start + span.Length;
                    }
                    if (done == text.Length && done > 0) {
                        continue;
                    }
                    text = text.Substring(done);
                }
                words.Add(text);
                attrs.Add(a);
                targets.Add(r.Link);
                styles.Add(style);
            }
        }

        /// <summary>Adds formatted text to one line without wrapping (headings, table cells); records links.</summary>
        void Inline(PageLine hl, string s, byte normal, int width, bool unused) {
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

        /// <summary>
        /// A heading of the big look: "#" 5 rows high, "##" 4, "###" 3, "####" 2, "#####" bold and underlined, "######" bold, each level in its own
        /// color. A word too wide for the page takes the next smaller size. A blank line follows a big one.
        /// </summary>
        void BigHeading(string title, int level, int width) {
            byte[] colors = { Th.Heading1, Th.Heading2, Th.Heading3, Th.Heading4, Th.Heading5, Th.Heading6 };
            byte attr = colors[Math.Min(level, 6) - 1];
            int rgb = Th.HeadingRgb[Math.Min(level, 6) - 1];
            int size = level <= 4 ? 6 - level : 1;
            BigFont font = BigFont.Fit(title, ShortHeadings ? Math.Min(2, size) : size, false, width);
            // wrapped normal text: a long one on a narrow help page, or one no face fits and that is wider than the page
            if (font != null ? ShortHeadings && font.Wrap(title, width).Count > 2 : title.Length > width) {
                int first = _lines.Count;
                Paragraph("", "", title, width, attr);
                for (int i = first; i < _lines.Count; i++) {
                    _lines[i].HeadingRgb = rgb;
                    _lines[i].HeadingAttr = attr;
                }
                _lines.Add(new PageLine());
                return;
            }
            if (font == null) {
                PageLine hl = new PageLine();
                Append(hl, title, attr, Screen.StyleBold | (level == 5 ? Screen.StyleUnderline : 0));
                hl.HeadingRgb = rgb;
                hl.HeadingAttr = attr;
                _lines.Add(hl);
                return;
            }
            List<int> starts = font.Wrap(title, width);
            for (int i = 0; i < starts.Count; i++) {
                int end = i + 1 < starts.Count ? starts[i + 1] : title.Length;
                string part = title.Substring(starts[i], end - starts[i]).TrimEnd(' ');
                for (int row = 0; row < font.Rows; row++) {
                    PageLine hl = new PageLine();
                    Append(hl, font.Row(part, row).TrimEnd(' '), attr, font.Rows == 2 ? Screen.StyleBold : 0);
                    hl.Font = font;
                    hl.Heading = part;
                    hl.HeadingRgb = rgb;
                    hl.HeadingAttr = attr;
                    hl.Row = row;
                    _lines.Add(hl);
                }
            }
            _lines.Add(new PageLine());
        }

        /// <summary>Records a link.</summary>
        void AddLink(int line, int x, int len, string target) {
            PageLink k = new PageLink();
            k.Line = line;
            k.X = x;
            k.Len = len;
            k.Target = target;
            _links.Add(k);
        }

        /// <summary>Wraps a paragraph into lines.</summary>
        void Paragraph(string bullet, string indent, string text, int width) {
            Paragraph(bullet, indent, text, width, Th.Tool);
        }

        bool _quoteOn;                  // paragraph lines start with a quote bar
        byte _quoteBar;

        /// <summary>A new output line: the quote bar first when a quote is being laid out.</summary>
        PageLine NewLine() {
            PageLine hl = new PageLine();
            if (_quoteOn) {
                Append(hl, "▌", _quoteBar);
                Append(hl, " ", Th.Tool);
            }
            return hl;
        }

        /// <summary>A wrapped paragraph (list items with their bullet) in a text color.</summary>
        void Paragraph(string bullet, string indent, string text, int width, byte normal) {
            Theme t = Th;
            List<string> w = new List<string>();
            List<byte> a = new List<byte>();
            List<string> tg = new List<string>();
            List<int> st = new List<int>();
            Tokens(text, normal, w, a, tg, st);
            PageLine hl = NewLine();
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
                            PageLink last = _links[_links.Count - 1];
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
        /// Lays out a table in a box. Each column gets at least its longest word and at most its longest cell; the
        /// room that is left goes to the columns by how much more they want. Cells wrap at words inside their column
        /// ("&lt;br&gt;" breaks a line, a word longer than the column is cut into pieces) and keep their alignment
        /// (":--", ":-:", "--:"). With a header row (separator row present) the first row is emphasized and ruled
        /// off with a double line; when a row takes several lines, rules separate all rows. A table whose longest
        /// words do not fit gets narrower columns down to four characters, then it is wider than the window and
        /// scrolls sideways.
        /// </summary>
        void Table(List<string[]> rows, string[] align, bool header, int width) {
            Theme t = Th;
            if (rows.Count == 0) {
                return;
            }
            int cols = 0;
            for (int r = 0; r < rows.Count; r++) {
                cols = Math.Max(cols, rows[r].Length);
            }
            if (cols == 0) {
                return;
            }
            int[] minW = new int[cols];
            int[] maxW = new int[cols];
            for (int r = 0; r < rows.Count; r++) {
                for (int c = 0; c < rows[r].Length; c++) {
                    int longest;
                    int full = CellWidth(rows[r][c], out longest);
                    maxW[c] = Math.Max(maxW[c], full);
                    minW[c] = Math.Max(minW[c], longest);
                }
            }
            int avail = width - (3 * cols + 1);         // "│ a │ b │"
            int[] w = new int[cols];
            int sum = 0;
            for (int c = 0; c < cols; c++) {
                w[c] = Math.Max(1, minW[c]);
                maxW[c] = Math.Max(w[c], maxW[c]);
                sum += w[c];
            }
            // too wide at the longest words: the widest columns give up room, down to four characters
            while (sum > avail) {
                int widest = 0;
                for (int c = 1; c < cols; c++) {
                    if (w[c] > w[widest]) {
                        widest = c;
                    }
                }
                if (w[widest] <= 4) {
                    break;
                }
                w[widest]--;
                sum--;
            }
            // room left: shared by how much each column wants beyond what it has
            int extra = avail - sum;
            int want = 0;
            for (int c = 0; c < cols; c++) {
                want += maxW[c] - w[c];
            }
            if (extra > 0 && want > 0) {
                if (extra >= want) {
                    for (int c = 0; c < cols; c++) {
                        w[c] = maxW[c];
                    }
                } else {
                    int given = 0;
                    for (int c = 0; c < cols; c++) {
                        int g = (int)((long)extra * (maxW[c] - w[c]) / want);
                        w[c] += g;
                        given += g;
                    }
                    for (int c = 0; given < extra && c < cols; c++) {
                        if (w[c] < maxW[c]) {
                            w[c]++;
                            given++;
                        }
                    }
                }
            }
            // the cells, wrapped to their columns
            List<PageLine>[,] cells = new List<PageLine>[rows.Count, cols];
            List<PageLink>[,] cellLinks = new List<PageLink>[rows.Count, cols];
            int[] height = new int[rows.Count];
            bool tall = false;
            for (int r = 0; r < rows.Count; r++) {
                byte normal = header && r == 0 ? t.HelpHeading : t.Tool;
                height[r] = 1;
                for (int c = 0; c < cols; c++) {
                    cellLinks[r, c] = new List<PageLink>();
                    cells[r, c] = CellLines(c < rows[r].Length ? rows[r][c] : "", normal, w[c], cellLinks[r, c]);
                    height[r] = Math.Max(height[r], cells[r, c].Count);
                }
                if (height[r] > 1 && !(header && r == 0)) {
                    tall = true;
                }
            }
            _lines.Add(TableRule(w, '┌', '─', '┬', '┐'));
            for (int r = 0; r < rows.Count; r++) {
                for (int k = 0; k < height[r]; k++) {
                    PageLine hl = NewLine();
                    Append(hl, "│", t.HelpQuote);
                    for (int c = 0; c < cols; c++) {
                        List<PageLine> cl = cells[r, c];
                        PageLine part = k < cl.Count ? cl[k] : null;
                        int len = part != null ? part.Text.Length : 0;
                        char al = AlignOf(align, c);
                        int lead = al == 'r' ? w[c] - len : al == 'c' ? (w[c] - len) / 2 : 0;
                        lead = Math.Max(0, lead);
                        Append(hl, " " + new string(' ', lead), t.Tool);
                        if (part != null) {
                            int x0 = hl.Text.Length;
                            List<PageLink> ls = cellLinks[r, c];
                            for (int q = 0; q < ls.Count; q++) {
                                if (ls[q].Line == k) {
                                    AddLink(_lines.Count, x0 + ls[q].X, ls[q].Len, ls[q].Target);
                                }
                            }
                            AppendLine(hl, part);
                        }
                        Append(hl, new string(' ', Math.Max(0, w[c] - len - lead)) + " ", t.Tool);
                        Append(hl, "│", t.HelpQuote);
                    }
                    _lines.Add(hl);
                }
                if (r < rows.Count - 1) {
                    if (header && r == 0) {
                        _lines.Add(TableRule(w, '╞', '═', '╪', '╡'));
                    } else if (tall) {
                        _lines.Add(TableRule(w, '├', '─', '┼', '┤'));
                    }
                }
            }
            _lines.Add(TableRule(w, '└', '─', '┴', '┘'));
        }

        /// <summary>A rule line of a table box: left corner, the line over each column, the crossings, right corner.</summary>
        PageLine TableRule(int[] w, char left, char line, char cross, char right) {
            StringBuilder b = new StringBuilder();
            b.Append(left);
            for (int c = 0; c < w.Length; c++) {
                b.Append(line, w[c] + 2);
                b.Append(c < w.Length - 1 ? cross : right);
            }
            PageLine hl = NewLine();
            Append(hl, b.ToString(), Th.HelpQuote);
            return hl;
        }

        /// <summary>Appends a rendered line (text, colors and text styles) to another.</summary>
        static void AppendLine(PageLine dst, PageLine src) {
            if (src.Style != null) {
                if (dst.Style == null) {
                    dst.Style = new List<int>();
                }
                while (dst.Style.Count < dst.Text.Length) {
                    dst.Style.Add(0);
                }
                for (int i = 0; i < src.Text.Length; i++) {
                    dst.Style.Add(i < src.Style.Count ? src.Style[i] : 0);
                }
            }
            dst.Text.Append(src.Text.ToString());
            dst.Attr.AddRange(src.Attr);
        }

        /// <summary>
        /// The lines of a table cell wrapped to a column width: at blanks, at "&lt;br&gt;", and inside a word longer
        /// than the column. links gets the cell's links (Line: the cell line, X: the column in it).
        /// </summary>
        List<PageLine> CellLines(string cell, byte normal, int cw, List<PageLink> links) {
            List<PageLine> result = new List<PageLine>();
            string[] parts = BrTag.Split(cell.Trim());
            for (int p = 0; p < parts.Length; p++) {
                List<string> ws = new List<string>();
                List<byte> a = new List<byte>();
                List<string> tg = new List<string>();
                List<int> st = new List<int>();
                Tokens(parts[p].Trim(), normal, ws, a, tg, st);
                PageLine hl = new PageLine();
                for (int k = 0; k < ws.Count; k++) {
                    string run = ws[k];
                    int i = 0;
                    while (i < run.Length) {
                        int sp = run.IndexOf(' ', i);
                        string piece = sp < 0 ? run.Substring(i) : run.Substring(i, sp - i + 1);
                        i += piece.Length;
                        if (hl.Text.Length == 0) {
                            piece = piece.TrimStart(' ');
                        }
                        string word = piece.TrimEnd(' ');
                        if (hl.Text.Length > 0 && hl.Text.Length + word.Length > cw) {
                            result.Add(TrimLine(hl));
                            hl = new PageLine();
                            piece = piece.TrimStart(' ');
                            word = piece.TrimEnd(' ');
                        }
                        // a word longer than the column: pieces of the column's width
                        while (word.Length > cw) {
                            CellLink(links, result.Count, hl.Text.Length, cw, tg[k]);
                            Append(hl, word.Substring(0, cw), a[k], st[k]);
                            result.Add(hl);
                            hl = new PageLine();
                            word = word.Substring(cw);
                            piece = piece.Substring(cw);
                        }
                        if (piece.Length == 0) {
                            continue;
                        }
                        CellLink(links, result.Count, hl.Text.Length, word.Length, tg[k]);
                        Append(hl, piece, a[k], st[k]);
                    }
                }
                result.Add(TrimLine(hl));
            }
            return result;
        }

        /// <summary>Records a link piece of a table cell; a piece right after one of the same link on its line extends it.</summary>
        static void CellLink(List<PageLink> links, int line, int x, int len, string target) {
            if (target == null || len <= 0) {
                return;
            }
            if (links.Count > 0) {
                PageLink last = links[links.Count - 1];
                if (last.Line == line && last.Target == target && last.X + last.Len >= x - 1) {
                    last.Len = x + len - last.X;
                    return;
                }
            }
            PageLink k = new PageLink();
            k.Line = line;
            k.X = x;
            k.Len = len;
            k.Target = target;
            links.Add(k);
        }

        /// <summary>Removes the blanks at the end of a rendered line.</summary>
        static PageLine TrimLine(PageLine hl) {
            int n = hl.Text.Length;
            while (n > 0 && hl.Text[n - 1] == ' ') {
                n--;
            }
            hl.Text.Length = n;
            hl.Attr.RemoveRange(n, hl.Attr.Count - n);
            if (hl.Style != null && hl.Style.Count > n) {
                hl.Style.RemoveRange(n, hl.Style.Count - n);
            }
            return hl;
        }

        /// <summary>"&lt;br&gt;", "&lt;br/&gt;" or "&lt;br /&gt;": a line break inside a table cell.</summary>
        static readonly System.Text.RegularExpressions.Regex BrTag = new System.Text.RegularExpressions.Regex("<br\\s*/?>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Visible width of a table cell (Markdown marks and link targets removed) and of its longest word.</summary>
        int CellWidth(string cell, out int longest) {
            longest = 0;
            int widest = 0;
            string[] parts = BrTag.Split(cell.Trim());
            for (int p = 0; p < parts.Length; p++) {
                List<string> ws = new List<string>();
                List<byte> a = new List<byte>();
                List<string> tg = new List<string>();
                Tokens(parts[p].Trim(), Th.Tool, ws, a, tg, new List<int>());
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < ws.Count; i++) {
                    b.Append(ws[i]);
                }
                string s = b.ToString().Trim();
                widest = Math.Max(widest, s.Length);
                string[] words = s.Split(' ');
                for (int i = 0; i < words.Length; i++) {
                    longest = Math.Max(longest, words[i].Length);
                }
            }
            return widest;
        }
    }
}
