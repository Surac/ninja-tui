// A small rich text control for the text of a picture (art's text layers) or a note: paragraphs of characters with
// bold, italic, underline, a colour and links, bullet and numbered lists, and tables. Features say how much Markdown
// the control knows (Features is a bit pattern the program sets: Bold, Italic, Underline, Color, Background, Link, Bullet, Number, Table, Image;
// presets Text, Links, Lists, Tables and All); ToMarkdown and SetMarkdown convert to and from Markdown at that level. It wraps at words, edits like a memo (caret, selection
// with Shift, Ctrl+Left/Right by word, Home, End, typing, paste, cut, copy, Enter, Backspace, Del), takes the style
// keys Ctrl+B or Alt+B, Alt+I (Ctrl+I is Tab in a terminal), Ctrl+U or Alt+U, Ctrl+K (colour) and Ctrl+L (bullet list), and gives its content as runs: stretches
// of equal attributes, so a program stores or draws the text its own way. With the Layout feature each paragraph has a
// size (the terminal's font or 3 to 5 rows of the big font), an alignment and grey steps; the program stores those.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>A stretch of text with one set of attributes.</summary>
    public sealed class RichRun {
        /// <summary>The text (no line breaks).</summary>
        public string Text = "";
        /// <summary>Bold.</summary>
        public bool Bold;
        /// <summary>Italic.</summary>
        public bool Italic;
        /// <summary>Underlined.</summary>
        public bool Underline;
        /// <summary>Struck through.</summary>
        public bool Strike;
        /// <summary>The colour 0xRRGGBB, -1 for the control's own.</summary>
        public int Color = -1;
        /// <summary>The address the text links to (null: no link).</summary>
        public string Link;
        /// <summary>The background colour 0xRRGGBB (an entry of the 256 colour table), -1 for none.</summary>
        public int Back = -1;
        /// <summary>Inline code (written as `text`).</summary>
        public bool Code;

        /// <summary>A run.</summary>
        public RichRun(string text, bool bold, bool italic, bool underline, int color) {
            Text = text;
            Bold = bold;
            Italic = italic;
            Underline = underline;
            Color = color;
        }
    }

    /// <summary>The features of a RichMemo and of its Markdown, one bit each; the program switches on what it wants (the user cannot).</summary>
    [Flags]
    public enum RichFeatures {
        /// <summary>plain text only</summary>
        None = 0,
        /// <summary>bold (**text**)</summary>
        Bold = 1,
        /// <summary>italic (*text*)</summary>
        Italic = 2,
        /// <summary>underline (&lt;u&gt;text&lt;/u&gt;)</summary>
        Underline = 4,
        /// <summary>strike through (~~text~~; SGR 9, which nearly every terminal knows except the Linux console)</summary>
        Strike = 8,
        /// <summary>a text colour, an entry of the 256 colour table ([text]{c=196})</summary>
        Color = 16,
        /// <summary>a background colour ([text]{bg=17})</summary>
        Background = 32,
        /// <summary>links ([text](address))</summary>
        Link = 64,
        /// <summary>bullet lists ("- ")</summary>
        Bullet = 128,
        /// <summary>numbered lists ("1. ")</summary>
        Number = 256,
        /// <summary>tables (rows written as | cell | cell |, aligned on request)</summary>
        Table = 512,
        /// <summary>inline images: reserved</summary>
        Image = 1024,
        /// <summary>block elements: headings (#), quotes (&gt;), rules (---) and code blocks (```)</summary>
        Blocks = 2048,
        /// <summary>bold, italic, underline, strike through and text colour</summary>
        Text = Bold | Italic | Underline | Strike | Color,
        /// <summary>Text and links</summary>
        Links = Text | Link,
        /// <summary>Links and bullet and numbered lists</summary>
        Lists = Links | Bullet | Number,
        /// <summary>Lists and tables</summary>
        Tables = Lists | Table,
        /// <summary>every feature of Markdown</summary>
        All = Tables | Background | Image | Blocks,
        /// <summary>a size (big font), an alignment and grey steps per paragraph; Markdown cannot hold them, the program stores them</summary>
        Layout = 4096
    }

    /// <summary>How the lines of a paragraph of a RichMemo stand.</summary>
    public enum RichAlign {
        /// <summary>at the left edge</summary>
        Left,
        /// <summary>in the middle</summary>
        Center,
        /// <summary>at the right edge</summary>
        Right,
        /// <summary>both edges straight (the last line of a paragraph stays left)</summary>
        Justify
    }

    /// <summary>Where a RichMemo shows its own formatting buttons.</summary>
    public enum RichBar {
        /// <summary>no buttons</summary>
        None,
        /// <summary>a row of buttons above the text</summary>
        Top,
        /// <summary>a row of buttons below the text</summary>
        Bottom
    }

    /// <summary>An editable text with bold, italic, underline, colours and bullet lists.</summary>
    public sealed class RichMemo : Control {
        const int Bold = 1, Italic = 2, Underline = 4, Strike = 8;
        const int CodeBg = 511;     // the background value that marks inline code
        const int BgShift = 4, BgMask = 0x1FF << 4, LinkShift = 13;     // a style value: 4 style bits, the background index + 1, the link number

        sealed class Par {
            public StringBuilder Text = new StringBuilder();
            public List<int> Style = new List<int>();       // per character: Bold, Italic, Underline bits
            public List<int> Color = new List<int>();       // per character: 0xRRGGBB or -1
            public bool Bullet;
            public bool Number;
            public bool Table;
            public int Task;                                // a bullet item with a box: 1 open, 2 done
            public int Depth;                               // nesting of a list item (two blanks per level in Markdown)
            public int Kind;                                // 0 text, 1..6 heading level, 7 quote, 8 rule, 9 code line
            public int Size = 1;                            // screen rows of a line: 1 the terminal's font, 3..5 the big font
            public RichAlign Align;
            public bool Smooth;                             // grey steps in the big font
        }

        sealed class VisualLine {
            public int Par, At, Length, Indent;
            public int Height;                              // screen rows
            public int[] X;                                 // column of each character from the text's start, and of the end
        }

        readonly List<Par> _pars = new List<Par>();
        readonly List<string> _links = new List<string>();     // the addresses; the style of a character holds its number (from 1) above the three style bits
        RichFeatures _features = RichFeatures.Lists;
        int _row, _col;                 // the caret: paragraph and character
        int _ar = -1, _ac;              // the other end of the selection (-1: none)
        int _pendStyle, _pendColor = -1;    // what the next typed character gets
        int _top;                       // first shown visual line
        int _wantX = -1;                // the column Up and Down keep
        int _wrapW = -1, _wrapVersion = -1, _wrapRoom, _version;
        MarkdownPage _page;             // the layout of a read-only text
        int _pageVersion = -1;          // the content version the page was made from
        string _source = "";            // the Markdown of SetMarkdown
        int _sourceVersion = -1;        // the content version it belongs to
        bool _given;                    // the page's lines were given directly, not made from the content
        readonly List<VisualLine> _lines = new List<VisualLine>();
        static string _clipText = "";
        static List<Par> _clipPars;

        /// <summary>The control is for reading and copying only.</summary>
        public bool ReadOnly;
        /// <summary>The formatting buttons: B I U, colour, bullets, numbers, link and table as far as the level allows; they show what the caret has.</summary>
        public RichBar Bar = RichBar.None;
        /// <summary>
        /// The seal of a line, shown in a margin (null: no seals). It is asked with the paragraph's number and shown on
        /// its first row; on a read-only page with the number of the Markdown source line.
        /// </summary>
        public Func<int, Seal> LineSeal;
        /// <summary>The seals stand at the right edge instead of the left one.</summary>
        public bool SealsRight;

        /// <summary>The columns the seals take from the text (the left margin is free anyway).</summary>
        internal int SealRoom {
            get { return LineSeal != null && SealsRight ? 1 : 0; }
        }

        /// <summary>The screen column of the seals.</summary>
        int SealX {
            get { return SealsRight ? Bounds.X + Width - 2 : Bounds.X; }
        }

        /// <summary>The rows the text has (the control without its button row).</summary>
        int Rows {
            get { return Math.Max(1, Height - (Bar != RichBar.None ? 1 : 0)); }
        }

        /// <summary>The screen row of the first text row.</summary>
        int TextY {
            get { return Bounds.Y + (Bar == RichBar.Top ? 1 : 0); }
        }

        /// <summary>The screen row of the buttons.</summary>
        int BarY {
            get { return Bar == RichBar.Top ? Bounds.Y : Bounds.Y + Height - 1; }
        }

        /// <summary>The buttons: label, width, id (0 bold, 1 italic, 2 underline, 3 strike, 4 colour, 5 bullets, 6 numbers, 7 link, 8 table, 9 table align, 10 background, 11 size, 12 alignment, 13 grey steps).</summary>
        List<int[]> Buttons(out string[] labels) {
            List<int[]> l = new List<int[]>();
            List<string> n = new List<string>();
            string[] all = { "B", "I", "U", "S", "A", "Bg", "•", "1.", "Link", "Table", "Align" };
            int[] ids = { 0, 1, 2, 3, 4, 10, 5, 6, 7, 8, 9 };
            for (int i = 0; i < all.Length; i++) {
                int id = ids[i];
                if (!Has(id < 4 ? (RichFeatures)(1 << id) : id == 4 ? RichFeatures.Color : id == 10 ? RichFeatures.Background : id == 5 ? RichFeatures.Bullet : id == 6 ? RichFeatures.Number : id == 7 ? RichFeatures.Link : RichFeatures.Table)) {
                    continue;
                }
                n.Add(all[i]);
                l.Add(new int[] { id, all[i].Length + 2 });
            }
            if (Has(RichFeatures.Layout)) {
                Par p = _pars[_row];
                string[] layout = { "Size " + p.Size, p.Align.ToString(), "Grey" };
                for (int i = 0; i < layout.Length; i++) {
                    n.Add(layout[i]);
                    l.Add(new int[] { 11 + i, layout[i].Length + 2 });
                }
            }
            labels = n.ToArray();
            return l;
        }

        /// <summary>Runs button id.</summary>
        void PressButton(int id) {
            switch (id) {
                case 0: ToggleBold(); break;
                case 1: ToggleItalic(); break;
                case 2: ToggleUnderline(); break;
                case 3: ToggleStrike(); break;
                case 4: AskColor(); break;
                case 5: ToggleBullet(); break;
                case 6: ToggleNumbered(); break;
                case 7: AskLink(); break;
                case 8: InsertTable(2, 2); break;
                case 9: AlignTable(); break;
                case 10: AskBack(); break;
                case 11: SetSize(_pars[_row].Size == 1 ? 3 : _pars[_row].Size == 5 ? 1 : _pars[_row].Size + 1); break;
                case 12: SetAlign((RichAlign)(((int)_pars[_row].Align + 1) % 4)); break;
                case 13: SetSmooth(!_pars[_row].Smooth); break;
            }
        }

        /// <summary>Asks for the colour of the selection or of the next typed text.</summary>
        void AskColor() {
            int rgb = ColorDialog.Ask(App, "Text color", _pendColor >= 0 ? _pendColor : 0xFFFFFF);
            if (rgb >= 0) {
                SetColor(rgb);
            }
        }

        /// <summary>Asks for the background colour of the selection or of the next typed text; takes it off when the caret has one and there is no selection.</summary>
        void AskBack() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1) && (_pendStyle & BgMask) != 0) {
                SetBackColor(-1);
                return;
            }
            int rgb = ColorDialog.Ask(App, "Background color", 0x000080);
            if (rgb >= 0) {
                SetBackColor(rgb);
            }
        }

        /// <summary>Asks for the address of the selection's link.</summary>
        void AskLink() {
            string url = App.InputBox("Link", "~A~ddress (empty: no link)", LinkAtCaret() ?? "");
            if (url != null) {
                SetLink(url.Trim());
            }
        }

        /// <summary>True when the caret is in a paragraph of the kind of button id (bullet, numbers) or the pending style has its bit.</summary>
        bool ButtonOn(int id) {
            Par p = _pars[_row];
            switch (id) {
                case 0: return (_pendStyle & Bold) != 0;
                case 1: return (_pendStyle & Italic) != 0;
                case 2: return (_pendStyle & Underline) != 0;
                case 3: return (_pendStyle & Strike) != 0;
                case 4: return _pendColor >= 0;
                case 5: return p.Bullet;
                case 6: return p.Number;
                case 7: return LinkAtCaret() != null;
                case 10: return (_pendStyle & BgMask) != 0;
                case 13: return p.Smooth;
            }
            return false;
        }

        /// <summary>Draws the button row.</summary>
        void DrawBar(Screen s) {
            Theme t = App.Theme;
            int y = BarY;
            s.Fill(new Rect(Bounds.X, y, Math.Max(0, Width), 1), ' ', t.Menu);
            string[] labels;
            List<int[]> b = Buttons(out labels);
            int x = Bounds.X + 1;
            for (int i = 0; i < b.Count; i++) {
                if (x + b[i][1] > Bounds.X + Width) {
                    break;
                }
                bool on = ButtonOn(b[i][0]);
                byte a = on ? t.MenuSel : t.Menu;
                s.Text(x, y, " " + labels[i] + " ", a);
                if (b[i][0] <= 3) {
                    s.SetStyle(x + 1, y, 1 << b[i][0]);
                }
                if (b[i][0] == 10 && (_pendStyle & BgMask) != 0) {
                    s.SetBgRgb(x + 1, y, ColorModels.Xterm(((_pendStyle & BgMask) >> BgShift) - 1));
                }
                if (b[i][0] == 4 && _pendColor >= 0) {
                    s.SetFgRgb(x + 1, y, _pendColor);
                }
                x += b[i][1] + 1;
            }
        }

        /// <summary>The button under a screen column of the button row, or -1.</summary>
        int ButtonAt(int mx) {
            string[] labels;
            List<int[]> b = Buttons(out labels);
            int x = Bounds.X + 1;
            for (int i = 0; i < b.Count; i++) {
                if (mx >= x && mx < x + b[i][1]) {
                    return b[i][0];
                }
                x += b[i][1] + 1;
            }
            return -1;
        }
        /// <summary>Called with the address when a link is clicked (a click in a read-only field, Ctrl+click in an editable one).</summary>
        public Action<string> LinkClicked;

        /// <summary>The features the control knows (a bit pattern, set by the program): what it edits, shows, reads from and writes as Markdown. Switching one off removes it from the content.</summary>
        public RichFeatures Features {
            get { return _features; }
            set {
                _features = value;
                int keep = ((1 << LinkShift) - 1) & ~((Has(RichFeatures.Bold) ? 0 : Bold) | (Has(RichFeatures.Italic) ? 0 : Italic) | (Has(RichFeatures.Underline) ? 0 : Underline) | (Has(RichFeatures.Strike) ? 0 : Strike));
                for (int i = 0; i < _pars.Count; i++) {
                    Par q = _pars[i];
                    for (int c = 0; c < q.Style.Count; c++) {
                        int st = q.Style[c];
                        st = (st & keep) | (st & ~((1 << LinkShift) - 1));
                        bool isCode = (st & BgMask) >> BgShift == CodeBg;
                        if (isCode ? !Has(RichFeatures.Blocks) : !Has(RichFeatures.Background)) {
                            st &= ~BgMask;
                        }
                        if (!Has(RichFeatures.Link)) {
                            st &= (1 << LinkShift) - 1;
                        }
                        q.Style[c] = st;
                        if (!Has(RichFeatures.Color)) {
                            q.Color[c] = -1;
                        }
                    }
                    q.Bullet = q.Bullet && Has(RichFeatures.Bullet);
                    q.Number = q.Number && Has(RichFeatures.Number);
                    q.Table = q.Table && Has(RichFeatures.Table);
                    if (!Has(RichFeatures.Layout)) {
                        q.Size = 1;
                        q.Align = RichAlign.Left;
                        q.Smooth = false;
                    }
                    if (q.Kind > 0 && !Has(RichFeatures.Blocks)) {
                        q.Kind = 0;
                    }
                }
                _pendStyle &= keep;
                _version++;
            }
        }

        /// <summary>True when all the bits of f are on.</summary>
        bool Has(RichFeatures f) {
            return (_features & f) == f;
        }

        /// <summary>The number of an address in the table of links (from 1; 0 for none).</summary>
        int LinkId(string url) {
            if (string.IsNullOrEmpty(url)) {
                return 0;
            }
            int i = _links.IndexOf(url);
            if (i < 0) {
                _links.Add(url);
                i = _links.Count - 1;
            }
            return i + 1;
        }

        /// <summary>The address of a style value (null: none).</summary>
        string LinkOf(int style) {
            int id = style >> LinkShift;
            return id > 0 && id <= _links.Count ? _links[id - 1] : null;
        }

        /// <summary>Indent of the text of a paragraph: bullets take two columns, numbers three.</summary>
        static int Indent(Par p) {
            return (p.Bullet || p.Number ? 2 * p.Depth : 0) + (p.Number ? 3 : p.Bullet ? 2 : p.Kind == 7 ? 2 : p.Kind == 9 ? 1 : 0);
        }

        /// <summary>A rich text field at a position with a size.</summary>
        public RichMemo(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            _pars.Add(new Par());
        }

        /// <summary>The number of paragraphs.</summary>
        public int ParagraphCount {
            get { return _pars.Count; }
        }

        /// <summary>True when paragraph p is a bullet list item.</summary>
        public bool IsBullet(int p) {
            return _pars[p].Bullet;
        }

        /// <summary>True when paragraph p is a numbered list item.</summary>
        public bool IsNumbered(int p) {
            return _pars[p].Number;
        }

        /// <summary>True when paragraph p is a table row.</summary>
        public bool IsTableRow(int p) {
            return _pars[p].Table;
        }

        /// <summary>The text as Markdown at the control's level: **bold**, *italic*, &lt;u&gt;underline&lt;/u&gt;, [text](address), "- " and "1. " list items and table rows as they are; colours have no Markdown form and are left out.</summary>
        public string ToMarkdown() {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _pars.Count; i++) {
                Par q = _pars[i];
                if (i > 0) {
                    sb.Append('\n');
                }
                if (q.Table && Has(RichFeatures.Table)) {
                    sb.Append(q.Text.ToString());
                    continue;
                }
                if (q.Kind == 9 && Has(RichFeatures.Blocks)) {
                    if (i == 0 || _pars[i - 1].Kind != 9) {
                        sb.Append("```\n");
                    }
                    sb.Append(q.Text.ToString());
                    if (i + 1 >= _pars.Count || _pars[i + 1].Kind != 9) {
                        sb.Append("\n```");
                    }
                    continue;
                }
                if (q.Kind == 8 && Has(RichFeatures.Blocks)) {
                    sb.Append("---");
                    continue;
                }
                if (q.Kind >= 1 && q.Kind <= 6 && Has(RichFeatures.Blocks)) {
                    sb.Append(new string('#', q.Kind)).Append(' ');
                } else if (q.Kind == 7 && Has(RichFeatures.Blocks)) {
                    sb.Append("> ");
                }
                if ((q.Bullet && Has(RichFeatures.Bullet)) || (q.Number && Has(RichFeatures.Number))) {
                    sb.Append(' ', 2 * q.Depth);
                }
                if (q.Bullet && Has(RichFeatures.Bullet)) {
                    sb.Append(q.Task == 1 && Has(RichFeatures.Blocks) ? "- [ ] " : q.Task == 2 && Has(RichFeatures.Blocks) ? "- [x] " : "- ");
                } else if (q.Number && Has(RichFeatures.Number)) {
                    sb.Append(NumberOf(i)).Append(". ");
                }
                List<RichRun> runs = Runs(i);
                int k = 0;
                while (k < runs.Count) {
                    int e = k + 1;
                    while (e < runs.Count && runs[e].Color == runs[k].Color && runs[e].Back == runs[k].Back) {
                        e++;
                    }
                    StringBuilder grp = new StringBuilder();
                    for (int g = k; g < e; g++) {
                        grp.Append(RunMarkdown(runs[g]));
                    }
                    string gs = grp.ToString();
                    if ((runs[k].Color >= 0 || runs[k].Back >= 0) && gs.Trim().Length > 0) {      // the colours wrap the words, not the blanks around them
                        string core = gs.Trim();
                        int lead = gs.IndexOf(core, StringComparison.Ordinal);
                        string attr = runs[k].Color >= 0 ? "c=" + ColorModels.Nearest(runs[k].Color) : "";
                        if (runs[k].Back >= 0) {
                            attr += (attr.Length > 0 ? " " : "") + "bg=" + ColorModels.Nearest(runs[k].Back);
                        }
                        gs = gs.Substring(0, lead) + "[" + core + "]{" + attr + "}" + gs.Substring(lead + core.Length);
                    }
                    sb.Append(gs);
                    k = e;
                }
            }
            return sb.ToString();
        }

        /// <summary>One run as Markdown without its colour: ** * &lt;u&gt; and [text](address) around the words, the blanks outside.</summary>
        string RunMarkdown(RichRun run) {
            string x = run.Text, core = x.Trim();
            if (core.Length == 0) {
                return x;
            }
            int lead = x.IndexOf(core, StringComparison.Ordinal);
            string trail = x.Substring(lead + core.Length);
            if (run.Code && Has(RichFeatures.Blocks)) {
                return x.Substring(0, lead) + "`" + core + "`" + trail;
            }
            if (run.Bold && Has(RichFeatures.Bold)) {
                core = "**" + core + "**";
            }
            if (run.Italic && Has(RichFeatures.Italic)) {
                core = "*" + core + "*";
            }
            if (run.Strike && Has(RichFeatures.Strike)) {
                core = "~~" + core + "~~";
            }
            if (run.Underline && Has(RichFeatures.Underline)) {
                core = "<u>" + core + "</u>";
            }
            if (run.Link != null && Has(RichFeatures.Link)) {
                core = "[" + core + "](" + run.Link + ")";
            }
            return x.Substring(0, lead) + core + trail;
        }

        /// <summary>Replaces the content with Markdown (the inverse of ToMarkdown, at the control's level: lists and table rows are plain text below their level).</summary>
        public void SetMarkdown(string md) {
            _source = (md ?? "").Replace("\r", "");
            _given = false;
            int keepTop = _page != null ? _page.Top : 0;
            _pars.Clear();
            string[] lines = (md ?? "").Replace("\r", "").Split('\n');
            bool code = false;
            for (int i = 0; i < lines.Length; i++) {
                string line = lines[i];
                Par q = new Par();
                if (Has(RichFeatures.Blocks)) {
                    if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) {
                        code = !code;           // the fences are not kept: the lines between them are code
                        continue;
                    }
                    if (code) {
                        q.Kind = 9;
                        AppendPlain(q, line);
                        _pars.Add(q);
                        continue;
                    }
                    string tl = line.Trim();
                    if (tl.Length >= 3 && (tl.Replace("-", "").Length == 0 || tl.Replace("*", "").Length == 0 || tl.Replace("_", "").Length == 0)) {
                        q.Kind = 8;
                        _pars.Add(q);
                        continue;
                    }
                    int h = 0;
                    while (h < line.Length && line[h] == '#') {
                        h++;
                    }
                    if (h >= 1 && h <= 6 && h < line.Length && line[h] == ' ') {
                        q.Kind = h;
                        line = line.Substring(h + 1);
                    } else if (line.StartsWith("> ", StringComparison.Ordinal)) {
                        q.Kind = 7;
                        line = line.Substring(2);
                    }
                }
                if (Has(RichFeatures.Table) && line.TrimStart().StartsWith("|", StringComparison.Ordinal)) {
                    q.Table = true;
                    AppendPlain(q, line.Trim());
                    _pars.Add(q);
                    continue;
                }
                {
                    int lead = 0;
                    while (lead < line.Length && line[lead] == ' ') {
                        lead++;
                    }
                    string rest = line.Substring(lead);
                    bool item = (Has(RichFeatures.Bullet) && (rest.StartsWith("- ", StringComparison.Ordinal) || rest.StartsWith("* ", StringComparison.Ordinal)))
                        || (Has(RichFeatures.Number) && rest.Length > 2 && char.IsDigit(rest[0]) && rest.IndexOf(". ", StringComparison.Ordinal) > 0 && rest.Substring(0, rest.IndexOf(". ", StringComparison.Ordinal)).Trim().Length > 0 && IsDigits(rest.Substring(0, rest.IndexOf(". ", StringComparison.Ordinal))));
                    if (item && lead > 0) {
                        q.Depth = Math.Min(6, lead / 2);
                        line = rest;
                    }
                    if (Has(RichFeatures.Bullet) && (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))) {
                        q.Bullet = true;
                        line = line.Substring(2);
                        if (Has(RichFeatures.Blocks) && line.Length >= 4 && line[0] == '[' && (line[1] == ' ' || line[1] == 'x' || line[1] == 'X') && line[2] == ']' && line[3] == ' ') {
                            q.Task = line[1] == ' ' ? 1 : 2;
                            line = line.Substring(4);
                        }
                    } else {
                        int d = 0;
                        while (d < line.Length && char.IsDigit(line[d])) {
                            d++;
                        }
                        if (Has(RichFeatures.Number) && d > 0 && d + 1 < line.Length && line[d] == '.' && line[d + 1] == ' ') {
                            q.Number = true;
                            line = line.Substring(d + 2);
                        }
                    }
                }
                Inline(q, line, 0, null, -1);
                _pars.Add(q);
            }
            if (_pars.Count == 0) {
                _pars.Add(new Par());
            }
            _row = 0;
            _col = 0;
            _ar = -1;
            _version++;
            _sourceVersion = _version;
            if (_page != null) {
                _page.Top = keepTop;            // a page that gets a changed text keeps its view
            }
        }

        /// <summary>True when s is not empty and only digits.</summary>
        static bool IsDigits(string s) {
            for (int i = 0; i < s.Length; i++) {
                if (!char.IsDigit(s[i])) {
                    return false;
                }
            }
            return s.Length > 0;
        }

        /// <summary>Adds text without attributes.</summary>
        static void AppendPlain(Par q, string s) {
            for (int i = 0; i < s.Length; i++) {
                q.Text.Append(s[i]);
                q.Style.Add(0);
                q.Color.Add(-1);
            }
        }

        /// <summary>The position of the bracket that closes the one at i (nested brackets count); -1 when there is none.</summary>
        internal static int MatchBracket(string s, int i) {
            int depth = 0;
            if (s.IndexOf(']', i) < 0) {
                return -1;                  // a line full of "[" is not scanned once per bracket
            }
            for (int k = i; k < s.Length; k++) {
                depth += s[k] == '[' ? 1 : s[k] == ']' ? -1 : 0;
                if (depth == 0) {
                    return k;
                }
            }
            return -1;
        }

        /// <summary>Reads the attributes of a colour span: "196", "c=196", "bg=17" or "c=196 bg=17" (entries 0..255); false for anything else.</summary>
        internal static bool Attributes(string a, out int fg, out int bg) {
            fg = -1;
            bg = -1;
            string[] parts = a.Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) {
                return false;
            }
            for (int i = 0; i < parts.Length; i++) {
                string key = "c", val = parts[i];
                int eq = val.IndexOf('=');
                if (eq >= 0) {
                    key = val.Substring(0, eq);
                    val = val.Substring(eq + 1);
                }
                int n;
                if (!int.TryParse(val, out n) || n < 0 || n > 255 || key != "c" && key != "bg") {
                    return false;
                }
                if (key == "c") {
                    fg = n;
                } else {
                    bg = n;
                }
            }
            return true;
        }

        /// <summary>Parses the inline Markdown of a line into a paragraph: ** and * (or _), the tags u, and links.</summary>
        void Inline(Par q, string s, int style, string link, int color) {
            int i = 0;
            while (i < s.Length) {
                int close;
                if (Has(RichFeatures.Blocks) && s[i] == '`' && (close = s.IndexOf('`', i + 1)) > i + 1) {
                    string code = s.Substring(i + 1, close - i - 1);
                    for (int k = 0; k < code.Length; k++) {
                        q.Text.Append(code[k]);
                        q.Style.Add((style & ~BgMask) | (CodeBg << BgShift));
                        q.Color.Add(-1);
                    }
                    i = close + 1;
                    continue;
                }
                if (s[i] == '[') {
                    int end = MatchBracket(s, i);
                    if ((Has(RichFeatures.Color) || Has(RichFeatures.Background)) && end > 0 && end + 1 < s.Length && s[end + 1] == '{') {          // [text]{c=196 bg=17}: a colour span
                        int fg, bg, brace = s.IndexOf('}', end + 2);
                        if (brace > 0 && Attributes(s.Substring(end + 2, brace - end - 2), out fg, out bg)) {
                            Inline(q, s.Substring(i + 1, end - i - 1), bg >= 0 && Has(RichFeatures.Background) ? (style & ~BgMask) | ((bg + 1) << BgShift) : style, link, fg >= 0 && Has(RichFeatures.Color) ? ColorModels.Xterm(fg) : color);
                            i = brace + 1;
                            continue;
                        }
                    }
                    if (Has(RichFeatures.Link) && end > 0 && end + 1 < s.Length && s[end + 1] == '(') {      // [text](address): a link
                        int close2 = s.IndexOf(')', end + 2);
                        if (close2 > 0) {
                            Inline(q, s.Substring(i + 1, end - i - 1), style, s.Substring(end + 2, close2 - end - 2), color);
                            i = close2 + 1;
                            continue;
                        }
                    }
                }
                if (Has(RichFeatures.Bold) && s.Length - i >= 4 && s[i] == '*' && s[i + 1] == '*' && (close = s.IndexOf("**", i + 2, StringComparison.Ordinal)) > 0) {
                    Inline(q, s.Substring(i + 2, close - i - 2), style | Bold, link, color);
                    i = close + 2;
                    continue;
                }
                if (Has(RichFeatures.Strike) && string.CompareOrdinal(s, i, "~~", 0, 2) == 0 && (close = s.IndexOf("~~", i + 2, StringComparison.Ordinal)) > i + 2) {
                    Inline(q, s.Substring(i + 2, close - i - 2), style | Strike, link, color);
                    i = close + 2;
                    continue;
                }
                if (Has(RichFeatures.Strike) && s[i] == '~' && i + 2 < s.Length && s[i + 1] != '~' && s[i + 1] != ' ' && (close = s.IndexOf('~', i + 2)) > 0 && s[close - 1] != ' ' && (close + 1 >= s.Length || s[close + 1] != '~')) {
                    Inline(q, s.Substring(i + 1, close - i - 1), style | Strike, link, color);        // GFM also allows one tilde: ~text~
                    i = close + 1;
                    continue;
                }
                if (Has(RichFeatures.Italic) && (s[i] == '*' || s[i] == '_') && i + 1 < s.Length && s[i + 1] != s[i] && (close = s.IndexOf(s[i], i + 1)) > i + 1) {
                    Inline(q, s.Substring(i + 1, close - i - 1), style | Italic, link, color);
                    i = close + 1;
                    continue;
                }
                if (Has(RichFeatures.Underline) && string.CompareOrdinal(s, i, "<u>", 0, 3) == 0 && (close = s.IndexOf("</u>", i + 3, StringComparison.Ordinal)) > 0) {
                    Inline(q, s.Substring(i + 3, close - i - 3), style | Underline, link, color);
                    i = close + 4;
                    continue;
                }
                q.Text.Append(s[i]);
                q.Style.Add(style | (LinkId(link) << LinkShift));
                q.Color.Add(color);
                i++;
            }
        }

        /// <summary>The text without attributes, paragraphs separated by line feeds.</summary>
        public string PlainText {
            get {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < _pars.Count; i++) {
                    if (i > 0) {
                        sb.Append('\n');
                    }
                    sb.Append(_pars[i].Text.ToString());
                }
                return sb.ToString();
            }
        }

        /// <summary>The runs of paragraph p: stretches of characters with the same attributes.</summary>
        public List<RichRun> Runs(int p) {
            Par q = _pars[p];
            List<RichRun> l = new List<RichRun>();
            int i = 0;
            while (i < q.Text.Length) {
                int j = i + 1;
                while (j < q.Text.Length && q.Style[j] == q.Style[i] && q.Color[j] == q.Color[i]) {
                    j++;
                }
                int st = q.Style[i];
                RichRun run = new RichRun(q.Text.ToString(i, j - i), (st & Bold) != 0, (st & Italic) != 0, (st & Underline) != 0, q.Color[i]);
                run.Strike = (st & Strike) != 0;
                run.Link = LinkOf(st);
                int bgv = (st & BgMask) >> BgShift;
                run.Code = bgv == CodeBg;
                run.Back = bgv != 0 && !run.Code ? ColorModels.Xterm(bgv - 1) : -1;
                l.Add(run);
                i = j;
            }
            return l;
        }

        /// <summary>Replaces the content: the runs of each paragraph and whether it is a bullet item (bullets may be null).</summary>
        public void SetContent(List<List<RichRun>> paragraphs, List<bool> bullets) {
            _pars.Clear();
            for (int i = 0; i < paragraphs.Count; i++) {
                Par q = new Par();
                q.Bullet = bullets != null && i < bullets.Count && bullets[i];
                for (int k = 0; k < paragraphs[i].Count; k++) {
                    RichRun r = paragraphs[i][k];
                    for (int c = 0; c < r.Text.Length; c++) {
                        q.Text.Append(r.Text[c]);
                        q.Style.Add((r.Bold ? Bold : 0) | (r.Italic ? Italic : 0) | (r.Underline ? Underline : 0) | (r.Strike ? Strike : 0) | (LinkId(r.Link) << LinkShift) | (r.Code ? CodeBg << BgShift : r.Back >= 0 ? (ColorModels.Nearest(r.Back) + 1) << BgShift : 0));
                        q.Color.Add(r.Color);
                    }
                }
                _pars.Add(q);
            }
            if (_pars.Count == 0) {
                _pars.Add(new Par());
            }
            _row = 0;
            _col = 0;
            _ar = -1;
            _version++;
        }

        // ---- the edits ----

        /// <summary>Tells the program and the layout that something changed.</summary>
        void Touch() {
            _version++;
            OnTextChanged();
        }

        /// <summary>The ends of the selection in order; false when nothing is selected.</summary>
        bool Selection(out int r0, out int c0, out int r1, out int c1) {
            r0 = _row;
            c0 = _col;
            r1 = _ar;
            c1 = _ac;
            if (_ar < 0 || (_ar == _row && _ac == _col)) {
                return false;
            }
            if (r1 < r0 || (r1 == r0 && c1 < c0)) {
                int tr = r0, tc = c0;
                r0 = r1;
                c0 = c1;
                r1 = tr;
                c1 = tc;
            }
            return true;
        }

        /// <summary>Deletes the selection and puts the caret where it was; true when there was one.</summary>
        bool DeleteSelection() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _ar = -1;
                return false;
            }
            Par a = _pars[r0], b = _pars[r1];
            if (r0 == r1) {
                a.Text.Remove(c0, c1 - c0);
                a.Style.RemoveRange(c0, c1 - c0);
                a.Color.RemoveRange(c0, c1 - c0);
            } else {
                a.Text.Length = c0;
                a.Style.RemoveRange(c0, a.Style.Count - c0);
                a.Color.RemoveRange(c0, a.Color.Count - c0);
                a.Text.Append(b.Text.ToString(c1, b.Text.Length - c1));
                a.Style.AddRange(b.Style.GetRange(c1, b.Style.Count - c1));
                a.Color.AddRange(b.Color.GetRange(c1, b.Color.Count - c1));
                _pars.RemoveRange(r0 + 1, r1 - r0);
            }
            _row = r0;
            _col = c0;
            _ar = -1;
            return true;
        }

        /// <summary>Inserts text at the caret with the pending attributes (a line feed starts a new paragraph that keeps the bullet).</summary>
        void InsertText(string text) {
            DeleteSelection();
            for (int i = 0; i < text.Length; i++) {
                char ch = text[i];
                if (ch == '\r') {
                    continue;
                }
                if (ch == '\n') {
                    Split();
                    continue;
                }
                Par p = _pars[_row];
                p.Text.Insert(_col, ch);
                p.Style.Insert(_col, _pendStyle);
                p.Color.Insert(_col, _pendColor);
                _col++;
            }
            Touch();
        }

        /// <summary>Splits the paragraph at the caret.</summary>
        void Split() {
            Par p = _pars[_row];
            Par q = new Par();
            q.Bullet = p.Bullet;
            q.Number = p.Number;
            q.Table = p.Table;
            q.Size = p.Size;
            q.Align = p.Align;
            q.Smooth = p.Smooth;
            q.Text.Append(p.Text.ToString(_col, p.Text.Length - _col));
            q.Style.AddRange(p.Style.GetRange(_col, p.Style.Count - _col));
            q.Color.AddRange(p.Color.GetRange(_col, p.Color.Count - _col));
            p.Text.Length = _col;
            p.Style.RemoveRange(_col, p.Style.Count - _col);
            p.Color.RemoveRange(_col, p.Color.Count - _col);
            _pars.Insert(_row + 1, q);
            _row++;
            _col = 0;
        }

        /// <summary>The attributes of the character before the caret (or after it at the start): what typing continues with.</summary>
        void TakePending() {
            Par p = _pars[_row];
            int k = _col > 0 ? _col - 1 : 0;
            if (k < p.Text.Length) {
                _pendStyle = p.Style[k];
                _pendColor = p.Color[k];
            }
        }

        /// <summary>Sets or clears a style bit on the selection; without a selection on what is typed next.</summary>
        void Style(int bit) {
            if (((int)_features & bit) == 0) {
                return;
            }
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _pendStyle ^= bit;
                return;
            }
            bool all = true;                        // every selected character has it: then it is taken off
            for (int r = r0; r <= r1 && all; r++) {
                Par p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                for (int c = from; c < to; c++) {
                    if ((p.Style[c] & bit) == 0) {
                        all = false;
                        break;
                    }
                }
            }
            for (int r = r0; r <= r1; r++) {
                Par p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                for (int c = from; c < to; c++) {
                    p.Style[c] = all ? p.Style[c] & ~bit : p.Style[c] | bit;
                }
            }
            Touch();
        }

        /// <summary>The size of paragraph p: 1 (the terminal's font) or 3 to 5 rows of the big font.</summary>
        public int SizeOf(int p) {
            return _pars[p].Size;
        }

        /// <summary>The alignment of paragraph p.</summary>
        public RichAlign AlignOf(int p) {
            return _pars[p].Align;
        }

        /// <summary>True when the big text of paragraph p has grey steps.</summary>
        public bool SmoothOf(int p) {
            return _pars[p].Smooth;
        }

        /// <summary>Sets the size, alignment and grey steps of paragraph p (a loaded document); needs the Layout feature.</summary>
        public void SetParagraph(int p, int size, RichAlign align, bool smooth) {
            if (!Has(RichFeatures.Layout)) {
                return;
            }
            Par q = _pars[p];
            q.Size = size >= 3 && size <= 5 && !q.Table ? size : 1;
            q.Align = q.Table ? RichAlign.Left : align;
            q.Smooth = smooth;
            _version++;
        }

        /// <summary>Sets the size (1, 3, 4 or 5 rows) of the paragraphs of the selection, else of the caret's.</summary>
        public void SetSize(int size) {
            LayoutSelected(size, null, null);
        }

        /// <summary>Sets the alignment of the paragraphs of the selection, else of the caret's.</summary>
        public void SetAlign(RichAlign align) {
            LayoutSelected(null, align, null);
        }

        /// <summary>Switches the grey steps of the paragraphs of the selection, else of the caret's.</summary>
        public void SetSmooth(bool smooth) {
            LayoutSelected(null, null, smooth);
        }

        /// <summary>Sets what is given on every paragraph the selection touches.</summary>
        void LayoutSelected(int? size, RichAlign? align, bool? smooth) {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                r0 = _row;
                r1 = _row;
            }
            for (int r = r0; r <= r1; r++) {
                Par q = _pars[r];
                SetParagraph(r, size ?? q.Size, align ?? q.Align, smooth ?? q.Smooth);
            }
            Touch();
        }

        /// <summary>Bold on the selection (or the next typed text), off when it is all bold already.</summary>
        public void ToggleBold() {
            Style(Bold);
        }

        /// <summary>Italic, like ToggleBold.</summary>
        public void ToggleItalic() {
            Style(Italic);
        }

        /// <summary>Underline, like ToggleBold.</summary>
        public void ToggleUnderline() {
            Style(Underline);
        }

        /// <summary>Strike through, like ToggleBold.</summary>
        public void ToggleStrike() {
            Style(Strike);
        }

        /// <summary>Colours the selection (or the next typed text); -1 takes the control's colour.</summary>
        public void SetColor(int rgb) {
            if (!Has(RichFeatures.Color)) {
                return;
            }
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _pendColor = rgb;
                return;
            }
            for (int r = r0; r <= r1; r++) {
                Par p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                for (int c = from; c < to; c++) {
                    p.Color[c] = rgb;
                }
            }
            Touch();
        }

        /// <summary>Gives the selection (or the next typed text) a background colour, the nearest entry of the 256 colour table; -1 takes it off.</summary>
        public void SetBackColor(int rgb) {
            if (!Has(RichFeatures.Background)) {
                return;
            }
            int bits = rgb >= 0 ? (ColorModels.Nearest(rgb) + 1) << BgShift : 0;
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _pendStyle = (_pendStyle & ~BgMask) | bits;
                return;
            }
            for (int r = r0; r <= r1; r++) {
                Par p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                for (int c = from; c < to; c++) {
                    p.Style[c] = (p.Style[c] & ~BgMask) | bits;
                }
            }
            Touch();
        }

        /// <summary>Turns the paragraphs of the selection (or the caret's) into a bullet list, or back when all are items already.</summary>
        public void ToggleBullet() {
            ToggleList(false);
        }

        /// <summary>Like ToggleBullet for a numbered list.</summary>
        public void ToggleNumbered() {
            ToggleList(true);
        }

        /// <summary>The list kind of the paragraphs of the selection (or the caret's): on, or off again when all have it already.</summary>
        void ToggleList(bool numbered) {
            if (!Has(numbered ? RichFeatures.Number : RichFeatures.Bullet)) {
                return;
            }
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                r0 = _row;
                r1 = _row;
            }
            bool all = true;
            for (int r = r0; r <= r1; r++) {
                all = all && (numbered ? _pars[r].Number : _pars[r].Bullet) && !_pars[r].Table;
            }
            for (int r = r0; r <= r1; r++) {
                if (_pars[r].Table) {
                    continue;
                }
                _pars[r].Bullet = !all && !numbered;
                _pars[r].Number = !all && numbered;
            }
            Touch();
        }

        /// <summary>Makes the selection a link to an address (null or empty removes the link); without a selection nothing happens.</summary>
        public void SetLink(string url) {
            int r0, c0, r1, c1;
            if (!Has(RichFeatures.Link) || !Selection(out r0, out c0, out r1, out c1)) {
                return;
            }
            int id = LinkId(url);
            for (int r = r0; r <= r1; r++) {
                Par p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                for (int c = from; c < to; c++) {
                    p.Style[c] = (p.Style[c] & ((1 << LinkShift) - 1)) | (id << LinkShift);
                }
            }
            Touch();
        }

        /// <summary>The address of the link under the caret (null: none).</summary>
        public string LinkAtCaret() {
            Par p = _pars[_row];
            int k = _col < p.Text.Length ? _col : _col - 1;
            return k >= 0 && k < p.Text.Length ? LinkOf(p.Style[k]) : null;
        }

        /// <summary>Starts a table of rows by cols cells (a header row, a separator row and rows - 1 empty rows) below the caret's paragraph; Tables level.</summary>
        public void InsertTable(int cols, int rows) {
            if (!Has(RichFeatures.Table)) {
                return;
            }
            cols = Math.Max(1, Math.Min(12, cols));
            rows = Math.Max(1, Math.Min(100, rows));
            int at = _row + 1;
            for (int i = 0; i < rows + 1; i++) {
                Par q = new Par();
                q.Table = true;
                string cell = i == 1 ? "---" : "   ";
                string text = "|";
                for (int c = 0; c < cols; c++) {
                    text += (i == 1 ? "-" : " ") + cell + (i == 1 ? "-" : " ") + "|";
                }
                q.Text.Append(text);
                for (int k = 0; k < text.Length; k++) {
                    q.Style.Add(0);
                    q.Color.Add(-1);
                }
                _pars.Insert(at + i, q);
            }
            _row = at;
            _col = 2;
            _ar = -1;
            Touch();
        }

        /// <summary>Pads the cells of the table the caret is in to equal widths per column (separator rows with dashes).</summary>
        public void AlignTable() {
            if (!_pars[_row].Table) {
                return;
            }
            int a = _row, b = _row;
            while (a > 0 && _pars[a - 1].Table) {
                a--;
            }
            while (b + 1 < _pars.Count && _pars[b + 1].Table) {
                b++;
            }
            int cols = 0;
            for (int r = a; r <= b; r++) {
                cols = Math.Max(cols, Bars(_pars[r]).Count - 1);
            }
            int[] width = new int[Math.Max(1, cols)];
            for (int r = a; r <= b; r++) {
                List<int> bars = Bars(_pars[r]);
                for (int c = 0; c + 1 < bars.Count; c++) {
                    width[c] = Math.Max(width[c], bars[c + 1] - bars[c] - 1);
                }
            }
            for (int r = a; r <= b; r++) {
                Par q = _pars[r];
                List<int> bars = Bars(q);
                bool sep = IsSeparator(q);
                for (int c = bars.Count - 2; c >= 0; c--) {
                    int need = width[c] - (bars[c + 1] - bars[c] - 1);
                    for (int k = 0; k < need; k++) {
                        q.Text.Insert(bars[c + 1], sep ? '-' : ' ');
                        q.Style.Insert(bars[c + 1], 0);
                        q.Color.Insert(bars[c + 1], -1);
                    }
                }
            }
            Touch();
        }

        /// <summary>Finds the next occurrence of text after the caret (before it when backward), selects it and scrolls there; false when there is none (the search wraps around once).</summary>
        public bool Find(string text, bool caseSensitive, bool backward) {
            if (string.IsNullOrEmpty(text)) {
                return false;
            }
            if (ReadOnly) {
                SearchOptions o = new SearchOptions();
                o.Find = text;
                o.CaseSensitive = caseSensitive;
                o.Backward = backward;
                return LayPage(Math.Max(1, Width - 2 - SealRoom)).FindNext(o, false, PageRect);
            }
            StringComparison cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            int n = _pars.Count;
            int selStart = _ar == _row && _ar >= 0 ? Math.Min(_ac, _col) : _col;
            int selEnd = _ar == _row && _ar >= 0 ? Math.Max(_ac, _col) : _col;
            for (int step = 0; step <= n; step++) {
                int r = backward ? ((_row - step) % n + n) % n : (_row + step) % n;
                string s = _pars[r].Text.ToString();
                int at;
                if (step == 0) {
                    if (backward) {
                        at = selStart > 0 ? s.LastIndexOf(text, selStart - 1, cmp) : -1;
                    } else {
                        at = selEnd <= s.Length ? s.IndexOf(text, selEnd, cmp) : -1;
                    }
                } else {
                    at = backward ? s.LastIndexOf(text, cmp) : s.IndexOf(text, cmp);
                }
                if (at >= 0 && step == n && (backward ? at >= selStart : at < selEnd)) {
                    at = -1;
                }
                if (at >= 0) {
                    _ar = r;
                    _ac = at;
                    _row = r;
                    _col = at + text.Length;
                    Rewrap();
                    int k = CaretLine();
                    if (k < _top || k > _top && k >= LineAtRow(Rows - 1)) {
                        _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), k - Rows / 3 / _lines[k].Height));
                    }
                    return true;
                }
            }
            return false;
        }

        /// <summary>The anchor of a heading as GitHub makes it: lower case, blanks to dashes, other punctuation dropped.</summary>
        static string Slug(string heading) {
            StringBuilder sb = new StringBuilder();
            string h = heading.Trim().ToLowerInvariant();
            for (int i = 0; i < h.Length; i++) {
                if (char.IsLetterOrDigit(h[i]) || h[i] == '-' || h[i] == '_') {
                    sb.Append(h[i]);
                } else if (h[i] == ' ') {
                    sb.Append('-');
                }
            }
            return sb.ToString();
        }

        /// <summary>The headings (Features.Blocks) as "level text" lines for a table of contents, in order; GoToAnchor takes their index.</summary>
        public List<string> Headings() {
            if (ReadOnly) {
                return new List<string>(LayPage(Math.Max(1, Width - 2 - SealRoom)).Headings);
            }
            List<string> l = new List<string>();
            for (int i = 0; i < _pars.Count; i++) {
                if (_pars[i].Kind >= 1 && _pars[i].Kind <= 6) {
                    l.Add(_pars[i].Kind + " " + _pars[i].Text.ToString());
                }
            }
            return l;
        }

        /// <summary>Scrolls to the heading an anchor names ("#my-heading" or "my-heading", as GitHub writes it); false when there is none.</summary>
        public bool GoToAnchor(string anchor) {
            if (ReadOnly) {
                return LayPage(Math.Max(1, Width - 2 - SealRoom)).GoToAnchor(anchor);
            }
            string want = Slug(anchor.TrimStart('#').Replace('-', ' ')).Replace("--", "-");
            string raw = anchor.TrimStart('#').ToLowerInvariant();
            for (int i = 0; i < _pars.Count; i++) {
                if (_pars[i].Kind < 1 || _pars[i].Kind > 6) {
                    continue;
                }
                string slug = Slug(_pars[i].Text.ToString());
                if (slug == raw || slug == want) {
                    Rewrap();
                    for (int k = 0; k < _lines.Count; k++) {
                        if (_lines[k].Par == i) {
                            _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), k));
                            _row = i;
                            _col = 0;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>The positions of the cell bars of a table row.</summary>
        static List<int> Bars(Par q) {
            List<int> l = new List<int>();
            for (int i = 0; i < q.Text.Length; i++) {
                if (q.Text[i] == '|') {
                    l.Add(i);
                }
            }
            return l;
        }

        /// <summary>True for a row of dashes (the line under a table's header).</summary>
        static bool IsSeparator(Par q) {
            string s = q.Text.ToString().Replace("|", "").Replace("-", "").Replace(":", "").Trim();
            return s.Length == 0 && q.Text.ToString().Contains("-");
        }

        /// <summary>Moves the caret to the next cell of a table row (to the next row at the last one, a new row at the end of the table); false outside a table.</summary>
        bool NextCell(bool back) {
            Par q = _pars[_row];
            if (!q.Table) {
                return false;
            }
            List<int> bars = Bars(q);
            if (back) {
                for (int i = bars.Count - 1; i >= 0; i--) {
                    if (bars[i] < _col - 1 && i > 0) {
                        Go(_row, bars[i - 1] + 2 <= bars[i] ? bars[i - 1] + 1 : bars[i - 1] + 1, false, false);
                        return true;
                    }
                }
                int up = _row - 1;
                if (up > 0 && _pars[up].Table && IsSeparator(_pars[up])) {
                    up--;                   // the dash row has no cells
                }
                if (up >= 0 && _pars[up].Table) {
                    List<int> pb = Bars(_pars[up]);
                    Go(up, pb.Count >= 2 ? pb[pb.Count - 2] + 1 : 0, false, false);
                }
                return true;
            }
            for (int i = 0; i < bars.Count; i++) {
                if (bars[i] >= _col && i + 1 < bars.Count) {
                    Go(_row, bars[i] + 1, false, false);
                    return true;
                }
            }
            int down = _row + 1;
            if (down < _pars.Count && _pars[down].Table && IsSeparator(_pars[down])) {
                down++;                     // the dash row has no cells
            }
            if (down < _pars.Count && _pars[down].Table) {
                Go(down, Bars(_pars[down]).Count > 0 ? Bars(_pars[down])[0] + 1 : 0, false, false);
            } else {
                Par n = new Par();
                n.Table = true;
                string text = "|";
                for (int c = 0; c + 1 < bars.Count; c++) {
                    text += new string(' ', Math.Max(1, bars[c + 1] - bars[c] - 1)) + "|";
                }
                n.Text.Append(text);
                for (int k = 0; k < text.Length; k++) {
                    n.Style.Add(0);
                    n.Color.Add(-1);
                }
                _pars.Insert(down, n);
                Go(down, 1, false, false);
                Touch();
            }
            return true;
        }

        // ---- the read-only page ----

        /// <summary>The text last searched for in a read-only page (F3 finds it again).</summary>
        public string FindText = "";

        /// <summary>
        /// A read-only page shows headings "#" to "####" in the big fonts (4, 4, 3 and 3 rows) and every level in its own
        /// color of the theme (Heading1 to Heading6).
        /// </summary>
        public bool BigHeadings {
            get { return PageView.BigHeadings; }
            set {
                PageView.BigHeadings = value;
                PageView.Width = -1;
            }
        }

        internal MarkdownPage PageView {
            get {
                if (_page == null) {
                    _page = new MarkdownPage();
                }
                return _page;
            }
        }

        /// <summary>Where a read-only text is drawn: the last column is left for the scroll bar.</summary>
        Rect PageRect {
            get { return new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width - 1 - SealRoom), Math.Max(0, Height)); }
        }

        /// <summary>Shows Markdown lines as they are (the help window's topics), from the top.</summary>
        internal void ShowSource(List<string> lines) {
            PageView.Reset();
            ChangeSource(lines);
        }

        /// <summary>New lines for the page; the view stays.</summary>
        internal void ChangeSource(List<string> lines) {
            PageView.Source = lines;
            _page.Width = -1;
            _given = true;
        }

        /// <summary>The page laid out for a width, from the current content.</summary>
        internal MarkdownPage LayPage(int width) {
            MarkdownPage p = PageView;
            if (!_given && _pageVersion != _version) {
                string md = _sourceVersion == _version ? _source : ToMarkdown();
                p.Source = new List<string>(md.Split('\n'));
                p.TaskLinks = true;
                p.Width = -1;
                _pageVersion = _version;
            }
            p.Layout(App.Theme, width);
            return p;
        }

        /// <summary>Draws a page and the seals of its lines into an area that has no scroll bar in it.</summary>
        internal void DrawPage(Screen s, MarkdownPage p, Rect area) {
            p.Draw(s, new Rect(area.X, area.Y, Math.Max(0, area.W - SealRoom), area.H));
            if (LineSeal == null || area.W < 2) {
                return;
            }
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

        /// <summary>A read-only text: the page, with a scroll bar when it is longer than the control.</summary>
        void DrawReadOnly(Screen s) {
            Theme t = App.Theme;
            MarkdownPage p = LayPage(Math.Max(1, Width - 2 - SealRoom));
            DrawPage(s, p, new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width - 1), Math.Max(0, Height)));
            if (Width > 2) {
                s.Fill(new Rect(Bounds.X + Width - 1, Bounds.Y, 1, Math.Max(0, Height)), ' ', t.Tool);
                if (p.LineCount > Height) {
                    ScrollLane.DrawV(s, t, Bounds.X + Width - 1, Bounds.Y, Height, (t.Tool >> 4) & 15, p.LineCount, p.Top, Height);
                }
            }
        }

        /// <summary>The keys of a page: scrolling, Tab between links, Enter follows, Ctrl+F or / finds, F3 goes on.</summary>
        bool PageKey(KeyEvent e) {
            MarkdownPage p = LayPage(Math.Max(1, Width - 2 - SealRoom));
            if (e.Code == KeyCode.Tab && p.Links.Count == 0) {
                return false;                   // the dialog's next field
            }
            if (p.Key(e, PageRect)) {
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && char.ToUpperInvariant(e.Ch) == 'C') {
                TextClipboard.Set(p.Text());        // the whole page as plain text
                return true;
            }
            if (e.Code == KeyCode.Enter && p.SelectedTarget != null) {
                FollowTarget(p.SelectedTarget);
                return true;
            }
            if (e.Code == KeyCode.F3) {
                if (FindText.Length > 0 && !Find(FindText, false, e.Shift)) {
                    App.Message = "Not found: " + FindText;
                }
                return true;
            }
            if (e.Code == KeyCode.Char && ((e.Ctrl && !e.Alt && char.ToUpperInvariant(e.Ch) == 'F') || (!e.Ctrl && !e.Alt && e.Ch == '/'))) {
                string q = App.InputBox("Find", "~T~ext", FindText);
                if (q != null && q.Length > 0) {
                    FindText = q;
                    p.HitLine = -1;
                    if (!Find(FindText, false, false)) {
                        App.Message = "Not found: " + FindText;
                    }
                }
                return true;
            }
            return false;
        }

        /// <summary>Wheel and clicks of a page.</summary>
        bool PageMouse(KeyEvent e) {
            MarkdownPage p = LayPage(Math.Max(1, Width - 2 - SealRoom));
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                p.ScrollTo(PageRect, p.Top + (e.Mouse == MouseKind.WheelDown ? 3 : -3));
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0) {
                string target = p.TargetAt(PageRect, e.X, e.Y);
                if (target != null) {
                    FollowTarget(target);
                }
                return true;
            }
            return false;
        }

        /// <summary>A followed link: a task box is ticked, a heading of the page is scrolled to, anything else goes to LinkClicked.</summary>
        void FollowTarget(string target) {
            if (target.StartsWith("task:", StringComparison.Ordinal)) {
                TickTask(int.Parse(target.Substring(5)));
            } else if (!(target.StartsWith("#", StringComparison.Ordinal) && _page.GoToAnchor(target)) && LinkClicked != null) {
                LinkClicked(target);
            }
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
            SetMarkdown(string.Join("\n", _page.Source));
            Touch();
        }

        /// <summary>The attributes at the caret (what typing adds): for a tool bar that shows them.</summary>
        public void Pending(out bool bold, out bool italic, out bool underline, out int color) {
            bold = (_pendStyle & Bold) != 0;
            italic = (_pendStyle & Italic) != 0;
            underline = (_pendStyle & Underline) != 0;
            color = _pendColor;
        }

        /// <summary>The selected text.</summary>
        public string SelectedText() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                return "";
            }
            StringBuilder sb = new StringBuilder();
            for (int r = r0; r <= r1; r++) {
                Par p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                if (r > r0) {
                    sb.Append('\n');
                }
                sb.Append(p.Text.ToString(from, to - from));
            }
            return sb.ToString();
        }

        /// <summary>Copies the selection (text to the clipboard, the attributes kept for a paste in a RichMemo).</summary>
        void Copy() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                return;
            }
            _clipPars = new List<Par>();
            for (int r = r0; r <= r1; r++) {
                Par p = _pars[r], q = new Par();
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                q.Bullet = p.Bullet;
                q.Number = p.Number;
                q.Table = p.Table;
                q.Size = p.Size;
                q.Align = p.Align;
                q.Smooth = p.Smooth;
                q.Text.Append(p.Text.ToString(from, to - from));
                q.Style.AddRange(p.Style.GetRange(from, to - from));
                q.Color.AddRange(p.Color.GetRange(from, to - from));
                _clipPars.Add(q);
            }
            _clipText = SelectedText();
            TextClipboard.Set(_clipText);
        }

        /// <summary>Pastes: with the attributes when the clipboard still holds what this control copied, else plain text.</summary>
        void Paste(string text) {
            text = text.Replace("\r", "");
            if (_clipPars != null && text == _clipText) {
                DeleteSelection();
                for (int i = 0; i < _clipPars.Count; i++) {
                    if (i > 0) {
                        Split();
                        if (Has(RichFeatures.Layout)) {
                            _pars[_row].Size = _clipPars[i].Size;
                            _pars[_row].Align = _clipPars[i].Align;
                            _pars[_row].Smooth = _clipPars[i].Smooth;
                        }
                    }
                    Par src = _clipPars[i], p = _pars[_row];
                    p.Text.Insert(_col, src.Text.ToString());
                    p.Style.InsertRange(_col, src.Style);
                    p.Color.InsertRange(_col, src.Color);
                    _col += src.Text.Length;
                }
                Touch();
                return;
            }
            InsertText(text);
        }

        // ---- layout ----

        /// <summary>Width in characters of the text of a paragraph (the bullet takes two).</summary>
        int TextWidth(Par p) {
            return Math.Max(1, Width - 2 - SealRoom - Indent(p));
        }

        /// <summary>The big font of a character (null: the terminal's font).</summary>
        static BigFont FontOf(Par p, int c) {
            return p.Size > 1 ? BigFont.Get(p.Size, (p.Style[c] & Bold) != 0) : null;
        }

        /// <summary>The columns character c of a paragraph takes.</summary>
        static int CharWidth(Par p, int c) {
            BigFont f = FontOf(p, c);
            return f == null ? 1 : f.WidthOf(p.Text[c]);
        }

        /// <summary>The visual lines: each paragraph wrapped at spaces to the width and aligned.</summary>
        void Rewrap() {
            if (_wrapW == Width && _wrapVersion == _version && _wrapRoom == SealRoom) {
                return;
            }
            _wrapW = Width;
            _wrapRoom = SealRoom;
            _wrapVersion = _version;
            _lines.Clear();
            for (int i = 0; i < _pars.Count; i++) {
                Par p = _pars[i];
                int w = TextWidth(p), n = p.Text.Length, at = 0;
                do {
                    int end = at, used = 0;
                    while (end < n && (end == at || used + CharWidth(p, end) <= w)) {
                        used += CharWidth(p, end);
                        end++;
                    }
                    if (end < n && p.Text[end] != ' ') {
                        for (int k = end; k > at; k--) {
                            if (p.Text[k - 1] == ' ') {
                                end = k;
                                break;
                            }
                        }
                    }
                    _lines.Add(MakeLine(i, at, end - at, w));
                    at = end;
                } while (at < n);
            }
        }

        /// <summary>One visual line with the columns of its characters for the paragraph's alignment.</summary>
        VisualLine MakeLine(int par, int at, int length, int width) {
            Par p = _pars[par];
            VisualLine l = new VisualLine();
            l.Par = par;
            l.At = at;
            l.Length = length;
            l.Indent = Indent(p);
            l.Height = p.Size;
            l.X = new int[length + 1];
            int shown = length;                 // blanks at the end do not count for the alignment
            while (shown > 0 && p.Text[at + shown - 1] == ' ') {
                shown--;
            }
            int used = 0, blanks = 0;
            for (int i = 0; i < shown; i++) {
                used += CharWidth(p, at + i);
                if (p.Text[at + i] == ' ') {
                    blanks++;
                }
            }
            if (shown > 0 && p.Size > 1) {
                used--;                         // the blank column after the last big character
            }
            int free = Math.Max(0, width - used);
            int x = p.Align == RichAlign.Center ? free / 2 : p.Align == RichAlign.Right ? free : 0;
            bool justify = p.Align == RichAlign.Justify && at + length < p.Text.Length && blanks > 0;
            int blank = 0;
            for (int i = 0; i < length; i++) {
                l.X[i] = x;
                x += CharWidth(p, at + i);
                if (justify && i < shown && p.Text[at + i] == ' ') {
                    x += free * (blank + 1) / blanks - free * blank / blanks;
                    blank++;
                }
            }
            l.X[length] = x;
            return l;
        }

        /// <summary>The visual line the caret is on.</summary>
        int CaretLine() {
            Rewrap();
            for (int i = 0; i < _lines.Count; i++) {
                VisualLine l = _lines[i];
                if (l.Par == _row && _col >= l.At && (_col < l.At + l.Length || i + 1 >= _lines.Count || _lines[i + 1].Par != _row)) {
                    return i;
                }
            }
            return 0;
        }

        /// <summary>The caret position of line k at screen column x from the text's start.</summary>
        int ColumnAt(int k, int x) {
            VisualLine l = _lines[k];
            bool last = k + 1 >= _lines.Count || _lines[k + 1].Par != l.Par;
            int max = last ? l.Length : Math.Max(0, l.Length - 1);
            int i = 0;
            while (i < max && l.X[i + 1] <= x) {
                i++;
            }
            return l.At + i;
        }

        /// <summary>Puts the caret on visual line k at the screen column x from the text's start.</summary>
        void MoveToLine(int k, int x) {
            Rewrap();
            k = Math.Max(0, Math.Min(_lines.Count - 1, k));
            _row = _lines[k].Par;
            _col = ColumnAt(k, x);
        }

        /// <summary>The first line from which everything up to line k still fits the control.</summary>
        int FirstTopFor(int k) {
            int height = _lines[k].Height;
            while (k > 0 && height + _lines[k - 1].Height <= Rows) {
                k--;
                height += _lines[k].Height;
            }
            return k;
        }

        /// <summary>The visual line at screen row y of the text.</summary>
        int LineAtRow(int y) {
            int k = _top, bottom = 0;
            while (k + 1 < _lines.Count && y >= bottom + _lines[k].Height) {
                bottom += _lines[k].Height;
                k++;
            }
            return y < 0 ? Math.Max(0, k - 1) : k;
        }

        /// <summary>Keeps the caret on the screen.</summary>
        void Follow() {
            int k = CaretLine();
            _top = Math.Max(Math.Min(_top, k), FirstTopFor(k));
            _top = Math.Max(0, Math.Min(_top, FirstTopFor(_lines.Count - 1)));
        }

        /// <summary>The number of a numbered item: its place among the numbered paragraphs just above it.</summary>
        int NumberOf(int par) {
            int n = 1;
            int depth = _pars[par].Depth;
            for (int i = par - 1; i >= 0 && _pars[i].Number && _pars[i].Depth >= depth; i--) {
                if (_pars[i].Depth == depth) {
                    n++;
                }
            }
            return n;
        }

        // ---- drawing ----

        /// <summary>Draws the text with its attributes, the selection and the caret.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            if (ReadOnly) {
                DrawReadOnly(s);
                return;
            }
            Rewrap();
            Follow();
            byte field = ReadOnly ? t.List : t.Input;
            s.Fill(new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), Math.Max(0, Height)), ' ', field);
            if (Bar != RichBar.None) {
                DrawBar(s);
            }
            int r0, c0, r1, c1;
            bool sel = Selection(out r0, out c0, out r1, out c1);
            Rect clip = s.Clip;
            int left = Math.Max(clip.X, Bounds.X), top = Math.Max(clip.Y, TextY);
            s.Clip = new Rect(left, top, Math.Max(0, Math.Min(clip.X + clip.W, Bounds.X + Width - 1) - left), Math.Max(0, Math.Min(clip.Y + clip.H, TextY + Rows) - top));
            int y = 0;
            for (int k = _top; k < _lines.Count && y < Rows; k++) {
                VisualLine l = _lines[k];
                DrawLine(s, l, TextY + y, sel, r0, c0, r1, c1);
                y += l.Height;
            }
            s.Clip = clip;
            if (Focused && !ReadOnly) {
                int k = CaretLine();
                VisualLine l = _lines[k];
                int row = l.Height - 1;
                for (int i = _top; i < k; i++) {
                    row += _lines[i].Height;
                }
                s.CursorX = Math.Min(Bounds.X + Width - 2, Bounds.X + 1 + l.Indent + l.X[_col - l.At]);
                s.CursorY = TextY + Math.Min(row, Rows - 1);
                s.CursorBlock = false;
            }
            if (FirstTopFor(_lines.Count - 1) > 0 && Width > 2) {
                ScrollLane.DrawV(s, t, Bounds.X + Width - 1, TextY, Rows, (t.List >> 4) & 15, _lines.Count, _top, _lines.Count - FirstTopFor(_lines.Count - 1));
            }
        }

        /// <summary>Draws one visual line with its mark and seal from screen row y.</summary>
        void DrawLine(Screen s, VisualLine l, int y, bool sel, int r0, int c0, int r1, int c1) {
            Theme t = App.Theme;
            byte field = t.Input;
            Par p = _pars[l.Par];
            bool first = l.At == 0;
            Seal seal = first && LineSeal != null ? LineSeal(l.Par) : new Seal();
            if (p.Kind == 8) {
                for (int rx = 1; rx < Width - 1; rx++) {
                    s.Put(Bounds.X + rx, y, s.Ascii ? '-' : '─', field);
                }
                s.PutSeal(SealX, y, seal);
                return;
            }
            for (int row = 0; row < l.Height; row++) {
                if (p.Kind == 7) {
                    s.Put(Bounds.X + 1, y + row, s.Ascii ? '|' : '│', field);
                }
                if (p.Kind == 9) {
                    for (int rx = 1; rx < Width - 1; rx++) {
                        s.SetBgRgb(Bounds.X + rx, y + row, 0x262626);
                    }
                }
            }
            if (p.Bullet && first) {
                s.Put(Bounds.X + 1 + 2 * p.Depth, y, p.Task == 1 ? (s.Ascii ? 'o' : '☐') : p.Task == 2 ? (s.Ascii ? 'x' : '☑') : s.Ascii ? '*' : '•', field);
            } else if (p.Number && first) {
                s.Text(Bounds.X + 1 + 2 * p.Depth, y, NumberOf(l.Par) + ".", field);
            }
            for (int i = 0; i < l.Length; i++) {
                int c = l.At + i;
                int x = Bounds.X + 1 + l.Indent + l.X[i];
                bool inSel = sel && (l.Par > r0 || l.Par == r0 && c >= c0) && (l.Par < r1 || l.Par == r1 && c < c1);
                DrawChar(s, p, c, x, y, l.X[i + 1] - l.X[i], inSel);
            }
            s.PutSeal(SealX, y, seal);
        }

        /// <summary>Draws character c of a paragraph at (x, y) over advance columns, in its font and colors.</summary>
        void DrawChar(Screen s, Par p, int c, int x, int y, int advance, bool inSel) {
            Theme t = App.Theme;
            byte a = inSel ? t.EditSel : t.Input;
            bool link = (p.Style[c] >> LinkShift) > 0;
            int bgi = (p.Style[c] & BgMask) >> BgShift;
            bool heading = p.Kind >= 1 && p.Kind <= 6;
            int fg = -1, bg = -1;
            if (!inSel && bgi == CodeBg) {
                bg = 0x303030;
                fg = p.Color[c] >= 0 ? p.Color[c] : 0xE0A070;
            } else if (!inSel) {
                bg = bgi != 0 ? ColorModels.Xterm(bgi - 1) : -1;
                fg = p.Color[c] >= 0 ? p.Color[c] : link ? 0x5599FF : heading ? (p.Kind == 1 ? 0xFFD75F : p.Kind == 2 ? 0x87D7FF : 0xAFD787) : p.Kind == 9 ? 0xD0D0D0 : p.Kind == 7 ? 0xA8A8A8 : -1;
            }
            int style = (p.Style[c] & 15) | (heading ? Screen.StyleBold : 0) | (link ? Screen.StyleUnderline : 0);
            BigFont font = FontOf(p, c);
            if (font == null) {
                for (int i = 0; i < advance; i++) {         // a justified blank is wider than one column
                    s.Put(x + i, y, i == 0 ? p.Text[c] : ' ', a);
                    s.SetStyle(x + i, y, style);
                    if (bg >= 0) {
                        s.SetBgRgb(x + i, y, bg);
                    }
                    if (fg >= 0) {
                        s.SetFgRgb(x + i, y, fg);
                    }
                }
                return;
            }
            // big: bold has its own face; underline and strike go on one row, italic has no big form
            for (int row = 0; row < font.Rows; row++) {
                int line = (row == font.Rows - 1 ? style & Screen.StyleUnderline : 0) | (row == font.Rows / 2 ? style & Strike : 0);
                for (int i = 0; i < advance; i++) {
                    s.Put(x + i, y + row, ' ', a);
                }
                s.BigRow(x, y + row, p.Text[c].ToString(), font, row, a, p.Smooth && !inSel && bg < 0, fg);
                for (int i = 0; i < advance; i++) {
                    s.SetStyle(x + i, y + row, line);
                    if (bg >= 0) {
                        s.SetBgRgb(x + i, y + row, bg);
                    }
                }
            }
        }

        // ---- keys ----

        /// <summary>The start of the previous word before column c of a paragraph.</summary>
        static int WordLeft(Par p, int c) {
            while (c > 0 && p.Text[c - 1] == ' ') {
                c--;
            }
            while (c > 0 && p.Text[c - 1] != ' ') {
                c--;
            }
            return c;
        }

        /// <summary>The start of the next word after column c of a paragraph.</summary>
        static int WordRight(Par p, int c) {
            int n = p.Text.Length;
            while (c < n && p.Text[c] != ' ') {
                c++;
            }
            while (c < n && p.Text[c] == ' ') {
                c++;
            }
            return c;
        }

        /// <summary>Moves the caret; with Shift the selection grows from where it was.</summary>
        void Go(int row, int col, bool shift, bool keepWant) {
            if (shift) {
                if (_ar < 0) {
                    _ar = _row;
                    _ac = _col;
                }
            } else {
                _ar = -1;
            }
            _row = row;
            _col = col;
            if (!keepWant) {
                _wantX = -1;
            }
            TakePending();
        }

        /// <summary>Typing and editing keys, the style keys Ctrl+B, Alt+I, Ctrl+U, Ctrl+K and Ctrl+L, copy, cut and paste; Tab and Esc go to the dialog.</summary>
        public override bool OnKey(KeyEvent e) {
            if (ReadOnly) {
                return PageKey(e);
            }
            Rewrap();
            Par p = _pars[_row];
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt) {
                char c = char.ToUpperInvariant(e.Ch);
                if (c == 'C') {
                    Copy();
                    return true;
                }
                if (c == 'A') {
                    _ar = 0;
                    _ac = 0;
                    _row = _pars.Count - 1;
                    _col = _pars[_row].Text.Length;
                    return true;
                }
                if (ReadOnly) {
                    return false;
                }
                switch (c) {
                    case 'X':
                        Copy();
                        if (DeleteSelection()) {
                            Touch();
                        }
                        return true;
                    case 'V':
                        Paste(TextClipboard.Get());
                        return true;
                    case 'B':
                        ToggleBold();
                        return true;
                    case 'I':
                        ToggleItalic();
                        return true;
                    case 'U':
                        ToggleUnderline();
                        return true;
                    case 'L':
                        ToggleBullet();
                        return true;
                    case 'K':
                        AskColor();
                        return true;
                }
                return false;
            }
            if (e.Alt && !e.Ctrl && e.Code == KeyCode.Char && !ReadOnly) {
                char a = char.ToLowerInvariant(e.Ch);
                if (a == 'i') {
                    ToggleItalic();             // Ctrl+I is the Tab key in a terminal
                    return true;
                }
                if (a == 'b') {
                    ToggleBold();               // programs often own Ctrl+B
                    return true;
                }
                if (a == 'g') {
                    AskBack();                  // the background colour
                    return true;
                }
                if (a == 'y') {
                    ToggleStrike();             // Alt+S is the Search menu and Alt+Z the word wrap of the editors
                    return true;
                }
                if (a == 'u') {
                    ToggleUnderline();
                    return true;
                }
                if (a == 'r') {
                    AskColor();
                    return true;
                }
                if (a == 'n') {
                    ToggleBullet();
                    return true;
                }
                if (a == 'k' && Has(RichFeatures.Link)) {
                    AskLink();
                    return true;
                }
                if (a == 'l') {
                    ToggleNumbered();
                    return true;
                }
                if (a == 't' && Has(RichFeatures.Table)) {
                    InsertTable(2, 2);
                    return true;
                }
                if (a == 'a' && Has(RichFeatures.Table)) {
                    AlignTable();
                    return true;
                }
            }
            if (e.Code == KeyCode.Tab && !ReadOnly && !e.Ctrl && !e.Alt && _pars[_row].Table) {
                return NextCell(e.Shift);
            }
            if (e.Code == KeyCode.Tab && e.Shift && !ReadOnly && _pars[_row].Table) {
                return NextCell(true);
            }
            if (e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Char:
                    if (ReadOnly) {
                        return true;
                    }
                    InsertText(e.Ch.ToString());
                    return true;
                case KeyCode.Paste:
                    if (!ReadOnly) {
                        Paste(e.Text);
                    }
                    return true;
                case KeyCode.Enter:
                    if (ReadOnly) {
                        return false;
                    }
                    if ((p.Bullet || p.Number) && p.Text.Length == 0) {       // Enter on an empty item ends the list
                        p.Bullet = false;
                        p.Number = false;
                        Touch();
                        return true;
                    }
                    if (p.Table) {                              // Enter in a table row goes to the same cell of the next row
                        NextCell(false);
                        return true;
                    }
                    InsertText("\n");
                    return true;
                case KeyCode.Backspace:
                    if (ReadOnly) {
                        return true;
                    }
                    if (DeleteSelection()) {
                        Touch();
                    } else if (_col == 0 && (p.Bullet || p.Number)) {
                        p.Bullet = false;                       // at the start of an item it leaves the list first
                        p.Number = false;
                        Touch();
                    } else if (_col > 0) {
                        p.Text.Remove(_col - 1, 1);
                        p.Style.RemoveAt(_col - 1);
                        p.Color.RemoveAt(_col - 1);
                        _col--;
                        Touch();
                    } else if (_row > 0) {
                        Par a = _pars[_row - 1];
                        _col = a.Text.Length;
                        a.Text.Append(p.Text.ToString());
                        a.Style.AddRange(p.Style);
                        a.Color.AddRange(p.Color);
                        _pars.RemoveAt(_row);
                        _row--;
                        Touch();
                    }
                    return true;
                case KeyCode.Del:
                    if (ReadOnly) {
                        return true;
                    }
                    if (DeleteSelection()) {
                        Touch();
                    } else if (_col < p.Text.Length) {
                        p.Text.Remove(_col, 1);
                        p.Style.RemoveAt(_col);
                        p.Color.RemoveAt(_col);
                        Touch();
                    } else if (_row + 1 < _pars.Count) {
                        Par b = _pars[_row + 1];
                        p.Text.Append(b.Text.ToString());
                        p.Style.AddRange(b.Style);
                        p.Color.AddRange(b.Color);
                        _pars.RemoveAt(_row + 1);
                        Touch();
                    }
                    return true;
                case KeyCode.Left:
                    if (e.Ctrl) {
                        Go(_row, WordLeft(p, _col), e.Shift, false);
                    } else if (_col > 0) {
                        Go(_row, _col - 1, e.Shift, false);
                    } else if (_row > 0) {
                        Go(_row - 1, _pars[_row - 1].Text.Length, e.Shift, false);
                    }
                    return true;
                case KeyCode.Right:
                    if (e.Ctrl) {
                        Go(_row, WordRight(p, _col), e.Shift, false);
                    } else if (_col < p.Text.Length) {
                        Go(_row, _col + 1, e.Shift, false);
                    } else if (_row + 1 < _pars.Count) {
                        Go(_row + 1, 0, e.Shift, false);
                    }
                    return true;
                case KeyCode.Home:
                    if (e.Ctrl) {
                        Go(0, 0, e.Shift, false);
                    } else {
                        Go(_row, _lines[CaretLine()].At, e.Shift, false);
                    }
                    return true;
                case KeyCode.End: {
                    int k = CaretLine();
                    VisualLine l = _lines[k];
                    bool last = k + 1 >= _lines.Count || _lines[k + 1].Par != l.Par;
                    if (e.Ctrl) {
                        Go(_pars.Count - 1, _pars[_pars.Count - 1].Text.Length, e.Shift, false);
                    } else {
                        Go(_row, l.At + l.Length - (last || l.Length == 0 ? 0 : 1), e.Shift, false);
                    }
                    return true;
                }
                case KeyCode.Up:
                case KeyCode.Down:
                case KeyCode.PgUp:
                case KeyCode.PgDn: {
                    int k = CaretLine();
                    if (_wantX < 0) {
                        _wantX = _lines[k].X[_col - _lines[k].At];
                    }
                    int step = e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : e.Code == KeyCode.PgUp ? -Math.Max(1, Rows - 1) : Math.Max(1, Rows - 1);
                    int r = _row, c = _col;
                    MoveToLine(k + step, _wantX);
                    int nr = _row, nc = _col;
                    _row = r;
                    _col = c;
                    Go(nr, nc, e.Shift, true);
                    return true;
                }
            }
            return false;
        }

        /// <summary>A click puts the caret there, a drag selects, a double click selects a word, the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (ReadOnly) {
                return PageMouse(e);
            }
            Rewrap();
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), _top + (e.Mouse == MouseKind.WheelDown ? 3 : -3)));
                return true;
            }
            bool press = e.Mouse == MouseKind.Press && e.Button == 0;
            if (press && Bar != RichBar.None && e.Y == BarY) {
                int id = ButtonAt(e.X);
                if (id >= 0 && !ReadOnly) {
                    PressButton(id);
                }
                return true;
            }
            if (!press && !(e.Mouse == MouseKind.Drag && App.Capture == this)) {
                if (e.Mouse == MouseKind.Release && App.Capture == this) {
                    App.Capture = null;
                    return true;
                }
                return false;
            }
            int k = LineAtRow(e.Y - TextY);
            VisualLine l = _lines[k];
            int x = e.X - Bounds.X - 1 - l.Indent;
            int col = ColumnAt(k, x);
            if (press && _pars[l.Par].Task > 0 && l.At == 0 && e.X - Bounds.X - 1 == 2 * _pars[l.Par].Depth && e.Ctrl) {
                _pars[l.Par].Task = 3 - _pars[l.Par].Task;        // a click on the box ticks it
                Touch();
                return true;
            }
            if (press && LinkClicked != null && e.Ctrl && x >= l.X[0] && x < l.X[l.Length]) {
                int ln = _pars[l.Par].Style[col] >> LinkShift;
                if (ln > 0 && ln <= _links.Count) {
                    if (_links[ln - 1].StartsWith("#", StringComparison.Ordinal) && GoToAnchor(_links[ln - 1])) {
                        return true;            // a link to a heading of the same text
                    }
                    if (LinkClicked != null) {
                        LinkClicked(_links[ln - 1]);
                    }
                    return true;
                }
            }
            if (press) {
                App.Capture = this;
                if (e.Clicks >= 2) {
                    Par p = _pars[l.Par];
                    int a = col, b = col;
                    while (a > 0 && p.Text[a - 1] != ' ') {
                        a--;
                    }
                    while (b < p.Text.Length && p.Text[b] != ' ') {
                        b++;
                    }
                    _ar = l.Par;
                    _ac = a;
                    _row = l.Par;
                    _col = b;
                    return true;
                }
                Go(l.Par, col, e.Shift, false);
                return true;
            }
            Go(l.Par, col, true, false);
            return true;
        }
    }
}
