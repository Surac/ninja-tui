// The layout of a RichDocument: paragraphs wrapped at blanks to a width, aligned (also justified, with big-font
// characters of their own widths) and drawn into a rectangle from any line on.
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>One visual line of a RichLayout: a stretch of a paragraph and the columns of its characters.</summary>
    internal sealed class RichLine {
        public int Par, At, Length, Indent;
        public int Height;                              // screen rows of the text
        public int Lead, Tail;                          // rows of sheet above and below it (pages)
        public int Page;                                // the sheet it stands on, from 0 (pages)
        public int Gap, After;                          // empty rows of text above and below, to get past floating images
        public int Shift, Span;                         // beside a floating image: the first column and the columns of the line's stretch (Span 0: all)
        public bool Shared;                             // the next line stands on the same rows: this one takes none
        public int Down;                                // of a shared line: the rows from there to its text
        /// <summary>The rows the line takes, the sheet's around it included.</summary>
        public int Rows {
            get { return Shared ? 0 : Lead + Gap + Height + Tail + After; }
        }
        /// <summary>The rows above the line's text.</summary>
        public int Top {
            get { return Shared ? Down : Lead + Gap; }
        }
        public int[] X;                                 // column of each character from the text's start, and of the end
        public bool Hyphen;                             // it ends inside a word: a hyphen follows its last character
        public int Target = -1;                         // of a line of a contents or index block: the first paragraph it names
        public RichEntry Entry;                         // and what it shows
        public RichPar Own;                             // a line outside the text (a footnote): its paragraph
        public List<RichLine> Notes;                    // the footnotes drawn below this line, the rule above them first
        public int NoteAt;                              // the rows from the line's text to the rule
    }

    /// <summary>The sheets a text is shown on: size and margins in cells, and the header and footer of every sheet.</summary>
    public sealed class RichPageSetup {
        /// <summary>Columns of the sheet, the margins included.</summary>
        public int Columns { get; set; } = 80;
        /// <summary>Rows of the sheet, the margins included.</summary>
        public int Rows { get; set; } = 60;
        /// <summary>The left margin in columns.</summary>
        public int Left { get; set; } = 8;
        /// <summary>The right margin in columns.</summary>
        public int Right { get; set; } = 8;
        /// <summary>The top margin in rows; the header stands in its middle row.</summary>
        public int Top { get; set; } = 3;
        /// <summary>The bottom margin in rows; the footer stands in its middle row.</summary>
        public int Bottom { get; set; } = 3;
        /// <summary>The text of every sheet's header; {page} and {pages} stand for the numbers.</summary>
        public string Header { get; set; } = "";
        /// <summary>The text of every sheet's footer; {page} and {pages} stand for the numbers.</summary>
        public string Footer { get; set; } = "{page}";

        /// <summary>Columns of the text between the margins.</summary>
        internal int TextColumns {
            get { return Math.Max(8, Columns - Left - Right); }
        }

        /// <summary>Rows of text on a sheet.</summary>
        internal int TextRows {
            get { return Math.Max(1, Rows - Top - Bottom); }
        }
    }

    /// <summary>The lines of a paragraph at one width and what they were made from: an unchanged paragraph keeps them.</summary>
    internal sealed class RichWrapped {
        public readonly int Width;
        readonly int _size, _left, _right, _first, _depth, _kind, _rows, _room, _note, _space;
        readonly RichAlign _align;
        readonly bool _bullet, _number, _table;
        readonly string _text, _label, _image;
        readonly int[] _style;
        readonly RichTab[] _tabs;
        public RichLine[] Lines;

        /// <summary>Remembers what the lines are made from.</summary>
        public RichWrapped(RichPar p, int width) {
            Width = width;
            _size = p.Size;
            _align = p.Align;
            _left = p.Left;
            _right = p.Right;
            _first = p.First;
            _depth = p.Depth;
            _kind = p.Kind;
            _rows = p.ImageRows;
            _room = p.LabelRoom;
            _note = p.FirstNote;
            _space = p.LineSpace;
            _bullet = p.Bullet;
            _number = p.Number;
            _table = p.Table;
            _label = p.Label;
            _image = p.ImagePath;
            _text = p.Text.ToString();
            _style = p.Style.ToArray();
            _tabs = p.Tabs;
        }

        /// <summary>True when the lines still fit the paragraph.</summary>
        public bool Fits(RichPar p) {
            return _size == p.Size && _align == p.Align && _left == p.Left && _right == p.Right && _first == p.First
                && _depth == p.Depth && _kind == p.Kind && _rows == p.ImageRows && _room == p.LabelRoom && _note == p.FirstNote && _space == p.LineSpace && _bullet == p.Bullet && _number == p.Number
                && _table == p.Table && _label == p.Label && _image == p.ImagePath && _tabs == p.Tabs
                && p.Text.Equals(_text.AsSpan()) && CollectionsMarshal.AsSpan(p.Style).SequenceEqual(_style);
        }
    }

    /// <summary>A RichDocument wrapped to a width: its visual lines, and drawing them into a rectangle from any line on.
    /// RichMemo adds caret and selection; printing or a preview draws a document with this alone.</summary>
    public sealed class RichLayout {
        RichDocument _doc;
        int _width = -1, _version = -1;
        internal readonly List<RichLine> Lines = new List<RichLine>();

        /// <summary>The layout of a document.</summary>
        public RichLayout(RichDocument document) {
            _doc = document;
        }

        /// <summary>The document that is laid out.</summary>
        public RichDocument Document {
            get { return _doc; }
            set {
                _doc = value;
                _version = -1;
            }
        }

        /// <summary>Draws what an image block shows: the screen, its rectangle, the path and the text (null: a frame with
        /// the text). Drawing is clipped to what is in view.</summary>
        public Action<Screen, Rect, string, string> DrawImage { get; set; }

        /// <summary>Draws what is in a frame (see RichMemo.DrawFrame).</summary>
        public Action<Screen, RichPageFrame, Rect> DrawFrame { get; set; }

        readonly List<int> _sheetTops = new List<int>();    // the row each sheet starts on, counted from the first line
        int _topsVersion = -1, _topsWidth = -1;

        /// <summary>The row of the text a sheet starts on (pages).</summary>
        internal int SheetTop(int page) {
            if (_topsVersion != _version || _topsWidth != _width) {
                _topsVersion = _version;
                _topsWidth = _width;
                _sheetTops.Clear();
                int rows = 0;
                for (int k = 0; k < Lines.Count; k++) {
                    if (Lines[k].Rows > 0 && Lines[k].Lead > 0 && _sheetTops.Count <= Lines[k].Page) {
                        while (_sheetTops.Count < Lines[k].Page) {
                            _sheetTops.Add(rows);
                        }
                        _sheetTops.Add(rows + Lines[k].Lead - (_setup != null ? _setup.Top : 0));
                    }
                    rows += Lines[k].Rows;
                }
            }
            if (_sheetTops.Count == 0) {
                return 0;
            }
            return _sheetTops[Math.Clamp(page, 0, _sheetTops.Count - 1)];
        }

        /// <summary>Draws the frames over the text: the sheets' left edge at column left, the text's first row at screen
        /// row origin. The selected one shows its corners, the lower right one sizes it.</summary>
        internal void DrawFrames(Screen s, Theme t, int left, int origin, int selected) {
            if (_setup == null) {
                return;
            }
            Rect clip = s.Clip;
            int[] order = _doc.FrameOrder();
            for (int n = 0; n < order.Length; n++) {
                int i = order[n];
                RichPageFrame f = _doc.PageFrames[i];
                for (int page = f.Master ? 0 : f.Page; page < _pageCount && (f.Master || page == f.Page); page++) {
                    if (!_doc.StandsOn(f, page)) {
                        continue;
                    }
                    Rect r = new Rect(left + f.Column, origin + SheetTop(page) + f.Row, f.Width, f.Height);
                    int x = Math.Max(clip.X, r.X), y = Math.Max(clip.Y, r.Y);
                    int w = Math.Min(clip.X + clip.W, r.X + r.W) - x, h = Math.Min(clip.Y + clip.H, r.Y + r.H) - y;
                    if (w <= 0 || h <= 0) {
                        continue;
                    }
                    s.Clip = new Rect(x, y, w, h);
                    if (DrawFrame != null) {
                        s.Fill(r, ' ', t.Input);
                        DrawFrame(s, f.Clone(), r);
                    } else {
                        s.Fill(r, ' ', t.Input);
                        if (r.W >= 2 && r.H >= 2) {
                            s.Frame(r, t.Input, false);
                        }
                        string label = f.Data.Length > r.W - 2 ? Hot.Shorten(f.Data, Math.Max(0, r.W - 2)) : f.Data;
                        s.Text(r.X + 1, r.Y + r.H / 2, label, t.Input);
                    }
                    if (i == selected) {
                        byte a = t.ListSel;
                        s.Put(r.X, r.Y, s.Ascii ? '#' : '■', a);
                        s.Put(r.X + r.W - 1, r.Y, s.Ascii ? '#' : '■', a);
                        s.Put(r.X, r.Y + r.H - 1, s.Ascii ? '#' : '■', a);
                        s.Put(r.X + r.W - 1, r.Y + r.H - 1, s.Ascii ? '+' : '◢', a);
                    }
                    s.Clip = clip;
                }
            }
            s.Clip = clip;
        }

        /// <summary>Keeps the frames of a sheet free of text; text coordinates, with a blank column beside each.</summary>
        void Surround(RichFrame text, int page) {
            for (int i = 0; i < _doc.PageFrames.Length; i++) {
                RichPageFrame f = _doc.PageFrames[i];
                if (f.Wrap && _doc.StandsOn(f, page)) {
                    text.Exclude.Add(new Rect(f.Column - _setup.Left - 1, f.Row - _setup.Top, f.Width + 2, f.Height));
                }
            }
        }

        /// <summary>True when something kept free stands in these rows.</summary>
        static bool Occupied(RichFrame text, int row, int height) {
            for (int i = 0; i < text.Exclude.Count; i++) {
                Rect e = text.Exclude[i];
                if (e.Y < row + height && e.Y + e.H > row && e.X < text.Width && e.X + e.W > 0) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The number of visual lines of the last Wrap.</summary>
        public int LineCount {
            get { return Lines.Count; }
        }

        /// <summary>The screen rows of visual line k (a big-font line takes several).</summary>
        public int RowsOf(int k) {
            return Lines[k].Height;
        }

        /// <summary>The paragraph visual line k belongs to.</summary>
        public int ParagraphOf(int k) {
            return Lines[k].Par;
        }

        RichPageSetup _setup;
        int _pageCount = 1;

        /// <summary>The sheets the text is shown on; null: one endless page. Set it again after changing its values.</summary>
        public RichPageSetup Pages {
            get { return _setup; }
            set {
                _setup = value;
                _version = -1;
            }
        }

        /// <summary>The number of sheets of the last Wrap (1 without Pages).</summary>
        public int PageCount {
            get { return _pageCount; }
        }

        /// <summary>The sheet a paragraph starts on, from 1, as of the last Wrap.</summary>
        public int PageOf(int paragraph) {
            for (int k = 0; k < Lines.Count; k++) {
                if (Lines[k].Par >= paragraph) {
                    return Lines[k].Page + 1;
                }
            }
            return _pageCount;
        }

        /// <summary>Shares the lines out on sheets: each gets the rows of sheet above and below it. A line that does not
        /// fit starts the next sheet, a page break paragraph ends one.</summary>
        void Paginate() {
            _pageCount = 1;
            for (int k = 0; k < Lines.Count; k++) {
                Lines[k].Lead = 0;
                Lines[k].Tail = 0;
                Lines[k].Page = 0;
                Lines[k].Notes = null;
            }
            if (Lines.Count == 0) {
                return;
            }
            List<RichLine> notes = new List<RichLine>();
            if (_setup == null) {
                for (int k = 0; k < Lines.Count; k++) {
                    NoteLines(Lines[k], _width, notes);
                }
                Close(Lines[Lines.Count - 1], notes, 0);
                return;
            }
            int page = 0, used = 0;
            Lines[0].Lead = _setup.Top;
            for (int k = 0; k < Lines.Count; k++) {
                RichLine line = Lines[k];
                bool broken = k > 0 && _doc.Pars[Lines[k - 1].Par].Kind == (int)RichKind.Page;
                int held = notes.Count;
                NoteLines(line, _width, notes);
                if (used > 0 && (broken || used + line.Height + RowsOf(notes) > _setup.TextRows)) {
                    List<RichLine> next = new List<RichLine>();
                    notes.RemoveRange(held, notes.Count - held);
                    Close(Lines[k - 1], notes, used);
                    notes = next;
                    NoteLines(line, _width, notes);
                    line.Lead = 1 + _setup.Top;             // one row between the sheets
                    page++;
                    used = 0;
                }
                line.Page = page;
                used += line.Height;
            }
            Close(Lines[Lines.Count - 1], notes, used);
            _pageCount = page + 1;
        }

        /// <summary>Adds the lines of the footnotes that stand in a line's characters, at a width of the view; the first ones
        /// bring the rule above them.</summary>
        internal void NoteLines(RichLine line, int width, List<RichLine> notes) {
            if (line.Own != null) {
                return;
            }
            RichPar p = _doc.Pars[line.Par];
            for (int c = line.At; c < line.At + line.Length; c++) {
                if ((p.Style[c] & RichDocument.Note) == 0) {
                    continue;
                }
                if (notes.Count == 0) {
                    RichPar rule = new RichPar();
                    rule.Kind = (int)RichKind.Rule;
                    notes.Add(MakeLine(rule, line.Par, 0, 0, width - 2, 0));
                    notes[0].Own = rule;
                }
                RichPar q = _doc.NotePar(p.Style[c], RichDocument.NoteNumber(p, c), _ascii);
                int at = 0, n = q.Text.Length;
                do {
                    int indent, w;
                    Margins(q, at, width - 2, out indent, out w);
                    int end = Break(q, at, w, indent, _doc.Hyphenator);
                    RichLine l = MakeLine(q, line.Par, at, end - at, w, indent);
                    l.Own = q;
                    notes.Add(l);
                    at = end;
                } while (at < n);
            }
        }

        /// <summary>The rows of footnote lines.</summary>
        internal static int RowsOf(List<RichLine> notes) {
            int rows = 0;
            for (int i = 0; i < notes.Count; i++) {
                rows += notes[i].Height;
            }
            return rows;
        }

        /// <summary>Ends a sheet (or the text) after a line whose sheet has used rows of text above and including it: the
        /// footnotes go to the foot of the sheet, or below the text.</summary>
        void Close(RichLine last, List<RichLine> notes, int used) {
            int rows = RowsOf(notes);
            int free = _setup == null ? rows : Math.Max(rows, _setup.TextRows - used);
            last.Tail = free + (_setup == null ? 0 : _setup.Bottom);
            last.NoteAt = last.Height + last.After + free - rows;
            last.Notes = rows == 0 ? null : notes;
        }

        bool _ascii;        // the screen drawn last shows ASCII: footnote numbers in their own lines are plain

        /// <summary>Draws the rows of sheet around a line that starts at screen row y: the sheet from column left, what lies
        /// beside and between sheets shaded, the header and footer in the margins.</summary>
        internal void DrawSheet(Screen s, Theme t, RichLine l, Rect area, int left, int y) {
            for (int row = 0; row < l.Rows; row++) {
                s.Fill(new Rect(area.X, y + row, area.W, 1), s.Ascii ? '.' : '░', t.Desktop);
                if (row >= (l.Lead > _setup.Top ? l.Lead - _setup.Top : 0)) {
                    s.Fill(new Rect(left, y + row, _setup.Columns, 1), ' ', t.Input);
                }
            }
            if (l.Lead >= _setup.Top && _setup.Top > 0) {
                DrawMargin(s, t, _setup.Header, l.Page, left, y + l.Lead - _setup.Top + _setup.Top / 2);
            }
            if (l.Tail >= _setup.Bottom && _setup.Bottom > 0) {
                DrawMargin(s, t, _setup.Footer, l.Page, left, y + l.Rows - _setup.Bottom + _setup.Bottom / 2);
            }
        }

        /// <summary>Draws a header or footer centred between the side margins of the sheet.</summary>
        void DrawMargin(Screen s, Theme t, string text, int page, int left, int y) {
            if (string.IsNullOrEmpty(text)) {
                return;
            }
            string shown = text.Replace("{pages}", _pageCount.ToString()).Replace("{page}", (page + 1).ToString());
            int room = _setup.TextColumns;
            if (shown.Length > room) {
                shown = Hot.Shorten(shown, room);
            }
            s.Text(left + _setup.Left + (room - shown.Length) / 2, y, shown, t.Input);
        }

        /// <summary>Wraps each paragraph at blanks to a width (one column of margin on both sides included) and aligns it.</summary>
        public void Wrap(int width) {
            if (_width == width && _version == _doc.Version) {
                return;
            }
            _width = width;
            _version = _doc.Version;
            Lines.Clear();
            _doc.Renumber();
            // floating images make a line's room depend on the lines above it: then the lines are placed row by row,
            // on their sheets as they come
            bool framed = _setup != null && _doc.HasWrappingFrames;
            bool floating = framed;
            for (int i = 0; i < _doc.Pars.Count && !floating; i++) {
                floating = _doc.Pars[i].ImagePath != null && _doc.Pars[i].ImageFloat != RichFloat.None;
            }
            RichFrame text = new RichFrame(width - 2, int.MaxValue);     // its Exclude: the floating images still beside the text
            int row = 0, page = 0, floor = 0, lead = floating && _setup != null ? _setup.Top : 0;
            _pageCount = 1;
            if (framed) {
                Surround(text, 0);
            }
            List<RichLine> notes = new List<RichLine>();    // the footnotes of the sheet so far (floating images)
            bool full = false;                              // the next line and its footnotes need another sheet
            for (int i = 0; i < _doc.Pars.Count; i++) {
                RichPar p = _doc.Pars[i];
                int n = p.Text.Length, at = 0;
                bool image = p.ImagePath != null && p.ImageFloat != RichFloat.None;
                bool flows = p.ImagePath == null && !p.Table && !RichDocument.IsBreak(p);
                if (floating) {
                    for (int f = text.Exclude.Count - 1; f >= 0; f--) {
                        if (text.Exclude[f].Y + text.Exclude[f].H <= row) {
                            text.Exclude.RemoveAt(f);
                        }
                    }
                }
                if (floating) {
                    // one line after the other: find its rows and the stretches beside the images that are free there
                    full = _setup != null && i > 0 && _doc.Pars[i - 1].Kind == (int)RichKind.Page;    // a page break ends the sheet
                    int entry = 0;
                    bool more = true;
                    List<RichEntry> entries = RichDocument.IsDirectory(p) ? _doc.EntriesOf(p) : null;
                    while (more) {
                        int gap = 0, height = p.ImagePath != null ? p.ImageRows : p.Size + p.LineSpace;
                        if (!flows && !image) {
                            gap = Math.Max(0, floor - row);                 // a block goes below the images
                            text.Exclude.Clear();
                            if (framed) {
                                Surround(text, page);
                            }
                        }
                        int wide = 0, left = 0;
                        if (image) {
                            if (_setup != null) {
                                height = Math.Min(height, _setup.TextRows);
                            }
                            wide = Math.Max(1, Math.Min(p.ImageWidth, width - 2));
                            left = p.ImageFloat == RichFloat.Right ? width - 2 - wide : p.ImageFloat == RichFloat.Column ? Math.Min(p.ImageColumn, width - 2 - wide) : 0;
                            for (int f = 0; f < text.Exclude.Count; f++) {  // below an image that stands in the way
                                Rect e = text.Exclude[f];
                                if (e.Y < row + gap + height && e.Y + e.H > row + gap && e.X < left + wide && e.X + e.W > left) {
                                    gap = e.Y + e.H - row;
                                    f = -1;
                                }
                            }
                        }
                        if (framed && !image && !RichDocument.IsBreak(p)) {
                            // the first rows from here on with room beside or below the frames
                            int below = gap;
                            while (row + below + height <= _setup.TextRows && (flows ? text.Exclude.Count > 0 && Fitting(text, row + below, height, p, at, _doc.Hyphenator).Count == 0 : Occupied(text, row + below, height))) {
                                below++;
                            }
                            if (row + below + height <= _setup.TextRows || row > 0) {
                                gap = below;
                            } else {
                                text.Exclude.Clear();       // no room on a whole sheet: the text lies under its frames
                            }
                        }
                        if (_setup != null && row > 0 && (full || row + gap + height + RowsOf(notes) > _setup.TextRows)) {
                            full = false;
                            // the next sheet: the line before closes this one
                            RichLine last = Lines[Lines.Count - 1];
                            if (last.Shared) {
                                last.Shared = false;
                                last.Lead = 0;
                                last.Gap = last.Down;
                                row += last.Down + last.Height;
                            }
                            last.After = 0;
                            Close(last, notes, row);
                            notes = new List<RichLine>();
                            lead = 1 + _setup.Top;                          // one row between the sheets
                            page++;
                            row = 0;
                            floor = 0;
                            text.Exclude.Clear();
                            if (framed) {
                                Surround(text, page);
                            }
                            continue;
                        }
                        List<Rect> free = null;
                        if (flows && text.Exclude.Count > 0) {
                            free = Fitting(text, row + gap, height, p, at, _doc.Hyphenator);
                            if (free.Count == 0) {
                                int next = int.MaxValue;                    // nothing free: below the first image that ends
                                for (int f = 0; f < text.Exclude.Count; f++) {
                                    next = Math.Min(next, text.Exclude[f].Y + text.Exclude[f].H);
                                }
                                gap = Math.Max(1, next - row);
                                if (_setup != null && row + gap + height > _setup.TextRows) {
                                    gap = Math.Max(1, _setup.TextRows - row);
                                }
                                // the rows passed over belong to the line that comes
                                RichLine before = Lines[Lines.Count - 1];
                                if (before.Shared) {
                                    before.Shared = false;
                                    before.Lead = lead;
                                    before.Gap = before.Down - lead;
                                    row += before.Down - lead + before.Height;
                                    lead = 0;
                                    gap = Math.Max(0, gap - (before.Gap + before.Height));
                                }
                                before.After += gap;
                                row += gap;
                                for (int f = text.Exclude.Count - 1; f >= 0; f--) {
                                    if (text.Exclude[f].Y + text.Exclude[f].H <= row) {
                                        text.Exclude.RemoveAt(f);
                                    }
                                }
                                continue;
                            }
                        }
                        int first = Lines.Count;
                        if (image) {
                            RichLine l = MakeLine(i, 0, 0, wide, 0);
                            l.Height = height;
                            l.Shift = left;
                            l.Span = wide;
                            l.Shared = true;
                            l.Down = lead + gap;
                            l.Page = page;
                            Lines.Add(l);
                            text.Exclude.Add(new Rect(left - 1, row + gap, wide + 2, height));     // a blank column to the text
                            floor = Math.Max(floor, row + gap + height);
                            break;
                        }
                        for (int k = 0; k < (free == null ? 1 : free.Count); k++) {
                            int stretch = free == null ? width - 2 : free[k].W, indent = 0, w = stretch, end = 0;
                            RichLine l;
                            if (entries != null) {
                                l = MakeLine(i, 0, 0, stretch, 0);
                                l.Entry = entry < entries.Count ? entries[entry] : null;
                                l.Target = l.Entry != null ? l.Entry.Paragraphs[0] : -1;
                                entry++;
                                more = entry < entries.Count;
                            } else {
                                if (p.ImagePath == null) {
                                    Margins(p, at, stretch, out indent, out w);
                                    if (free != null && (indent >= stretch || at < n && CharWidth(p, at) > w) && (k + 1 < free.Count || Lines.Count > first)
                                        || Lines.Count > first && stretch < width - 2 && Splits(p, at, w, indent, _doc.Hyphenator)) {
                                        continue;
                                    }
                                    end = Break(p, at, w, indent, _doc.Hyphenator);
                                }
                                l = MakeLine(i, at, p.ImagePath != null ? 0 : end - at, w, indent);
                                int held = notes.Count;
                                NoteLines(l, width, notes);
                                if (_setup != null && notes.Count > held && row > 0 && Lines.Count == first && row + gap + height + RowsOf(notes) > _setup.TextRows) {
                                    notes.RemoveRange(held, notes.Count - held);
                                    full = true;            // the same line again, on the next sheet
                                    break;
                                }
                                at = end;
                                more = p.ImagePath == null && (at < n || at == n && n > 0 && p.Text[n - 1] == '\n' && l.Length > 0);
                            }
                            if (free != null) {
                                l.Shift = free[k].X;
                                l.Span = stretch;
                            }
                            l.Page = page;
                            l.Shared = true;
                            l.Down = lead + gap;
                            Lines.Add(l);
                            if (!more) {
                                break;
                            }
                        }
                        if (Lines.Count > first) {                          // the last on these rows moves the text down
                            RichLine l = Lines[Lines.Count - 1];
                            l.Shared = false;
                            l.Lead = lead;
                            l.Gap = gap;
                            row += gap + l.Height;
                            lead = 0;
                            for (int f = text.Exclude.Count - 1; f >= 0; f--) {
                                if (text.Exclude[f].Y + text.Exclude[f].H <= row) {
                                    text.Exclude.RemoveAt(f);
                                }
                            }
                        }
                    }
                    continue;
                }
                if (RichDocument.IsDirectory(p)) {
                    List<RichEntry> entries = _doc.EntriesOf(p);
                    for (int h = 0; h < Math.Max(1, entries.Count); h++) {
                        RichLine entry = MakeLine(i, 0, 0, width - 2, 0);
                        entry.Entry = h < entries.Count ? entries[h] : null;
                        entry.Target = entry.Entry != null ? entry.Entry.Paragraphs[0] : -1;
                        Lines.Add(entry);
                    }
                    continue;
                }
                RichWrapped cached = p.Wrapped != null && p.Wrapped.Width == width ? p.Wrapped : p.Wrapped2 != null && p.Wrapped2.Width == width ? p.Wrapped2 : null;
                if (cached != null && cached.Fits(p)) {
                    for (int k = 0; k < cached.Lines.Length; k++) {
                        cached.Lines[k].Par = i;            // paragraphs before it may have come or gone
                        cached.Lines[k].After = 0;          // what floating images gave it before is gone
                        cached.Lines[k].Gap = 0;
                        Lines.Add(cached.Lines[k]);
                    }
                    continue;
                }
                int from = Lines.Count;
                do {
                    int indent, w;
                    Margins(p, at, width - 2, out indent, out w);
                    int end = Break(p, at, w, indent, _doc.Hyphenator);
                    Lines.Add(MakeLine(i, at, end - at, w, indent));
                    at = end;
                } while (at < n || at == n && n > 0 && p.Text[n - 1] == '\n' && Lines[Lines.Count - 1].Length > 0);
                RichWrapped made = new RichWrapped(p, width);
                made.Lines = new RichLine[Lines.Count - from];
                Lines.CopyTo(from, made.Lines, 0, made.Lines.Length);
                if (p.Wrapped != null && p.Wrapped.Width != width) {
                    p.Wrapped2 = p.Wrapped;
                }
                p.Wrapped = made;
            }
            if (!floating) {
                Paginate();
                return;
            }
            // the text ends below every image, and the last sheet is filled
            RichLine end_ = Lines[Lines.Count - 1];
            if (end_.Shared) {
                end_.Shared = false;
                end_.Lead = lead;
                end_.Gap = end_.Down - lead;
                row += end_.Gap + end_.Height;
            }
            end_.After = Math.Max(0, floor - row);
            _pageCount = page + 1;
            Close(end_, notes, row + end_.After);
        }

        /// <summary>Wraps to the rectangle's width and draws the lines from firstLine on, as far as whole or part of them fit.</summary>
        public void Draw(Screen s, Theme t, Rect r, int firstLine) {
            Wrap(_setup != null ? _setup.TextColumns + 2 : r.W);
            s.Fill(r, ' ', t.Input);
            Rect clip = s.Clip;
            int x = Math.Max(clip.X, r.X), y = Math.Max(clip.Y, r.Y);
            s.Clip = new Rect(x, y, Math.Max(0, Math.Min(clip.X + clip.W, r.X + r.W) - x), Math.Max(0, Math.Min(clip.Y + clip.H, r.Y + r.H) - y));
            int from = Math.Max(0, Math.Min(firstLine, Lines.Count - 1)), row = 0;
            while (from > 0 && Lines[from - 1].Shared) {
                from--;
            }
            if (_setup != null) {               // the sheets first: lines beside each other share their rows
                for (int k = from; k < Lines.Count && row < r.H; k++) {
                    DrawSheet(s, t, Lines[k], r, r.X, r.Y + row);
                    row += Lines[k].Rows;
                }
            }
            row = 0;
            for (int k = from; k < Lines.Count && row < r.H; k++) {
                DrawLine(s, t, Lines[k], r.X + (_setup != null ? _setup.Left - 1 : 0), _setup != null ? _setup.TextColumns + 2 : r.W, r.Y + row + Lines[k].Top, r.X, new Seal(), false, 0, 0, 0, 0);
                row += Lines[k].Rows;
            }
            row = 0;                            // images that start above the first line reach into view
            for (int k = from - 1; k >= 0 && row > -200; k--) {
                row -= Lines[k].Rows;
                RichPar p = _doc.Pars[Lines[k].Par];
                if (p.ImagePath != null && p.ImageFloat != RichFloat.None && row + Lines[k].Top + Lines[k].Height > 0) {
                    DrawLine(s, t, Lines[k], r.X + (_setup != null ? _setup.Left - 1 : 0), _setup != null ? _setup.TextColumns + 2 : r.W, r.Y + row + Lines[k].Top, r.X, new Seal(), false, 0, 0, 0, 0);
                }
            }
            if (_setup != null) {               // the frames lie over the sheets and their text
                int above = 0;
                for (int k = 0; k < from; k++) {
                    above += Lines[k].Rows;
                }
                DrawFrames(s, t, r.X, r.Y - above, -1);
            }
            s.Clip = clip;
        }

        const int MinText = 8;      // columns the indents leave for the text where the width allows it

        /// <summary>Indent of the text of the line that starts at character at, and the columns left for it: bullets take two
        /// columns, numbers three, then the paragraph's indents, which give way in a narrow view.</summary>
        internal static void Margins(RichPar p, int at, int width, out int indent, out int text) {
            int mark = (p.Bullet || p.Number ? 2 * p.Depth : 0) + MarkWidth(p);
            bool plain = p.Table || p.ImagePath != null || p.Kind == (int)RichKind.Code;
            int own = plain ? 0 : p.Left + (at == 0 ? p.First : 0), right = plain ? 0 : p.Right;
            own = Math.Max(0, Math.Min(own, width - mark - MinText));
            right = Math.Max(0, Math.Min(right, width - mark - own - MinText));
            indent = mark + own;
            text = Math.Max(1, width - indent - right);
        }

        /// <summary>The columns before the text of a paragraph: its bullet, number, quote bar or code margin.</summary>
        internal static int MarkWidth(RichPar p) {
            if (p.Bullet) {
                return 2;
            }
            if (p.Number) {
                return Math.Max(3, (p.Label == null ? 0 : p.LabelRoom) + 1);
            }
            if (p.Label != null) {                  // a numbered heading, in the heading's font
                BigFont f = p.Size > 1 ? BigFont.Get(p.Size, false) : null;
                if (f == null) {
                    return p.Label.Length + 1;
                }
                int w = f.WidthOf(' ');
                for (int i = 0; i < p.Label.Length; i++) {
                    w += f.WidthOf(p.Label[i]);
                }
                return w;
            }
            return p.Kind == 7 ? 2 : p.Kind == 9 ? 1 : 0;
        }

        /// <summary>The big font of a character (null: the terminal's font).</summary>
        static BigFont FontOf(RichPar p, int c) {
            return p.Size > 1 ? BigFont.Get(p.Size, (p.Style[c] & RichDocument.Bold) != 0, (p.Style[c] & RichDocument.Italic) != 0) : null;
        }

        /// <summary>The columns character c of a paragraph takes.</summary>
        internal static int CharWidth(RichPar p, int c) {
            if ((p.Style[c] & RichDocument.Note) != 0) {
                return RichDocument.NoteNumber(p, c).ToString().Length;
            }
            BigFont f = FontOf(p, c);
            return p.Text[c] == '\n' ? 0 : f == null ? 1 : f.WidthOf(p.Text[c]);
        }

        const int TabEvery = 4;     // the columns between the stops where a paragraph sets none

        /// <summary>The columns of the characters from at to end of a line whose text starts at indent, and of its end, into
        /// x; returns the end's. A tab goes to the next stop after it, with what follows placed as the stop's kind says.</summary>
        static int Measure(RichPar p, int at, int end, int indent, int[] x) {
            int used = 0;
            for (int i = at; i < end; i++) {
                if (x != null) {
                    x[i - at] = used;
                }
                if (p.Text[i] != '\t') {
                    used += CharWidth(p, i);
                    continue;
                }
                int column = indent + used, stop = (column / TabEvery + 1) * TabEvery;
                RichTabKind kind = RichTabKind.Left;
                for (int t = 0; p.Tabs != null && t < p.Tabs.Length; t++) {
                    if (p.Tabs[t].Column > column) {
                        stop = p.Tabs[t].Column;
                        kind = p.Tabs[t].Kind;
                        break;
                    }
                }
                int back = 0;           // how much of the following text stands left of the stop
                if (kind != RichTabKind.Left) {
                    int whole = 0, point = -1;
                    for (int k = i + 1; k < end && p.Text[k] != '\t' && p.Text[k] != '\n'; k++) {
                        if (point < 0 && (p.Text[k] == '.' || p.Text[k] == ',')) {
                            point = whole;
                        }
                        whole += CharWidth(p, k);
                    }
                    back = kind == RichTabKind.Right ? whole : kind == RichTabKind.Center ? whole / 2 : point < 0 ? whole : point;
                }
                used += Math.Max(1, stop - column - back);
            }
            if (x != null) {
                x[end - at] = used;
            }
            return used;
        }

        /// <summary>True when the paragraph has a tab character from character at on.</summary>
        static bool HasTab(RichPar p, int at, int end) {
            for (int i = at; i < end; i++) {
                if (p.Text[i] == '\t') {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The free stretches beside frames and images that take the next word of a paragraph whole; a stretch
        /// as wide as the text takes every word.</summary>
        static List<Rect> Fitting(RichFrame text, int row, int height, RichPar p, int at, Func<string, IList<int>> hyphens) {
            List<Rect> free = RichFlow.Free(text, row, height);
            for (int i = free.Count - 1; i >= 0; i--) {
                int indent, w;
                Margins(p, at, free[i].W, out indent, out w);
                if (free[i].W < text.Width && Splits(p, at, w, indent, hyphens)) {
                    free.RemoveAt(i);
                }
            }
            return free;
        }

        /// <summary>True when a line of w columns from character at on would end inside a word.</summary>
        static bool Splits(RichPar p, int at, int w, int indent, Func<string, IList<int>> hyphens) {
            if (at >= p.Text.Length) {
                return false;
            }
            int end = Break(p, at, w, indent, hyphens);
            return end < p.Text.Length && p.Text[end] != ' ' && p.Text[end] != '\t' && p.Text[end] != '\n'
                && p.Text[end - 1] != ' ' && p.Text[end - 1] != '\t' && p.Text[end - 1] != '\n' && !Divides(p, end, hyphens);
        }

        /// <summary>True when the hyphenator lets the line end before character cut, inside a word.</summary>
        static bool Divides(RichPar p, int cut, Func<string, IList<int>> hyphens) {
            if (hyphens == null || cut < 2 || cut >= p.Text.Length || !char.IsLetter(p.Text[cut])) {
                return false;
            }
            if (p.Text[cut - 1] == '-') {
                return char.IsLetter(p.Text[cut - 2]);      // behind the hyphen of a compound word
            }
            if (!char.IsLetter(p.Text[cut - 1])) {
                return false;
            }
            int start = cut, end = cut;
            while (start > 0 && char.IsLetter(p.Text[start - 1])) {
                start--;
            }
            while (end < p.Text.Length && char.IsLetter(p.Text[end])) {
                end++;
            }
            IList<int> places = hyphens(p.Text.ToString(start, end - start));
            return places != null && places.Contains(cut - start);
        }

        /// <summary>The columns of the hyphen behind character c.</summary>
        static int HyphenWidth(RichPar p, int c) {
            BigFont f = FontOf(p, c);
            return f == null ? 1 : f.WidthOf('-');
        }

        /// <summary>Where a line of a paragraph that starts at character at and is w columns wide ends: at a blank where
        /// there is one, after one character at least.</summary>
        internal static int Break(RichPar p, int at, int w, int indent, Func<string, IList<int>> hyphens) {
            int n = p.Text.Length, end = at, used = 0;
            bool tabs = false;
            while (end < n) {
                tabs = tabs || p.Text[end] == '\t';
                int with = tabs ? Measure(p, at, end + 1, indent, null) : used + CharWidth(p, end);
                if (end > at && with > w && p.Text[end] != '\n') {
                    break;
                }
                used = with;
                end++;
                if (p.Text[end - 1] == '\n') {
                    return end;                 // a line break ends the line
                }
            }
            while (end < n && end > at && p.Text[end] == ' ') {
                end++;                          // the blanks after the last word stay on its line
            }
            if (end < n && p.Text[end - 1] != ' ' && p.Text[end] != '\t') {
                for (int k = end; k > at; k--) {
                    if (p.Text[k - 1] == ' ' || p.Text[k - 1] == '\t') {
                        return k;
                    }
                    if (Divides(p, k, hyphens) && Measure(p, at, k, indent, null) + (p.Text[k - 1] == '-' ? 0 : HyphenWidth(p, k - 1)) <= w) {
                        return k;
                    }
                }
            }
            return end;
        }

        /// <summary>One visual line with the columns of its characters for the paragraph's alignment.</summary>
        internal RichLine MakeLine(int par, int at, int length, int width, int indent) {
            return MakeLine(_doc.Pars[par], par, at, length, width, indent);
        }

        /// <summary>One visual line of a paragraph that may stand outside the text, listed under paragraph par.</summary>
        internal RichLine MakeLine(RichPar p, int par, int at, int length, int width, int indent) {
            RichLine l = new RichLine();
            l.Par = par;
            l.At = at;
            l.Length = length;
            l.Indent = indent;
            l.Height = p.ImagePath != null ? p.ImageRows : p.Size + p.LineSpace;
            l.X = new int[length + 1];
            int shown = length;                 // blanks at the end do not count for the alignment
            while (shown > 0 && (p.Text[at + shown - 1] == ' ' || p.Text[at + shown - 1] == '\n')) {
                shown--;
            }
            int used = 0, blanks = 0;
            for (int i = 0; i < shown; i++) {
                used += CharWidth(p, at + i);
                if (p.Text[at + i] == ' ') {
                    blanks++;
                }
            }
            bool tabbed = HasTab(p, at, at + length);
            if (tabbed) {
                used = Measure(p, at, at + shown, indent, null);
            }
            if (length > 0 && shown == length && p.Text[at + length - 1] != '-' && Divides(p, at + length, _doc.Hyphenator)
                    && used + HyphenWidth(p, at + length - 1) <= width) {
                l.Hyphen = true;
                used += HyphenWidth(p, at + length - 1);
            }
            if (shown > 0 && p.Size > 1) {
                used--;                         // the blank column after the last big character
            }
            int free = Math.Max(0, width - used);
            int x = p.Align == RichAlign.Center ? free / 2 : p.Align == RichAlign.Right ? free : 0;
            bool justify = !tabbed && p.Align == RichAlign.Justify && at + length < p.Text.Length && blanks > 0 && p.Text[at + length - 1] != '\n';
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
            if (tabbed) {
                int shift = l.X[0];
                Measure(p, at, at + length, indent, l.X);
                for (int i = 0; i <= length; i++) {
                    l.X[i] += shift;
                }
            }
            return l;
        }

        /// <summary>The caret position of line k at screen column x from the text's start.</summary>
        internal int ColumnAt(int k, int x) {
            RichLine l = Lines[k];
            bool last = k + 1 >= Lines.Count || Lines[k + 1].Par != l.Par;
            int max = last ? l.Length : Math.Max(0, l.Length - 1);
            int i = 0;
            while (i < max && l.X[i + 1] <= x) {
                i++;
            }
            return l.At + i;
        }

        /// <summary>Draws one visual line with its mark and seal from screen row y; the text starts one column right of left.</summary>
        internal void DrawLine(Screen s, Theme t, RichLine l, int left, int width, int y, int sealX, Seal seal, bool sel, int r0, int c0, int r1, int c1, List<SearchHit> marks = null) {
            byte field = t.Input;
            _ascii = s.Ascii;
            if (l.Notes != null) {
                int ny = y + l.NoteAt;
                for (int n = 0; n < l.Notes.Count; n++) {
                    DrawLine(s, t, l.Notes[n], left, width, ny, sealX, new Seal(), false, 0, 0, 0, 0);
                    ny += l.Notes[n].Height;
                }
            }
            if (l.Span > 0) {                   // beside a floating image: within its stretch
                left += l.Shift;
                width = l.Span + 2;
            }
            RichPar p = l.Own ?? _doc.Pars[l.Par];
            bool first = l.At == 0;
            if (p.ImagePath != null) {
                Rect area = new Rect(left + 1, y, Math.Max(1, width - 2), l.Height);
                if (p.ImagePath.StartsWith(MathFormula.Scheme, StringComparison.Ordinal)) {
                    MathFormula.Draw(s, area, p.ImagePath.Substring(MathFormula.Scheme.Length), field);
                } else if (DrawImage != null) {
                    Rect clip = s.Clip;
                    int cx = Math.Max(clip.X, area.X), cy = Math.Max(clip.Y, area.Y);
                    s.Clip = new Rect(cx, cy, Math.Max(0, Math.Min(clip.X + clip.W, area.X + area.W) - cx), Math.Max(0, Math.Min(clip.Y + clip.H, area.Y + area.H) - cy));
                    DrawImage(s, area, p.ImagePath, p.ImageAlt);
                    s.Clip = clip;
                } else {
                    if (area.H >= 2) {
                        s.Frame(area, field, false);
                    }
                    string label = "[" + p.ImageAlt + "]";
                    s.Text(area.X + 1, y + area.H / 2, label.Length > area.W - 2 ? Hot.Shorten(label, Math.Max(0, area.W - 2)) : label, field);
                }
                s.PutSeal(sealX, y, seal);
                return;
            }
            if (p.Kind == 8) {
                for (int rx = 1; rx < width - 1; rx++) {
                    s.Put(left + rx, y, s.Ascii ? '-' : '─', field);
                }
                s.PutSeal(sealX, y, seal);
                return;
            }
            if (RichDocument.IsDirectory(p)) {
                string pages = null;
                for (int i = 0, last = 0; _setup != null && l.Entry != null && i < l.Entry.Paragraphs.Count; i++) {
                    int number = PageOf(l.Entry.Paragraphs[i]);
                    if (number != last) {
                        pages = pages == null ? number.ToString() : pages + ", " + number;
                        last = number;
                    }
                }
                DrawEntry(s, t, l, left + 1, y, Math.Max(1, width - 2), pages);
                s.PutSeal(sealX, y, seal);
                return;
            }
            if (p.Kind == (int)RichKind.Page) {
                const string label = " page break ";
                for (int rx = 1; rx < width - 1; rx++) {
                    s.Put(left + rx, y, s.Ascii ? '.' : '┄', field);
                }
                if (width - 2 > label.Length) {
                    s.Text(left + (width - label.Length) / 2, y, label, field);
                }
                s.PutSeal(sealX, y, seal);
                return;
            }
            for (int row = 0; row < l.Height; row++) {
                if (p.Kind == 7) {
                    s.Put(left + 1 + Math.Max(0, l.Indent - 2 - (first ? p.First : 0)), y + row, s.Ascii ? '|' : '│', field);
                }
                if (p.Kind == 9) {
                    for (int rx = 1; rx < width - 1; rx++) {
                        s.SetBgRgb(left + rx, y + row, t.SideSurface.Rgb);
                    }
                }
            }
            if (p.Bullet && first) {
                s.Put(left + 1 + l.Indent - 2, y, p.Task == 1 ? (s.Ascii ? 'o' : '☐') : p.Task == 2 ? (s.Ascii ? 'x' : '☑') : s.Ascii ? '*' : '•', field);
            } else if (p.Number && first) {
                s.Text(left + 1 + l.Indent - MarkWidth(p), y, p.Label, field);
            } else if (p.Label != null && first) {
                DrawLabel(s, t, p, left + 1 + l.Indent - MarkWidth(p), y);
            }
            for (int i = 0; i < l.Length; i++) {
                int c = l.At + i;
                if (p.Text[c] == '\n') {
                    continue;
                }
                int x = left + 1 + l.Indent + l.X[i];
                bool inSel = sel && (l.Par > r0 || l.Par == r0 && c >= c0) && (l.Par < r1 || l.Par == r1 && c < c1);
                bool marked = !inSel && marks != null && RichMemo.Marks(marks, l.Par, c);
                bool ends = !inSel && !marked && EndsRun(p, c) && !(l.Par == CaretPar && (c == CaretAt || c + 1 == CaretAt));
                bool wrong = Misspelled != null && RichMemo.Marks(Misspelled, l.Par, c);
                DrawChar(s, t, p, c, x, y, l.X[i + 1] - l.X[i], inSel, marked, ends, false, wrong);
            }
            if (l.Hyphen) {
                DrawChar(s, t, p, l.At + l.Length - 1, left + 1 + l.Indent + l.X[l.Length], y, HyphenWidth(p, l.At + l.Length - 1), false, false, false, true);
            }
            s.PutSeal(sealX, y, seal);
        }

        /// <summary>Draws a line of a table of contents at (x, y) over width columns: the heading with its number, indented
        /// by its level; with a page number, dots lead to it at the right.</summary>
        internal void DrawEntry(Screen s, Theme t, RichLine l, int x, int y, int width, string page) {
            byte a = t.Input;
            if (l.Entry == null) {
                string none = _doc.Pars[l.Par].Kind == (int)RichKind.Index ? "(no entries)" : "(no headings)";
                s.Text(x, y, none.Length > width ? Hot.Shorten(none, width) : none, a);
                return;
            }
            int indent = Math.Min(l.Entry.Indent, width / 2);
            string text = l.Entry.Text;
            int room = width - indent - (page == null ? 0 : page.Length + 3);
            if (room < 1) {
                return;
            }
            if (text.Length > room) {
                text = Hot.Shorten(text, room);
            }
            s.Text(x + indent, y, text, a);
            if (page != null) {
                for (int c = indent + text.Length + 1; c < width - page.Length - 1; c++) {
                    s.Put(x + c, y, '.', a);
                }
                s.Text(x + width - page.Length, y, page, a);
            }
        }

        /// <summary>Draws the number of a heading at (x, y) in the heading's font and color.</summary>
        static void DrawLabel(Screen s, Theme t, RichPar p, int x, int y) {
            int fg = HeadingColor(p.Kind, t);
            BigFont font = p.Size > 1 ? BigFont.Get(p.Size, false) : null;
            if (font == null) {
                s.Text(x, y, p.Label, t.Input);
                for (int i = 0; i < p.Label.Length; i++) {
                    s.SetStyle(x + i, y, Screen.StyleBold);
                    s.SetFgRgb(x + i, y, fg);
                }
                return;
            }
            for (int row = 0; row < font.Rows; row++) {
                s.BigRow(x, y + row, p.Label, font, row, t.Input, p.Smooth, fg, p.Pixels);
            }
        }

        /// <summary>The colors of character c of a paragraph, 0xRRGGBB; -1 the theme's. With a theme (on the screen) links,
        /// headings and code take its colors, without one (a page to publish) the document's own fixed ones.</summary>
        internal static void Colors(RichPar p, int c, out int fg, out int bg, Theme t = null) {
            bool link = RichDocument.IsLink(p.Style[c]);
            int bgi = (p.Style[c] & RichDocument.BgMask) >> RichDocument.BgShift;
            if ((p.Style[c] & RichDocument.CommentBit) != 0) {
                bg = 0xFFF0A0;                      // a marker's yellow with black, readable in every theme
                fg = 0x000000;
            } else if (bgi == RichDocument.CodeBg) {
                bg = t != null ? t.SideSurface.Rgb : 0x303030;
                fg = p.Color[c] >= 0 ? p.Color[c] : t != null ? t.Rgb[t.HelpCode & 15] : 0xE0A070;
            } else {
                bg = bgi != 0 ? ColorModels.Xterm(bgi - 1) : -1;
                bool heading = p.Kind >= 1 && p.Kind <= 6;
                fg = p.Color[c] >= 0 ? p.Color[c] : link ? (t != null ? t.Rgb[t.HelpLink & 15] : 0x5599FF) : heading ? HeadingColor(p.Kind, t)
                    : p.Kind == 9 ? (t != null ? -1 : 0xD0D0D0) : p.Kind == 7 ? (t != null ? t.Rgb[t.HelpQuote & 15] : 0xA8A8A8) : -1;
            }
        }

        /// <summary>The color of a heading of a level.</summary>
        internal static int HeadingColor(int kind, Theme t = null) {
            if (t != null) {
                return t.HeadingRgb[Math.Max(1, Math.Min(6, kind)) - 1];
            }
            return kind == 1 ? 0xFFD75F : kind == 2 ? 0x87D7FF : 0xAFD787;
        }

        /// <summary>The paragraph and character of the writing mark; the seal under it is hidden (-1: none).</summary>
        internal int CaretPar = -1, CaretAt = -1;

        /// <summary>The misspelled words of the line being drawn (null: none).</summary>
        internal List<SearchHit> Misspelled;

        /// <summary>Character c is the last visible one of a run of its bold and italic.</summary>
        static bool EndsRun(RichPar p, int c) {
            if (char.IsWhiteSpace(p.Text[c])) {
                return false;
            }
            const int Styles = RichDocument.Bold | RichDocument.Italic;
            for (int k = c + 1; k < p.Text.Length; k++) {
                if (p.Text[k] == '\n' || (p.Style[k] & Styles) != (p.Style[c] & Styles)) {
                    return true;
                }
                if (!char.IsWhiteSpace(p.Text[k])) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Draws character c of a paragraph at (x, y) over advance columns, in its font and colors.</summary>
        static void DrawChar(Screen s, Theme t, RichPar p, int c, int x, int y, int advance, bool inSel, bool marked, bool seal, bool hyphen = false, bool wrong = false) {
            char ch = hyphen ? '-' : p.Size <= 1 && !s.Ascii ? RichDocument.ScriptChar(p.Text[c], p.Style[c]) : p.Text[c];           // a hyphen looks like the character it follows
            byte a = inSel ? t.EditSel : marked ? t.EditExec : t.Input;
            inSel = inSel || marked;                // a marked character shows the mark's colors alone
            if ((p.Style[c] & RichDocument.Note) != 0) {
                string mark = RichDocument.NoteMark(RichDocument.NoteNumber(p, c), s.Ascii);
                for (int i = 0; i < advance; i++) {
                    s.Put(x + i, y, i < mark.Length ? mark[i] : ' ', a);
                    if (!inSel) {
                        s.SetFgRgb(x + i, y, t.Rgb[t.HelpLink & 15]);
                    }
                }
                return;
            }
            bool link = RichDocument.IsLink(p.Style[c]);
            int bgi = (p.Style[c] & RichDocument.BgMask) >> RichDocument.BgShift;
            bool heading = p.Kind >= 1 && p.Kind <= 6;
            int fg = -1, bg = -1;
            if (!inSel) {
                Colors(p, c, out fg, out bg, t);
            }
            bool wrongShown = wrong && !inSel;
            if (wrongShown) {                       // a misspelled word: its own text color on the theme's background
                a = (byte)((a & 0x0F) | (t.Spelling & 0xF0));
                bg = t.SpellingRgb;
            }
            int style = (p.Style[c] & 15) | (heading ? Screen.StyleBold : 0) | (p.Kind == 5 && p.Size <= 1 ? Screen.StyleUnderline : 0) | (link ? Screen.StyleUnderline : 0);
            BigFont font = FontOf(p, c);
            if (font == null) {
                for (int i = 0; i < advance; i++) {         // a justified blank is wider than one column
                    s.Put(x + i, y, i == 0 && ch != '\t' ? ch : ' ', a);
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
            bool sealed_ = s.NeedsSeal(font, ch, p.Pixels);
            bool bold = font.Bold, italic = font.Italic;
            bool plain = sealed_ && s.SealOnly(font);
            if (plain) {
                font = BigFont.Get(p.Size, false);
                style &= ~((bold ? Screen.StyleBold : 0) | (italic ? Screen.StyleItalic : 0));     // the seal says it
            }
            // big: bold and italic have their own faces or a seal; underline and strike go on one row
            for (int row = 0; row < font.Rows; row++) {
                int line = (row == font.Rows - 1 ? style & Screen.StyleUnderline : 0) | (row == font.Rows / 2 ? style & RichDocument.Strike : 0);
                if (font.Spaced && row == font.Rows - 1 && !s.IsShaped(font, ch, p.Pixels)) {      // the terminal's letter keeps its own bold and italic
                    line |= style & (Screen.StyleBold | Screen.StyleItalic);
                }
                for (int i = 0; i < advance; i++) {
                    s.Put(x + i, y + row, ' ', a);
                }
                if (ch != '\t') {
                    // the low half of a surrogate pair is drawn with its high half: one code point, one glyph
                    string one = c > 0 && char.IsSurrogatePair(p.Text[c - 1], ch) ? p.Text.ToString(c - 1, 2) : ch.ToString();
                    s.BigRow(x, y + row, one, font, row, a, p.Smooth && !inSel && (bg < 0 || wrongShown && s.Resolve(SixelUse.BigText, p.Pixels) == PixelRaster.Sixel), fg, p.Pixels);
                }
                for (int i = 0; i < advance; i++) {
                    s.SetStyle(x + i, y + row, line);
                    if (bg >= 0) {
                        s.SetBgRgb(x + i, y + row, bg);
                    }
                }
            }
            if (sealed_ && seal) {
                s.StyleSeal(x + advance - 1, y, bold, italic, a);
            }
        }
    }
}
