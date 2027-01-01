// A small rich text control for the text of a picture (art's text layers) or a note: paragraphs of characters with
// bold, italic, underline, a colour and links, bullet and numbered lists, and tables. Features say how much Markdown
// the control knows (Features is a bit pattern the program sets: Bold, Italic, Underline, Color, Background, Link, Bullet, Number, Table, Image;
// presets Text, Links, Lists, Tables and All); ToMarkdown and SetMarkdown convert to and from Markdown at that level. It wraps at words, edits like a memo (caret, selection
// with Shift, Ctrl+Left/Right by word, Home, End, typing, paste, cut, copy, Enter, Backspace, Del), takes the style
// keys Ctrl+Z and Ctrl+Y (undo and redo), Ctrl+B or Alt+B, Alt+I (Ctrl+I is Tab in a terminal), Ctrl+U or Alt+U,
// Ctrl+K (link), Alt+R (colour), Ctrl+L, Ctrl+E (align, with RichFeatures.Layout; else Ctrl+L is the bullet
// list, as Alt+N always), Tab and Shift+Tab (list depth), Ctrl+Up/Down (paragraphs), Ctrl+Backspace/Del (words), and
// gives its content as runs: stretches
// of equal attributes, so a program stores or draws the text its own way. With the Layout feature each paragraph has a
// size (the terminal's font or 2 to 5 rows of the big font), an alignment and grey steps; the program stores those.
// With Indent a paragraph has left, right and first line indents; with Breaks Shift+Enter starts a line inside the
// paragraph and Ctrl+Enter a new page (RichFlow goes on in the next frame). With TabStops Tab puts a tab character in
// (in a list item behind its start; Tab at the start still changes the depth) and each paragraph has its stops; with
// Ruler a row above the text shows indents and stops: a click sets a stop of the kind the button at the left shows,
// marks are dragged, a stop dragged off the row goes away, Ctrl takes the first line's mark out of the joined one.
// With HeadingNumbers and ListStyles the headings and lists are numbered after the chosen scheme and style; with
// Contents a table of contents follows the headings, a click on a line of it goes to the heading (RichFlow shows the
// number of the frame a heading is in). With StyleNames a paragraph carries the name of the program's style.
// The text itself is a RichDocument (RichDocument.cs, property Document); this control shows and edits it; RichLayout wraps and draws it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A stretch of text with one set of attributes.</summary>
    public sealed class RichRun {
        /// <summary>The text (no line breaks).</summary>
        public string Text { get; set; } = "";
        /// <summary>Bold.</summary>
        public bool Bold { get; set; }
        /// <summary>Italic.</summary>
        public bool Italic { get; set; }
        /// <summary>Underlined.</summary>
        public bool Underline { get; set; }
        /// <summary>Struck through.</summary>
        public bool Strike { get; set; }
        /// <summary>Raised.</summary>
        public bool Superscript { get; set; }
        /// <summary>Lowered.</summary>
        public bool Subscript { get; set; }
        /// <summary>The colour 0xRRGGBB, -1 for the control's own.</summary>
        public int Color { get; set; } = -1;
        /// <summary>The address the text links to (null: no link).</summary>
        public string Link { get; set; }
        /// <summary>The run is footnote marks with this text in Markdown (null: text).</summary>
        public string Note { get; set; }
        /// <summary>The background colour 0xRRGGBB (an entry of the 256 colour table), -1 for none.</summary>
        public int Back { get; set; } = -1;
        /// <summary>Inline code (written as `text`).</summary>
        public bool Code { get; set; }
        internal bool Escaped;                  // the Markdown source wrote its punctuation with a backslash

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
        /// <summary>Plain text only</summary>
        None = 0,
        /// <summary>Bold (**text**)</summary>
        Bold = 1,
        /// <summary>Italic (*text*)</summary>
        Italic = 2,
        /// <summary>Underline (&lt;u&gt;text&lt;/u&gt;)</summary>
        Underline = 4,
        /// <summary>Strike through (~~text~~; SGR 9, which nearly every terminal knows except the Linux console)</summary>
        Strike = 8,
        /// <summary>A text colour, an entry of the 256 colour table ([text]{c=196})</summary>
        Color = 16,
        /// <summary>A background colour ([text]{bg=17})</summary>
        Background = 32,
        /// <summary>Links ([text](address))</summary>
        Link = 64,
        /// <summary>Bullet lists ("- ")</summary>
        Bullet = 128,
        /// <summary>Numbered lists ("1. ")</summary>
        Number = 256,
        /// <summary>Tables (rows written as | cell | cell |, aligned on request)</summary>
        Table = 512,
        /// <summary>Image blocks: ![text](path){height=rows} on a line of its own</summary>
        Image = 1024,
        /// <summary>Block elements: headings (#), quotes (&gt;), rules (---) and code blocks (```)</summary>
        Blocks = 2048,
        /// <summary>Bold, italic, underline, strike through and text colour</summary>
        Text = Bold | Italic | Underline | Strike | Color,
        /// <summary>Text and links</summary>
        Links = Text | Link,
        /// <summary>Links and bullet and numbered lists</summary>
        Lists = Links | Bullet | Number,
        /// <summary>Lists and tables</summary>
        Tables = Lists | Table,
        /// <summary>Every feature of Markdown</summary>
        All = Tables | Background | Image | Blocks | Footnotes,
        /// <summary>A size (big font), an alignment and grey steps per paragraph; Markdown cannot hold them, the program stores them</summary>
        Layout = 4096,
        /// <summary>Left, right and first line indent per paragraph ({indent=4 right=2 first=-2} on the line before it)</summary>
        Indent = 8192,
        /// <summary>Line breaks inside a paragraph (a backslash at the end of a line) and page breaks (&lt;!-- pagebreak --&gt;)</summary>
        Breaks = 16384,
        /// <summary>Tab characters and tab stops per paragraph ({tabs="20l 32c 48r 60d"} on the line before it); without stops
        /// every 4 columns</summary>
        TabStops = 32768,
        /// <summary>A ruler above the text of a RichMemo that shows and sets indents and tab stops</summary>
        Ruler = 65536,
        /// <summary>Numbers before the headings, after a scheme of the document ({numbering=decimal} on the first line; "{-}"
        /// behind a heading leaves it out)</summary>
        HeadingNumbers = 131072,
        /// <summary>Numbered lists with 1, a, A, i or I, starting at a number or continuing the list before ({list=a start=3}
        /// on the line before the item)</summary>
        ListStyles = 262144,
        /// <summary>A table of contents as a block of its own that follows the headings ([TOC] or [TOC]{depth=2} on a line)</summary>
        Contents = 524288,
        /// <summary>A style name per paragraph ({style="Name"} on the line before it); what a style looks like is the program's</summary>
        StyleNames = 1048576,
        /// <summary>Footnotes (text[^1] and a line "[^1]: note"): numbered in the order they stand, their texts at the foot
        /// of the sheet, of a RichFlow's frame, or below the text</summary>
        Footnotes = 2097152,
        /// <summary>Formulas ($$source$$ on a line of its own): blocks like images, set by MathFormula</summary>
        Formula = 4194304,
        /// <summary>Frames on the sheets that the text flows around (RichPageFrame, with PageSetup)</summary>
        Frames = 8388608,
        /// <summary>Jump marks, numbered captions and cross references that stay up to date</summary>
        References = 16777216,
        /// <summary>Index marks and an index of the marked terms</summary>
        Index = 33554432,
        /// <summary>Superscript and subscript (&lt;sup&gt;, &lt;sub&gt;)</summary>
        Scripts = 67108864,
        /// <summary>Comments at places of the text</summary>
        Comments = 134217728
    }

    /// <summary>How the lines of a paragraph of a RichMemo stand.</summary>
    public enum RichAlign {
        /// <summary>At the left edge</summary>
        Left,
        /// <summary>In the middle</summary>
        Center,
        /// <summary>At the right edge</summary>
        Right,
        /// <summary>Both edges straight (the last line of a paragraph stays left)</summary>
        Justify
    }

    /// <summary>Where a RichMemo shows its own formatting buttons.</summary>
    public enum RichBar {
        /// <summary>No buttons</summary>
        None,
        /// <summary>A row of buttons above the text</summary>
        Top,
        /// <summary>A row of buttons below the text</summary>
        Bottom
    }

    /// <summary>Which of the TextWidths settings a RichMemo follows.</summary>
    public enum RichFit {
        /// <summary>The page with its margins; page width 0: the control</summary>
        Page,
        /// <summary>The share of the control Markdown takes, centred</summary>
        Markdown,
        /// <summary>The control's whole width, whatever the settings say: small memos in dialogs</summary>
        Control
    }

    /// <summary>An editable text with bold, italic, underline, colours and bullet lists.</summary>
    public sealed partial class RichMemo : Control, ISplittable {
        /// <inheritdoc/>
        public override bool TakesEnter {
            get { return true; }
        }

        const int Bold = RichDocument.Bold, Italic = RichDocument.Italic, Underline = RichDocument.Underline, Strike = RichDocument.Strike;
        const int BgShift = RichDocument.BgShift, BgMask = RichDocument.BgMask, LinkShift = RichDocument.LinkShift;
        const int CodeBg = RichDocument.CodeBg;

        RichDocument _doc;
        readonly RichLayout _layout;
        int _row, _col;                 // the caret: paragraph and character
        int _ar = -1, _ac;              // the other end of the selection (-1: none)
        int _pendStyle, _pendColor = -1;    // what the next typed character gets
        int _top;                       // first shown visual line
        int _followRow = -1;            // the caret and size the view followed last
        int _followCol;
        int _followLines;
        int _followHeight;
        int _wantX = -1;                // the column Up and Down keep

        /// <summary>The visual lines as last wrapped.</summary>
        List<RichLine> _lines {
            get { return _layout.Lines; }
        }
        static string _clipText = "";
        static List<RichPar> _clipPars;
        static RichDocument _clipDoc;       // the document the copied paragraphs came from

        /// <summary>The paragraphs of the document.</summary>
        List<RichPar> _pars {
            get { return _doc.Pars; }
        }

        /// <summary>The text with its attributes, apart from the screen: what this control shows and edits.</summary>
        public RichDocument Document {
            get { return _doc; }
            set {
                _doc = value ?? new RichDocument();
                _layout.Document = _doc;
                SelectedFrame = -1;
                Home();
            }
        }

        /// <summary>The caret to the start, nothing selected.</summary>
        void Home() {
            _row = 0;
            _col = 0;
            _ar = -1;
            _top = 0;
        }

        /// <summary>The formatting buttons: B I U, colour, bullets, numbers, link and table as far as the level allows; they show what the caret has.</summary>
        public RichBar Bar { get; set; } = RichBar.None;
        /// <summary>
        /// The seal of a line, shown in a margin (null: no seals). It is asked with the paragraph's number and shown on
        /// its first row; on a read-only page with the number of the Markdown source line.
        /// </summary>
        public Func<int, Seal> LineSeal { get; set; }
        /// <summary>The seals stand at the right edge instead of the left one.</summary>
        public bool SealsRight { get; set; }

        /// <summary>The columns the seals take from the text (the left margin is free anyway).</summary>
        internal int SealRoom {
            get { return LineSeal != null && SealsRight ? 1 : 0; }
        }

        /// <summary>The screen column of the seals.</summary>
        int SealX {
            get { return SealsRight ? Bounds.X + Width - 2 : Bounds.X; }
        }

        /// <summary>The rows the text has (the control without its button row, ruler and sideways lane).</summary>
        int Rows {
            get { return Math.Max(1, Height - (Bar != RichBar.None ? 1 : 0) - (RulerOn ? 1 : 0) - (MaxScrollX > 0 ? 1 : 0)); }
        }

        // ---- the page ----

        /// <summary>Shows the text on sheets, as a word processor does: sheet size, margins, header and footer; null (the
        /// default) is one endless page. Set it again after changing its values.</summary>
        public RichPageSetup PageSetup {
            get { return _layout.Pages; }
            set {
                SelectedFrame = -1;
                _pageView = _pageView && value != null;
                _layout.Pages = value;
                _followRow = -1;
                _top = 0;
                _scrollX = 0;
            }
        }

        /// <summary>The number of sheets (1 without PageSetup).</summary>
        public int PageCount {
            get {
                Rewrap();
                return _layout.PageCount;
            }
        }

        /// <summary>The sheet the caret is on, from 1.</summary>
        public int CaretPage {
            get {
                int k = CaretLine();
                return _lines.Count == 0 ? 1 : _lines[k].Page + 1;
            }
        }

        /// <summary>The sheet a paragraph starts on, from 1.</summary>
        public int PageOf(int paragraph) {
            Rewrap();
            return _layout.PageOf(paragraph);
        }

        /// <summary>Which width setting the text follows (default: the page).</summary>
        public RichFit Fit { get; set; }

        int _scrollX;                   // columns of the page that are left of the view
        int _over;                      // rows of the first line that are above the view (a line taller than it)
        readonly LaneGrip _lane = new LaneGrip();

        /// <summary>The columns the text can show between the edges.</summary>
        int ViewColumns {
            get { return Math.Max(1, Width - SealRoom - 2); }
        }

        /// <summary>The width of the page with its margins (the TextWidths setting); 0: the text follows the control.</summary>
        int PageColumns {
            get {
                if (PageSetup != null) {
                    return PageSetup.Columns;
                }
                TextWidths w = App == null ? null : App.TextWidths;
                return Fit != RichFit.Page || w == null || w.PageColumns <= 0 ? 0 : Math.Max(w.PageColumns, w.PageLeft + w.PageRight + 8);
            }
        }

        /// <summary>The page's left margin.</summary>
        int PageLeft {
            get { return PageSetup != null ? PageSetup.Left : PageColumns == 0 ? 0 : App.TextWidths.PageLeft; }
        }

        /// <summary>The width the text is wrapped in, with the column left and right of it.</summary>
        int FrameWidth {
            get {
                if (PageSetup != null) {
                    return PageSetup.TextColumns + 2;
                }
                if (PageColumns > 0) {
                    return PageColumns - App.TextWidths.PageLeft - App.TextWidths.PageRight + 2;
                }
                int full = Width - SealRoom;
                if (Fit != RichFit.Markdown || App == null) {
                    return full;
                }
                return Math.Max(Math.Min(full, TextWidths.MinPercent), full * App.TextWidths.MarkdownPercent / 100);
            }
        }

        /// <summary>How far the page can be scrolled sideways.</summary>
        int MaxScrollX {
            get { return Math.Max(0, PageColumns - ViewColumns); }
        }

        /// <summary>The screen column of the page's first column: a narrow page stands in the middle, a wide one is scrolled.</summary>
        int PageX {
            get {
                if (PageColumns == 0) {
                    return Bounds.X + 1 + (Width - SealRoom - FrameWidth) / 2;
                }
                return Bounds.X + 1 + (MaxScrollX > 0 ? -Math.Max(0, Math.Min(_scrollX, MaxScrollX)) : (ViewColumns - PageColumns) / 2);
            }
        }

        /// <summary>The screen column the wrapped lines are drawn from; their text starts one column right of it.</summary>
        int FrameX {
            get { return PageX - 1 + PageLeft; }
        }

        /// <summary>The screen row of the sideways lane.</summary>
        int LaneY {
            get { return TextY + Rows; }
        }

        /// <summary>The screen row of the first text row.</summary>
        int TextY {
            get { return Bounds.Y + (Bar == RichBar.Top ? 1 : 0) + (RulerOn ? 1 : 0); }
        }

        /// <summary>The screen row of the buttons.</summary>
        int BarY {
            get { return Bar == RichBar.Top ? Bounds.Y : Bounds.Y + Height - 1; }
        }

        /// <summary>The buttons: label, width, id (0 bold, 1 italic, 2 underline, 3 strike, 4 colour, 5 bullets, 6 numbers, 7 link, 8 table, 9 table align, 10 background, 11 size, 12 alignment, 13 grey steps, 14 pixels, 15 indent less, 16 indent more).</summary>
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
            if (Has(RichFeatures.Indent)) {
                n.Add("<-");
                l.Add(new int[] { 15, 4 });
                n.Add("->");
                l.Add(new int[] { 16, 4 });
            }
            if (Has(RichFeatures.Layout)) {
                RichPar p = _pars[_row];
                string[] layout = { "Size " + p.Size, p.Align.ToString(), "Grey", p.Pixels == null ? "Pixels" : p.Pixels.ToString() };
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
                case 11: SetSize(_pars[_row].Size >= 12 ? 1 : _pars[_row].Size >= 6 ? _pars[_row].Size + 2 : _pars[_row].Size + 1); break;    // 1 to 6, 8, 10, 12
                case 12: SetAlign((RichAlign)(((int)_pars[_row].Align + 1) % 4)); break;
                case 13: SetSmooth(!_pars[_row].Smooth); break;
                case 14: SetPixels(_pars[_row].Pixels == null ? PixelRaster.Half : _pars[_row].Pixels == PixelRaster.Sixel ? null : _pars[_row].Pixels + 1); break;
                case 15: MoveIndent(-IndentStep); break;
                case 16: MoveIndent(IndentStep); break;
            }
        }

        /// <summary>Asks for the colour of the selection or of the next typed text.</summary>
        void AskColor() {
            int rgb = ColorDialog.Ask(App, "Text Color", _pendColor >= 0 ? _pendColor : 0xFFFFFF);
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
            int rgb = ColorDialog.Ask(App, "Background Color", 0x000080);
            if (rgb >= 0) {
                SetBackColor(rgb);
            }
        }

        /// <summary>Asks for the address of the selection's link.</summary>
        void AskLink() {
            string url = App.InputBox("Link", "~A~ddress (Empty: No Link)", LinkAtCaret() ?? "");
            if (url != null) {
                SetLink(url.Trim());
            }
        }

        /// <summary>True when the caret is in a paragraph of the kind of button id (bullet, numbers) or the pending style has its bit.</summary>
        bool ButtonOn(int id) {
            RichPar p = _pars[_row];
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
                case 14: return p.Pixels != null;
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
        /// <summary>Called with the address when a link is clicked with Ctrl.</summary>
        public event Action<string> LinkClicked;

        /// <summary>The features the control knows (a bit pattern, set by the program): what it edits, shows, reads from and writes as Markdown. Switching one off removes it from the content.</summary>
        public RichFeatures Features {
            get { return _doc.Features; }
            set {
                _doc.Features = value;
                if (_frame >= _doc.PageFrames.Length) {
                    SelectedFrame = -1;
                }
                _pendStyle &= _doc.StyleMask;
            }
        }

        /// <summary>True when all the bits of f are on.</summary>
        bool Has(RichFeatures f) {
            return _doc.Has(f);
        }

        /// <summary>A rich text field at a position with a size.</summary>
        public RichMemo(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            _doc = new RichDocument();
            _layout = new RichLayout(_doc);
        }

        /// <inheritdoc/>
        public Control NewView() {
            RichMemo second = new RichMemo(0, 0, 1, 1);
            second.App = App;
            second.Host = Host;
            second.Document = _doc;
            second.Bar = Bar;
            second.Fit = Fit;
            second.FormulaClicked += delegate(int p) {
                if (FormulaClicked != null) {
                    FormulaClicked(p);
                }
            };
            second.DrawFrame = DrawFrame;
            second.MastersLocked = MastersLocked;
            second.FrameEditor = FrameEditor;
            second.FrameEditEnded += delegate(int i) {
                if (FrameEditEnded != null) {
                    FrameEditEnded(i);
                }
            };
            second.FrameActivated += delegate(int i) {
                if (FrameActivated != null) {
                    FrameActivated(i);
                }
            };
            second.FrameSelected += delegate() {
                if (FrameSelected != null) {
                    FrameSelected();
                }
            };
            second.LinkClicked += delegate(string target) {
                if (LinkClicked != null) {
                    LinkClicked(target);
                }
            };
            second.Saved += delegate(string path) {
                if (Saved != null) {
                    Saved(path);
                }
            };
            second._row = _row;
            second._col = _col;
            second._top = _top;
            return second;
        }

        /// <summary>The program's spelling checker (null: none): misspelled words are marked, a right click offers its
        /// suggestions. Code is left alone.</summary>
        public ISpellChecker Spelling { get; set; }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            RichMemo f = (RichMemo)first;
            if (_doc != f._doc) {
                Document = f._doc;
            }
            LineSeal = f.LineSeal;
            SealsRight = f.SealsRight;
            Spelling = f.Spelling;
            Fit = f.Fit;
            DrawImage = f.DrawImage;
            DrawFrame = f.DrawFrame;
            MastersLocked = f.MastersLocked;
            _row = Math.Max(0, Math.Min(_row, _pars.Count - 1));     // the other view may have removed text
            _col = Math.Max(0, Math.Min(_col, _pars[_row].Text.Length));
            if (_ar >= _pars.Count || _ar >= 0 && _ac > _pars[_ar].Text.Length) {
                _ar = -1;
            }
            WikiLinks = ((RichMemo)first).WikiLinks;
            WikiSuggest = ((RichMemo)first).WikiSuggest;
        }

        /// <inheritdoc/>
        public void LeaveView() {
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

        // ---- image blocks ----

        /// <summary>Draws what an image block shows: the screen, its rectangle, the path and the text (null: a frame with
        /// the text). Drawing is clipped to what is in view.</summary>
        public Action<Screen, Rect, string, string> DrawImage {
            get { return _layout.DrawImage; }
            set { _layout.DrawImage = value; }
        }

        /// <summary>True when paragraph p is an image block.</summary>
        public bool IsImage(int p) {
            return _pars[p].ImagePath != null;
        }

        /// <summary>The path of image block p (null: no image).</summary>
        public string ImagePathOf(int p) {
            return _pars[p].ImagePath;
        }

        /// <summary>The text that stands for image block p (null: no image).</summary>
        public string ImageAltOf(int p) {
            return _pars[p].ImageAlt;
        }

        /// <summary>The rows image block p takes.</summary>
        public int ImageRowsOf(int p) {
            return _pars[p].ImageRows;
        }

        /// <summary>Puts an image block behind the caret's paragraph (in its place when that is empty), the caret on it;
        /// needs the Image feature. One step for Undo.</summary>
        public void InsertImage(string path, string alt, int rows) {
            if (!Has(RichFeatures.Image) || string.IsNullOrEmpty(path)) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _ar = -1;
            _row = _doc.InsertImage(_row, path, alt, rows);
            _col = 0;
            Changed();
        }

        /// <summary>Puts a formula block behind the cursor's paragraph (Features.Formula): a picture like an image,
        /// floating and sized the same way, as many rows high as MathFormula.Measure says.</summary>
        public void InsertFormula(string source) {
            source = OneLine(source);
            if (!Has(RichFeatures.Formula) || source.Length == 0) {
                return;
            }
            int columns, rows;
            MathFormula.Measure(source, out columns, out rows);
            _doc.Begin(_row, _col, "");
            _ar = -1;
            _row = _doc.InsertImage(_row, MathFormula.Scheme + source, source, rows);
            _col = 0;
            Changed();
        }

        /// <summary>The source of formula block p (null: p is no formula).</summary>
        public string FormulaOf(int p) {
            string path = _pars[p].ImagePath;
            return path != null && path.StartsWith(MathFormula.Scheme, StringComparison.Ordinal) ? path.Substring(MathFormula.Scheme.Length) : null;
        }

        /// <summary>Gives formula block p another source; one that had the rows of its formula gets those of the new one.</summary>
        public void SetFormula(int p, string source) {
            string old = FormulaOf(p);
            source = OneLine(source);
            if (old == null || source.Length == 0 || source == old) {
                return;
            }
            int columns, was, rows;
            MathFormula.Measure(old, out columns, out was);
            MathFormula.Measure(source, out columns, out rows);
            _doc.Break();
            _doc.Begin(_row, _col, "");
            _doc.SetPicture(p, MathFormula.Scheme + source, source, _pars[p].ImageRows == was ? rows : _pars[p].ImageRows);
            Changed();
        }

        /// <summary>A source without line breaks and blanks around it.</summary>
        static string OneLine(string source) {
            return (source ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        /// <summary>Formula block p was double clicked, or Enter pressed with the cursor on it.</summary>
        public event Action<int> FormulaClicked;

        /// <summary>Where image block p stands (None: on rows of its own).</summary>
        public RichFloat ImageFloatOf(int p) {
            return _pars[p].ImageFloat;
        }

        /// <summary>The columns of floating image p (0: the image does not float).</summary>
        public int ImageWidthOf(int p) {
            return _pars[p].ImageWidth;
        }

        /// <summary>The first column of an image that floats from a column on.</summary>
        public int ImageColumnOf(int p) {
            return _pars[p].ImageColumn;
        }

        /// <summary>Lets the following text flow around image block p: at the left or right edge or from a column, width
        /// columns wide; None puts it back on rows of its own. One step for Undo.</summary>
        public void SetImageFloat(int p, RichFloat side, int width, int column) {
            if (_pars[p].ImagePath == null) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.SetImageFloat(p, side, width, column);
            Changed();
        }

        /// <summary>Changes the rows of image block p. One step for Undo.</summary>
        public void SetImageRows(int p, int rows) {
            if (_pars[p].ImagePath == null) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.SetImageRows(p, rows);
            Changed();
        }

        // ---- kinds, caret and paragraphs ----

        /// <summary>What kind of line paragraph p is.</summary>
        public RichKind KindOf(int p) {
            return (RichKind)_pars[p].Kind;
        }

        /// <summary>Makes the paragraphs of the selection, else the caret's, of a kind; needs the Blocks feature. A rule
        /// is one paragraph: behind the caret's when that has text. One step for Undo.</summary>
        public void SetKind(RichKind kind) {
            if (!Has(RichFeatures.Blocks)) {
                return;
            }
            int r0, r1;
            Paragraphs(out r0, out r1);
            if (kind == RichKind.Rule) {
                r0 = r1 = _row;
                _ar = -1;
            }
            _doc.Begin(_row, _col, "");
            for (int r = r0; r <= r1; r++) {
                int at = _doc.SetKindAt(r, kind);
                if (at != r) {
                    _row = at;
                    _col = 0;
                }
            }
            Changed();
        }

        /// <summary>The paragraph the caret is in.</summary>
        public int CaretParagraph {
            get { return _row; }
        }

        /// <summary>The character of the paragraph the caret is before.</summary>
        public int CaretColumn {
            get { return _col; }
        }

        /// <summary>The selection in order; false when nothing is selected.</summary>
        public bool SelectedRange(out int paragraph0, out int column0, out int paragraph1, out int column1) {
            return Selection(out paragraph0, out column0, out paragraph1, out column1);
        }

        /// <summary>Puts the caret to a place, nothing selected; places outside the text are moved into it.</summary>
        public void SetCaret(int paragraph, int column) {
            Select(paragraph, column, paragraph, column);
        }

        /// <summary>Selects from (p0, c0) to (p1, c1), where the caret goes; the text scrolls to it.</summary>
        public void Select(int p0, int c0, int p1, int c1) {
            _ar = Math.Max(0, Math.Min(_pars.Count - 1, p0));
            _ac = Math.Max(0, Math.Min(_pars[_ar].Text.Length, c0));
            _row = Math.Max(0, Math.Min(_pars.Count - 1, p1));
            _col = Math.Max(0, Math.Min(_pars[_row].Text.Length, c1));
            if (_ar == _row && _ac == _col) {
                _ar = -1;
            }
            _wantX = -1;
            _doc.Break();
        }

        /// <summary>Puts the paragraphs of a Markdown text in before paragraph at (ParagraphCount: at the end), the caret
        /// behind them; returns how many. One step for Undo.</summary>
        public int InsertParagraphs(int at, string markdown) {
            at = Math.Max(0, Math.Min(_pars.Count, at));
            _doc.Begin(_row, _col, "");
            int n = _doc.InsertMarkdown(at, markdown);
            _ar = -1;
            _row = at + n - 1;
            _col = _pars[_row].Text.Length;
            Changed();
            return n;
        }

        /// <summary>Puts a Markdown text in at the caret, in place of the selection, with its form: headings, lists and
        /// attributes. One step for Undo; the caret stands behind it.</summary>
        public void PasteMarkdown(string markdown) {
            RichDocument source = new RichDocument { Features = _doc.Features };
            source.SetMarkdown(markdown);
            _doc.Break();
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _doc.Paste(ref _row, ref _col, source.Pars, source);
            _ar = -1;
            Changed();
            _doc.Break();
        }

        /// <summary>Takes count paragraphs from at on out (one empty one stays of an emptied text). One step for Undo.</summary>
        public void DeleteParagraphs(int at, int count) {
            at = Math.Max(0, Math.Min(_pars.Count - 1, at));
            count = Math.Min(count, _pars.Count - at);
            if (count <= 0) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.RemoveParagraphs(at, count);
            _ar = -1;
            SetCaret(Math.Min(at, _pars.Count - 1), 0);
            Changed();
        }

        // ---- the content (RichDocument) ----

        /// <summary>The text as Markdown at the control's level (see RichDocument.ToMarkdown).</summary>
        public string ToMarkdown() {
            return _doc.ToMarkdown();
        }

        /// <summary>Replaces the content with Markdown.</summary>
        public void SetMarkdown(string md) {
            _doc.SetMarkdown(md);
            Home();
        }

        /// <summary>The text without attributes, paragraphs separated by line feeds.</summary>
        public string PlainText {
            get { return _doc.PlainText; }
        }

        /// <summary>The runs of paragraph p: stretches of characters with the same attributes.</summary>
        public List<RichRun> Runs(int p) {
            return _doc.Runs(p);
        }

        /// <summary>Replaces the content: the runs of each paragraph and whether it is a bullet item (bullets may be null).</summary>
        public void SetContent(List<List<RichRun>> paragraphs, List<bool> bullets) {
            _doc.SetContent(paragraphs, bullets);
            Home();
        }

        /// <summary>The headings (Features.Blocks) as "level text" lines for a table of contents; GoToAnchor takes their index.</summary>
        public List<string> Headings() {
            return _doc.Headings();
        }

        /// <summary>Takes the last change back.</summary>
        public void Undo() {
            if (_doc.Undo(ref _row, ref _col)) {
                if (_frame >= _doc.PageFrames.Length) {
                    SelectedFrame = -1;
                }
                _ar = -1;
                Changed();
            }
        }

        /// <summary>Makes the change again that Undo took back.</summary>
        public void Redo() {
            if (_doc.Redo(ref _row, ref _col)) {
                if (_frame >= _doc.PageFrames.Length) {
                    SelectedFrame = -1;
                }
                _ar = -1;
                Changed();
            }
        }

        // ---- the edits ----

        // ---- the file and the commands ----

        /// <summary>The Markdown file the text was loaded from or saved to (null: none yet).</summary>
        public string FileName {
            get { return _doc.FileName; }
            set { _doc.FileName = value; }
        }
        /// <summary>The text changed since it was loaded or saved.</summary>
        public bool Modified {
            get { return _doc.Modified; }
            set { _doc.Modified = value; }
        }
        /// <summary>Says where a word may be divided at a line's end (see RichDocument.Hyphenator).</summary>
        public Func<string, IList<int>> Hyphenator {
            get { return _doc.Hyphenator; }
            set { _doc.Hyphenator = value; }
        }

        /// <summary>Called after the text was saved to a file.</summary>
        public event Action<string> Saved;

        /// <summary>Loads a Markdown file (UTF-8).</summary>
        public void Load(string path) {
            SetMarkdown(TextStore.Current.ReadText(path));
            FileName = Path.GetFullPath(path);
            Modified = false;
        }

        /// <summary>Saves the text as a Markdown file (UTF-8, line feeds); false when the write failed (the user has been told).</summary>
        public bool Save(string path) {
            try {
                TextStore.Current.WriteText(path, ToMarkdown() + "\n");
            } catch (IOException ex) {
                App.MessageBox("Save", "Cannot write " + path + ":\n" + ex.Message, "O~K~");
                return false;
            } catch (UnauthorizedAccessException ex) {
                App.MessageBox("Save", "Cannot write " + path + ":\n" + ex.Message, "O~K~");
                return false;
            }
            FileName = Path.GetFullPath(path);
            Modified = false;
            if (Saved != null) {
                Saved(FileName);
            }
            return true;
        }

        /// <summary>Saves under the current name, or asks for one; false when cancelled or failed.</summary>
        public bool SaveOrAsk(bool asName) {
            string f = FileName;
            if (asName || f == null) {
                f = FileDialog.Ask(App, "Save Rich Text As", "*.md", true, FileName != null ? Path.GetDirectoryName(FileName) : null);
                if (f == null) {
                    return false;
                }
            }
            return Save(f);
        }

        /// <summary>Asks to save a changed text before it goes away; false when the user wants to keep it.</summary>
        public bool AskSave(string title) {
            if (!Modified) {
                return true;
            }
            int r = App.MessageBox("Unsaved Changes", "Save the changes to " + title + "?", "~S~ave", "~D~on't Save", "Cancel");
            if (r == 0) {
                return SaveOrAsk(false);
            }
            return r == 1;
        }

        /// <summary>The formatting commands as a menu (right click; a program can add it to its Format menu).</summary>
        public Menu FormatMenu() {
            Menu m = new Menu("Format");
            Entry(m, "~B~old", "Alt+B", delegate() { ToggleBold(); });
            Entry(m, "~I~talic", "Alt+I", delegate() { ToggleItalic(); });
            Entry(m, "~U~nderline", "Alt+U", delegate() { ToggleUnderline(); });
            Entry(m, "~C~olor...", "Alt+R", delegate() { AskColor(); });
            m.Separator();
            Entry(m, "~B~ullet List", "Alt+N", delegate() { ToggleBullet(); });
            Entry(m, "~N~umbered List", "Alt+L", delegate() { ToggleNumbered(); });
            if (Has(RichFeatures.HeadingNumbers) || Has(RichFeatures.ListStyles)) {
                Entry(m, "Numbering ~1~.1...", "", delegate() { AskNumbering(); });
            }
            if (Has(RichFeatures.Indent) || Has(RichFeatures.TabStops)) {
                Entry(m, "Paragrap~h~...", "", delegate() { AskParagraph(); });
            }
            m.Separator();
            Entry(m, "~L~ink...", "Ctrl+K", delegate() { AskLink(); });
            if (Has(RichFeatures.Footnotes)) {
                Entry(m, "~F~ootnote...", "", delegate() { AskNote(); });
            }
            Entry(m, "Insert ~T~able", "Alt+T", delegate() { InsertTable(2, 2); });
            Entry(m, "~A~lign Table", "Alt+A", delegate() { AlignTable(); });
            if (Has(RichFeatures.Contents)) {
                Entry(m, "Contents O~v~erview...", "", delegate() { AskContents(); });
            }
            if (Has(RichFeatures.Breaks)) {
                Entry(m, "Line B~r~eak", "Shift+Enter", delegate() { InsertLineBreak(); });
                Entry(m, "~P~age Break", "Ctrl+Enter", delegate() { InsertPageBreak(); });
            }
            if (Has(RichFeatures.Ruler)) {
                m.Separator();
                Entry(m, ShowRuler ? "Hide R~u~ler" : "Show R~u~ler", "", delegate() { ShowRuler = !ShowRuler; });
            }
            return m;
        }

        const int IndentStep = 4;

        /// <summary>Adds a menu entry: its text, its key (shown only), what it does.</summary>
        static void Entry(Menu m, string text, string keys, Action run) {
            m.Add(text, keys, null, "");
            m.All[m.All.Count - 1].Run = run;
        }

        /// <summary>Tells the program that the document changed.</summary>
        void Changed() {
            RefreshReferences(null);
            _marks = null;              // marked matches belong to the text as it was
            _doc.Touched();
            _wantX = -1;                // an edit moves the caret: up and down start from its new column
            Modified = true;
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
            RichPar first = _pars[r0];
            if (c0 < first.Text.Length) {       // what is typed instead looks like the first character taken out
                _pendStyle = (first.Style[c0] & RichDocument.Note) != 0 ? 0 : first.Style[c0];
                _pendColor = first.Color[c0];
            }
            _doc.Delete(r0, c0, r1, c1);
            _row = r0;
            _col = c0;
            _ar = -1;
            return true;
        }

        /// <summary>Inserts text at the caret with the pending attributes (a line feed starts a new paragraph that keeps the bullet).</summary>
        void InsertText(string text) {
            if (text.Length != 1 || _ar >= 0) {
                _doc.Break();
            }
            _doc.Begin(_row, _col, text.Length == 1 && text != " " ? "type" : "");
            DeleteSelection();
            if ((_pars[_row].ImagePath != null || RichDocument.IsBreak(_pars[_row])) && text.Length > 0 && text[0] != '\n') {
                _col = _pars[_row].Text.Length;
                Split();                        // an image or a break holds no text: it goes into a paragraph behind it
            }
            InsertAtCaret(text);
            _doc.End(_row, _col);
            Changed();
        }

        /// <summary>Puts text in at the caret with the pending attributes, within a step begun.</summary>
        void InsertAtCaret(string text) {
            int first, end;
            if (ReferenceRun(_row, _col, out first, out end) && first < _col) {
                _col = end;                 // a reference's text is the document's: typing goes behind it
            }
            if (RichDocument.ReferenceTarget(_doc.LinkOf(_pendStyle)) != null) {
                _pendStyle &= (1 << LinkShift) - 1;
            }
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++) {
                string line = Has(RichFeatures.TabStops) ? lines[i] : lines[i].Replace('\t', ' ');
                if (i > 0) {
                    Split();
                }
                if (line.Length == 1) {
                    _doc.Insert(_row, _col, line[0], _pendStyle & ~RichDocument.Escaped, _pendColor);
                } else if (line.Length > 1) {
                    _doc.Insert(_row, _col, line, _pendStyle & ~RichDocument.Escaped, _pendColor);
                }
                _col += line.Length;
            }
        }

        /// <summary>Splits the paragraph at the caret.</summary>
        void Split() {
            _doc.Split(_row, _col);
            _row++;
            _col = 0;
        }

        /// <summary>Starts a new line inside the paragraph (Shift+Enter); needs the Breaks feature.</summary>
        public void InsertLineBreak() {
            RichPar p = _pars[_row];
            if (!Has(RichFeatures.Breaks) || p.Table || p.ImagePath != null || RichDocument.IsBreak(p) || p.Kind == (int)RichKind.Code) {
                return;
            }
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _doc.Insert(_row, _col, '\n', _pendStyle, _pendColor);
            _col++;
            Changed();
        }

        /// <summary>Puts a table of contents of the heading levels 1 to depth at the caret, or sets the depth of the one the
        /// caret is on; needs the Contents feature.</summary>
        public void InsertContents(int depth) {
            if (!Has(RichFeatures.Contents) || _pars[_row].Table) {
                return;
            }
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _doc.InsertContents(ref _row, ref _col, depth);
            _ar = -1;
            Changed();
        }

        /// <summary>Asks for the depth of the table of contents and puts it in or changes it.</summary>
        public void AskContents() {
            int now = _doc.ContentsDepthOf(_row);
            List<FormField> fields = new List<FormField>();
            fields.Add(FormField.Number("depth", "~L~evels", now > 0 ? now : 3, 1, 6, 1));
            if (FormDialog.Ask(App, "Table of Contents", fields, null)) {
                InsertContents(fields[0].Value);
            }
        }

        /// <summary>Gives the paragraphs of the selection, else the caret's, a style name (null or empty: none); needs the
        /// StyleNames feature.</summary>
        public void SetStyleName(string name) {
            if (!Has(RichFeatures.StyleNames)) {
                return;
            }
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, "");
            for (int r = r0; r <= r1; r++) {
                _doc.SetStyleName(r, name);
            }
            Changed();
        }

        /// <summary>The style name of paragraph p ("": none).</summary>
        public string StyleNameOf(int p) {
            return _doc.StyleNameOf(p);
        }

        /// <summary>Changes paragraphs through the document as one step to take back: the program sets what it wants by
        /// paragraph number (SetParagraph, SetIndent, SetTabs, SetKind, SetStyleName) inside change.</summary>
        public void ChangeParagraphs(Action<RichDocument> change) {
            _doc.Begin(_row, _col, "");
            change(_doc);
            _row = Math.Min(_row, _pars.Count - 1);
            _col = Math.Min(_col, _pars[_row].Text.Length);
            _ar = Math.Min(_ar, _pars.Count - 1);
            if (_ar >= 0) {
                _ac = Math.Min(_ac, _pars[_ar].Text.Length);
            }
            Changed();
        }

        /// <summary>Puts a page break at the caret (Ctrl+Enter); needs the Breaks feature.</summary>
        public void InsertPageBreak() {
            if (!Has(RichFeatures.Breaks) || _pars[_row].Table) {
                return;
            }
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            _doc.InsertPage(ref _row, ref _col);
            _ar = -1;
            Changed();
        }

        /// <summary>Sets the left, right and first line indent in columns of the paragraphs of the selection, else of the
        /// caret's; needs the Indent feature.</summary>
        public void SetIndent(int left, int right, int first) {
            if (!Has(RichFeatures.Indent)) {
                return;
            }
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, _drag == DragNone ? "" : "ruler");     // a drag is one step
            for (int r = r0; r <= r1; r++) {
                _doc.SetIndent(r, left, right, first);
            }
            _doc.End(_row, _col);
            Changed();
        }

        /// <summary>Moves the left indent of the paragraphs of the selection, else of the caret's, by some columns.</summary>
        public void MoveIndent(int by) {
            if (!Has(RichFeatures.Indent)) {
                return;
            }
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, "");
            for (int r = r0; r <= r1; r++) {
                int left, right, first;
                _doc.IndentOf(r, out left, out right, out first);
                _doc.SetIndent(r, left + by, right, first);
            }
            Changed();
        }

        /// <summary>Asks for the indents and tab stops of the paragraphs of the selection, else of the caret's.</summary>
        public void AskParagraph() {
            int left, right, first;
            _doc.IndentOf(_row, out left, out right, out first);
            string stops = RichDocument.TabText(_doc.TabsOf(_row));
            List<FormField> fields = new List<FormField>();
            if (Has(RichFeatures.Indent)) {
                fields.Add(FormField.Number("left", "~L~eft Indent", left, 0, 60, 1));
                fields.Add(FormField.Number("right", "~R~ight Indent", right, 0, 60, 1));
                fields.Add(FormField.Number("first", "~F~irst Line", first, -60, 60, 1));
            }
            if (Has(RichFeatures.TabStops)) {
                FormField f = FormField.TextLine("tabs", "~T~abs (8l 20d)", stops);
                f.Check = delegate(string text) {
                    List<RichTab> unused;
                    return RichDocument.TryTabs(text, out unused) ? null : "column and l, c, r or d";
                };
                fields.Add(f);
            }
            if (!FormDialog.Ask(App, "Paragraph", fields, null)) {
                return;
            }
            if (Has(RichFeatures.Indent) && (fields[0].Value != left || fields[1].Value != right || fields[2].Value != first)) {
                SetIndent(fields[0].Value, fields[1].Value, fields[2].Value);
            }
            List<RichTab> tabs;
            if (Has(RichFeatures.TabStops) && fields[fields.Count - 1].Text != stops && RichDocument.TryTabs(fields[fields.Count - 1].Text, out tabs)) {
                SetTabs(tabs);
            }
        }

        /// <summary>Asks for the heading numbers of the document and the numbering of the caret's list item.</summary>
        public void AskNumbering() {
            const string styles = "1aAiI";
            List<FormField> fields = new List<FormField>();
            FormField scheme = null, word = null, without = null, style = null, start = null, goOn = null;
            if (Has(RichFeatures.HeadingNumbers)) {
                scheme = FormField.Choice("scheme", "~H~eadings", (int)_doc.HeadingScheme, "No Numbers", "1, 1.1, 1.1.1", "I., A., 1., a)", "Chapter 1, 1.1");
                word = FormField.TextLine("word", "Chapter ~W~ord", _doc.ChapterWord);
                FormField chosen = scheme;
                word.Active = delegate() { return chosen.Value == (int)RichHeadingScheme.Chapter; };
                fields.Add(scheme);
                fields.Add(word);
                if (_pars[_row].Kind >= 1 && _pars[_row].Kind <= 6) {
                    without = new FormField(FormKind.Check, "without", "~T~his One Without", _doc.IsUnnumbered(_row) ? 1 : 0);
                    without.Active = delegate() { return chosen.Value != (int)RichHeadingScheme.None; };
                    fields.Add(without);
                }
            }
            char was = '1';
            int number = 0;
            bool more = false;
            if (Has(RichFeatures.ListStyles) && _pars[_row].Number) {
                _doc.ListOf(_row, out was, out number, out more);
                style = FormField.Choice("style", "~L~ist", styles.IndexOf(was), "1, 2, 3", "a, b, c", "A, B, C", "i, ii, iii", "I, II, III");
                start = FormField.Number("start", "~S~tart at (0: Next)", number, 0, 9999, 1);
                goOn = new FormField(FormKind.Check, "continue", "~C~ontinue the List", more ? 1 : 0);
                FormField from = start;
                goOn.Active = delegate() { return from.Value == 0; };      // a start number of its own leaves nothing to continue
                fields.Add(style);
                fields.Add(start);
                fields.Add(goOn);
            }
            if (fields.Count == 0) {
                App.Message = "The caret is in no numbered list";
                return;
            }
            if (!FormDialog.Ask(App, "Numbering", fields, null)) {
                return;
            }
            if (scheme != null) {
                SetHeadingNumbers((RichHeadingScheme)scheme.Value, word.Text);
            }
            if (without != null && (without.Value != 0) != _doc.IsUnnumbered(_row)) {
                SetUnnumbered(without.Value != 0);
            }
            if (style != null && styles[style.Value] != was) {
                SetListStyle(styles[style.Value]);
            }
            if (start != null && (start.Value != number || (goOn.Value != 0) != more)) {
                SetListStart(start.Value, goOn.Value != 0);
            }
        }

        /// <summary>Sets the scheme of the heading numbers and the chapter word; needs the HeadingNumbers feature.</summary>
        public void SetHeadingNumbers(RichHeadingScheme scheme, string chapterWord) {
            if (!Has(RichFeatures.HeadingNumbers) || scheme == _doc.HeadingScheme && chapterWord == _doc.ChapterWord) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.HeadingScheme = scheme;
            _doc.ChapterWord = chapterWord;
            Changed();
        }

        /// <summary>Leaves the number of the caret's heading out, or puts it back.</summary>
        public void SetUnnumbered(bool without) {
            _doc.Begin(_row, _col, "");
            _doc.SetUnnumbered(_row, without);
            Changed();
        }

        /// <summary>Gives the caret's numbered list its style: '1', 'a', 'A', 'i' or 'I'.</summary>
        public void SetListStyle(char style) {
            _doc.Begin(_row, _col, "");
            _doc.SetListStyle(_row, style);
            Changed();
        }

        /// <summary>Lets the caret's item start at a number (0: the next one) or count on from the list before.</summary>
        public void SetListStart(int start, bool goOn) {
            _doc.Begin(_row, _col, "");
            _doc.SetListStart(_row, start, goOn);
            Changed();
        }

        /// <summary>Sets the tab stops of the paragraphs of the selection, else of the caret's (null or empty: none); needs
        /// the TabStops feature.</summary>
        public void SetTabs(IList<RichTab> tabs) {
            if (!Has(RichFeatures.TabStops)) {
                return;
            }
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, _drag == DragNone ? "" : "ruler");     // a drag is one step
            for (int r = r0; r <= r1; r++) {
                _doc.SetTabs(r, tabs);
            }
            _doc.End(_row, _col);
            Changed();
        }

        /// <summary>The attributes of the character before the caret (or after it at the start): what typing continues with.</summary>
        void TakePending() {
            RichPar p = _pars[_row];
            int k = _col > 0 ? _col - 1 : 0;
            if (k < p.Text.Length) {
                _pendStyle = (p.Style[k] & RichDocument.Note) != 0 ? 0 : p.Style[k];
                _pendColor = p.Color[k];
            }
        }

        /// <summary>Sets or clears a style bit on the selection; without a selection on what is typed next.</summary>
        void Style(int bit) {
            if (bit <= RichDocument.Strike && ((int)Features & bit) == 0) {      // the first bits are their features' too
                return;
            }
            int other = bit == RichDocument.Superscript ? RichDocument.Subscript : bit == RichDocument.Subscript ? RichDocument.Superscript : 0;
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _pendStyle = (_pendStyle ^ bit) & ~other;
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.ToggleStyle(r0, c0, r1, c1, bit);
            Changed();
        }

        /// <summary>The size of paragraph p: 1 (the terminal's font) or 2 to 5 rows of the big font.</summary>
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
            _doc.SetParagraph(p, size, align, smooth);
        }

        /// <summary>Sets the size (1 to 5 rows) of the paragraphs of the selection, else of the caret's.</summary>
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

        /// <summary>What the big text of paragraph p is drawn with (Default: the screen's choice).</summary>
        public PixelRaster? PixelsOf(int p) {
            return _pars[p].Pixels;
        }

        /// <summary>Chooses half blocks, quadrant blocks or Sixel (or the screen's choice) for the big text of the paragraphs
        /// of the selection, else of the caret's; needs the Layout feature.</summary>
        public void SetPixels(PixelRaster? pixels) {
            if (!Has(RichFeatures.Layout)) {
                return;
            }
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, "");
            for (int r = r0; r <= r1; r++) {
                _doc.SetPixels(r, pixels);
            }
            Changed();
        }

        /// <summary>The paragraphs of the selection, else the caret's.</summary>
        void Paragraphs(out int r0, out int r1) {
            int c0, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                r0 = _row;
                r1 = _row;
            }
        }

        /// <summary>Sets what is given on every paragraph the selection touches.</summary>
        void LayoutSelected(int? size, RichAlign? align, bool? smooth) {
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, "");
            for (int r = r0; r <= r1; r++) {
                RichPar q = _pars[r];
                _doc.SetParagraph(r, size ?? q.Size, align ?? q.Align, smooth ?? q.Smooth);
            }
            Changed();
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
            _doc.Begin(_row, _col, "");
            _doc.SetColor(r0, c0, r1, c1, rgb);
            Changed();
        }

        /// <summary>Gives the selection (or the next typed text) a background colour, the nearest entry of the 256 colour table; -1 takes it off.</summary>
        public void SetBackColor(int rgb) {
            if (!Has(RichFeatures.Background)) {
                return;
            }
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _pendStyle = (_pendStyle & ~BgMask) | RichDocument.BackBits(rgb);
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.SetBack(r0, c0, r1, c1, rgb);
            Changed();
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
            int r0, r1;
            Paragraphs(out r0, out r1);
            _doc.Begin(_row, _col, "");
            _doc.ToggleList(r0, r1, numbered);
            Changed();
        }

        /// <summary>Makes the selection a link to an address (null or empty removes the link); without a selection nothing happens.</summary>
        public void SetLink(string url) {
            int r0, c0, r1, c1;
            if (!Has(RichFeatures.Link) || !Selection(out r0, out c0, out r1, out c1)) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.SetLink(r0, c0, r1, c1, url);
            Changed();
        }

        /// <summary>Puts a footnote with a text (Markdown) at the caret; needs the Footnotes feature.</summary>
        public void InsertNote(string text) {
            if (!Has(RichFeatures.Footnotes) || string.IsNullOrWhiteSpace(text) || _pars[_row].ImagePath != null || RichDocument.IsBreak(_pars[_row])) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.InsertNote(_row, _col, text.Trim());
            _col++;
            Changed();
        }

        /// <summary>The index of the footnote's character at or before the caret (-1: none).</summary>
        int NoteIndex() {
            RichPar p = _pars[_row];
            if (_col < p.Text.Length && (p.Style[_col] & RichDocument.Note) != 0) {
                return _col;
            }
            return _col > 0 && _col <= p.Text.Length && (p.Style[_col - 1] & RichDocument.Note) != 0 ? _col - 1 : -1;
        }

        /// <summary>The text of the footnote at the caret (null: none).</summary>
        public string NoteAtCaret() {
            int k = NoteIndex();
            return k < 0 ? null : _doc.NoteOf(_pars[_row].Style[k]);
        }

        /// <summary>Gives the footnote at the caret another text; an empty one removes the footnote.</summary>
        public void SetNote(string text) {
            int k = NoteIndex();
            if (k < 0) {
                return;
            }
            _doc.Begin(_row, _col, "");
            if (string.IsNullOrWhiteSpace(text)) {
                _doc.Delete(_row, k, _row, k + 1);
                _col = k;
            } else {
                _doc.SetNote(_row, k, text.Trim());
            }
            Changed();
        }

        /// <summary>Asks for the text of a new footnote, or of the one at the caret (empty removes it).</summary>
        public void AskNote() {
            string old = NoteAtCaret();
            string text = App.InputBox("Footnote", old == null ? "~T~ext" : "~T~ext (Empty: Remove)", old ?? "");
            if (text == null) {
                return;
            }
            if (old == null) {
                InsertNote(text);
            } else {
                SetNote(text);
            }
        }

        /// <summary>The address of the link under the caret (null: none).</summary>
        public string LinkAtCaret() {
            RichPar p = _pars[_row];
            int k = _col < p.Text.Length ? _col : _col - 1;
            return k >= 0 && k < p.Text.Length ? _doc.LinkOf(p.Style[k]) : null;
        }

        /// <summary>Starts a table of rows by cols cells (a header row, a separator row and rows - 1 empty rows) below the caret's paragraph; Tables level.</summary>
        public void InsertTable(int cols, int rows) {
            if (!Has(RichFeatures.Table)) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.InsertTable(_row + 1, cols, rows);
            _row++;
            _col = 2;
            _ar = -1;
            Changed();
        }

        /// <summary>Pads the cells of the table the caret is in to equal widths per column (separator rows with dashes).</summary>
        public void AlignTable() {
            if (!_pars[_row].Table) {
                return;
            }
            _doc.Begin(_row, _col, "");
            _doc.AlignTable(_row);
            _col = Math.Min(_col, _pars[_row].Text.Length);
            Changed();
        }

        /// <summary>Finds the next occurrence of text after the caret (before it when backward), selects it and scrolls there; false when there is none (the search wraps around once).</summary>
        public bool Find(string text, bool caseSensitive, bool backward) {
            if (string.IsNullOrEmpty(text)) {
                return false;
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
                        // a match that starts before the selection: LastIndexOf wants the place where it may end
                        int end = Math.Min(s.Length - 1, selStart + text.Length - 2);
                        at = selStart > 0 && end >= 0 ? s.LastIndexOf(text, end, cmp) : -1;
                    } else {
                        at = selEnd <= s.Length ? s.IndexOf(text, selEnd, cmp) : -1;
                    }
                } else {
                    at = backward ? s.LastIndexOf(text, cmp) : s.IndexOf(text, cmp);
                }
                if (at >= 0) {
                    _ar = r;
                    _ac = at;
                    _row = r;
                    _col = at + text.Length;
                    _wantX = -1;                // Up and Down start from the found place
                    Rewrap();
                    int k = CaretLine();
                    if (k < _top || k > _top && k >= LineAtRow(Rows - 1)) {
                        _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), k - Rows / 3 / _lines[k].Rows));
                    }
                    return true;
                }
            }
            return false;
        }

        /// <summary>Scrolls to the heading an anchor names ("#my-heading" or "my-heading", as GitHub writes it); false when there is none.</summary>
        public bool GoToAnchor(string anchor) {
            int marked = _doc.FindAnchor(anchor.TrimStart('#'));
            if (marked >= 0) {
                Rewrap();
                for (int k = 0; k < _lines.Count; k++) {
                    if (_lines[k].Par == marked) {
                        _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), k));
                        _row = marked;
                        _col = 0;
                        return true;
                    }
                }
            }
            string text = anchor.TrimStart('#').Trim();
            string want = RichDocument.Slug(anchor.TrimStart('#').Replace('-', ' ')).Replace("--", "-");
            string raw = anchor.TrimStart('#').ToLowerInvariant();
            for (int i = 0; i < _pars.Count; i++) {
                if (_pars[i].Kind < 1 || _pars[i].Kind > 6) {
                    continue;
                }
                string slug = RichDocument.Slug(_pars[i].Text.ToString().Replace(RichDocument.NoteChar.ToString(), ""));
                if (slug == raw || slug == want || string.Equals(_pars[i].Text.ToString().Trim(), text, StringComparison.OrdinalIgnoreCase)) {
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

        /// <summary>Moves the caret to the next cell of a table row (to the next row at the last one, a new row at the end of the table); false outside a table.</summary>
        bool NextCell(bool back) {
            RichPar q = _pars[_row];
            if (!q.Table) {
                return false;
            }
            List<int> bars = RichDocument.Bars(q);
            int cell = -1;                          // the cell of the caret: the last bar before it starts it
            for (int i = 0; i + 1 < bars.Count; i++) {
                if (bars[i] < _col) {
                    cell = i;
                }
            }
            if (!_doc.TableAligned(_row)) {       // leaving a cell lines the columns up
                _doc.Begin(_row, _col, "");
                _doc.AlignTable(_row);
                bars = RichDocument.Bars(_pars[_row]);
                Changed();
            }
            if (back) {
                if (cell > 0) {
                    SelectCell(_row, cell - 1);
                    return true;
                }
                int up = _row - 1;
                if (up > 0 && _pars[up].Table && RichDocument.IsSeparator(_pars[up])) {
                    up--;                   // the dash row has no cells
                }
                if (up >= 0 && _pars[up].Table) {
                    SelectCell(up, RichDocument.Bars(_pars[up]).Count - 2);
                }
                return true;
            }
            if (cell + 2 < bars.Count) {
                SelectCell(_row, cell + 1);
                return true;
            }
            int down = _row + 1;
            if (down < _pars.Count && _pars[down].Table && RichDocument.IsSeparator(_pars[down])) {
                down++;                     // the dash row has no cells
            }
            if (down < _pars.Count && _pars[down].Table) {
                SelectCell(down, 0);
            } else {
                _doc.Begin(_row, _col, "");
                _doc.AddRow(down, bars);
                SelectCell(down, 0);
                Changed();
            }
            return true;
        }

        /// <summary>Selects the text of a table cell so that typing replaces it; an empty cell gets the caret behind its filling blank.</summary>
        void SelectCell(int row, int cell) {
            RichPar p = _pars[row];
            List<int> bars = RichDocument.Bars(p);
            if (cell < 0 || cell + 1 >= bars.Count) {
                Go(row, bars.Count > 0 ? bars[0] + 1 : 0, false, false);
                return;
            }
            int from = bars[cell] + 1, to = bars[cell + 1];
            while (from < to && p.Text[from] == ' ') {
                from++;
            }
            while (to > from && p.Text[to - 1] == ' ') {
                to--;
            }
            if (from == to) {
                Go(row, Math.Min(bars[cell] + 2, bars[cell + 1]), false, false);
                return;
            }
            Go(row, from, false, false);
            Go(row, to, true, false);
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
                RichPar p = _pars[r];
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                if (r > r0) {
                    sb.Append('\n');
                }
                sb.Append(p.Text.ToString(from, to - from).Replace(RichDocument.NoteChar.ToString(), ""));
            }
            return sb.ToString();
        }

        /// <summary>Copies the selection (text to the clipboard, the attributes kept for a paste in a RichMemo).</summary>
        void Copy() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                return;
            }
            _clipDoc = _doc;
            _clipPars = new List<RichPar>();
            for (int r = r0; r <= r1; r++) {
                RichPar p = _pars[r], q = p.Clone();       // with every attribute of the paragraph
                int from = r == r0 ? c0 : 0, to = r == r1 ? c1 : p.Text.Length;
                q.Text = new StringBuilder(p.Text.ToString(from, to - from));
                q.Style = p.Style.GetRange(from, to - from);
                q.Color = p.Color.GetRange(from, to - from);
                q.Anchor = null;                // an anchor stays where it is
                if (from > 0 || to < p.Text.Length) {
                    q.Art = null;
                }
                _clipPars.Add(q);
            }
            _clipText = SelectedText();
            TextClipboard.Set(_clipText);
        }

        /// <summary>Takes the selection out as one undo step; false when nothing is selected.</summary>
        bool Remove() {
            int r0, c0, r1, c1;
            if (!Selection(out r0, out c0, out r1, out c1)) {
                _ar = -1;
                return false;
            }
            _doc.Begin(_row, _col, "");
            DeleteSelection();
            Changed();
            return true;
        }

        /// <summary>The caret's list item becomes a plain paragraph.</summary>
        void LeaveList() {
            _doc.Begin(_row, _col, "");
            _doc.LeaveList(_row);
            Changed();
        }

        /// <summary>Pastes: with the attributes when the clipboard still holds what this control copied, else plain text.</summary>
        void Paste(string text) {
            text = text.Replace("\r", "");
            if (_clipPars != null && text == _clipText) {
                _doc.Break();
                _doc.Begin(_row, _col, "");
                DeleteSelection();
                _doc.Paste(ref _row, ref _col, _clipPars, _clipDoc);
                Changed();
                return;
            }
            _doc.Break();                       // a paste is a step of its own, also of a single character
            InsertText(text);
            _doc.Break();
        }

        // ---- layout ----

        /// <summary>Wraps the document to the control's width.</summary>
        void Rewrap() {
            _layout.Wrap(FrameWidth);
            // page numbers are known after wrapping; a number that grows may move lines, so wrap once more
            if (Has(RichFeatures.References) && _layout.PageCount > 1 && RefreshReferences(_layout.PageOf)) {
                _layout.Wrap(FrameWidth);
            }
        }

        /// <summary>The visual line the caret is on.</summary>
        int CaretLine() {
            Rewrap();
            for (int i = 0; i < _lines.Count; i++) {
                RichLine l = _lines[i];
                if (l.Par == _row && _col >= l.At && (_col < l.At + l.Length || i + 1 >= _lines.Count || _lines[i + 1].Par != _row)) {
                    return i;
                }
            }
            return 0;
        }

        /// <summary>Puts the caret on visual line k at the screen column x from the text's start.</summary>
        void MoveToLine(int k, int x) {
            Rewrap();
            k = Math.Max(0, Math.Min(_lines.Count - 1, k));
            _row = _lines[k].Par;
            _col = CharPairs.Snap(_pars[_row].Text, _layout.ColumnAt(k, x - _lines[k].Shift));
        }

        /// <summary>Scrolls a paragraph to the top of the view, as far as the text goes.</summary>
        void ShowParagraph(int par) {
            Rewrap();
            for (int k = 0; k < _lines.Count; k++) {
                if (_lines[k].Par == par) {
                    _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), k));
                    break;
                }
            }
        }

        /// <summary>The first line from which everything up to line k still fits the control; withTail false leaves out
        /// the sheet below line k (the caret's line needs only its text to show).</summary>
        int FirstTopFor(int k, bool withTail = true) {
            int height = withTail ? _lines[k].Rows : _lines[k].Top + _lines[k].Height;
            while (k > 0 && height + _lines[k - 1].Rows <= Rows) {
                k--;
                height += _lines[k].Rows;
            }
            return k;
        }

        /// <summary>The visual line at screen row y of the text.</summary>
        int LineAtRow(int y) {
            int k = _top, bottom = 0;
            while (k + 1 < _lines.Count && y >= bottom + _lines[k].Rows) {
                bottom += _lines[k].Rows;
                k++;
            }
            return y < 0 ? Math.Max(0, k - 1) : k;
        }

        /// <summary>The visual line under a cell of the text: a floating image or a stretch beside one, else the line of the row.</summary>
        int LineAtCell(int x, int y) {
            int from = Math.Max(0, Math.Min(_top, _lines.Count - 1)), row = 0;
            while (from > 0 && _lines[from - 1].Shared) {
                from--;
            }
            for (int k = from - 1; k >= 0 && row > -200; k--) {
                row -= _lines[k].Rows;
                RichLine l = _lines[k];
                if (l.Span > 0 && x >= l.Shift && x < l.Shift + l.Span && y >= row + l.Top && y < row + l.Top + l.Height) {
                    return k;
                }
            }
            row = 0;
            for (int k = from; k < _lines.Count && row <= y; k++) {
                RichLine l = _lines[k];
                if (l.Span > 0 && x >= l.Shift && x < l.Shift + l.Span && y >= row + l.Top && y < row + l.Top + l.Height) {
                    return k;
                }
                row += l.Rows;
            }
            return LineAtRow(y);
        }

        /// <summary>Keeps the caret on the screen after it moved; the wheel and the scroll bar may look elsewhere.</summary>
        void Follow() {
            if (_top >= _lines.Count || _lines[_top].Rows <= Rows) {
                _over = 0;
            }
            if (SelectedFrame >= 0) {               // the view stays with the frame, not the caret
                _top = Math.Max(0, Math.Min(_top, FirstTopFor(_lines.Count - 1)));
                return;
            }
            if (_row == _followRow && _col == _followCol && _lines.Count == _followLines && Rows == _followHeight) {
                _top = Math.Max(0, Math.Min(_top, FirstTopFor(_lines.Count - 1)));
                return;
            }
            _followRow = _row;
            _followCol = _col;
            _followLines = _lines.Count;
            _followHeight = Rows;
            int k = CaretLine();
            _top = Math.Max(Math.Min(_top, k), FirstTopFor(k, _lines[k].Notes != null));    // footnotes below it come into view
            _top = Math.Max(0, Math.Min(_top, FirstTopFor(_lines.Count - 1)));
            // a line taller than the view (below a frame): down to the caret's row
            _over = _top == k ? Math.Max(0, _lines[k].Top + _lines[k].Height - Rows) : 0;
            if (MaxScrollX > 0) {
                RichLine l = _lines[k];
                int x = PageLeft + l.Shift + l.Indent + l.X[_col - l.At];      // the caret's column on the page
                if (x < _scrollX + 1) {
                    _scrollX = x < ViewColumns ? 0 : x - PageLeft;
                } else if (x >= _scrollX + ViewColumns) {
                    _scrollX = x - ViewColumns + 1;
                }
            }
            _scrollX = Math.Max(0, Math.Min(_scrollX, MaxScrollX));
        }

        // ---- ruler ----

        const string TabMarks = "└┴┘┼";
        const int DragNone = 0, DragFirst = 1, DragLeft = 2, DragRight = 3, DragTab = 4, DragBoth = 5;

        bool _showRuler = true;
        int _drag, _dragColumn;
        RichTabKind _tabKind, _dragKind;

        /// <summary>Whether the ruler is in view (needs the Ruler feature).</summary>
        public bool ShowRuler {
            get { return _showRuler; }
            set { _showRuler = value; }
        }

        /// <summary>The kind of the tab stop that a click on the ruler sets; the button left of the ruler changes it.</summary>
        public RichTabKind RulerTabKind {
            get { return _tabKind; }
            set { _tabKind = value; }
        }

        /// <summary>True when the ruler takes a row.</summary>
        bool RulerOn {
            get { return _showRuler && Has(RichFeatures.Ruler); }
        }

        /// <summary>The columns of the text the ruler stands for: the width without the margins and the seals.</summary>
        int RulerWidth {
            get { return Math.Max(1, FrameWidth - 2); }
        }

        /// <summary>Draws the ruler: column numbers, the tab stops and the indents of the caret's paragraph; the button at
        /// the left shows the kind a click sets.</summary>
        void DrawRuler(Screen s) {
            Theme t = App.Theme;
            int y = TextY - 1, w = RulerWidth, columns = PageColumns == 0 ? w : PageColumns;
            s.Fill(new Rect(Bounds.X, y, Math.Max(0, Width), 1), ' ', t.Menu);
            Rect clip = s.Clip;
            int low = Math.Max(clip.X, Bounds.X + 1), high = Math.Min(clip.X + clip.W, Bounds.X + Width - 1);
            s.Clip = new Rect(low, clip.Y, Math.Max(0, high - low), clip.H);
            for (int c = 0; c < columns; c++) {
                if (c % 10 == 0 && c > 0 && c + 1 < columns) {
                    s.Text(PageX + c - 1, y, c.ToString(), t.Menu);
                    c += c.ToString().Length - 1;
                } else {
                    s.Put(PageX + c, y, s.Ascii ? '.' : '·', t.Menu);
                }
            }
            int x0 = FrameX + 1;                        // the screen column of the text's column 0
            int left, right, first;
            _doc.IndentOf(_row, out left, out right, out first);
            List<RichTab> tabs = _doc.TabsOf(_row);
            for (int i = 0; i < tabs.Count; i++) {
                if (tabs[i].Column < w) {
                    s.Put(x0 + tabs[i].Column, y, s.Ascii ? "LCRD"[(int)tabs[i].Kind] : TabMarks[(int)tabs[i].Kind], t.Menu);
                }
            }
            if (Has(RichFeatures.Indent) || PageColumns > 0) {
                if (first == 0) {
                    s.Put(x0 + Math.Min(left, w - 1), y, s.Ascii ? 'X' : '◆', t.Menu);
                } else {
                    s.Put(x0 + Math.Min(left, w - 1), y, s.Ascii ? '^' : '▲', t.Menu);
                    s.Put(x0 + Math.Min(left + first, w - 1), y, s.Ascii ? 'v' : '▼', t.Menu);
                }
                s.Put(x0 + Math.Max(0, w - 1 - right), y, s.Ascii ? '<' : '◄', t.Menu);
            }
            s.Clip = clip;
            s.Put(Bounds.X, y, s.Ascii ? "LCRD"[(int)_tabKind] : TabMarks[(int)_tabKind], t.Status);
        }

        /// <summary>A press on the ruler: the button changes the kind, a mark is taken to be dragged, an empty column gets
        /// a tab stop. Ctrl takes the first line's mark out of the joined one.</summary>
        void RulerPress(int column, bool ctrl) {
            if (column < 0) {
                _tabKind = (RichTabKind)(((int)_tabKind + 1) % 4);
                return;
            }
            int left, right, first;
            _doc.IndentOf(_row, out left, out right, out first);
            _drag = DragNone;
            if (Has(RichFeatures.Indent)) {
                if (first != 0 && column == left + first) {
                    _drag = DragFirst;
                } else if (column == left) {
                    _drag = first != 0 ? DragLeft : ctrl ? DragFirst : DragBoth;
                } else if (column == RulerWidth - 1 - right) {
                    _drag = DragRight;
                }
            }
            List<RichTab> tabs = _doc.TabsOf(_row);
            for (int i = 0; _drag == DragNone && i < tabs.Count; i++) {
                if (tabs[i].Column == column) {
                    _drag = DragTab;
                    _dragKind = tabs[i].Kind;
                }
            }
            if (_drag == DragNone && Has(RichFeatures.TabStops) && column > 0 && column < RulerWidth) {
                tabs.Add(new RichTab(column, _tabKind));
                SetTabs(tabs);
                _drag = DragTab;
                _dragKind = _tabKind;
            }
            _dragColumn = column;
            _doc.Break();
        }

        /// <summary>Moves the mark that is dragged to a column of the ruler; a tab stop that is dragged off the ruler's row goes.</summary>
        void RulerDrag(int column, bool off) {
            column = Math.Max(0, Math.Min(RulerWidth - 1, column));
            int left, right, first;
            _doc.IndentOf(_row, out left, out right, out first);
            if (_drag == DragTab) {
                List<RichTab> tabs = _doc.TabsOf(_row);
                for (int i = tabs.Count - 1; i >= 0; i--) {
                    if (tabs[i].Column == _dragColumn) {
                        tabs.RemoveAt(i);
                    }
                }
                _dragColumn = off || column < 1 ? -1 : column;
                if (_dragColumn > 0) {
                    tabs.Add(new RichTab(_dragColumn, _dragKind));
                }
                SetTabs(tabs);
            } else if (!off && column != _dragColumn) {
                if (_drag == DragFirst) {
                    SetIndent(left, right, column - left);
                } else if (_drag == DragLeft) {
                    SetIndent(column, right, left + first - column);    // the first line stays where it is
                } else if (_drag == DragBoth) {
                    SetIndent(column, right, first);
                } else if (_drag == DragRight) {
                    SetIndent(left, RulerWidth - 1 - column, first);
                }
                _dragColumn = column;
            }
        }

        // ---- drawing ----

        /// <summary>True for a paragraph whose words are checked: running text, not code, images or breaks.</summary>
        static bool Prose(RichPar p) {
            return p.ImagePath == null && !RichDocument.IsBreak(p) && p.Kind != (int)RichKind.Code && !RichDocument.IsDirectory(p);
        }

        /// <summary>The misspelled words of a line, for the layout to draw on the theme's spelling background.</summary>
        List<SearchHit> Misspelled(RichLine l) {
            RichPar p = _pars[l.Par];
            if (!Prose(p)) {
                return null;
            }
            List<SearchHit> words = null;
            string text = p.Text.ToString();
            int next = 0, at, length;
            while (SpellWords.Next(text, ref next, out at, out length) && at < l.At + l.Length) {
                // a word the caret stands behind is still being typed; inline code is no prose
                if (at + length <= l.At || l.Par == _row && _col == at + length || (p.Style[at] & BgMask) >> BgShift == RichDocument.CodeBg || !Spelling.IsMisspelled(text.Substring(at, length))) {
                    continue;
                }
                if (words == null) {
                    words = new List<SearchHit>();
                }
                words.Add(new SearchHit { Line = l.Par, Column = at, EndLine = l.Par, EndColumn = at + length });
            }
            return words;
        }

        /// <summary>Draws the text with its attributes, the selection and the caret.</summary>
        public override void Draw(Screen s) {
            if (_chain != null) {
                DrawChain(s);
                return;
            }
            if (Zoomed) {
                DrawZoomed(s);
                return;
            }
            if (_pageView) {
                DrawPageView(s);
                return;
            }
            Theme t = App.Theme;
            Rewrap();
            Follow();
            byte field = t.Input;
            s.Fill(new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), Math.Max(0, Height)), ' ', field);
            if (Bar != RichBar.None) {
                DrawBar(s);
            }
            if (RulerOn) {
                DrawRuler(s);
            }
            int r0, c0, r1, c1;
            bool sel = Selection(out r0, out c0, out r1, out c1);
            Rect clip = s.Clip;
            int left = Math.Max(clip.X, Bounds.X), top = Math.Max(clip.Y, TextY);
            s.Clip = new Rect(left, top, Math.Max(0, Math.Min(clip.X + clip.W, Bounds.X + Width - 1) - left), Math.Max(0, Math.Min(clip.Y + clip.H, TextY + Rows) - top));
            // lines beside each other share their rows: drawing starts with the first of them, the sheets before the text
            int from = Math.Max(0, Math.Min(_top, _lines.Count - 1)), y = -_over;
            while (from > 0 && _lines[from - 1].Shared) {
                from--;
            }
            if (PageSetup != null) {
                for (int k = from; k < _lines.Count && y < Rows; k++) {
                    _layout.DrawSheet(s, t, _lines[k], new Rect(Bounds.X, TextY, Width, Rows), PageX, TextY + y);
                    y += _lines[k].Rows;
                }
            }
            y = -_over;
            _layout.CaretPar = Focused ? _row : -1;
            _layout.CaretAt = _col;
            for (int k = from; k < _lines.Count && y < Rows; k++) {
                RichLine l = _lines[k];
                Seal seal = l.At == 0 && LineSeal != null ? LineSeal(l.Par) : new Seal();
                _layout.Misspelled = Spelling != null && !(sel && l.Par >= r0 && l.Par <= r1) ? Misspelled(l) : null;
                _layout.DrawLine(s, t, l, FrameX, FrameWidth == Width - SealRoom ? Width : FrameWidth, TextY + y + l.Top, SealX, seal, sel, r0, c0, r1, c1, _marks);
                _layout.Misspelled = null;
                if (WikiLinks && !(sel && l.Par >= r0 && l.Par <= r1)) {
                    MarkWiki(s, t, l, TextY + y + l.Top + l.Height - 1);
                }
                y += l.Rows;
            }
            y = -_over;                         // images that start above the view reach into it
            for (int k = from - 1; k >= 0 && y > -200; k--) {
                RichLine l = _lines[k];
                y -= l.Rows;
                if (_pars[l.Par].ImagePath != null && _pars[l.Par].ImageFloat != RichFloat.None && y + l.Top + l.Height > 0) {
                    _layout.DrawLine(s, t, l, FrameX, FrameWidth == Width - SealRoom ? Width : FrameWidth, TextY + y + l.Top, SealX, new Seal(), sel, r0, c0, r1, c1, _marks);
                }
            }
            if (PageSetup != null) {
                _layout.DrawFrames(s, t, PageX, TextOrigin(), SelectedFrame);
            }
            if (_frameState == RichFrameState.Editing) {
                PlaceEditor();
                _editor.DrawState(s);
            }
            s.Clip = clip;
            if (Focused && SelectedFrame < 0) {
                int k = CaretLine();
                RichLine l = _lines[k];
                int row = l.Top + l.Height - 1 - _over;
                for (int i = from; i < k; i++) {
                    row += _lines[i].Rows;
                }
                for (int i = k; i < from; i++) {
                    row -= _lines[i].Rows;
                }
                s.CursorX = Math.Max(Bounds.X, Math.Min(Bounds.X + Width - 2, FrameX + 1 + l.Shift + l.Indent + l.X[_col - l.At]));
                s.CursorY = TextY + Math.Min(row, Rows - 1);
                s.CursorBlock = false;
            }
            if (FirstTopFor(_lines.Count - 1) > 0 && Width > 2) {
                ScrollLane.DrawV(s, t, Bounds.X + Width - 1, TextY, Rows, (t.List >> 4) & 15, _lines.Count, _top, _lines.Count - FirstTopFor(_lines.Count - 1));
            }
            if (MaxScrollX > 0 && Width > 2) {
                ScrollLane.DrawH(s, t, Bounds.X, LaneY, Width - 1, (t.List >> 4) & 15, PageColumns, Math.Min(_scrollX, MaxScrollX), ViewColumns);
            }
            if (_offers != null && Focused) {
                DrawOffers(s, t);
            }
        }

        // ---- keys ----

        /// <summary>True for a character between words.</summary>
        static bool IsBlank(char c) {
            return c == ' ' || c == '\n' || c == '\t';
        }

        /// <summary>The start of the previous word before column c of a paragraph.</summary>
        static int WordLeft(RichPar p, int c) {
            while (c > 0 && IsBlank(p.Text[c - 1])) {
                c--;
            }
            while (c > 0 && !IsBlank(p.Text[c - 1])) {
                c--;
            }
            return c;
        }

        /// <summary>The start of the next word after column c of a paragraph.</summary>
        static int WordRight(RichPar p, int c) {
            int n = p.Text.Length;
            while (c < n && !IsBlank(p.Text[c])) {
                c++;
            }
            while (c < n && IsBlank(p.Text[c])) {
                c++;
            }
            return c;
        }

        /// <summary>Moves the caret; with Shift the selection grows from where it was.</summary>
        void Go(int row, int col, bool shift, bool keepWant) {
            _doc.Break();
            if (shift) {
                if (_ar < 0) {
                    _ar = _row;
                    _ac = _col;
                }
            } else {
                _ar = -1;
            }
            _row = row;
            _col = row >= 0 && row < _pars.Count ? CharPairs.Snap(_pars[row].Text, col) : col;
            if (!keepWant) {
                _wantX = -1;
            }
            TakePending();
        }

        /// <summary>Typing and editing keys, the style and alignment keys, copy, cut and paste; Tab moves list items, else it and Esc go to the dialog.</summary>
        public override bool OnKey(KeyEvent e) {
            if (Zoomed) {
                return ZoomKey(e);
            }
            if (_pageView) {
                return PageViewKey(e);
            }
            if (_offers != null && OfferKey(e)) {
                return true;
            }
            if (FrameKey(e)) {
                return true;
            }
            if (_frameState == RichFrameState.Editing) {
                return false;                       // the window's keys, not the text's
            }
            if (WikiLinks && e.Code == KeyCode.Enter && e.Ctrl && LinkClicked != null) {
                string target = WikiTargetAtCaret();
                if (target != null) {
                    LinkClicked(target);
                    return true;
                }
            }
            if (e.Code == KeyCode.Enter && !e.Ctrl && !e.Alt && !e.Shift && _ar < 0 && FormulaClicked != null && FormulaOf(_row) != null) {
                FormulaClicked(_row);
                return true;
            }
            if (_chain != null && ChainKey(e)) {
                _offers = null;
                return true;
            }
            bool typing = (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) || (_offers != null && e.Code == KeyCode.Backspace);
            bool used = EditKey(e);
            if (typing && used) {
                Offer();
            } else {
                _offers = null;
            }
            return used;
        }

        /// <summary>The keys of the text itself.</summary>
        bool EditKey(KeyEvent e) {
            if (e.Code == KeyCode.F3 && !e.Ctrl && !e.Alt) {
                FindNext(e.Shift);
                return true;
            }
            Rewrap();
            RichPar p = _pars[_row];
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt) {
                char c = char.ToUpperInvariant(e.Ch);
                if (c == 'C') {
                    Copy();
                    return true;
                }
                if (c == 'A') {
                    SelectAll();
                    return true;
                }
                if (c == 'F') {
                    AskFind();
                    return true;
                }
                switch (c) {
                    case 'X':
                        Copy();
                        Remove();
                        return true;
                    case 'Z':
                        Undo();
                        return true;
                    case 'Y':
                        Redo();
                        return true;
                    case 'V':
                        Paste(TextClipboard.Get());
                        return true;
                    case 'E':                   // Ctrl+R stays free: it is Replace in the programs
                        if (!Has(RichFeatures.Layout)) {
                            break;
                        }
                        SetAlign(RichAlign.Center);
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
                        if (Has(RichFeatures.Layout) && !e.Shift) {
                            SetAlign(RichAlign.Left);
                        } else {
                            ToggleBullet();
                        }
                        return true;
                    case 'K':
                        if (Has(RichFeatures.Link)) {
                            AskLink();
                        } else {
                            AskColor();
                        }
                        return true;
                }
                return false;
            }
            if (e.Alt && !e.Ctrl && e.Code == KeyCode.Char) {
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
            if (e.Code == KeyCode.Tab && !e.Ctrl && !e.Alt && _pars[_row].Table) {
                return NextCell(e.Shift);
            }
            if (e.Code == KeyCode.Tab && e.Shift && _pars[_row].Table) {
                return NextCell(true);
            }
            if (e.Code == KeyCode.Tab && !e.Ctrl && !e.Alt && (p.Bullet || p.Number) && (e.Shift || _col == 0 || !Has(RichFeatures.TabStops))) {
                int from, to;
                Paragraphs(out from, out to);
                _doc.Begin(_row, _col, "");
                for (int i = from; i <= to; i++) {
                    if (_pars[i].Bullet || _pars[i].Number) {
                        _doc.Indent(i, e.Shift ? -1 : 1);           // Tab moves list items in, Shift+Tab out
                    }
                }
                _doc.End(_row, _col);
                Changed();
                return true;
            }
            if (e.Code == KeyCode.Tab && !e.Ctrl && !e.Alt && !e.Shift && Has(RichFeatures.TabStops) && p.ImagePath == null) {
                InsertText("\t");
                ReportTyped('\t', _row, _col - 1);
                return true;
            }
            if (e.Alt) {
                return false;
            }
            if (e.Ctrl && (e.Code == KeyCode.Backspace || e.Code == KeyCode.Del)) {
                if (!HasSelection) {                                // the word before or after the caret goes
                    int to = e.Code == KeyCode.Backspace ? WordLeft(p, _col) : WordRight(p, _col);
                    if (to != _col) {
                        Go(_row, to, true, false);
                    }
                }
                if (Remove()) {
                    return true;
                }
            }
            if (e.Ctrl && (e.Code == KeyCode.Up || e.Code == KeyCode.Down)) {
                if (e.Code == KeyCode.Up) {                         // paragraph by paragraph
                    Go(_col > 0 || _row == 0 ? _row : _row - 1, 0, e.Shift, false);
                } else if (_row + 1 < _pars.Count) {
                    Go(_row + 1, 0, e.Shift, false);
                } else {
                    Go(_row, p.Text.Length, e.Shift, false);
                }
                return true;
            }
            switch (e.Code) {
                case KeyCode.Char:
                    InsertText(e.Ch.ToString());
                    ReportTyped(e.Ch, _row, _col - 1);
                    return true;
                case KeyCode.Paste:
                    Paste(e.Text);
                    return true;
                case KeyCode.Enter:
                    if (Has(RichFeatures.Breaks) && e.Ctrl) {
                        InsertPageBreak();
                        return true;
                    }
                    if (Has(RichFeatures.Breaks) && e.Shift) {
                        InsertLineBreak();
                        ReportTyped('\n', _row, _col - 1);
                        return true;
                    }
                    if ((p.Bullet || p.Number) && p.Text.Length == 0) {       // Enter on an empty item ends the list
                        LeaveList();
                        return true;
                    }
                    if ((p.Kind == (int)RichKind.Quote || p.Kind == (int)RichKind.Code) && p.Text.Length == 0) {
                        SetKind(RichKind.Text);                 // Enter on an empty line ends the block
                        return true;
                    }
                    if (p.Table) {                              // Enter in a table row goes to the same cell of the next row
                        NextCell(false);
                        return true;
                    }
                    InsertText("\n");
                    ReportTyped('\n', _row - 1, _row > 0 ? _pars[_row - 1].Text.Length : -1);
                    return true;
                case KeyCode.Backspace:
                    _wantX = -1;                        // any key but Up and Down forgets the column
                    if (Remove()) {
                        return true;
                    }
                    if (_col == 0 && (p.Bullet || p.Number)) {
                        LeaveList();                            // at the start of an item it leaves the list first
                    } else if (_col > 0) {
                        _doc.Begin(_row, _col, "back");
                        int from = CharPairs.Step(p.Text, _col, -1), first, end;
                        if (ReferenceRun(_row, from, out first, out end)) {
                            from = first;                   // a reference goes as a whole
                            _col = end;
                        }
                        while (_col > from) {
                            _doc.Remove(_row, --_col);
                        }
                        _doc.End(_row, _col);
                        Changed();
                    } else if (_row > 0) {
                        _doc.Begin(_row, _col, "");
                        _row--;
                        _col = _pars[_row].Text.Length;
                        _doc.Join(_row);
                        Changed();
                    }
                    return true;
                case KeyCode.Del:
                    _wantX = -1;                        // any key but Up and Down forgets the column
                    if (Remove()) {
                        return true;
                    }
                    if (_col < p.Text.Length) {
                        _doc.Begin(_row, _col, "del");
                        int first, end = CharPairs.Step(p.Text, _col, 1), last;
                        if (ReferenceRun(_row, _col, out first, out last)) {
                            _col = first;
                            end = last;
                        }
                        for (int i = end - _col; i > 0; i--) {
                            _doc.Remove(_row, _col);
                        }
                        _doc.End(_row, _col);
                        Changed();
                    } else if (_row + 1 < _pars.Count) {
                        _doc.Begin(_row, _col, "");
                        _doc.Join(_row);
                        Changed();
                    }
                    return true;
                case KeyCode.Left:
                    _wantX = -1;                        // also at the text's end, where the caret stays
                    int r0, c0, r1, c1;
                    if (!e.Ctrl && !e.Shift && Selection(out r0, out c0, out r1, out c1)) {
                        Go(r0, c0, false, false);       // a selection closes up at its start, as in Windows text boxes
                    } else if (e.Ctrl) {
                        Go(_row, WordLeft(p, _col), e.Shift, false);
                    } else if (_col > 0) {
                        Go(_row, CharPairs.Step(p.Text, _col, -1), e.Shift, false);
                    } else if (_row > 0) {
                        Go(_row - 1, _pars[_row - 1].Text.Length, e.Shift, false);
                    }
                    return true;
                case KeyCode.Right:
                    _wantX = -1;                        // also at the text's end, where the caret stays
                    if (!e.Ctrl && !e.Shift && Selection(out r0, out c0, out r1, out c1)) {
                        Go(r1, c1, false, false);       // Right closes it up at its end
                    } else if (e.Ctrl) {
                        Go(_row, WordRight(p, _col), e.Shift, false);
                    } else if (_col < p.Text.Length) {
                        Go(_row, CharPairs.Step(p.Text, _col, 1), e.Shift, false);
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
                    RichLine l = _lines[k];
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
                    if (e.Code == KeyCode.Up || e.Code == KeyCode.PgUp) {
                        while (k > 0 && _lines[k - 1].Target >= 0 && _lines[k - 1].Par == _row) {
                            k--;                    // the lines of a table of contents are one paragraph
                        }
                    }
                    if (_wantX < 0) {
                        _wantX = _lines[k].Shift + _lines[k].X[_col - _lines[k].At];
                    }
                    int step = e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : e.Code == KeyCode.PgUp ? -Math.Max(1, Rows - 1) : Math.Max(1, Rows - 1);
                    int target = Math.Max(0, Math.Min(_lines.Count - 1, k + step));
                    int low = k, high = k;                  // the lines on the caret's rows
                    while (low > 0 && _lines[low - 1].Shared) {
                        low--;
                    }
                    while (_lines[high].Shared && high + 1 < _lines.Count) {
                        high++;
                    }
                    if (step < 0 ? low > 0 : high + 1 < _lines.Count) {
                        target = step < 0 ? Math.Min(target, low - 1) : Math.Max(target, high + 1);
                        while (target > 0 && _lines[target - 1].Shared) {
                            target--;
                        }
                        while (_lines[target].Shared && target + 1 < _lines.Count && _wantX >= _lines[target + 1].Shift) {
                            target++;
                        }
                    }
                    int r = _row, c = _col;
                    MoveToLine(target, _wantX);
                    int nr = _row, nc = _col;
                    _row = r;
                    _col = c;
                    Go(nr, nc, e.Shift, true);
                    return true;
                }
            }
            return false;
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            if (!Bounds.Contains(x, y)) {
                return null;
            }
            Menu m = new Menu("Edit");
            if (Spelling != null && x >= FrameX + 1 && y >= TextY) {
                Rewrap();
                int k = LineAtCell(x - FrameX - 1, y - TextY), at, length;
                RichLine l = _lines[k];
                RichPar p = _pars[l.Par];
                int c = _layout.ColumnAt(k, x - FrameX - 1 - l.Shift - l.Indent);
                if (Prose(p) && SpellWords.At(Spelling, p.Text.ToString(), c, out at, out length) && (p.Style[at] & BgMask) >> BgShift != RichDocument.CodeBg) {
                    int par = l.Par, start = at, end = at + length;
                    SpellWords.Offer(m, Spelling, p.Text.ToString(at, length), delegate(string word) {
                        Go(par, start, false, false);
                        Go(par, end, true, false);
                        InsertText(word);
                        _doc.Break();
                    });
                }
            }
            m.Add("~U~ndo", "Ctrl+Z", null, "take the last change back").Do(Undo);
            m.Add("~R~edo", "Ctrl+Y", null, "do the undone change again").Do(Redo);
            m.Separator();
            m.Add("Cu~t~", "Ctrl+X", null, "the selection to the clipboard and away").Do(delegate() { Copy(); Remove(); }).When(delegate() { return HasSelection; });
            m.Add("~C~opy", "Ctrl+C", null, "the selection to the clipboard").Do(Copy).When(delegate() { return HasSelection; });
            m.Add("~P~aste", "Ctrl+V", null, "the clipboard at the cursor").Do(delegate() { Paste(TextClipboard.Get()); });
            m.Separator();
            m.Add("Select ~A~ll", "Ctrl+A", null, "the whole text").Do(SelectAll);
            m.Separator();
            m.Add("~F~ind...", "Ctrl+F", null, "search for text").Do(AskFind);
            m.Separator();
            Menu format = FormatMenu();
            for (int i = 0; i < format.Items.Count; i++) {
                m.Add(format.Items[i]);
            }
            return m;
        }

        /// <summary>True when text is selected.</summary>
        public bool HasSelection {
            get {
                int r0, c0, r1, c1;
                return Selection(out r0, out c0, out r1, out c1);
            }
        }

        /// <summary>Selects the whole text.</summary>
        public void SelectAll() {
            _ar = 0;
            _ac = 0;
            _row = _pars.Count - 1;
            _col = _pars[_row].Text.Length;
            _wantX = -1;
        }

        string _find = "";              // the text asked for last

        /// <summary>Asks for a text and selects its next place.</summary>
        public void AskFind() {
            string x = App.InputBox("Find", "~T~ext", _find);
            if (x == null || x.Length == 0) {
                return;
            }
            _find = x;
            FindNext(false);
        }

        /// <summary>Asks for a text and its replacement and replaces every place, as one step for Undo.</summary>
        public void AskReplace() {
            string x = App.InputBox("Replace", "~T~ext", _find);
            if (x == null || x.Length == 0) {
                return;
            }
            string with = App.InputBox("Replace", "~W~ith", "");
            if (with == null) {
                return;
            }
            _find = x;
            int n = ReplaceAll(new SearchOptions { Find = x, Replace = with });
            App.Message = n == 0 ? "Not found: " + x : "Replaced " + n + (n == 1 ? " place" : " places") + ".";
        }

        /// <summary>Selects the next (or previous) place of the text asked for; without one it asks.</summary>
        public void FindNext(bool back) {
            if (_find.Length == 0) {
                AskFind();
            } else if (!Find(_find, false, back)) {
                App.Message = "Not found: " + _find;
            }
        }

        /// <summary>What a click at a character selects: the caret, with two clicks the word, with three the paragraph.</summary>
        void Pick(int par, int col, int clicks, bool shift) {
            if (clicks >= 3) {
                _ar = par;
                _ac = 0;
                _row = par;
                _col = _pars[par].Text.Length;
            } else if (clicks == 2) {
                RichPar p = _pars[par];
                int a = col, b = col;
                while (a > 0 && !IsBlank(p.Text[a - 1])) {
                    a--;
                }
                while (b < p.Text.Length && !IsBlank(p.Text[b])) {
                    b++;
                }
                _ar = par;
                _ac = a;
                _row = par;
                _col = b;
            } else {
                Go(par, col, shift, false);
            }
        }

        /// <summary>A click puts the caret there, a drag selects, a double click selects a word, a triple click the
        /// paragraph, the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (Zoomed) {
                return ZoomMouse(e);
            }
            if (_pageView) {
                return PageViewMouse(e);
            }
            if (_offers != null && OfferMouse(e)) {
                return true;
            }
            if (MaxScrollX > 0) {
                if (e.Mouse == MouseKind.WheelLeft || e.Mouse == MouseKind.WheelRight) {
                    _scrollX = Math.Max(0, Math.Min(MaxScrollX, _scrollX + (e.Mouse == MouseKind.WheelRight ? 4 : -4)));
                    return true;
                }
                int at = Math.Min(_scrollX, MaxScrollX);
                if (_lane.Mouse(e, this, e.Y == LaneY, e.X - Bounds.X, Width - 1, PageColumns, ViewColumns, ref at)) {
                    _scrollX = at;
                    return true;
                }
            }
            Rewrap();
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                bool down = e.Mouse == MouseKind.WheelDown;
                if (down && _lines[_top].Rows - _over > Rows) {
                    _over = Math.Min(_over + 3, _lines[_top].Rows - Rows);
                    return true;
                }
                if (!down && _over > 0) {
                    _over = Math.Max(0, _over - 3);
                    return true;
                }
                int was = _top;
                _top = Math.Max(0, Math.Min(FirstTopFor(_lines.Count - 1), _top + (down ? 3 : -3)));
                while (_top > 0 && _top < _lines.Count && _lines[_top - 1].Shared) {
                    _top += down ? 1 : -1;              // never between lines that share their rows
                }
                if (_top != was) {
                    _over = down ? 0 : Math.Max(0, _lines[_top].Rows - Rows);
                }
                return true;
            }
            if (_chain != null) {
                return ChainMouse(e);
            }
            if (PageSetup != null && FrameMouse(e)) {
                return true;
            }
            bool press = e.Mouse == MouseKind.Press && e.Button == 0;
            if (press && RulerOn && e.Y == TextY - 1) {
                App.Capture = this;
                RulerPress(e.X == Bounds.X ? -1 : Math.Max(0, e.X - FrameX - 1), e.Ctrl);
                return true;
            }
            if (_drag != DragNone && App.Capture == this && (e.Mouse == MouseKind.Drag || e.Mouse == MouseKind.Release)) {
                RulerDrag(e.X - FrameX - 1, e.Y != TextY - 1);
                if (e.Mouse == MouseKind.Release) {
                    _drag = DragNone;
                    App.Capture = null;
                }
                return true;
            }
            if (press && Bar != RichBar.None && e.Y == BarY) {
                int id = ButtonAt(e.X);
                if (id >= 0) {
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
            int k = LineAtCell(e.X - FrameX - 1, e.Y - TextY + _over);
            RichLine l = _lines[k];
            int x = e.X - FrameX - 1 - l.Shift - l.Indent;
            int col = CharPairs.Snap(_pars[l.Par].Text, _layout.ColumnAt(k, x));
            if (press && l.Target >= 0) {
                App.Capture = null;
                Go(l.Target, 0, false, false);
                ShowParagraph(l.Target);
                return true;
            }
            if (press && _pars[l.Par].Task > 0 && l.At == 0 && e.X - FrameX - 1 == l.Shift + l.Indent - 2 && e.Ctrl) {
                _doc.Begin(_row, _col, "");
                _doc.ToggleTask(l.Par);                         // a click on the box ticks it
                Changed();
                return true;
            }
            if (press && !e.Shift && e.Clicks >= 2 && FormulaClicked != null && FormulaOf(l.Par) != null) {
                App.Capture = null;
                Go(l.Par, 0, false, false);
                FormulaClicked(l.Par);
                return true;
            }
            if (press && !e.Shift && e.Clicks <= 1 && WikiClick(l, x)) {
                return true;
            }
            if (press && e.Ctrl && x >= l.X[0] && x < l.X[l.Length]) {
                string url = col < _pars[l.Par].Style.Count ? _doc.LinkOf(_pars[l.Par].Style[col]) : null;
                string mark = RichDocument.ReferenceTarget(url);
                if (mark != null) {
                    GoToAnchor(mark);
                    return true;                // a cross reference leads to its target
                }
                if (url != null && LinkClicked != null) {
                    if (url.StartsWith("#", StringComparison.Ordinal) && GoToAnchor(url)) {
                        return true;            // a link to a heading of the same text
                    }
                    if (LinkClicked != null) {
                        LinkClicked(url);
                    }
                    return true;
                }
            }
            if (press) {
                App.Capture = this;
                Pick(l.Par, col, e.Clicks, e.Shift);
                return true;
            }
            Go(l.Par, col, true, false);
            return true;
        }
    }
}
