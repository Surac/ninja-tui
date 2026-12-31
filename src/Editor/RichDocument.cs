// A rich text apart from the screen: paragraphs of characters with bold, italic, underline, strike, colour,
// background, link and code, and the paragraph's kind (heading, quote, rule, code, list item, task, table row) with
// size, alignment and pixels of the big font. It reads and writes Markdown, edits by paragraph and character position
// and takes changes back: a step keeps the list of paragraphs and copies only those it changes. RichMemo shows and
// edits it on the screen.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>What kind of line a paragraph is (needs RichFeatures.Blocks).</summary>
    public enum RichKind {
        /// <summary>Running text (also list items and table rows).</summary>
        Text,
        /// <summary>A heading of level 1.</summary>
        Heading1,
        /// <summary>A heading of level 2.</summary>
        Heading2,
        /// <summary>A heading of level 3.</summary>
        Heading3,
        /// <summary>A heading of level 4.</summary>
        Heading4,
        /// <summary>A heading of level 5.</summary>
        Heading5,
        /// <summary>A heading of level 6.</summary>
        Heading6,
        /// <summary>A quoted line.</summary>
        Quote,
        /// <summary>A horizontal rule (a paragraph without text).</summary>
        Rule,
        /// <summary>A line of a code block.</summary>
        Code,
        /// <summary>A page break (a paragraph without text; needs RichFeatures.Breaks).</summary>
        Page,
        /// <summary>A table of contents (a paragraph without text; needs RichFeatures.Contents).</summary>
        Contents,
        /// <summary>An index of the marked terms (a paragraph without text; needs RichFeatures.Index).</summary>
        Index
    }

    /// <summary>The scheme of the numbers before headings.</summary>
    public enum RichHeadingScheme {
        /// <summary>No numbers.</summary>
        None,
        /// <summary>1, 1.1, 1.1.1.</summary>
        Decimal,
        /// <summary>I., A., 1., a), i) by level.</summary>
        Outline,
        /// <summary>A chapter word and a number at level 1 ("Chapter 1"), below it 1.1, 1.1.1.</summary>
        Chapter
    }

    /// <summary>How text stands at a tab stop.</summary>
    public enum RichTabKind {
        /// <summary>It starts at the stop.</summary>
        Left,
        /// <summary>Its middle is at the stop.</summary>
        Center,
        /// <summary>It ends at the stop.</summary>
        Right,
        /// <summary>Its decimal point or comma is at the stop.</summary>
        Decimal
    }

    /// <summary>Where an image stands: a block on rows of its own, or floating with the following text flowing around it.</summary>
    public enum RichFloat {
        /// <summary>On rows of its own.</summary>
        None,
        /// <summary>At the left edge.</summary>
        Left,
        /// <summary>At the right edge.</summary>
        Right,
        /// <summary>From a column of the text on.</summary>
        Column
    }

    /// <summary>A tab stop of a paragraph: the column, counted from the text's left margin, and its kind.</summary>
    public struct RichTab {
        /// <summary>The column.</summary>
        public int Column;
        /// <summary>The kind.</summary>
        public RichTabKind Kind;

        /// <summary>A stop at a column.</summary>
        public RichTab(int column, RichTabKind kind) {
            Column = column;
            Kind = kind;
        }
    }

    /// <summary>One paragraph of a RichDocument: its characters with their attributes and what kind of line it is.</summary>
    internal sealed class RichPar {
        public StringBuilder Text = new StringBuilder();
        public List<int> Style = new List<int>();       // per character: Bold, Italic, Underline bits
        public List<int> Color = new List<int>();       // per character: 0xRRGGBB or -1
        public bool Bullet;
        public bool Number;
        public bool Table;
        public int Task;                                // a bullet item with a box: 1 open, 2 done
        public int Depth;                               // nesting of a list item (two blanks per level in Markdown)
        public int Kind;                                // 0 text, 1..6 heading level, 7 quote, 8 rule, 9 code line, 10 page break, 11 contents (Depth: levels)
        public int Left, Right, First;                  // indents in columns; First is the first line's, relative to Left
        public RichTab[] Tabs;                          // by column (null: none); replaced, never changed in place
        public char ListStyle;                          // of a numbered item: a, A, i or I (0: digits)
        public int ListStart;                           // the item's number (0: the next one)
        public bool Continue;                           // the item counts on from the list before
        public bool Unnumbered;                         // a heading without a number
        public string StyleName;                        // the program's style of the paragraph (null: none)
        public int LineSpace;                           // empty rows after every line
        public string Anchor;                           // the mark references point at (null: none)
        public string Caption;                          // the caption category (null: no caption)
        public int FirstNote;                           // derived by Renumber: the number of its first footnote
        public int Count;                               // derived by Renumber: the number of a numbered item
        public string Label;                            // derived by Renumber: what stands before the text (null: nothing)
        public int LabelRoom;                           // derived by Renumber: the widest label of the item's list
        public int Size = 1;                            // screen rows of a line: 1 the terminal's font, 2 and more the big font
        public RichAlign Align;
        public string CodeInfo;                         // of a code line: what stood behind the opening fence (null: nothing)
        public bool HardBreak;                          // the Markdown line ended in a backslash
        public string Art;                              // comments "<!-- art ... -->" below the line, kept as written, not shown
        public bool ArtOnly;                            // an empty line made to hold Art that had nothing above it
        public bool Smooth = true;                      // grey steps in the big font
        public PixelRaster? Pixels;                     // the raster of the big font (null: the program's)
        public string ImagePath, ImageAlt;              // an image block: no text of its own (null: none)
        public string ImageTitle;                       // its title in Markdown, with the blank before it (null: none)
        public int ImageRows;                           // the rows it takes
        public RichFloat ImageFloat;                    // a floating image: the next paragraphs flow around it
        public int ImageWidth, ImageColumn;             // of a floating image: its columns, and where RichFloat.Column starts it
        public int Epoch;                               // the undo step the paragraph was last copied for
        public RichWrapped Wrapped, Wrapped2;           // the visual lines of the last two widths it was laid out in

        /// <summary>A copy with its own text and attributes.</summary>
        public RichPar Clone() {
            RichPar q = (RichPar)MemberwiseClone();
            q.Text = new StringBuilder(Text.ToString());
            q.Style = new List<int>(Style);
            q.Color = new List<int>(Color);
            q.Wrapped = null;
            q.Wrapped2 = null;
            return q;
        }
    }

    /// <summary>A rich text: paragraphs with attributes, read and written as Markdown, edited with undo; no screen.</summary>
    public sealed partial class RichDocument {
        internal const int Bold = 1, Italic = 2, Underline = 4, Strike = 8;
        internal const int Note = 1 << 30;          // a footnote's character; its "link" is ^ and the note's Markdown
        internal const char NoteChar = '\uFFFC';
        internal const int CodeBg = 511;     // the background value that marks inline code
        internal const int BgShift = 4, BgMask = 0x1FF << 4, LinkShift = 16;     // a style value: 4 style bits, the background index + 1, raised, lowered, escaped, the link number
        internal const int Escaped = 1 << 15;       // the Markdown source wrote the character with a backslash
        const int UndoSteps = 1000;

        internal readonly List<RichPar> Pars = new List<RichPar>();
        readonly List<string> _links = new List<string>();     // the addresses; the style of a character holds its number (from 1) above the style bits
        readonly Dictionary<string, string> _titles = new Dictionary<string, string>();     // of links: blank and quoted title, by address
        readonly List<Step> _undo = new List<Step>(), _redo = new List<Step>();
        RichFeatures _features = RichFeatures.Lists;
        RichHeadingScheme _scheme;
        string _chapterWord = "Chapter";
        string _kind = "";
        int _row, _col, _epoch;

        /// <summary>Counts the changes; a view lays out again when it differs.</summary>
        public int Version { get; private set; }

        Func<string, IList<int>> _hyphenator;

        /// <summary>Says where a word may be divided at a line's end: given a word (letters only), the numbers of letters
        /// that may stand before the hyphen (null or empty: nowhere). Null: words are not divided.</summary>
        public Func<string, IList<int>> Hyphenator {
            get { return _hyphenator; }
            set {
                _hyphenator = value;
                for (int i = 0; i < Pars.Count; i++) {
                    Pars[i].Wrapped = null;
                    Pars[i].Wrapped2 = null;
                }
                Version++;
            }
        }
        /// <summary>The Markdown file the text was loaded from or saved to (null: none yet).</summary>
        public string FileName { get; set; }
        /// <summary>The text changed since it was loaded or saved.</summary>
        public bool Modified { get; set; }

        /// <summary>An empty document.</summary>
        public RichDocument() {
            Pars.Add(new RichPar());
        }

        /// <summary>The number of paragraphs.</summary>
        public int ParagraphCount {
            get { return Pars.Count; }
        }

        /// <summary>The features the document knows: what it edits, reads from and writes as Markdown. Switching one off removes it from the content (and from the steps to take back).</summary>
        public RichFeatures Features {
            get { return _features; }
            set {
                _features = value;
                if (!Has(RichFeatures.Frames)) {
                    PageFrames = new RichPageFrame[0];
                    PageKinds = new string[0];
                }
                int keep = StyleMask;
                for (int i = 0; i < Pars.Count; i++) {
                    RichPar q = Pars[i];
                    for (int c = q.Style.Count - 1; c >= 0; c--) {
                        if ((q.Style[c] & Note) != 0 && !Has(RichFeatures.Footnotes)) {
                            q.Text.Remove(c, 1);
                            q.Style.RemoveAt(c);
                            q.Color.RemoveAt(c);
                        }
                    }
                    for (int c = 0; c < q.Style.Count; c++) {
                        int st = q.Style[c];
                        st = (st & keep) | (st & ~((1 << LinkShift) - 1));
                        bool isCode = (st & BgMask) >> BgShift == CodeBg;
                        if (isCode ? !Has(RichFeatures.Blocks) : !Has(RichFeatures.Background)) {
                            st &= ~BgMask;
                        }
                        if (!Has(RichFeatures.Link) && IsLink(st)) {
                            st &= (1 << LinkShift) - 1;
                        }
                        if (!Has(RichFeatures.Index) && (st & IndexBit) != 0) {
                            st &= (1 << LinkShift) - 1;
                        }
                        if (!Has(RichFeatures.Comments) && (st & CommentBit) != 0) {
                            st &= (1 << LinkShift) - 1;
                        }
                        q.Style[c] = st;
                        if (!Has(RichFeatures.Scripts)) {
                            q.Style[c] &= ~(Superscript | Subscript);
                        }
                        if (!Has(RichFeatures.Color)) {
                            q.Color[c] = -1;
                        }
                    }
                    q.Bullet = q.Bullet && Has(RichFeatures.Bullet);
                    q.Number = q.Number && Has(RichFeatures.Number);
                    q.Table = q.Table && Has(RichFeatures.Table);
                    if (q.ImagePath != null && !Keeps(q)) {
                        AppendPlain(q, IsFormula(q) ? "$$" + q.ImageAlt + "$$" : "![" + q.ImageAlt + "](" + q.ImagePath + ")");
                        q.ImagePath = null;
                        q.ImageAlt = null;
                    }
                    if (!Has(RichFeatures.Layout)) {
                        q.Size = 1;
                        q.Align = RichAlign.Left;
                        q.Smooth = true;
                        q.Pixels = null;
                        q.LineSpace = 0;
                    }
                    if (q.Kind > 0 && !Has(q.Kind == (int)RichKind.Page ? RichFeatures.Breaks : q.Kind == (int)RichKind.Contents ? RichFeatures.Contents : q.Kind == (int)RichKind.Index ? RichFeatures.Index : RichFeatures.Blocks)) {
                        q.Kind = 0;
                    }
                    if (!Has(RichFeatures.Indent)) {
                        q.Left = 0;
                        q.Right = 0;
                        q.First = 0;
                    }
                    if (!Has(RichFeatures.Breaks)) {
                        q.Text.Replace('\n', ' ');
                    }
                    if (!Has(RichFeatures.ListStyles)) {
                        q.ListStyle = '\0';
                        q.ListStart = 0;
                        q.Continue = false;
                    }
                    if (!Has(RichFeatures.HeadingNumbers)) {
                        q.Unnumbered = false;
                        _scheme = RichHeadingScheme.None;
                    }
                    if (!Has(RichFeatures.StyleNames)) {
                        q.StyleName = null;
                    }
                    if (!Has(RichFeatures.References)) {
                        q.Anchor = null;
                        q.Caption = null;
                    }
                    if (!Has(RichFeatures.TabStops)) {
                        q.Text.Replace('\t', ' ');
                        q.Tabs = null;
                    }
                }
                Forget();
            }
        }

        /// <summary>The style bits that the features leave.</summary>
        internal int StyleMask {
            get { return ((1 << LinkShift) - 1) & ~((Has(RichFeatures.Bold) ? 0 : Bold) | (Has(RichFeatures.Italic) ? 0 : Italic) | (Has(RichFeatures.Underline) ? 0 : Underline) | (Has(RichFeatures.Strike) ? 0 : Strike)); }
        }

        /// <summary>True when all the bits of f are on.</summary>
        internal bool Has(RichFeatures f) {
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
        internal string LinkOf(int style) {
            int id = (style & ~(IndexBit | CommentBit)) >> LinkShift;
            return (style & Note) == 0 && id > 0 && id <= _links.Count ? _links[id - 1] : null;
        }

        /// <summary>The Markdown of the footnote a style value marks (null: no footnote).</summary>
        internal string NoteOf(int style) {
            int id = (style & ~Note) >> LinkShift;
            return (style & Note) != 0 && id > 0 && id <= _links.Count ? _links[id - 1].Substring(1) : null;
        }

        /// <summary>True when a style value is a link's.</summary>
        internal static bool IsLink(int style) {
            return (style & (Note | IndexBit | CommentBit)) == 0 && style >> LinkShift > 0;
        }

        /// <summary>The style of a footnote's character.</summary>
        int NoteStyle(string text) {
            _notes = true;
            return Note | (LinkId("^" + text) << LinkShift);
        }

        bool _notes;                        // a footnote was made: Renumber counts them
        readonly Dictionary<string, string> _defs = new Dictionary<string, string>(StringComparer.Ordinal);    // label to text, while Markdown is read or written
        int _written;                       // footnotes written so far

        /// <summary>The number of the footnote at character c of a paragraph, as of the last Renumber.</summary>
        internal static int NoteNumber(RichPar q, int c) {
            int n = q.FirstNote;
            for (int i = 0; i < c; i++) {
                if ((q.Style[i] & Note) != 0) {
                    n++;
                }
            }
            return n;
        }

        /// <summary>A footnote's number as it stands in the text: raised digits, plain ones on an ASCII screen.</summary>
        internal static string NoteMark(int n, bool ascii) {
            string digits = n.ToString();
            if (ascii) {
                return digits;
            }
            char[] raised = new char[digits.Length];
            for (int i = 0; i < digits.Length; i++) {
                raised[i] = "\u2070\u00B9\u00B2\u00B3\u2074\u2075\u2076\u2077\u2078\u2079"[digits[i] - '0'];
            }
            return new string(raised);
        }

        /// <summary>The footnotes' texts in the order of their numbers.</summary>
        public List<string> Notes() {
            List<string> l = new List<string>();
            for (int i = 0; i < Pars.Count; i++) {
                for (int c = 0; c < Pars[i].Style.Count; c++) {
                    if ((Pars[i].Style[c] & Note) != 0) {
                        l.Add(NoteOf(Pars[i].Style[c]));
                    }
                }
            }
            return l;
        }

        /// <summary>Puts a footnote before character c of paragraph r.</summary>
        internal void InsertNote(int r, int c, string text) {
            Insert(r, c, NoteChar, NoteStyle(text), -1);
        }

        /// <summary>Gives the footnote at character c of paragraph r another text.</summary>
        internal void SetNote(int r, int c, string text) {
            Own(r).Style[c] = NoteStyle(text);
        }

        /// <summary>The paragraph a footnote is laid out as: its number hanging before its text.</summary>
        internal RichPar NotePar(int style, int number, bool ascii) {
            RichPar q = new RichPar();
            q.Number = true;
            q.Label = NoteMark(number, ascii);
            q.LabelRoom = q.Label.Length;
            Inline(q, NoteOf(style).Replace('\n', ' '), 0, null, -1, ' ', ' ');
            return q;
        }

        /// <summary>The text as Markdown at the control's level: **bold**, *italic*, &lt;u&gt;underline&lt;/u&gt;, [text](address), "- " and "1. " list items and table rows as they are; colours have no Markdown form and are left out.</summary>
        public string ToMarkdown() {
            StringBuilder sb = new StringBuilder();
            Renumber();
            if (_scheme != RichHeadingScheme.None) {
                sb.Append("{numbering=").Append(_scheme.ToString().ToLowerInvariant());
                if (_scheme == RichHeadingScheme.Chapter) {
                    sb.Append(" word=\"").Append(_chapterWord).Append('"');
                }
                sb.Append("}\n");
            }
            string fence = "```";
            _defs.Clear();
            _written = 0;
            for (int i = 0; i < Pars.Count; i++) {
                RichPar q = Pars[i];
                if (i > 0) {
                    bool made = Pars[i - 1].ArtOnly && Pars[i - 1].Text.Length == 0;
                    if (Pars[i - 1].HardBreak && q.Text.Length > 0) {
                        sb.Append('\\');
                    }
                    if (Pars[i - 1].Art != null) {
                        sb.Append(made ? "" : "\n").Append(Pars[i - 1].Art);
                        made = false;
                    }
                    if (!made) {
                        sb.Append('\n');
                    }
                }
                // what returns before the layout line gets its style line here, a table or code block once at its start
                bool code = q.Kind == 9 && Has(RichFeatures.Blocks), table = q.Table && Has(RichFeatures.Table);
                if (q.StyleName != null && Has(RichFeatures.StyleNames) && (q.ImagePath != null || IsBreak(q) || table && !(i > 0 && Pars[i - 1].Table) || code && !(i > 0 && Pars[i - 1].Kind == 9))) {
                    sb.Append("{style=\"").Append(q.StyleName).Append("\"}\n");
                }
                if (q.ImagePath != null) {
                    // a destination with blanks or brackets stands in angle brackets (CommonMark, link destination)
                    if (IsFormula(q)) {
                        sb.Append("$$").Append(q.ImageAlt).Append("$$");
                    } else {
                        sb.Append("![").Append(q.ImageAlt).Append("](").Append(Destined(q.ImagePath)).Append(q.ImageTitle).Append(')');
                    }
                    int natural = 4, columns;
                    if (IsFormula(q)) {
                        MathFormula.Measure(q.ImageAlt, out columns, out natural);
                    }
                    if (q.ImageFloat == RichFloat.None && q.ImageRows == Math.Max(1, Math.Min(200, natural))) {
                        continue;                       // as it is read without a {...}
                    }
                    sb.Append("{height=").Append(q.ImageRows);
                    if (q.ImageFloat != RichFloat.None) {
                        sb.Append(" width=").Append(q.ImageWidth);
                        if (q.ImageFloat == RichFloat.Column) {
                            sb.Append(" column=").Append(q.ImageColumn);
                        } else {
                            sb.Append(q.ImageFloat == RichFloat.Left ? " float=left" : " float=right");
                        }
                    }
                    sb.Append('}');
                    continue;
                }
                if (q.Table && Has(RichFeatures.Table)) {
                    sb.Append(q.Text.ToString());
                    continue;
                }
                if (q.Kind == 9 && Has(RichFeatures.Blocks)) {
                    if (i == 0 || Pars[i - 1].Kind != 9 || Pars[i - 1].CodeInfo != q.CodeInfo) {
                        fence = Fence(i);
                        sb.Append(fence).Append(q.CodeInfo).Append('\n');
                    }
                    sb.Append(q.Text.ToString());
                    if (i + 1 >= Pars.Count || Pars[i + 1].Kind != 9 || Pars[i + 1].CodeInfo != q.CodeInfo) {
                        sb.Append('\n').Append(fence);
                    }
                    continue;
                }
                if (q.Kind == 8 && Has(RichFeatures.Blocks)) {
                    sb.Append("---");
                    continue;
                }
                if (q.Kind == (int)RichKind.Page && Has(RichFeatures.Breaks)) {
                    sb.Append(PageMark);
                    continue;
                }
                if (q.Kind == (int)RichKind.Index && Has(RichFeatures.Index)) {
                    sb.Append(IndexMark);
                    continue;
                }
                if (q.Kind == (int)RichKind.Contents && Has(RichFeatures.Contents)) {
                    sb.Append(ContentsMark);
                    if (q.Depth != ContentsLevels) {
                        sb.Append("{depth=").Append(q.Depth).Append('}');
                    }
                    continue;
                }
                bool indented = Has(RichFeatures.Indent) && (q.Left != 0 || q.Right != 0 || q.First != 0);
                bool stopped = Has(RichFeatures.TabStops) && q.Tabs != null;
                bool listed = q.Number && Has(RichFeatures.ListStyles) && (q.ListStart > 0 || q.Continue
                    || q.ListStyle != '\0' && !(i > 0 && Pars[i - 1].Number && Pars[i - 1].Depth == q.Depth && Pars[i - 1].ListStyle == q.ListStyle));
                bool styled = q.StyleName != null && Has(RichFeatures.StyleNames);
                bool spaced = q.LineSpace > 0 && Has(RichFeatures.Layout);
                bool marked = (q.Anchor != null || q.Caption != null) && Has(RichFeatures.References);
                if (indented || stopped || listed || styled || marked || spaced) {
                    AppendLayout(sb, q, indented, stopped, listed, styled, marked, spaced);
                }
                int start = sb.Length;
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
                    sb.Append(q.Count).Append(". ");
                }
                sb.Append(Body(i, sb.Length == start));
                if (q.Unnumbered && q.Kind >= 1 && q.Kind <= 6) {
                    sb.Append(" {-}");
                }
                if (Has(RichFeatures.Breaks)) {
                    sb.Replace("\n", "\\\n", start, sb.Length - start);      // CommonMark: a backslash ends a hard line
                    if (EndsOpen(sb)) {
                        sb.Append(' ');                             // a backslash of the text itself is no break
                    }
                }
            }
            if (Pars[Pars.Count - 1].Art != null) {
                sb.Append(Pars[Pars.Count - 1].ArtOnly && Pars[Pars.Count - 1].Text.Length == 0 ? "" : "\n").Append(Pars[Pars.Count - 1].Art);
            }
            for (int n = 1; n <= _written; n++) {
                sb.Append("\n[^").Append(n).Append("]: ").Append(_defs[n.ToString()]);
            }
            return sb.ToString();
        }

        const string PageMark = "<!-- pagebreak -->";
        const string ContentsMark = "[TOC]";
        const string IndexMark = "[INDEX]";
        const int ContentsLevels = 3;       // the heading levels a table of contents lists when nothing else is said

        /// <summary>Writes the line of indents and tab stops that stands before a paragraph.</summary>
        static void AppendLayout(StringBuilder sb, RichPar q, bool indented, bool stopped, bool listed, bool styled, bool marked, bool spaced) {
            sb.Append('{');
            if (spaced) {
                sb.Append("space=").Append(q.LineSpace).Append(' ');
            }
            if (marked && q.Anchor != null) {
                sb.Append("anchor=\"").Append(q.Anchor).Append("\" ");
            }
            if (marked && q.Caption != null) {
                sb.Append("caption=\"").Append(q.Caption).Append("\" ");
            }
            if (styled) {
                sb.Append("style=\"").Append(q.StyleName).Append("\" ");
            }
            if (listed) {
                sb.Append("list=").Append(q.ListStyle == '\0' ? '1' : q.ListStyle).Append(' ');
                if (q.ListStart > 0) {
                    sb.Append("start=").Append(q.ListStart).Append(' ');
                }
                if (q.Continue) {
                    sb.Append("continue=1 ");
                }
            }
            if (indented && q.Left != 0) {
                sb.Append("indent=").Append(q.Left).Append(' ');
            }
            if (indented && q.Right != 0) {
                sb.Append("right=").Append(q.Right).Append(' ');
            }
            if (indented && q.First != 0) {
                sb.Append("first=").Append(q.First).Append(' ');
            }
            if (stopped) {
                sb.Append("tabs=\"").Append(TabText(q.Tabs)).Append("\" ");
            }
            sb.Length--;
            sb.Append("}\n");
        }

        /// <summary>Tab stops as text, "20l 32c 48r 60d": the column and the kind's first letter.</summary>
        public static string TabText(IList<RichTab> tabs) {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; tabs != null && i < tabs.Count; i++) {
                if (i > 0) {
                    sb.Append(' ');
                }
                sb.Append(tabs[i].Column).Append("lcrd"[(int)tabs[i].Kind]);
            }
            return sb.ToString();
        }

        /// <summary>Reads tab stops written as by TabText (a column without a letter is a left stop); false when one is not.</summary>
        public static bool TryTabs(string text, out List<RichTab> tabs) {
            tabs = new List<RichTab>();
            string[] parts = (text ?? "").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++) {
                string p = parts[i];
                int kind = "lcrd".IndexOf(char.ToLowerInvariant(p[p.Length - 1]));
                int column;
                if (!int.TryParse(kind < 0 ? p : p.Substring(0, p.Length - 1), out column) || column < 1 || column > 999) {
                    return false;
                }
                tabs.Add(new RichTab(column, (RichTabKind)Math.Max(0, kind)));
            }
            return true;
        }

        /// <summary>Stops in the order of their columns, one per column (the later one counts); null for none.</summary>
        static RichTab[] Sorted(IList<RichTab> tabs) {
            SortedList<int, RichTab> by = new SortedList<int, RichTab>();
            for (int i = 0; tabs != null && i < tabs.Count; i++) {
                if (tabs[i].Column >= 1 && tabs[i].Column <= 999) {
                    by[tabs[i].Column] = tabs[i];
                }
            }
            if (by.Count == 0) {
                return null;
            }
            RichTab[] r = new RichTab[by.Count];
            by.Values.CopyTo(r, 0);
            return r;
        }

        /// <summary>Sets the tab stops of paragraph p (null or empty: none); needs the TabStops feature.</summary>
        public void SetTabs(int p, IList<RichTab> tabs) {
            if (!Has(RichFeatures.TabStops) || Pars[p].Table || Pars[p].ImagePath != null) {
                return;
            }
            Own(p).Tabs = Sorted(tabs);
            Version++;
        }

        /// <summary>The tab stops of paragraph p by column.</summary>
        public List<RichTab> TabsOf(int p) {
            return Pars[p].Tabs == null ? new List<RichTab>() : new List<RichTab>(Pars[p].Tabs);
        }

        /// <summary>Gives the items of a read list the style their first item names.</summary>
        void SpreadListStyles() {
            char[] style = new char[7];
            for (int i = 0; i < Pars.Count; i++) {
                RichPar q = Pars[i];
                if (q.Number) {
                    if (q.ListStyle != '\0') {
                        style[q.Depth] = q.ListStyle;
                    }
                    q.ListStyle = style[q.Depth] == '1' ? '\0' : style[q.Depth];
                    Array.Clear(style, q.Depth + 1, style.Length - q.Depth - 1);
                } else if (!q.Bullet && !(i + 1 < Pars.Count && Pars[i + 1].Number && Pars[i + 1].Continue)) {
                    Array.Clear(style, 0, style.Length);
                }
            }
        }

        /// <summary>Reads the first line of a text when it names the heading numbers, {numbering=chapter word="Kapitel"}.</summary>
        bool SchemeLine(string line) {
            if (!line.StartsWith("{numbering=", StringComparison.Ordinal) || !line.EndsWith("}", StringComparison.Ordinal)) {
                return false;
            }
            string body = line.Substring(11, line.Length - 12);
            int at = body.IndexOf(" word=\"", StringComparison.Ordinal);
            if (at >= 0 && body.EndsWith("\"", StringComparison.Ordinal) && body.Length >= at + 8) {
                _chapterWord = body.Substring(at + 7, body.Length - at - 8);
                body = body.Substring(0, at);
            }
            RichHeadingScheme scheme;
            if (!Enum.TryParse(body, true, out scheme) || !Enum.IsDefined(typeof(RichHeadingScheme), scheme)) {
                return false;
            }
            _scheme = scheme;
            return true;
        }

        /// <summary>Reads a line of indents and tab stops, {indent=4 right=2 first=-2 tabs="20l 48r"}; false for any other line.</summary>
        static bool LayoutLine(string line, out int left, out int right, out int first, out List<RichTab> tabs, out char list, out int start, out bool goOn, out string name, out string anchor, out string caption, out int space) {
            space = 0;
            name = null;
            anchor = null;
            caption = null;
            list = '\0';
            start = 0;
            goOn = false;
            left = 0;
            right = 0;
            first = 0;
            tabs = null;
            if (line.Length < 3 || line[0] != '{' || line[line.Length - 1] != '}') {
                return false;
            }
            string body = line.Substring(1, line.Length - 2);
            int named = body.IndexOf("style=\"", StringComparison.Ordinal);
            if (named >= 0) {
                int end = body.IndexOf('"', named + 7);
                if (end < 0) {
                    return false;
                }
                name = body.Substring(named + 7, end - named - 7);
                body = body.Remove(named, end + 1 - named);
            }
            int marked = body.IndexOf("anchor=\"", StringComparison.Ordinal);
            if (marked >= 0) {
                int end = body.IndexOf('"', marked + 8);
                if (end < 0) {
                    return false;
                }
                anchor = body.Substring(marked + 8, end - marked - 8);
                body = body.Remove(marked, end + 1 - marked);
            }
            int captioned = body.IndexOf("caption=\"", StringComparison.Ordinal);
            if (captioned >= 0) {
                int end = body.IndexOf('"', captioned + 9);
                if (end < 0) {
                    return false;
                }
                caption = body.Substring(captioned + 9, end - captioned - 9);
                body = body.Remove(captioned, end + 1 - captioned);
            }
            int at = body.IndexOf("tabs=\"", StringComparison.Ordinal);
            if (at >= 0) {
                int end = body.IndexOf('"', at + 6);
                if (end < 0 || !TryTabs(body.Substring(at + 6, end - at - 6), out tabs)) {
                    return false;
                }
                body = body.Remove(at, end + 1 - at);
            }
            string[] parts = body.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++) {
                int eq = parts[i].IndexOf('=');
                int n;
                if (eq == 4 && parts[i].Length == 6 && parts[i].StartsWith("list", StringComparison.Ordinal) && "1aAiI".IndexOf(parts[i][5]) >= 0) {
                    list = parts[i][5];
                    continue;
                }
                if (eq < 0 || !int.TryParse(parts[i].Substring(eq + 1), out n)) {
                    return false;
                }
                string key = parts[i].Substring(0, eq);
                if (key == "indent") {
                    left = n;
                } else if (key == "right") {
                    right = n;
                } else if (key == "first") {
                    first = n;
                } else if (key == "start") {
                    start = Math.Max(0, n);
                } else if (key == "space") {
                    space = Math.Max(0, Math.Min(MaxLineSpace, n));
                } else if (key == "continue") {
                    goOn = n != 0;
                } else {
                    return false;
                }
            }
            return parts.Length > 0 || tabs != null || name != null || anchor != null || caption != null;
        }

        /// <summary>True when the text ends in an odd number of backslashes, which would read as a line break.</summary>
        static bool EndsOpen(StringBuilder sb) {
            int n = 0;
            while (n < sb.Length && sb[sb.Length - 1 - n] == '\\') {
                n++;
            }
            return n % 2 == 1;
        }

        /// <summary>True when a line ends in a backslash that asks for a line break.</summary>
        static bool BreaksOff(string line) {
            int n = 0;
            while (n < line.Length && line[line.Length - 1 - n] == '\\') {
                n++;
            }
            return n % 2 == 1;
        }

        /// <summary>The fence of the code block that starts at paragraph i: longer than any run of backticks that begins one
        /// of its lines (CommonMark, fenced code blocks).</summary>
        string Fence(int i) {
            int most = 2;
            for (; i < Pars.Count && Pars[i].Kind == 9; i++) {
                string line = Pars[i].Text.ToString().TrimStart();
                int n = 0;
                while (n < line.Length && line[n] == '`') {
                    n++;
                }
                most = Math.Max(most, n);
            }
            return new string('`', most + 1);
        }

        /// <summary>The text of paragraph p as Markdown: the plain marks where they read back as written, else with
        /// backslash escapes, else with HTML tags; atStart: nothing stands before it in its line.</summary>
        string Body(int p, bool atStart) {
            RichPar q = Pars[p];
            List<RichRun> runs = Runs(p);
            string text = q.Text.ToString();
            bool escape = text.EndsWith("\\", StringComparison.Ordinal) || text.IndexOf("\\\n", StringComparison.Ordinal) >= 0
                || text.TrimStart().StartsWith("```", StringComparison.Ordinal) && !(runs[0].Code && Has(RichFeatures.Blocks));
            int before = _written;
            string md = Colored(runs, escape, false);
            if (!ReadsAs(q, md)) {
                _written = before;
                md = Colored(runs, true, false);
                if (!ReadsAs(q, md)) {
                    _written = before;
                    md = Colored(runs, true, true);
                }
            }
            // a text that looks like the start of a block gets a backslash (CommonMark, backslash escapes)
            int at = 0;
            while (at < md.Length && md[at] == ' ') {
                at++;
            }
            string rest = md.Substring(at), line = rest.TrimEnd();
            int d = 0;
            while (d < rest.Length && char.IsDigit(rest[d])) {
                d++;
            }
            int h = 0;
            while (h < rest.Length && rest[h] == '#') {
                h++;
            }
            bool item = !(q.Bullet || q.Number);        // behind "# " and "> " a list item or table row is still seen
            if (item && d > 0 && string.CompareOrdinal(rest, d, ". ", 0, 2) == 0) {
                md = md.Insert(at + d, "\\");
            } else if (item && (rest.StartsWith("- ", StringComparison.Ordinal) || rest.StartsWith("* ", StringComparison.Ordinal) || rest.StartsWith("|", StringComparison.Ordinal))
                || atStart && (h >= 1 && h <= 6 && h < rest.Length && rest[h] == ' ' || rest.StartsWith("> ", StringComparison.Ordinal)
                    || line == ContentsMark || line == IndexMark || line.StartsWith(ContentsMark + "{depth=", StringComparison.Ordinal) || line == PageMark && Has(RichFeatures.Breaks) || line.StartsWith(ArtText.Start, StringComparison.Ordinal)     // other HTML comments stay comments
                    || line.StartsWith("![", StringComparison.Ordinal) || line.StartsWith("{", StringComparison.Ordinal) && line.EndsWith("}", StringComparison.Ordinal)
                    || line.Length >= 3 && (line.Replace("-", "").Length == 0 || line.Replace("*", "").Length == 0 || line.Replace("_", "").Length == 0))) {
                md = md.Insert(at, "\\");
            } else if (q.Bullet && (md.StartsWith("[ ] ", StringComparison.Ordinal) || md.StartsWith("[x] ", StringComparison.Ordinal) || md.StartsWith("[X] ", StringComparison.Ordinal))) {
                md = "\\" + md;
            }
            if (q.Kind >= 1 && q.Kind <= 6 && !q.Unnumbered && md.EndsWith(" {-}", StringComparison.Ordinal)) {
                md = md.Insert(md.Length - 3, "\\");
            }
            // a line that reads as a footnote definition gets a backslash: before the colon behind a footnote's mark
            for (int s = 0; Has(RichFeatures.Footnotes) && s >= 0; s = md.IndexOf('\n', s) + 1) {
                int close = s > 0 || atStart ? DefinitionEnd(md, s) : -1;
                if (close > 0) {
                    md = md.Insert(_written > before && _defs.ContainsKey(md.Substring(s + 2, close - s - 2)) ? close + 1 : s, "\\");
                }
                if (md.IndexOf('\n', s) < 0) {
                    break;
                }
            }
            return md;
        }

        /// <summary>True when the Markdown reads as the paragraph's characters and attributes (on blanks only underline,
        /// link and code count).</summary>
        bool ReadsAs(RichPar q, string md) {
            RichPar t = new RichPar();
            Inline(t, md, 0, null, -1, ' ', ' ');
            if (t.Text.Length != q.Text.Length) {
                return false;
            }
            for (int i = 0; i < t.Text.Length; i++) {
                if (t.Text[i] != q.Text[i]) {
                    return false;
                }
                int a = q.Style[i] & ~Escaped, b = t.Style[i] & ~Escaped;
                if (char.IsWhiteSpace(t.Text[i])) {
                    int keep = Underline | ~((1 << LinkShift) - 1);
                    if ((a & BgMask) >> BgShift == CodeBg) {
                        keep |= BgMask;
                    }
                    a &= keep;
                    b &= keep;
                } else if (q.Color[i] != t.Color[i] && (q.Color[i] < 0 || ColorModels.Xterm(ColorModels.Nearest(q.Color[i])) != t.Color[i])) {
                    return false;
                }
                if (a != b) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The runs as Markdown: the colours wrap the stretches of one colour and background.</summary>
        string Colored(List<RichRun> runs, bool escape, bool tags) {
            StringBuilder sb = new StringBuilder();
            int k = 0;
            while (k < runs.Count) {
                int e = k + 1;
                while (e < runs.Count && runs[e].Color == runs[k].Color && runs[e].Back == runs[k].Back) {
                    e++;
                }
                string gs = Marked(runs, k, e, 0, escape, tags);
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
            return sb.ToString();
        }

        /// <summary>The runs from to end with their marks, outermost first: link, underline, strike, italic, bold, then the
        /// text; a mark spans all neighbours that share it.</summary>
        string Marked(List<RichRun> runs, int from, int end, int level, bool escape, bool tags) {
            StringBuilder sb = new StringBuilder();
            if (level == 5) {
                for (int i = from; i < end; i++) {
                    Leaf(sb, runs[i], escape);
                }
                return sb.ToString();
            }
            int k = from;
            while (k < end) {
                int e = k + 1;
                while (e < end && SameMark(runs[k], runs[e], level)) {
                    e++;
                }
                string inner = Marked(runs, k, e, level + 1, escape, tags);
                RichRun r = runs[k];
                string open = null, close = null;
                if (level == 0 && r.Link != null && Has(RichFeatures.Link)) {
                    // a destination with blanks or brackets stands in angle brackets (CommonMark, link destination)
                    open = "[";
                    string title;
                    _titles.TryGetValue(r.Link, out title);
                    close = "](" + Destined(r.Link) + title + ")";
                } else if (level == 1 && r.Underline && Has(RichFeatures.Underline)) {
                    open = "<u>";
                    close = "</u>";
                } else if (level == 2 && r.Strike && Has(RichFeatures.Strike)) {
                    open = tags ? "<s>" : "~~";
                    close = tags ? "</s>" : "~~";
                } else if (level == 3 && r.Italic && Has(RichFeatures.Italic)) {
                    open = tags ? "<i>" : "*";
                    close = tags ? "</i>" : "*";
                } else if (level == 4 && r.Bold && Has(RichFeatures.Bold)) {
                    open = tags ? "<b>" : "**";
                    close = tags ? "</b>" : "**";
                }
                if (open == null) {
                    sb.Append(inner);
                } else if (level <= 1 || tags) {
                    sb.Append(open).Append(inner).Append(close);
                } else {
                    string core = inner.Trim();                // * ** ~~ do not open before a blank
                    if (core.Length == 0) {
                        sb.Append(inner);
                    } else {
                        int lead = inner.IndexOf(core, StringComparison.Ordinal);
                        sb.Append(inner, 0, lead).Append(open).Append(core).Append(close).Append(inner.Substring(lead + core.Length));
                    }
                }
                k = e;
            }
            return sb.ToString();
        }

        /// <summary>True when two runs share the mark of a nesting level.</summary>
        static bool SameMark(RichRun a, RichRun b, int level) {
            return level == 0 ? a.Link == b.Link : level == 1 ? a.Underline == b.Underline : level == 2 ? a.Strike == b.Strike : level == 3 ? a.Italic == b.Italic : a.Bold == b.Bold;
        }

        /// <summary>Writes a run's text: inline code between backticks, else the characters, escaped when asked.</summary>
        void Leaf(StringBuilder sb, RichRun run, bool escape) {
            string x = run.Text;
            if (Has(RichFeatures.Scripts) && (run.Superscript || run.Subscript) && run.Note == null) {
                string tag = run.Superscript ? "sup" : "sub";
                bool raised = run.Superscript, lowered = run.Subscript;
                run.Superscript = false;
                run.Subscript = false;
                sb.Append('<').Append(tag).Append('>');
                Leaf(sb, run, escape);
                sb.Append("</").Append(tag).Append('>');
                run.Superscript = raised;
                run.Subscript = lowered;
                return;
            }
            if (run.Note != null) {
                for (int i = 0; i < x.Length; i++) {
                    _written++;
                    _defs[_written.ToString()] = run.Note.Replace('\n', ' ');
                    sb.Append("[^").Append(_written).Append(']');
                }
                return;
            }
            if (run.Code && Has(RichFeatures.Blocks)) {
                string fence = "`";
                while (BacktickRun(x, 0, fence.Length) >= 0) {
                    fence += "`";
                }
                // one blank on both sides is taken off when read (CommonMark, code spans)
                bool pad = x.StartsWith("`", StringComparison.Ordinal) || x.EndsWith("`", StringComparison.Ordinal)
                    || x.StartsWith(" ", StringComparison.Ordinal) && x.EndsWith(" ", StringComparison.Ordinal) && x.Trim().Length > 0;
                sb.Append(fence).Append(pad ? " " : "").Append(x).Append(pad ? " " : "").Append(fence);
                return;
            }
            for (int i = 0; i < x.Length; i++) {
                if (escape && "\\*_`[]~<".IndexOf(x[i]) >= 0 || run.Escaped && Escapable(x[i])) {
                    sb.Append('\\');
                }
                sb.Append(x[i]);
            }
        }

        /// <summary>True for a character a backslash makes plain text (CommonMark: ASCII punctuation).</summary>
        static bool Escapable(char c) {
            return c < 128 && (char.IsPunctuation(c) || char.IsSymbol(c));
        }

        /// <summary>Reads the destination of a link or image from from on, in angle brackets or not, with its title if it has
        /// one (with the blank before it); after is where the text goes on behind the ")". False when it does not close.</summary>
        static bool Destination(string s, int from, out string address, out string title, out int after) {
            address = null;
            title = null;
            after = 0;
            bool angle = from < s.Length && s[from] == '<';
            if (angle) {
                from++;
            }
            int end = angle ? from : s.IndexOf(')', from);
            if (angle) {                                        // the first ">" without a backslash closes
                while (end < s.Length && s[end] != '>') {
                    end += s[end] == '\\' && end + 1 < s.Length ? 2 : 1;
                }
                end = end < s.Length ? end : -1;
            }
            int blank = angle ? (end >= 0 && end + 1 < s.Length && s[end + 1] == ' ' ? end + 1 : -1) : s.IndexOf(' ', from);
            if (blank >= 0 && blank + 1 < s.Length && (angle || end < 0 || blank < end) && (s[blank + 1] == '"' || s[blank + 1] == '\'')) {
                int quote = s.IndexOf(s[blank + 1] + ")", blank + 2, StringComparison.Ordinal);
                if (quote >= 0) {
                    address = angle ? Unbracketed(s.Substring(from, end - from)) : s.Substring(from, blank - from);
                    title = s.Substring(blank, quote + 1 - blank);
                    after = quote + 2;
                    return true;
                }
            }
            if (end < 0 || angle && (end + 1 >= s.Length || s[end + 1] != ')')) {
                return false;
            }
            address = angle ? Unbracketed(s.Substring(from, end - from)) : s.Substring(from, end - from);
            after = end + (angle ? 2 : 1);
            return true;
        }

        /// <summary>A destination as it is written: with blanks or brackets in angle brackets, where "&lt;", "&gt;" and a
        /// backslash before one of them get a backslash (CommonMark, link destination).</summary>
        static string Destined(string address) {
            if (address.IndexOfAny(new char[] { ' ', '(', ')' }) < 0 && !address.StartsWith("<", StringComparison.Ordinal)) {
                return address;
            }
            StringBuilder sb = new StringBuilder("<");
            for (int i = 0; i < address.Length; i++) {
                char c = address[i];
                if (c == '<' || c == '>' || c == '\\' && (i + 1 >= address.Length || "<>\\".IndexOf(address[i + 1]) >= 0)) {
                    sb.Append('\\');
                }
                sb.Append(c);
            }
            return sb.Append('>').ToString();
        }

        /// <summary>The address of what stood between angle brackets.</summary>
        static string Unbracketed(string written) {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < written.Length; i++) {
                if (written[i] == '\\' && i + 1 < written.Length && "<>\\".IndexOf(written[i + 1]) >= 0) {
                    i++;
                }
                sb.Append(written[i]);
            }
            return sb.ToString();
        }

        /// <summary>Where the next run of exactly n backticks starts at or after from (-1: none).</summary>
        internal static int BacktickRun(string s, int from, int n) {
            int i = from;
            while ((i = s.IndexOf('`', i)) >= 0) {
                int e = i;
                while (e < s.Length && s[e] == '`') {
                    e++;
                }
                if (e - i == n) {
                    return i;
                }
                i = e;
            }
            return -1;
        }

        /// <summary>Replaces the content with Markdown (the inverse of ToMarkdown, at the control's level: lists and table rows are plain text below their level).</summary>
        public void SetMarkdown(string md) {
            PageFrames = new RichPageFrame[0];
            PageKinds = new string[0];
            Pars.Clear();
            string[] lines = (md ?? "").Replace("\r", "").Split('\n');
            bool code = false;
            int ticks = 0;                                  // the backticks of the open code block's fence
            int left = 0, right = 0, first = 0;             // the indents and tab stops of the next paragraph
            List<RichTab> tabs = null;
            char list = '\0';
            int start = 0;
            bool goOn = false;
            string named = null, codeStyle = null, codeInfo = null, tableStyle = null, nextAnchor = null, nextCaption = null;
            int nextSpace = 0;
            _scheme = RichHeadingScheme.None;
            int from = 0;
            if (Has(RichFeatures.HeadingNumbers) && SchemeLine(lines[0].Trim())) {
                from = 1;
            }
            _defs.Clear();
            if (Has(RichFeatures.Footnotes)) {
                lines = TakeNotes(lines);
            }
            for (int i = from; i < lines.Length; i++) {
                string line = lines[i];
                RichPar q = new RichPar();
                int end = code ? -1 : ArtText.End(lines, i);
                if (end >= 0) {                                 // an object's full part: kept with the line above it
                    if (Pars.Count == 0) {
                        Pars.Add(new RichPar { ArtOnly = true });
                    }
                    RichPar above = Pars[Pars.Count - 1];
                    string art = string.Join("\n", lines, i, end - i + 1);
                    above.Art = above.Art == null ? art : above.Art + "\n" + art;
                    i = end;
                    continue;
                }
                if (!code && !Has(RichFeatures.Breaks) && i + 1 < lines.Length && lines[i + 1].Length > 0 && !line.TrimStart().StartsWith("|", StringComparison.Ordinal)
                    && !line.TrimStart().StartsWith("```", StringComparison.Ordinal) && (line.Length - line.TrimEnd('\\').Length) % 2 == 1) {
                    q.HardBreak = true;
                    line = line.Substring(0, line.Length - 1);
                }
                if (!code && named != null && !(line.Length > 1 && line[0] == '{' && line[line.Length - 1] == '}')) {
                    if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) {
                        codeStyle = named;
                    } else {
                        q.StyleName = named;
                        tableStyle = line.TrimStart().StartsWith("|", StringComparison.Ordinal) ? named : null;
                    }
                    named = null;
                } else if (!code && line.TrimStart().StartsWith("|", StringComparison.Ordinal)) {
                    q.StyleName = tableStyle;           // the further rows of a styled table
                } else if (!code) {
                    tableStyle = null;
                }
                if (!code && Has(RichFeatures.Index) && line.Trim() == IndexMark) {
                    q.Kind = (int)RichKind.Index;
                    Pars.Add(q);
                    continue;
                }
                if (!code && Has(RichFeatures.Contents) && line.Trim().StartsWith(ContentsMark, StringComparison.Ordinal)) {
                    string rest = line.Trim().Substring(ContentsMark.Length);
                    int depth = ContentsLevels;
                    if (rest.Length == 0 || rest.StartsWith("{depth=", StringComparison.Ordinal) && rest.EndsWith("}", StringComparison.Ordinal) && int.TryParse(rest.Substring(7, rest.Length - 8), out depth)) {
                        q.Kind = (int)RichKind.Contents;
                        q.Depth = Math.Max(1, Math.Min(6, depth));
                        Pars.Add(q);
                        continue;
                    }
                }
                if (!code && Has(RichFeatures.Breaks) && line.Trim() == PageMark) {
                    q.Kind = (int)RichKind.Page;
                    Pars.Add(q);
                    continue;
                }
                int a, b, c;
                List<RichTab> stops;
                char style;
                int number;
                bool more;
                string name, anchor, caption;
                int space;
                if (!code && (Has(RichFeatures.Indent) || Has(RichFeatures.TabStops) || Has(RichFeatures.ListStyles) || Has(RichFeatures.StyleNames) || Has(RichFeatures.References) || Has(RichFeatures.Layout)) && i + 1 < lines.Length && LayoutLine(line.Trim(), out a, out b, out c, out stops, out style, out number, out more, out name, out anchor, out caption, out space)) {
                    nextSpace = Has(RichFeatures.Layout) ? space : 0;
                    nextAnchor = Has(RichFeatures.References) ? anchor : null;
                    nextCaption = Has(RichFeatures.References) ? caption : null;
                    named = Has(RichFeatures.StyleNames) && name != null && name.Length > 0 ? name : null;
                    list = Has(RichFeatures.ListStyles) ? style : '\0';
                    start = Has(RichFeatures.ListStyles) ? number : 0;
                    goOn = Has(RichFeatures.ListStyles) && more;
                    left = Has(RichFeatures.Indent) ? a : 0;
                    right = Has(RichFeatures.Indent) ? b : 0;
                    first = Has(RichFeatures.Indent) ? c : 0;
                    tabs = Has(RichFeatures.TabStops) ? stops : null;
                    continue;
                }
                if (!code) {
                    q.Anchor = nextAnchor;
                    q.Caption = nextCaption;
                    q.LineSpace = nextSpace;
                    nextSpace = 0;
                    nextAnchor = null;
                    nextCaption = null;
                    SetIndents(q, left, right, first);
                    q.Tabs = Sorted(tabs);
                    tabs = null;
                    left = 0;
                    right = 0;
                    first = 0;
                }
                if (!code && (Has(RichFeatures.Image) && Image(q, line.Trim()) || Has(RichFeatures.Formula) && Formula(q, line.Trim()))) {
                    Pars.Add(q);
                    continue;
                }
                if (Has(RichFeatures.Blocks)) {
                    if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) && (code || line.TrimStart().TrimStart('`').IndexOf('`') < 0)) {
                        string mark = line.Trim();
                        int n = 0;
                        while (n < mark.Length && mark[n] == '`') {
                            n++;
                        }
                        // the fences are not kept: the lines between them are code; only a line of as many backticks closes
                        if (!code) {
                            code = true;
                            ticks = n;
                            codeInfo = n < mark.Length ? mark.Substring(n) : null;
                            continue;
                        }
                        if (n >= ticks && n == mark.Length) {
                            code = false;
                            codeStyle = null;
                            continue;
                        }
                    }
                    if (code) {
                        q.Kind = 9;
                        q.StyleName = codeStyle;
                        q.CodeInfo = codeInfo;
                        AppendPlain(q, line);
                        Pars.Add(q);
                        continue;
                    }
                    string tl = line.Trim();
                    if (tl.Length >= 3 && (tl.Replace("-", "").Length == 0 || tl.Replace("*", "").Length == 0 || tl.Replace("_", "").Length == 0)) {
                        q.Kind = 8;
                        Pars.Add(q);
                        continue;
                    }
                    int h = 0;
                    while (h < line.Length && line[h] == '#') {
                        h++;
                    }
                    if (h >= 1 && h <= 6 && h < line.Length && line[h] == ' ') {
                        q.Kind = h;
                        line = line.Substring(h + 1);
                        if (Has(RichFeatures.HeadingNumbers) && line.EndsWith(" {-}", StringComparison.Ordinal)) {
                            q.Unnumbered = true;
                            line = line.Substring(0, line.Length - 4);
                        }
                    } else if (line.StartsWith("> ", StringComparison.Ordinal)) {
                        q.Kind = 7;
                        line = line.Substring(2);
                    }
                }
                if (Has(RichFeatures.Table) && line.TrimStart().StartsWith("|", StringComparison.Ordinal)) {
                    q.Table = true;
                    AppendPlain(q, line.Trim());
                    Pars.Add(q);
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
                while (Has(RichFeatures.Breaks) && BreaksOff(line) && i + 1 < lines.Length) {
                    line = line.Substring(0, line.Length - 1) + "\n" + lines[++i];
                }
                Inline(q, line, 0, null, -1, ' ', ' ');
                if (q.Number) {
                    q.ListStyle = list;                  // '1' is kept until SpreadListStyles has seen it
                    q.ListStart = start;
                    q.Continue = goOn;
                }
                Pars.Add(q);
                list = '\0';
                start = 0;
                goOn = false;
            }
            SpreadListStyles();
            if (Pars.Count == 0) {
                Pars.Add(new RichPar());
            }
            UpdateReferences(null);             // the texts in the file may be out of date; pages follow with the layout
            Forget();
        }

        /// <summary>Where the "]" of a footnote definition "[^label]:" that starts at at stands (-1: none); a label has no
        /// blanks, brackets or backslashes.</summary>
        static int DefinitionEnd(string s, int at) {
            if (string.CompareOrdinal(s, at, "[^", 0, 2) != 0) {
                return -1;
            }
            int close = at + 2;
            while (close < s.Length && " []\\\n".IndexOf(s[close]) < 0) {
                close++;
            }
            return close > at + 2 && close + 1 < s.Length && s[close] == ']' && s[close + 1] == ':' ? close : -1;
        }

        /// <summary>Takes the lines "[^label]: text" outside code blocks into the definitions; returns the other lines.</summary>
        string[] TakeNotes(string[] lines) {
            List<string> rest = new List<string>();
            string fence = null;                    // the backticks of the open code block
            for (int i = 0; i < lines.Length; i++) {
                string t = lines[i].Trim();
                int end = fence == null ? ArtText.End(lines, i) : -1;
                if (end >= 0) {
                    for (; i < end; i++) {
                        rest.Add(lines[i]);
                    }
                    rest.Add(lines[i]);
                    continue;
                }
                if (t.StartsWith("```", StringComparison.Ordinal)) {
                    int n = 0;
                    while (n < t.Length && t[n] == '`') {
                        n++;
                    }
                    fence = fence == null ? t.Substring(0, n) : n >= fence.Length && n == t.Length ? null : fence;
                }
                int close = fence == null ? DefinitionEnd(lines[i], 0) : -1;
                if (close > 0) {
                    _defs[lines[i].Substring(2, close - 2)] = lines[i].Substring(close + 2).Trim();
                } else {
                    rest.Add(lines[i]);
                }
            }
            if (rest.Count == 0) {
                rest.Add("");
            }
            return rest.ToArray();
        }

        /// <summary>Puts indents on a paragraph within their limits: 0 to 60 columns, the first line not left of the margin.</summary>
        static void SetIndents(RichPar q, int left, int right, int first) {
            q.Left = Math.Max(0, Math.Min(60, left));
            q.Right = Math.Max(0, Math.Min(60, right));
            q.First = Math.Max(-q.Left, Math.Min(60, first));
        }

        /// <summary>Sets the left, right and first line indent of paragraph p in columns (first is relative to left and may
        /// hang: negative); needs the Indent feature.</summary>
        public void SetIndent(int p, int left, int right, int first) {
            if (!Has(RichFeatures.Indent) || Pars[p].Table || Pars[p].ImagePath != null) {
                return;
            }
            SetIndents(Own(p), left, right, first);
            Version++;
        }

        /// <summary>The indents of paragraph p in columns.</summary>
        public void IndentOf(int p, out int left, out int right, out int first) {
            left = Pars[p].Left;
            right = Pars[p].Right;
            first = Pars[p].First;
        }

        /// <summary>Gives paragraph p a style name (null or empty: none; quotes and line ends are left out); needs the
        /// StyleNames feature.</summary>
        public void SetStyleName(int p, string name) {
            if (!Has(RichFeatures.StyleNames)) {
                return;
            }
            name = (name ?? "").Replace("\"", "").Replace("\n", " ").Replace("\r", "").Trim();
            Own(p).StyleName = name.Length == 0 ? null : name;
            Version++;
        }

        /// <summary>The style name of paragraph p ("": none).</summary>
        public string StyleNameOf(int p) {
            return Pars[p].StyleName ?? "";
        }

        /// <summary>Makes paragraph p running text, a heading, a quote or a code line (needs the Blocks feature); tables, images,
        /// rules, breaks and tables of contents keep what they are.</summary>
        public void SetKind(int p, RichKind kind) {
            if (kind == RichKind.Rule || kind == RichKind.Page || kind == RichKind.Contents || kind == RichKind.Index || IsBreak(Pars[p])) {
                return;
            }
            SetKindAt(p, kind);
            Version++;
        }

        /// <summary>The kind of paragraph p.</summary>
        public RichKind KindOf(int p) {
            return (RichKind)Pars[p].Kind;
        }

        /// <summary>Puts a page break in at character col of paragraph row and moves the position behind it.</summary>
        internal void InsertPage(ref int row, ref int col) {
            if (col > 0 && Pars[row].ImagePath == null) {
                Split(row, col);
                row++;
            } else if (Pars[row].ImagePath != null) {
                Split(row, 0);
                row++;
            }
            InsertBreak(row);
            row++;
            col = 0;
        }

        /// <summary>Puts a page break paragraph in front of paragraph row.</summary>
        internal void InsertBreak(int row) {
            RichPar page = New();
            page.Kind = (int)RichKind.Page;
            Pars.Insert(row, page);
        }

        /// <summary>Puts a table of contents of the heading levels 1 to depth in before the caret's paragraph, or behind it
        /// when the position is at its end, and moves the position behind the table; on a table it only sets the depth.</summary>
        internal void InsertContents(ref int row, ref int col, int depth) {
            depth = Math.Max(1, Math.Min(6, depth));
            if (Pars[row].Kind == (int)RichKind.Contents) {
                Own(row).Depth = depth;
                return;
            }
            InsertPage(ref row, ref col);
            RichPar q = Own(row - 1);
            q.Kind = (int)RichKind.Contents;
            q.Depth = depth;
        }

        /// <summary>Puts an index block in as InsertContents puts in a table of contents.</summary>
        internal void InsertIndex(ref int row, ref int col) {
            InsertPage(ref row, ref col);
            Own(row - 1).Kind = (int)RichKind.Index;
        }

        /// <summary>The depth of the table of contents in paragraph p (0: the paragraph is none).</summary>
        public int ContentsDepthOf(int p) {
            return Pars[p].Kind == (int)RichKind.Contents ? Pars[p].Depth : 0;
        }

        /// <summary>True for a paragraph that is a line of its own without text: a rule or a page break.</summary>
        internal static bool IsBreak(RichPar p) {
            return p.Kind == (int)RichKind.Rule || p.Kind == (int)RichKind.Page || IsDirectory(p);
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

        /// <summary>Reads a line that is an image and nothing else, ![text](path) with an optional {height=rows} (4 rows
        /// without), into a paragraph; width=columns with float=left, float=right or column=n lets text flow around it.
        /// False for any other line.</summary>
        static bool Image(RichPar q, string line) {
            if (!line.StartsWith("![", StringComparison.Ordinal)) {
                return false;
            }
            int end = MatchBracket(line, 1);
            if (end < 0 || end + 1 >= line.Length || line[end + 1] != '(') {
                return false;
            }
            string path, title;
            int after;
            if (!Destination(line, end + 2, out path, out title, out after) || path.Length == 0) {
                return false;
            }
            if (!Placed(q, path, line.Substring(2, end - 2), line.Substring(after), 4)) {
                return false;
            }
            q.ImageTitle = title;
            return true;
        }

        /// <summary>Reads a line that is a formula and nothing else, $$source$$ with the same optional {…} as an image (the
        /// rows of the formula without), into a paragraph. False for any other line.</summary>
        static bool Formula(RichPar q, string line) {
            int close = line.Length > 4 && line.StartsWith("$$", StringComparison.Ordinal) ? line.LastIndexOf("$$", StringComparison.Ordinal) : -1;
            string source = close > 2 ? line.Substring(2, close - 2).Trim() : "";
            if (source.Length == 0) {
                return false;
            }
            int columns, rows;
            MathFormula.Measure(source, out columns, out rows);
            return Placed(q, MathFormula.Scheme + source, source, line.Substring(close + 2), rows);
        }

        /// <summary>Makes a paragraph the picture block that rest ({height=… width=… float=… column=…}) places.</summary>
        static bool Placed(RichPar q, string path, string alt, string rest, int natural) {
            int rows = natural, width = 0, column = 0;
            RichFloat side = RichFloat.None;
            if (rest.Length > 0) {
                if (!rest.StartsWith("{", StringComparison.Ordinal) || !rest.EndsWith("}", StringComparison.Ordinal)) {
                    return false;
                }
                foreach (string part in rest.Substring(1, rest.Length - 2).Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
                    int equals = part.IndexOf('=');
                    string key = equals < 0 ? part : part.Substring(0, equals), value = equals < 0 ? "" : part.Substring(equals + 1);
                    if (key == "float" && (value == "left" || value == "right")) {
                        side = value == "left" ? RichFloat.Left : RichFloat.Right;
                        continue;
                    }
                    int number;
                    if (!int.TryParse(value, out number)) {
                        return false;
                    }
                    if (key == "height") {
                        rows = number;
                    } else if (key == "width") {
                        width = number;
                    } else if (key == "column") {
                        column = number;
                        side = RichFloat.Column;
                    } else {
                        return false;
                    }
                }
            }
            q.ImagePath = path;
            q.ImageAlt = alt;
            q.ImageRows = Math.Max(1, Math.Min(200, rows));
            q.ImageFloat = side;
            q.ImageWidth = side == RichFloat.None ? 0 : width > 0 ? Math.Min(500, width) : 20;
            q.ImageColumn = side == RichFloat.Column ? Math.Max(0, column) : 0;
            return true;
        }

        /// <summary>Puts an image block behind paragraph p, or in its place when that is empty; returns where it is.</summary>
        internal int InsertImage(int p, string path, string alt, int rows) {
            if (Pars[p].ImagePath != null || Pars[p].Text.Length > 0) {
                Pars.Insert(++p, New());
            }
            RichPar q = New();
            q.ImagePath = path;
            q.ImageAlt = alt ?? "";
            q.ImageRows = Math.Max(1, Math.Min(200, rows));
            Pars[p] = q;
            return p;
        }

        /// <summary>Lets the text flow around an image block (None: it stands on rows of its own).</summary>
        internal void SetImageFloat(int p, RichFloat side, int width, int column) {
            RichPar q = Own(p);
            q.ImageFloat = side;
            q.ImageWidth = side == RichFloat.None ? 0 : Math.Max(1, Math.Min(500, width));
            q.ImageColumn = side == RichFloat.Column ? Math.Max(0, column) : 0;
        }

        /// <summary>True for a picture block that is a formula.</summary>
        static bool IsFormula(RichPar q) {
            return q.ImagePath != null && q.ImagePath.StartsWith(MathFormula.Scheme, StringComparison.Ordinal);
        }

        /// <summary>True when the features allow a picture block.</summary>
        bool Keeps(RichPar q) {
            return Has(IsFormula(q) ? RichFeatures.Formula : RichFeatures.Image);
        }

        /// <summary>Gives a picture block another picture.</summary>
        internal void SetPicture(int p, string path, string alt, int rows) {
            RichPar q = Own(p);
            q.ImagePath = path;
            q.ImageAlt = alt;
            q.ImageRows = Math.Max(1, Math.Min(200, rows));
        }

        /// <summary>Changes the rows of an image block.</summary>
        internal void SetImageRows(int p, int rows) {
            Own(p).ImageRows = Math.Max(1, Math.Min(200, rows));
        }

        /// <summary>Adds text without attributes.</summary>
        static void AppendPlain(RichPar q, string s) {
            for (int i = 0; i < s.Length; i++) {
                q.Text.Append(s[i]);
                q.Style.Add(0);
                q.Color.Add(-1);
            }
        }

        /// <summary>The position of the bracket that closes the one at i (nested brackets count, escaped ones and those in
        /// code do not); -1 when there is none.</summary>
        internal static int MatchBracket(string s, int i) {
            if (s.IndexOf(']', i) < 0) {
                return -1;                  // a line full of "[" is not scanned once per bracket
            }
            int depth = 0;
            for (int k = i; k < s.Length; k = Skip(s, k)) {
                depth += s[k] == '[' ? 1 : s[k] == ']' ? -1 : 0;
                if (depth == 0) {
                    return k;
                }
            }
            return -1;
        }

        /// <summary>The position behind what starts at k: an escaped character, a code span or one character.</summary>
        static int Skip(string s, int k) {
            if (s[k] == '\\') {
                return k + 2;
            }
            if (s[k] == '`') {
                int e = k;
                while (e < s.Length && s[e] == '`') {
                    e++;
                }
                int close = BacktickRun(s, e, e - k);
                return close < 0 ? e : close + e - k;
            }
            return k + 1;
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

        /// <summary>Reads inline Markdown to the end of a paragraph: code, links, colour spans, the tags u b i s and the
        /// emphasis marks; before and after stand for what surrounds the text.</summary>
        internal void Inline(RichPar q, string s, int style, string link, int color, char before, char after) {
            int i = 0, begin = q.Text.Length;
            List<Delimiter> marks = null;
            while (i < s.Length) {
                char ch = s[i];
                int close;
                if (ch == '\\' && i + 1 < s.Length && s[i + 1] < 128 && (char.IsPunctuation(s[i + 1]) || char.IsSymbol(s[i + 1]))) {
                    Put(q, s[i + 1], style | Escaped, link, color); // CommonMark: a backslash makes punctuation plain text
                    i += 2;
                    continue;
                }
                if (Has(RichFeatures.Blocks) && ch == '`') {
                    int e = i;
                    while (e < s.Length && s[e] == '`') {
                        e++;
                    }
                    close = BacktickRun(s, e, e - i);
                    if (close >= 0) {
                        string code = s.Substring(e, close - e);
                        if (code.Length > 2 && code[0] == ' ' && code[code.Length - 1] == ' ' && code.Trim().Length > 0) {
                            code = code.Substring(1, code.Length - 2);
                        }
                        for (int k = 0; k < code.Length; k++) {
                            Put(q, code[k], (style & ~BgMask) | (CodeBg << BgShift), link, color);
                        }
                        i = close + e - i;
                    } else {
                        while (i < e) {
                            Put(q, s[i++], style, link, color);
                        }
                    }
                    continue;
                }
                if (ch == '[') {
                    int end = MatchBracket(s, i);
                    string note;
                    if (Has(RichFeatures.Footnotes) && end > i + 2 && s[i + 1] == '^' && !(end + 1 < s.Length && s[end + 1] == '(') && _defs.TryGetValue(s.Substring(i + 2, end - i - 2), out note)) {
                        q.Text.Append(NoteChar);
                        q.Style.Add(NoteStyle(note));
                        q.Color.Add(-1);
                        i = end + 1;
                        continue;
                    }
                    if ((Has(RichFeatures.Color) || Has(RichFeatures.Background)) && end > 0 && end + 1 < s.Length && s[end + 1] == '{') {          // [text]{c=196 bg=17}: a colour span
                        int fg, bg, brace = s.IndexOf('}', end + 2);
                        if (brace > 0 && Attributes(s.Substring(end + 2, brace - end - 2), out fg, out bg)) {
                            Inline(q, s.Substring(i + 1, end - i - 1), bg >= 0 && Has(RichFeatures.Background) ? (style & ~BgMask) | ((bg + 1) << BgShift) : style, link, fg >= 0 && Has(RichFeatures.Color) ? ColorModels.Xterm(fg) : color, '[', ']');
                            i = brace + 1;
                            continue;
                        }
                    }
                    if (Has(RichFeatures.Link) && end > 0 && end + 1 < s.Length && s[end + 1] == '(') {      // [text](address): a link
                        string address, title;
                        int behind;
                        if (Destination(s, end + 2, out address, out title, out behind)) {
                            if (title != null) {
                                _titles[address] = title;
                            }
                            Inline(q, s.Substring(i + 1, end - i - 1), style, address, color, '[', ']');
                            i = behind;
                            continue;
                        }
                    }
                }
                if (ch == '<' && Has(RichFeatures.Scripts) && (string.CompareOrdinal(s, i, "<sup>", 0, 5) == 0 || string.CompareOrdinal(s, i, "<sub>", 0, 5) == 0)) {
                    string end = "</" + s.Substring(i + 1, 4);
                    int stop = s.IndexOf(end, i + 5, StringComparison.Ordinal);
                    if (stop >= 0) {
                        Inline(q, s.Substring(i + 5, stop - i - 5), style | (s[i + 3] == 'p' ? Superscript : Subscript), link, color, '>', '<');
                        i = stop + 6;
                        continue;
                    }
                }
                if (ch == '<') {
                    int tag = i + 1 < s.Length ? "ubis".IndexOf(s[i + 1]) : -1;
                    if (tag >= 0 && i + 2 < s.Length && s[i + 2] == '>') {
                        int bit = tag == 0 ? Underline : tag == 1 ? Bold : tag == 2 ? Italic : Strike;
                        RichFeatures need = tag == 0 ? RichFeatures.Underline : tag == 1 ? RichFeatures.Bold : tag == 2 ? RichFeatures.Italic : RichFeatures.Strike;
                        string end = "</" + s[i + 1] + ">";
                        close = s.IndexOf(end, i + 3, StringComparison.Ordinal) < 0 ? -1 : i + 3;
                        while (close >= 0 && close < s.Length && string.CompareOrdinal(s, close, end, 0, 4) != 0) {
                            close = Skip(s, close);
                        }
                        if (Has(need) && close >= 0 && close < s.Length) {
                            Inline(q, s.Substring(i + 3, close - i - 3), style | bit, link, color, '>', '<');
                            i = close + 4;
                            continue;
                        }
                    }
                }
                if ((ch == '*' || ch == '_') && (Has(RichFeatures.Bold) || Has(RichFeatures.Italic)) || ch == '~' && Has(RichFeatures.Strike)) {
                    int e = i;
                    while (e < s.Length && s[e] == ch) {
                        e++;
                    }
                    // CommonMark 6.2: left and right flanking delimiter runs
                    char prev = i > 0 ? s[i - 1] : before, next = e < s.Length ? s[e] : after;
                    bool prevBlank = char.IsWhiteSpace(prev), nextBlank = char.IsWhiteSpace(next);
                    bool prevPunct = char.IsPunctuation(prev) || char.IsSymbol(prev), nextPunct = char.IsPunctuation(next) || char.IsSymbol(next);
                    bool left = !nextBlank && (!nextPunct || prevBlank || prevPunct);
                    bool right = !prevBlank && (!prevPunct || nextBlank || nextPunct);
                    if (ch != '~' || e - i <= 2) {
                        Delimiter d = new Delimiter();
                        d.Ch = ch;
                        d.At = q.Text.Length;
                        d.Length = d.Whole = e - i;
                        d.Opens = ch == '_' ? left && (!right || prevPunct) : left;
                        d.Closes = ch == '_' ? right && (!left || nextPunct) : right;
                        if (marks == null) {
                            marks = new List<Delimiter>();
                        }
                        marks.Add(d);
                    }
                    while (i < e) {
                        Put(q, s[i++], style, link, color);
                    }
                    continue;
                }
                Put(q, ch, style, link, color);
                i++;
            }
            if (marks != null) {
                Emphasis(q, begin, marks);
            }
        }

        /// <summary>Adds one character with its attributes to a paragraph.</summary>
        void Put(RichPar q, char c, int style, string link, int color) {
            q.Text.Append(c);
            q.Style.Add(style | LinkStyle(link));
            q.Color.Add(color);
        }

        /// <summary>A run of * _ or ~ that may open or close a span.</summary>
        sealed class Delimiter {
            public char Ch;
            public int At, Length, Whole;       // where its unused characters start, how many are left, how many it had
            public bool Opens, Closes;
        }

        /// <summary>Pairs the delimiter runs found from character begin on (CommonMark appendix, "process emphasis"),
        /// styles what they enclose and takes the used delimiters out.</summary>
        void Emphasis(RichPar q, int begin, List<Delimiter> marks) {
            bool[] used = new bool[q.Text.Length - begin];
            List<Delimiter> open = new List<Delimiter>();
            Dictionary<int, int> bottom = new Dictionary<int, int>();       // below this stack height no opener of that sort is left
            for (int i = 0; i < marks.Count; i++) {
                Delimiter c = marks[i];
                while (c.Closes && c.Length > 0) {
                    int sort = c.Ch * 8 + (c.Opens ? 3 : 0) + c.Whole % 3;
                    int low;
                    bottom.TryGetValue(sort, out low);
                    int k = open.Count - 1;
                    for (; k >= low; k--) {
                        Delimiter o = open[k];
                        if (o.Ch != c.Ch) {
                            continue;
                        }
                        if (c.Ch == '~' ? o.Length == c.Length
                            : !((c.Opens || o.Closes) && (o.Whole + c.Whole) % 3 == 0 && !(o.Whole % 3 == 0 && c.Whole % 3 == 0))
                                && Has(o.Length >= 2 && c.Length >= 2 ? RichFeatures.Bold : RichFeatures.Italic)) {
                            break;
                        }
                    }
                    if (k < low) {
                        bottom[sort] = open.Count;
                        break;
                    }
                    Delimiter op = open[k];
                    int n = c.Ch == '~' ? c.Length : op.Length >= 2 && c.Length >= 2 ? 2 : 1;
                    int bit = c.Ch == '~' ? Strike : n == 2 ? Bold : Italic;
                    for (int x = op.At + op.Length; x < c.At; x++) {
                        q.Style[x] |= bit;
                    }
                    op.Length -= n;
                    for (int x = 0; x < n; x++) {
                        used[op.At + op.Length + x - begin] = true;
                        used[c.At + x - begin] = true;
                    }
                    c.At += n;
                    c.Length -= n;
                    open.RemoveRange(op.Length > 0 ? k + 1 : k, open.Count - (op.Length > 0 ? k + 1 : k));
                    List<int> keys = new List<int>(bottom.Keys);
                    for (int x = 0; x < keys.Count; x++) {
                        bottom[keys[x]] = Math.Min(bottom[keys[x]], open.Count);
                    }
                }
                if (c.Opens && c.Length > 0) {
                    open.Add(c);
                }
            }
            int to = begin;
            for (int x = begin; x < q.Text.Length; x++) {
                if (used[x - begin]) {
                    continue;
                }
                q.Text[to] = q.Text[x];
                q.Style[to] = q.Style[x];
                q.Color[to] = q.Color[x];
                to++;
            }
            q.Style.RemoveRange(to, q.Text.Length - to);
            q.Color.RemoveRange(to, q.Text.Length - to);
            q.Text.Length = to;
        }

        /// <summary>The text without attributes, paragraphs separated by line feeds.</summary>
        public string PlainText {
            get {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Pars.Count; i++) {
                    if (i > 0) {
                        sb.Append('\n');
                    }
                    sb.Append(Pars[i].ImagePath != null ? Pars[i].ImageAlt : Pars[i].Text.ToString());
                }
                return sb.ToString();
            }
        }

        /// <summary>The runs of paragraph p: stretches of characters with the same attributes.</summary>
        public List<RichRun> Runs(int p) {
            RichPar q = Pars[p];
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
                run.Superscript = (st & Superscript) != 0;
                run.Subscript = (st & Subscript) != 0;
                run.Link = LinkOf(st);
                run.Note = NoteOf(st);
                int bgv = (st & BgMask) >> BgShift;
                run.Code = bgv == CodeBg;
                run.Escaped = (st & Escaped) != 0;
                run.Back = bgv != 0 && !run.Code ? ColorModels.Xterm(bgv - 1) : -1;
                l.Add(run);
                i = j;
            }
            return l;
        }

        /// <summary>Replaces the content: the runs of each paragraph and whether it is a bullet item (bullets may be null).</summary>
        public void SetContent(List<List<RichRun>> paragraphs, List<bool> bullets) {
            PageFrames = new RichPageFrame[0];
            PageKinds = new string[0];
            Pars.Clear();
            for (int i = 0; i < paragraphs.Count; i++) {
                RichPar q = new RichPar();
                q.Bullet = bullets != null && i < bullets.Count && bullets[i];
                for (int k = 0; k < paragraphs[i].Count; k++) {
                    RichRun r = paragraphs[i][k];
                    for (int c = 0; c < r.Text.Length; c++) {
                        q.Text.Append(r.Text[c]);
                        if (r.Note != null) {
                            q.Style.Add(NoteStyle(r.Note));
                            q.Color.Add(-1);
                            continue;
                        }
                        q.Style.Add((r.Bold ? Bold : 0) | (r.Italic ? Italic : 0) | (r.Underline ? Underline : 0) | (r.Strike ? Strike : 0) | (r.Superscript ? Superscript : 0) | (r.Subscript ? Subscript : 0) | LinkStyle(r.Link) | (r.Code ? CodeBg << BgShift : r.Back >= 0 ? (ColorModels.Nearest(r.Back) + 1) << BgShift : 0));
                        q.Color.Add(r.Color);
                    }
                }
                Pars.Add(q);
            }
            if (Pars.Count == 0) {
                Pars.Add(new RichPar());
            }
            Forget();
        }

        /// <summary>The scheme of the numbers before the headings; needs the HeadingNumbers feature.</summary>
        public RichHeadingScheme HeadingScheme {
            get { return _scheme; }
            set {
                if (Has(RichFeatures.HeadingNumbers) && value != _scheme) {
                    _scheme = value;
                    Version++;
                }
            }
        }

        /// <summary>The word before the number of a level 1 heading in the Chapter scheme.</summary>
        public string ChapterWord {
            get { return _chapterWord; }
            set {
                _chapterWord = (value ?? "").Replace("\"", "").Trim();
                Version++;
            }
        }

        /// <summary>A number in a list style: 3, c, C, iii or III.</summary>
        static string Format(int n, char style) {
            if (n > 0 && (style == 'a' || style == 'A')) {
                string letters = "";
                for (int v = n; v > 0; v = (v - 1) / 26) {
                    letters = (char)((style == 'a' ? 'a' : 'A') + (v - 1) % 26) + letters;
                }
                return letters;
            }
            if (n > 0 && n < 4000 && (style == 'i' || style == 'I')) {
                int[] values = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
                string[] signs = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < values.Length; i++) {
                    while (n >= values[i]) {
                        sb.Append(signs[i]);
                        n -= values[i];
                    }
                }
                return style == 'i' ? sb.ToString().ToLowerInvariant() : sb.ToString();
            }
            return n.ToString();
        }

        /// <summary>Sets the number of every numbered item and the label before every item and numbered heading; layouts and
        /// the Markdown writer call it.</summary>
        internal void Renumber() {
            int[] last = new int[7], level = new int[6];
            bool[] open = new bool[7];
            List<RichPar>[] lists = new List<RichPar>[7];
            for (int k = 0; k < lists.Length; k++) {
                lists[k] = new List<RichPar>();
            }
            int notes = 0;
            Dictionary<string, int> captions = null;        // the captions counted so far, per category
            for (int i = 0; i < Pars.Count; i++) {
                RichPar q = Pars[i];
                q.Label = null;
                q.FirstNote = notes + 1;
                for (int c = 0; _notes && c < q.Style.Count; c++) {
                    if ((q.Style[c] & Note) != 0) {
                        notes++;
                    }
                }
                if (q.Number) {
                    int d = q.Depth;
                    q.Count = q.ListStart > 0 ? q.ListStart : open[d] || q.Continue ? last[d] + 1 : 1;
                    last[d] = q.Count;
                    open[d] = true;
                    for (int k = d + 1; k < open.Length; k++) {
                        open[k] = false;
                        last[k] = 0;
                        Align(lists[k]);
                    }
                    q.Label = Format(q.Count, q.ListStyle) + ".";
                    lists[d].Add(q);
                    continue;
                }
                for (int k = q.Bullet ? q.Depth : 0; k < open.Length; k++) {
                    open[k] = false;            // a bullet deeper down leaves the list above it open
                    Align(lists[k]);
                }
                if (q.Caption != null && !q.Bullet && q.Kind == 0) {
                    captions = captions ?? new Dictionary<string, int>(StringComparer.Ordinal);
                    int count;
                    captions.TryGetValue(q.Caption, out count);
                    q.Count = captions[q.Caption] = count + 1;
                    q.Label = q.Caption + " " + q.Count + ":";
                }
                if (q.Kind >= 1 && q.Kind <= 6 && _scheme != RichHeadingScheme.None && !q.Unnumbered) {
                    int h = q.Kind - 1;
                    for (int k = 0; k < h; k++) {
                        level[k] = Math.Max(1, level[k]);
                    }
                    level[h]++;
                    for (int k = h + 1; k < level.Length; k++) {
                        level[k] = 0;
                    }
                    q.Label = HeadingLabel(level, h);
                }
            }
            for (int k = 0; k < lists.Length; k++) {
                Align(lists[k]);
            }
        }

        /// <summary>Gives the items of a list that ended the room of its widest label, so their texts line up.</summary>
        static void Align(List<RichPar> list) {
            int room = 0;
            for (int i = 0; i < list.Count; i++) {
                room = Math.Max(room, list[i].Label.Length);
            }
            for (int i = 0; i < list.Count; i++) {
                list[i].LabelRoom = room;
            }
            list.Clear();
        }

        /// <summary>The label of a heading of level h + 1 with the counts of the levels.</summary>
        string HeadingLabel(int[] level, int h) {
            if (_scheme == RichHeadingScheme.Outline) {
                return Format(level[h], "IA\0ai\0"[h]) + (h < 3 ? "." : ")");
            }
            if (_scheme == RichHeadingScheme.Chapter && h == 0) {
                return (_chapterWord.Length > 0 ? _chapterWord + " " : "") + level[0];
            }
            string s = level[0].ToString();
            for (int k = 1; k <= h; k++) {
                s += "." + level[k];
            }
            return s;
        }

        /// <summary>The numbered items around item p that belong to its list: same depth, deeper items between them allowed.</summary>
        void ListAround(int p, out int first, out int lastItem) {
            int depth = Pars[p].Depth;
            first = p;
            lastItem = p;
            for (int i = p - 1; i >= 0 && (Pars[i].Number || Pars[i].Bullet) && Pars[i].Depth >= depth && (Pars[i].Number || Pars[i].Depth > depth); i--) {
                if (Pars[i].Depth == depth) {
                    first = i;
                }
            }
            for (int i = p + 1; i < Pars.Count && (Pars[i].Number || Pars[i].Bullet) && Pars[i].Depth >= depth && (Pars[i].Number || Pars[i].Depth > depth); i++) {
                if (Pars[i].Depth == depth) {
                    lastItem = i;
                }
            }
        }

        /// <summary>Gives the list around item p its style: '1', 'a', 'A', 'i' or 'I'; needs the ListStyles feature.</summary>
        public void SetListStyle(int p, char style) {
            if (!Has(RichFeatures.ListStyles) || !Pars[p].Number || "1aAiI".IndexOf(style) < 0) {
                return;
            }
            int first, lastItem, depth = Pars[p].Depth;
            ListAround(p, out first, out lastItem);
            for (int i = first; i <= lastItem; i++) {
                if (Pars[i].Number && Pars[i].Depth == depth) {
                    Own(i).ListStyle = style == '1' ? '\0' : style;
                }
            }
            Version++;
        }

        /// <summary>Lets item p start at a number (0: the next one) or count on from the list before it.</summary>
        public void SetListStart(int p, int start, bool goOn) {
            if (!Has(RichFeatures.ListStyles) || !Pars[p].Number) {
                return;
            }
            RichPar q = Own(p);
            q.ListStart = Math.Max(0, start);
            q.Continue = goOn && start <= 0;
            Version++;
        }

        /// <summary>The style, start and continuation of numbered item p.</summary>
        public void ListOf(int p, out char style, out int start, out bool goOn) {
            style = Pars[p].ListStyle == '\0' ? '1' : Pars[p].ListStyle;
            start = Pars[p].ListStart;
            goOn = Pars[p].Continue;
        }

        /// <summary>Leaves the number of heading p out, or puts it back.</summary>
        public void SetUnnumbered(int p, bool without) {
            if (Has(RichFeatures.HeadingNumbers) && Pars[p].Kind >= 1 && Pars[p].Kind <= 6) {
                Own(p).Unnumbered = without;
                Version++;
            }
        }

        /// <summary>True when heading p has its number left out.</summary>
        public bool IsUnnumbered(int p) {
            return Pars[p].Unnumbered;
        }

        /// <summary>The label before paragraph p: a list number, a heading number or null.</summary>
        public string LabelOf(int p) {
            Renumber();
            return Pars[p].Label;
        }

        /// <summary>The anchor of a heading as GitHub makes it: lower case, blanks to dashes, other punctuation dropped.</summary>
        internal static string Slug(string heading) {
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
            List<string> l = new List<string>();
            for (int i = 0; i < Pars.Count; i++) {
                if (Pars[i].Kind >= 1 && Pars[i].Kind <= 6) {
                    l.Add(Pars[i].Kind + " " + Pars[i].Text.ToString().Replace(NoteChar.ToString(), ""));
                }
            }
            return l;
        }

        /// <summary>The positions of the cell bars of a table row.</summary>
        internal static List<int> Bars(RichPar q) {
            List<int> l = new List<int>();
            for (int i = 0; i < q.Text.Length; i++) {
                if (q.Text[i] == '|') {
                    l.Add(i);
                }
            }
            return l;
        }

        /// <summary>True for a row of dashes (the line under a table's header).</summary>
        internal static bool IsSeparator(RichPar q) {
            string s = q.Text.ToString().Replace("|", "").Replace("-", "").Replace(":", "").Trim();
            return s.Length == 0 && q.Text.ToString().Contains("-");
        }

        // ---- undo ----

        /// <summary>One state: the paragraphs (shared until changed) and where the caret was.</summary>
        sealed class Step {
            public RichPar[] Pars;
            public RichPageFrame[] Frames;
            public string[] Kinds;
            public int Row, Col;
            public RichHeadingScheme Scheme;
            public string Word;
            public Action Back, Again;          // the program's own part of the step (AddUndo)
        }

        /// <summary>Puts a program's own change into the newest step: Undo runs undo, Redo runs redo. Call it inside
        /// RichMemo.ChangeParagraphs (or after Begin), so that both go back together with what the text changed.</summary>
        public void AddUndo(Action undo, Action redo) {
            if (_undo.Count == 0) {
                return;
            }
            Step s = _undo[_undo.Count - 1];
            s.Back = undo + s.Back;             // what was added last is taken back first
            s.Again += redo;
        }

        /// <summary>The number of steps Undo can take back.</summary>
        public int UndoCount {
            get { return _undo.Count; }
        }

        /// <summary>Starts a change: keeps the state before it. A kind ("type", "back", "del") continues the step before when the caret is where that one ended.</summary>
        public void Begin(int row, int col, string kind) {
            _redo.Clear();
            Version++;
            if (kind.Length > 0 && kind == _kind && row == _row && col == _col && _undo.Count > 0) {
                return;
            }
            _undo.Add(Keep(row, col));
            if (_undo.Count > UndoSteps) {
                _undo.RemoveAt(0);
            }
            _kind = kind;
            _epoch++;
        }

        /// <summary>Ends a change that may be continued: where the caret is now.</summary>
        public void End(int row, int col) {
            _row = row;
            _col = col;
        }

        /// <summary>The next change is a step of its own.</summary>
        public void Break() {
            _kind = "";
        }

        /// <summary>The content changed: views lay out again.</summary>
        internal void Touched() {
            Version++;
        }

        /// <summary>Takes the last step back and gives the caret of then; false when there is none.</summary>
        public bool Undo(ref int row, ref int col) {
            return Swap(_undo, _redo, ref row, ref col);
        }

        /// <summary>Makes the step again that Undo took back.</summary>
        public bool Redo(ref int row, ref int col) {
            return Swap(_redo, _undo, ref row, ref col);
        }

        /// <summary>The state as it is.</summary>
        Step Keep(int row, int col) {
            Step s = new Step();
            s.Pars = Pars.ToArray();
            s.Frames = PageFrames;
            s.Kinds = PageKinds;
            s.Scheme = _scheme;
            s.Word = _chapterWord;
            s.Row = row;
            s.Col = col;
            return s;
        }

        /// <summary>Goes to the last state of one stack and keeps the present one on the other.</summary>
        bool Swap(List<Step> from, List<Step> to, ref int row, ref int col) {
            if (from.Count == 0) {
                return false;
            }
            Step s = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Step now = Keep(row, col);
            now.Back = s.Back;
            now.Again = s.Again;
            to.Add(now);
            Pars.Clear();
            Pars.AddRange(s.Pars);
            PageFrames = s.Frames;
            PageKinds = s.Kinds;
            _scheme = s.Scheme;
            _chapterWord = s.Word;
            row = s.Row;
            col = s.Col;
            _kind = "";
            _epoch++;               // the paragraphs are shared with the steps: copy before the next change
            Version++;
            Action own = from == _undo ? s.Back : s.Again;
            if (own != null) {
                own();
            }
            return true;
        }

        /// <summary>Paragraph i, ready to be changed: a copy when a step still holds it.</summary>
        RichPar Own(int i) {
            RichPar p = Pars[i];
            if (p.Epoch != _epoch) {
                p = p.Clone();
                p.Epoch = _epoch;
                Pars[i] = p;
            }
            return p;
        }

        /// <summary>A new paragraph that belongs to the present step.</summary>
        RichPar New() {
            RichPar p = new RichPar();
            p.Epoch = _epoch;
            return p;
        }

        /// <summary>New content: no steps to take back.</summary>
        void Forget() {
            _undo.Clear();
            _redo.Clear();
            _kind = "";
            Version++;
        }

        // ---- edits by position ----

        /// <summary>Puts one character with its attributes into paragraph r at c.</summary>
        internal void Insert(int r, int c, char ch, int style, int color) {
            RichPar p = Own(r);
            p.Text.Insert(c, ch);
            p.Style.Insert(c, style);
            p.Color.Insert(c, color);
        }

        /// <summary>Puts characters of the same attributes into paragraph r at c in one step: one by one a long paste takes
        /// quadratic time.</summary>
        internal void Insert(int r, int c, string chars, int style, int color) {
            RichPar p = Own(r);
            p.Text = new StringBuilder(p.Text.ToString().Insert(c, chars));       // one piece: fast to index
            List<int> styles = new List<int>(chars.Length), colors = new List<int>(chars.Length);
            for (int i = 0; i < chars.Length; i++) {
                styles.Add(style);
                colors.Add(color);
            }
            p.Style.InsertRange(c, styles);
            p.Color.InsertRange(c, colors);
        }

        /// <summary>Takes the character at c out of paragraph r.</summary>
        internal void Remove(int r, int c) {
            RichPar p = Own(r);
            p.Text.Remove(c, 1);
            p.Style.RemoveAt(c);
            p.Color.RemoveAt(c);
        }

        /// <summary>Deletes from one position to a later one.</summary>
        internal void Delete(int r0, int c0, int r1, int c1) {
            if (r0 < r1 && Pars[r0].ImagePath != null) {
                // the selection begins on an image: it goes, the rest of the last paragraph stays
                if (Pars[r1].ImagePath == null) {
                    RichPar last = Own(r1);
                    last.Text.Remove(0, c1);
                    last.Style.RemoveRange(0, c1);
                    last.Color.RemoveRange(0, c1);
                }
                Pars.RemoveRange(r0, r1 - r0);
                return;
            }
            if (r0 < r1 && Pars[r1].ImagePath != null) {
                // it ends on one: the image stays, what is selected before it goes
                RichPar first = Own(r0);
                first.Text.Length = c0;
                first.Style.RemoveRange(c0, first.Style.Count - c0);
                first.Color.RemoveRange(c0, first.Color.Count - c0);
                Pars.RemoveRange(r0 + 1, r1 - r0 - 1);
                return;
            }
            RichPar a = Own(r0), b = Pars[r1];
            if (r0 == r1) {
                a.Text.Remove(c0, c1 - c0);
                a.Style.RemoveRange(c0, c1 - c0);
                a.Color.RemoveRange(c0, c1 - c0);
                return;
            }
            string rest = b.Text.ToString(c1, b.Text.Length - c1);
            List<int> styles = b.Style.GetRange(c1, b.Style.Count - c1), colors = b.Color.GetRange(c1, b.Color.Count - c1);
            a.Text.Length = c0;
            a.Style.RemoveRange(c0, a.Style.Count - c0);
            a.Color.RemoveRange(c0, a.Color.Count - c0);
            a.Text.Append(rest);
            a.Style.AddRange(styles);
            a.Color.AddRange(colors);
            Pars.RemoveRange(r0 + 1, r1 - r0);
        }

        /// <summary>Splits paragraph r at c; the new one is of the same kind of list, table and layout.</summary>
        internal void Split(int r, int c) {
            if (Pars[r].ImagePath != null) {
                Pars.Insert(r + 1, New());             // behind an image comes a plain line
                return;
            }
            RichPar p = Own(r), q = New();
            q.Bullet = p.Bullet;
            q.Number = p.Number;
            q.Table = p.Table;
            q.CodeInfo = p.CodeInfo;
            q.HardBreak = p.HardBreak;                          // what stands behind the line goes with its end
            q.Art = p.Art;
            p.HardBreak = false;
            p.Art = null;
            if (p.Bullet || p.Number) {
                q.Depth = p.Depth;                              // the new item stands on the same level
                if (p.Task > 0) {
                    q.Task = c == 0 ? p.Task : 1;               // the text keeps its tick, a new item is open
                    p.Task = c == 0 ? 1 : p.Task;
                }
            }
            q.Kind = p.Kind == (int)RichKind.Quote || p.Kind == (int)RichKind.Code ? p.Kind : 0;     // blocks go on
            if (p.Kind >= 1 && p.Kind <= 6 && c < p.Text.Length) {
                q.Kind = p.Kind;                                // the text that moves down stays a heading
                q.Unnumbered = p.Unnumbered;
                if (c == 0) {
                    p.Kind = 0;                                 // Enter in front of it leaves a plain empty line
                    p.Unnumbered = false;
                }
            }
            q.Left = p.Left;
            q.Right = p.Right;
            q.First = p.First;
            q.Tabs = p.Tabs;
            q.ListStyle = p.ListStyle;
            q.StyleName = p.StyleName;
            q.LineSpace = p.LineSpace;
            if (c == 0) {
                q.Caption = p.Caption;          // Enter in front of a caption leaves an empty line, caption and mark stay with the words
                q.Anchor = p.Anchor;
                p.Caption = null;
                p.Anchor = null;
            } else {
                q.Caption = null;               // the text that moves down is plain
                q.Anchor = null;
            }
            q.Size = p.Size;
            q.Align = p.Align;
            q.Smooth = p.Smooth;
            q.Pixels = p.Pixels;
            q.Text.Append(p.Text.ToString(c, p.Text.Length - c));
            q.Style.AddRange(p.Style.GetRange(c, p.Style.Count - c));
            q.Color.AddRange(p.Color.GetRange(c, p.Color.Count - c));
            p.Text.Length = c;
            p.Style.RemoveRange(c, p.Style.Count - c);
            p.Color.RemoveRange(c, p.Color.Count - c);
            Pars.Insert(r + 1, q);
        }

        /// <summary>Appends paragraph r + 1 to paragraph r.</summary>
        internal void Join(int r) {
            if (Pars[r].ImagePath != null || Pars[r + 1].ImagePath != null) {
                // an image takes no text: only an empty line beside it goes away
                if (Pars[r + 1].ImagePath == null && Pars[r + 1].Text.Length == 0) {
                    Pars.RemoveAt(r + 1);
                } else if (Pars[r].ImagePath == null && Pars[r].Text.Length == 0) {
                    Pars.RemoveAt(r);
                }
                return;
            }
            if (IsBreak(Pars[r])) {
                Pars.RemoveAt(r);               // a rule or page break goes away as a whole
                return;
            }
            if (IsBreak(Pars[r + 1])) {
                Pars.RemoveAt(r + 1);
                return;
            }
            if (Pars[r].Text.Length == 0 && Pars[r + 1].Text.Length > 0) {
                Pars.RemoveAt(r);               // an empty line goes: what follows keeps its own look
                return;
            }
            RichPar a = Own(r), b = Pars[r + 1];
            a.Text.Append(b.Text.ToString());
            a.Style.AddRange(b.Style);
            a.Color.AddRange(b.Color);
            Pars.RemoveAt(r + 1);
        }

        /// <summary>Puts copied paragraphs in at a position and moves it behind them.</summary>
        internal void Paste(ref int row, ref int col, List<RichPar> clip, RichDocument from) {
            if (from != this) {                 // links and footnotes are numbered per document
                List<RichPar> own = new List<RichPar>();
                for (int i = 0; i < clip.Count; i++) {
                    RichPar q = clip[i].Clone();
                    for (int c = 0; c < q.Style.Count; c++) {
                        int id = (q.Style[c] & ~(Note | IndexBit | CommentBit)) >> LinkShift;
                        if (id > 0) {
                            q.Style[c] = (q.Style[c] & (((1 << LinkShift) - 1) | Note | IndexBit | CommentBit)) | LinkId(from._links[id - 1]) << LinkShift;
                            _notes = _notes || (q.Style[c] & Note) != 0;
                        }
                    }
                    own.Add(q);
                }
                clip = own;
            }
            for (int i = 0; i < clip.Count; i++) {
                RichPar src = clip[i];
                if (src.ImagePath != null && Keeps(src)) {
                    RichPar image = src.Clone();
                    image.Epoch = _epoch;
                    if (Pars[row].ImagePath == null && Pars[row].Text.Length == 0) {
                        Pars[row] = image;
                    } else {
                        if (Pars[row].ImagePath == null && col < Pars[row].Text.Length) {
                            Split(row, col);
                        }
                        Pars.Insert(++row, image);
                    }
                    col = 0;
                    continue;
                }
                if (Pars[row].ImagePath != null) {
                    Pars.Insert(++row, New());          // text goes behind an image
                    col = 0;
                } else if (i > 0) {
                    Split(row, col);
                    row++;
                    col = 0;
                    if (Has(RichFeatures.Indent)) {
                        RichPar m = Own(row);
                        SetIndents(m, src.Left, src.Right, src.First);
                    }
                    if (Has(RichFeatures.TabStops)) {
                        Own(row).Tabs = src.Tabs;
                    }
                    if (Has(RichFeatures.ListStyles)) {
                        Own(row).ListStyle = src.ListStyle;
                    }
                    if (Has(RichFeatures.Layout)) {
                        RichPar n = Own(row);
                        n.Size = src.Size;
                        n.Align = src.Align;
                        n.Smooth = src.Smooth;
                        n.Pixels = src.Pixels;
                    }
                }
                RichPar p = Own(row);
                if (Has(RichFeatures.StyleNames) && (i > 0 || p.Text.Length == 0)) {
                    p.StyleName = src.StyleName;
                }
                if (i > 0 || p.Text.Length == 0) {      // a new or an empty line takes the kind of what comes
                    p.Kind = src.Kind;
                    p.Bullet = src.Bullet;
                    p.Number = src.Number;
                    p.Task = src.Task;
                    p.Depth = src.Depth;
                }
                p.Text.Insert(col, src.Text.ToString());
                p.Style.InsertRange(col, src.Style);
                p.Color.InsertRange(col, src.Color);
                col += src.Text.Length;
            }
        }

        /// <summary>The characters of paragraph r that a range from (r0, c0) to (r1, c1) covers.</summary>
        static void Span(RichPar p, int r, int r0, int c0, int r1, int c1, out int from, out int to) {
            from = r == r0 ? c0 : 0;
            to = r == r1 ? c1 : p.Text.Length;
        }

        /// <summary>Sets a style bit on a range, or clears it when every character has it.</summary>
        internal void ToggleStyle(int r0, int c0, int r1, int c1, int bit) {
            bool all = true;
            for (int r = r0; r <= r1 && all; r++) {
                int from, to;
                Span(Pars[r], r, r0, c0, r1, c1, out from, out to);
                for (int c = from; c < to && all; c++) {
                    all = (Pars[r].Style[c] & bit) != 0;
                }
            }
            for (int r = r0; r <= r1; r++) {
                RichPar p = Own(r);
                int from, to;
                Span(p, r, r0, c0, r1, c1, out from, out to);
                for (int c = from; c < to; c++) {
                    int other = bit == Superscript ? Subscript : bit == Subscript ? Superscript : 0;    // one excludes the other
                    p.Style[c] = all ? p.Style[c] & ~bit : (p.Style[c] | bit) & ~other;
                }
            }
        }

        /// <summary>Colours a range; -1 takes the colour off.</summary>
        internal void SetColor(int r0, int c0, int r1, int c1, int rgb) {
            for (int r = r0; r <= r1; r++) {
                RichPar p = Own(r);
                int from, to;
                Span(p, r, r0, c0, r1, c1, out from, out to);
                for (int c = from; c < to; c++) {
                    p.Color[c] = rgb;
                }
            }
        }

        /// <summary>The style bits of a background colour (the nearest of the 256 colour table; -1: none).</summary>
        internal static int BackBits(int rgb) {
            return rgb >= 0 ? (ColorModels.Nearest(rgb) + 1) << BgShift : 0;
        }

        /// <summary>Gives a range a background colour; -1 takes it off.</summary>
        internal void SetBack(int r0, int c0, int r1, int c1, int rgb) {
            int bits = BackBits(rgb);
            for (int r = r0; r <= r1; r++) {
                RichPar p = Own(r);
                int from, to;
                Span(p, r, r0, c0, r1, c1, out from, out to);
                for (int c = from; c < to; c++) {
                    p.Style[c] = (p.Style[c] & ~BgMask) | bits;
                }
            }
        }

        /// <summary>Makes a range a link to an address (null or empty removes the link).</summary>
        internal void SetLink(int r0, int c0, int r1, int c1, string url) {
            int id = LinkId(url);
            for (int r = r0; r <= r1; r++) {
                RichPar p = Own(r);
                int from, to;
                Span(p, r, r0, c0, r1, c1, out from, out to);
                for (int c = from; c < to; c++) {
                    if ((p.Style[c] & Note) == 0) {
                        p.Style[c] = (p.Style[c] & ((1 << LinkShift) - 1)) | (id << LinkShift);
                    }
                }
            }
        }

        /// <summary>Turns paragraphs into a list (bullets or numbers), or back when all are items already; table rows stay.</summary>
        internal void ToggleList(int r0, int r1, bool numbered) {
            bool all = true;
            for (int r = r0; r <= r1; r++) {
                all = all && (numbered ? Pars[r].Number : Pars[r].Bullet) && !Pars[r].Table;
            }
            for (int r = r0; r <= r1; r++) {
                if (!Pars[r].Table) {
                    RichPar p = Own(r);
                    p.Bullet = !all && !numbered;
                    p.Number = !all && numbered;
                }
            }
        }

        /// <summary>A list item becomes a plain paragraph.</summary>
        internal void LeaveList(int r) {
            RichPar p = Own(r);
            p.Bullet = false;
            p.Number = false;
        }

        /// <summary>Moves a list item deeper or back (0 to 6).</summary>
        internal void Indent(int r, int by) {
            RichPar p = Own(r);
            p.Depth = Math.Max(0, Math.Min(6, p.Depth + by));
        }

        /// <summary>Ticks or unticks the box of a task item.</summary>
        internal void ToggleTask(int r) {
            RichPar p = Own(r);
            p.Task = 3 - p.Task;
        }

        /// <summary>Sets size, alignment and grey steps of paragraph p; needs the Layout feature.</summary>
        public void SetParagraph(int p, int size, RichAlign align, bool smooth) {
            if (!Has(RichFeatures.Layout)) {
                return;
            }
            RichPar q = Own(p);
            q.Size = size >= 2 && !q.Table ? size : 1;
            q.Align = q.Table ? RichAlign.Left : align;
            q.Smooth = smooth;
            Version++;
        }

        /// <summary>Makes paragraph p of a kind; a heading, quote, rule or code line is no list item. A rule goes behind a
        /// paragraph that has text. Table rows keep theirs. Returns the paragraph that got the kind.</summary>
        internal int SetKindAt(int p, RichKind kind) {
            if (!Has(RichFeatures.Blocks) || kind == RichKind.Page || Pars[p].Table || Pars[p].ImagePath != null) {
                return p;
            }
            if (kind == RichKind.Rule && Pars[p].Text.Length > 0) {
                Pars.Insert(++p, New());
            }
            RichPar q = Own(p);
            q.Kind = (int)kind;
            if (kind != RichKind.Text) {
                q.Bullet = false;
                q.Number = false;
                q.Task = 0;
                q.Depth = 0;
            }
            return p;
        }

        /// <summary>Puts the paragraphs of a Markdown text in before paragraph at (ParagraphCount: at the end); returns how
        /// many. What the features do not know is left out as in SetMarkdown.</summary>
        internal int InsertMarkdown(int at, string md) {
            RichDocument part = new RichDocument();
            part._features = _features;
            part.SetMarkdown(md);
            for (int i = 0; i < part.Pars.Count; i++) {
                RichPar q = part.Pars[i];
                q.Epoch = _epoch;
                for (int c = 0; c < q.Style.Count; c++) {          // the addresses of links are numbered per document
                    int id = (q.Style[c] & ~(Note | IndexBit | CommentBit)) >> LinkShift;
                    if (id > 0) {
                        q.Style[c] = (q.Style[c] & (((1 << LinkShift) - 1) | Note | IndexBit | CommentBit)) | LinkId(part._links[id - 1]) << LinkShift;
                        _notes = _notes || (q.Style[c] & Note) != 0;
                    }
                }
                Pars.Insert(at + i, q);
            }
            return part.Pars.Count;
        }

        /// <summary>Takes count paragraphs from at on out; one empty paragraph stays when none would be left.</summary>
        internal void RemoveParagraphs(int at, int count) {
            Pars.RemoveRange(at, count);
            if (Pars.Count == 0) {
                Pars.Add(New());
            }
        }

        /// <summary>Sets what the big text of a paragraph is drawn with.</summary>
        internal void SetPixels(int r, PixelRaster? pixels) {
            Own(r).Pixels = pixels;
        }

        /// <summary>A table row of one paragraph with a text without attributes, put in at a place.</summary>
        void TableRow(int at, string text) {
            RichPar q = New();
            q.Table = true;
            AppendPlain(q, text);
            Pars.Insert(at, q);
        }

        /// <summary>Puts a table of rows by cols cells (a header row, a separator row and rows - 1 empty rows) in at a paragraph.</summary>
        internal void InsertTable(int at, int cols, int rows) {
            cols = Math.Max(1, Math.Min(12, cols));
            rows = Math.Max(1, Math.Min(100, rows));
            for (int i = 0; i < rows + 1; i++) {
                string cell = i == 1 ? "---" : "   ";
                string text = "|";
                for (int c = 0; c < cols; c++) {
                    text += (i == 1 ? "-" : " ") + cell + (i == 1 ? "-" : " ") + "|";
                }
                TableRow(at + i, text);
            }
        }

        /// <summary>Puts an empty row in with the cell widths that the bars of another row give.</summary>
        internal void AddRow(int at, List<int> bars) {
            string text = "|";
            for (int c = 0; c + 1 < bars.Count; c++) {
                text += new string(' ', Math.Max(1, bars[c + 1] - bars[c] - 1)) + "|";
            }
            TableRow(at, text);
        }

        /// <summary>The rows a to b of the table around a row and the width of its widest cell per column.</summary>
        int[] CellWidths(int row, out int a, out int b) {
            a = row;
            b = row;
            while (a > 0 && Pars[a - 1].Table) {
                a--;
            }
            while (b + 1 < Pars.Count && Pars[b + 1].Table) {
                b++;
            }
            int cols = 0;
            for (int r = a; r <= b; r++) {
                cols = Math.Max(cols, Bars(Pars[r]).Count - 1);
            }
            int[] width = new int[Math.Max(1, cols)];
            for (int r = a; r <= b; r++) {
                List<int> bars = Bars(Pars[r]);
                for (int c = 0; c + 1 < bars.Count; c++) {
                    width[c] = Math.Max(width[c], bars[c + 1] - bars[c] - 1);
                }
            }
            return width;
        }

        /// <summary>True when every cell of the table around a row is as wide as its column.</summary>
        internal bool TableAligned(int row) {
            int a, b;
            int[] width = CellWidths(row, out a, out b);
            for (int r = a; r <= b; r++) {
                List<int> bars = Bars(Pars[r]);
                for (int c = 0; c + 1 < bars.Count; c++) {
                    if (bars[c + 1] - bars[c] - 1 < width[c]) {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Pads the cells of the table around a row to equal widths per column (separator rows with dashes).</summary>
        internal void AlignTable(int row) {
            int a, b;
            int[] width = CellWidths(row, out a, out b);
            for (int r = a; r <= b; r++) {
                RichPar q = Own(r);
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
        }
    }
}
