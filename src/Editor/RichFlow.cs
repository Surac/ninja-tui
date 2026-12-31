// A RichDocument set into a chain of frames: text fills the first one and goes on in the next (columns, linked text
// frames, pages), flows around cells that are left free, and is drawn from any row of a frame on.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>An area a RichFlow fills: its size in cells and the parts the text has to go around.</summary>
    public sealed class RichFrame {
        /// <summary>Columns.</summary>
        public int Width { get; set; }
        /// <summary>Rows.</summary>
        public int Height { get; set; }
        /// <summary>Parts that stay free, in the frame's own cells (0, 0 is its top left).</summary>
        public List<Rect> Exclude { get; } = new List<Rect>();

        /// <summary>A frame of a size.</summary>
        public RichFrame(int width, int height) {
            Width = width;
            Height = height;
        }
    }

    /// <summary>One character of a placed line, or of what stands before its text.</summary>
    public sealed class RichFlowChar {
        /// <summary>Index in the paragraph; -1 for a bullet, number or heading number before the text.</summary>
        public int Index { get; internal set; }
        /// <summary>Column in the frame.</summary>
        public int Column { get; internal set; }
        /// <summary>Columns it takes.</summary>
        public int Width { get; internal set; }
        /// <summary>The character (a tab is a blank).</summary>
        public char Ch { get; internal set; }
        /// <summary>Screen rows of its font: 1 the terminal's, 2 to 5 the big font.</summary>
        public int Size { get; internal set; }
        /// <summary>Bold.</summary>
        public bool Bold { get; internal set; }
        /// <summary>Italic.</summary>
        public bool Italic { get; internal set; }
        /// <summary>Underlined.</summary>
        public bool Underline { get; internal set; }
        /// <summary>Struck through.</summary>
        public bool Strike { get; internal set; }
        /// <summary>Text color 0xRRGGBB; -1 the theme's.</summary>
        public int Color { get; internal set; }
        /// <summary>Background 0xRRGGBB; -1 the theme's.</summary>
        public int Back { get; internal set; }
    }

    /// <summary>A line as a flow placed it, in cells of its frame.</summary>
    public sealed class RichFlowLine {
        /// <summary>The paragraph.</summary>
        public int Paragraph { get; internal set; }
        /// <summary>What the paragraph is (Rule and Page have no characters).</summary>
        public RichKind Kind { get; internal set; }
        /// <summary>Left column of the line's stretch.</summary>
        public int X { get; internal set; }
        /// <summary>Top row.</summary>
        public int Y { get; internal set; }
        /// <summary>Columns of the stretch.</summary>
        public int Width { get; internal set; }
        /// <summary>Rows.</summary>
        public int Height { get; internal set; }
        /// <summary>The characters, from left to right.</summary>
        public List<RichFlowChar> Chars { get; } = new List<RichFlowChar>();
        /// <summary>The picture of an image block (null: none); it fills X, Y, Width, Height.</summary>
        public string ImagePath { get; internal set; }
        /// <summary>The picture's text.</summary>
        public string ImageAlt { get; internal set; }
    }

    /// <summary>A RichDocument wrapped into frames one after the other. A line uses every free stretch of its rows, from
    /// left to right, that is MinStretch columns or wider.</summary>
    public sealed partial class RichFlow {
        /// <summary>Free stretches narrower than this stay empty.</summary>
        public const int MinStretch = 4;
        const int EmptyFrames = 16;             // that many frames in a row without room for text end the layout

        /// <summary>A line of text in a frame: where it stands and how wide its stretch is.</summary>
        sealed class Placed {
            public RichLine Line;
            public int X, Y, Width;
        }

        readonly RichLayout _layout;
        readonly List<RichFrame> _frames = new List<RichFrame>();
        readonly List<List<Placed>> _lines = new List<List<Placed>>();

        /// <summary>Says where a word may be divided at a line's end (see RichDocument.Hyphenator).</summary>
        public Func<string, IList<int>> Hyphenator {
            get { return _layout.Document.Hyphenator; }
            set { _layout.Document.Hyphenator = value; }
        }

        /// <summary>The text did not fit into the frames given.</summary>
        public bool Overflow { get; private set; }

        /// <summary>A flow of a document; Fill lays it out.</summary>
        public RichFlow(RichDocument document) {
            _layout = new RichLayout(document);
        }

        /// <summary>The page number a table of contents shows for a heading in a frame (null: the frame's number, from 1).</summary>
        public Func<int, string> PageNumber { get; set; }

        /// <summary>Draws what an image block shows (see RichLayout.DrawImage).</summary>
        public Action<Screen, Rect, string, string> DrawImage {
            get { return _layout.DrawImage; }
            set { _layout.DrawImage = value; }
        }

        /// <summary>The number of frames of the last Fill.</summary>
        public int FrameCount {
            get { return _frames.Count; }
        }

        /// <summary>
        /// Sets the text into frames: frame is asked for number 0, 1, 2 and so on until the text is placed or it gives
        /// null (no further frame). Call it again after the document or a frame changed.
        /// </summary>
        public void Fill(Func<int, RichFrame> frame) {
            RichDocument doc = _layout.Document;
            _frames.Clear();
            _lines.Clear();
            Overflow = false;
            doc.Renumber();
            int par = 0, at = 0, empty = 0;
            List<RichLine> carry = new List<RichLine>();       // footnote lines that found no room in their frame
            while (par < doc.Pars.Count || carry.Count > 0) {
                RichFrame f = frame(_frames.Count);
                if (f == null || empty >= EmptyFrames) {
                    Overflow = true;
                    return;
                }
                _frames.Add(f);
                List<Placed> lines = new List<Placed>();
                _lines.Add(lines);
                int row = 0, floor = 0;                     // floor: the row below the floating images of this frame
                List<RichLine> notes = carry;                   // its footnotes: they take rows at its foot
                carry = new List<RichLine>();
                bool full = false;
                RichFrame room = new RichFrame(f.Width, f.Height);
                room.Exclude.AddRange(f.Exclude);
                while (par < doc.Pars.Count && !full) {
                    RichPar p = doc.Pars[par];
                    if (p.Kind == (int)RichKind.Page) {
                        par++;                      // the text goes on in the next frame
                        break;
                    }
                    if (p.ImagePath != null && p.ImageFloat != RichFloat.None) {
                        int wide = Math.Max(1, Math.Min(p.ImageWidth, f.Width)), high = Math.Max(1, Math.Min(p.ImageRows, f.Height));
                        int left = p.ImageFloat == RichFloat.Right ? f.Width - wide : p.ImageFloat == RichFloat.Column ? Math.Min(p.ImageColumn, f.Width - wide) : 0;
                        int top = row;
                        for (int i = 0; i < room.Exclude.Count; i++) {      // below what stands in the way
                            Rect e = room.Exclude[i];
                            if (e.Y < top + high && e.Y + e.H > top && e.X < left + wide && e.X + e.W > left) {
                                top = e.Y + e.H;
                                i = -1;
                            }
                        }
                        if (top + high > f.Height - RichLayout.RowsOf(notes)) {
                            if (lines.Count > 0) {
                                break;                          // it goes to the next frame
                            }
                            top = row;                          // no room anywhere: over what is in the way
                        }
                        Placed picture = new Placed();
                        picture.Line = _layout.MakeLine(par, 0, 0, wide, 0);
                        picture.Line.Height = high;
                        picture.X = left;
                        picture.Y = top;
                        picture.Width = wide;
                        lines.Add(picture);
                        room.Exclude.Add(new Rect(left - 1, top, wide + 2, high));      // a blank column to the text
                        floor = Math.Max(floor, top + high);
                        par++;
                        continue;
                    }
                    if (p.ImagePath != null || p.Table || RichDocument.IsBreak(p)) {
                        row = Math.Max(row, floor);                 // a block goes below the floating images
                    }
                    if (RichDocument.IsDirectory(p)) {
                        // the entries go on over frames; at counts those already placed
                        if (row >= f.Height - RichLayout.RowsOf(notes)) {
                            break;                  // the frame is full: the next one
                        }
                        List<RichEntry> entries = doc.EntriesOf(p);
                        foreach (Rect free in Free(room, row, 1)) {
                            Placed entry = new Placed();
                            entry.Line = _layout.MakeLine(par, 0, 0, free.W, 0);
                            entry.Line.Entry = at < entries.Count ? entries[at] : null;
                            entry.Line.Target = at < entries.Count ? entries[at].Paragraphs[0] : -1;
                            entry.X = free.X;
                            entry.Y = row;
                            entry.Width = free.W;
                            lines.Add(entry);
                            at++;
                            break;
                        }
                        if (at >= entries.Count && at > 0) {
                            par++;
                            at = 0;
                        }
                        row++;
                        continue;
                    }
                    // an image is no higher than the frame, else it would never be placed
                    int rows = p.ImagePath != null ? Math.Max(1, Math.Min(p.ImageRows, f.Height)) : Math.Max(1, p.Size);
                    if (row + rows > f.Height - RichLayout.RowsOf(notes)) {
                        break;
                    }
                    bool placed = false;
                    if (p.ImagePath != null) {
                        Rect widest = new Rect(0, 0, 0, 0);
                        foreach (Rect free in Free(room, row, rows)) {
                            widest = free.W > widest.W ? free : widest;
                        }
                        if (widest.W > 0) {
                            Placed image = new Placed();
                            image.Line = _layout.MakeLine(par, 0, 0, widest.W, 0);
                            image.Line.Height = rows;
                            image.X = widest.X;
                            image.Y = row;
                            image.Width = widest.W;
                            lines.Add(image);
                            par++;
                            row += rows;
                        } else {
                            row++;
                        }
                        continue;
                    }
                    foreach (Rect free in Free(room, row, rows)) {
                        int indent, w, n = p.Text.Length;
                        RichLayout.Margins(p, at, free.W, out indent, out w);
                        if (indent >= free.W || at < n && RichLayout.CharWidth(p, at) > w) {
                            continue;
                        }
                        int end = RichLayout.Break(p, at, w, indent, _layout.Document.Hyphenator);
                        Placed line = new Placed();
                        line.Line = _layout.MakeLine(par, at, end - at, w, indent);
                        int held = notes.Count;
                        _layout.NoteLines(line.Line, f.Width + 2, notes);
                        if (notes.Count > held && lines.Count > 0 && row + rows > f.Height - RichLayout.RowsOf(notes)) {
                            notes.RemoveRange(held, notes.Count - held);
                            full = true;                    // the line and its footnotes go to the next frame
                            break;
                        }
                        line.X = free.X;
                        line.Y = row;
                        line.Width = free.W;
                        lines.Add(line);
                        placed = true;
                        at = end;
                        if (at >= n && !(n > 0 && p.Text[n - 1] == '\n' && line.Line.Length > 0)) {
                            par++;
                            at = 0;
                            break;
                        }
                    }
                    row += placed ? rows : 1;           // nothing free here: one row down
                }
                int below = 0;                                  // the first row under the text
                for (int i = 0; i < lines.Count; i++) {
                    below = Math.Max(below, lines[i].Y + lines[i].Line.Height);
                }
                int foot = Math.Max(below, f.Height - RichLayout.RowsOf(notes)), shown = notes.Count;
                // what does not fit goes on in the next frame, under a rule of its own; a frame without text takes one line at least
                for (int n = 0, end = foot; n < notes.Count; n++) {
                    end += notes[n].Height;
                    if (end > f.Height && (n > 1 || below > 0)) {
                        shown = n > 1 ? n : 0;
                        break;
                    }
                }
                if (shown < notes.Count) {
                    carry.Add(notes[0]);
                    carry.AddRange(notes.GetRange(Math.Max(1, shown), notes.Count - Math.Max(1, shown)));
                }
                for (int n = 0; n < shown; n++) {
                    Placed note = new Placed();
                    note.Line = notes[n];
                    note.Y = foot;
                    note.Width = f.Width;
                    lines.Add(note);
                    foot += notes[n].Height;
                }
                empty = lines.Count == 0 ? empty + 1 : 0;
            }
        }

        /// <summary>The free stretches of rows rows from row on, left to right, MinStretch wide at least.</summary>
        internal static List<Rect> Free(RichFrame f, int row, int rows) {
            List<Rect> free = new List<Rect>();
            int x = 0;
            while (x < f.Width) {
                int stop = f.Width, skip = -1;
                for (int i = 0; i < f.Exclude.Count; i++) {
                    Rect e = f.Exclude[i];
                    if (e.Y >= row + rows || e.Y + e.H <= row || e.X + e.W <= x || e.W <= 0) {
                        continue;
                    }
                    if (e.X <= x) {
                        skip = Math.Max(skip, e.X + e.W);
                    } else {
                        stop = Math.Min(stop, e.X);
                    }
                }
                if (skip >= 0) {
                    x = skip;
                    continue;
                }
                if (stop - x >= MinStretch) {
                    free.Add(new Rect(x, row, stop - x, rows));
                }
                x = stop;
            }
            return free;
        }

        /// <summary>The rows of a frame that hold text.</summary>
        public int RowsUsed(int frame) {
            if (frame < 0 || frame >= _frames.Count) {
                return 0;                       // a frame the text did not reach
            }
            List<Placed> lines = _lines[frame];
            int used = 0;
            for (int i = 0; i < lines.Count; i++) {
                used = Math.Max(used, lines[i].Y + lines[i].Line.Height);
            }
            return used;
        }

        /// <summary>The first paragraph and character a frame shows; false for a frame without text.</summary>
        public bool StartOf(int frame, out int paragraph, out int column) {
            paragraph = 0;
            column = 0;
            if (frame < 0 || frame >= _frames.Count || _lines[frame].Count == 0) {
                return false;
            }
            paragraph = _lines[frame][0].Line.Par;
            column = _lines[frame][0].Line.At;
            return true;
        }

        /// <summary>
        /// Draws a frame with its top left corner at (x, y), rows rows from row firstRow of the frame on. Only the lines
        /// of text are drawn: the background and what stands in the free parts are the caller's.
        /// </summary>
        public void Draw(Screen s, Theme t, int frame, int x, int y, int firstRow, int rows) {
            Draw(s, t, frame, x, y, firstRow, rows, false, 0, 0, 0, 0);
        }

        /// <summary>Draws a frame with a selection marked, from character c0 of paragraph r0 to c1 of r1.</summary>
        internal void Draw(Screen s, Theme t, int frame, int x, int y, int firstRow, int rows, bool sel, int r0, int c0, int r1, int c1) {
            if (frame < 0 || frame >= _frames.Count) {
                return;
            }
            RichFrame f = _frames[frame];
            Rect clip = s.Clip;
            int left = Math.Max(clip.X, x), top = Math.Max(clip.Y, y);
            s.Clip = new Rect(left, top, Math.Max(0, Math.Min(clip.X + clip.W, x + f.Width) - left), Math.Max(0, Math.Min(clip.Y + clip.H, y + rows) - top));
            List<Placed> lines = _lines[frame];
            RichDocument doc = _layout.Document;
            for (int i = 0; i < lines.Count; i++) {
                Placed l = lines[i];
                if (l.Y + l.Line.Height <= firstRow || l.Y >= firstRow + rows) {
                    continue;
                }
                if (l.Line.Own == null && RichDocument.IsDirectory(doc.Pars[l.Line.Par])) {
                    _layout.DrawEntry(s, t, l.Line, x + l.X, y + l.Y - firstRow, l.Width, PagesOf(l.Line));
                    continue;
                }
                // DrawLine keeps a column of margin on both sides of the width it is given
                _layout.DrawLine(s, t, l.Line, x + l.X - 1, l.Width + 2, y + l.Y - firstRow, x, new Seal(), sel && l.Line.Own == null, r0, c0, r1, c1);
            }
            s.Clip = clip;
        }

        /// <summary>
        /// The lines of a frame with their characters, for a program that draws them itself (at another scale). Every
        /// position and size is in cells, so a layout in pixels of 12 x 24 a cell is the same layout. A line of a table of
        /// contents holds its entry and page number as characters.
        /// </summary>
        public List<RichFlowLine> LinesOf(int frame) {
            List<RichFlowLine> result = new List<RichFlowLine>();
            if (frame < 0 || frame >= _frames.Count) {
                return result;
            }
            RichDocument doc = _layout.Document;
            List<Placed> lines = _lines[frame];
            for (int i = 0; i < lines.Count; i++) {
                Placed l = lines[i];
                RichPar p = l.Line.Own ?? doc.Pars[l.Line.Par];
                RichFlowLine o = new RichFlowLine();
                o.Paragraph = l.Line.Par;
                o.Kind = (RichKind)p.Kind;
                o.X = l.X;
                o.Y = l.Y;
                o.Width = l.Width;
                o.Height = l.Line.Height;
                result.Add(o);
                if (p.ImagePath != null) {
                    o.ImagePath = p.ImagePath;
                    o.ImageAlt = p.ImageAlt;
                } else if (RichDocument.IsDirectory(p)) {
                    Entry(o, l);
                } else if (p.Kind != (int)RichKind.Rule && p.Kind != (int)RichKind.Page) {
                    Characters(o, l, p);
                }
            }
            return result;
        }

        /// <summary>Puts a text of the terminal's font into a line from a column on.</summary>
        static void Plain(RichFlowLine o, string text, int column, int color, bool bold) {
            for (int i = 0; i < text.Length; i++) {
                o.Chars.Add(new RichFlowChar { Index = -1, Column = column + i, Width = 1, Ch = text[i], Size = 1, Bold = bold, Color = color, Back = -1 });
            }
        }

        /// <summary>The characters of a line of a table of contents, as Draw shows them.</summary>
        void Entry(RichFlowLine o, Placed l) {
            if (l.Line.Entry == null) {
                Plain(o, o.Kind == RichKind.Index ? "(no entries)" : "(no headings)", l.X, -1, false);
                return;
            }
            string page = PagesOf(l.Line), text = l.Line.Entry.Text;
            int indent = Math.Min(l.Line.Entry.Indent, l.Width / 2);
            int room = l.Width - indent - (page == null ? 0 : page.Length + 3);
            if (room < 1) {
                return;
            }
            text = text.Length > room ? Hot.Shorten(text, room) : text;
            Plain(o, text, l.X + indent, -1, false);
            if (page != null) {
                int dots = l.Width - page.Length - 1 - (indent + text.Length + 1);
                Plain(o, new string('.', Math.Max(0, dots)), l.X + indent + text.Length + 1, -1, false);
                Plain(o, page, l.X + l.Width - page.Length, -1, false);
            }
        }

        /// <summary>The pages of the frames the paragraphs of an entry line stand in (null: none placed).</summary>
        string PagesOf(RichLine line) {
            string pages = null, last = null;
            for (int i = 0; line.Entry != null && i < line.Entry.Paragraphs.Count; i++) {
                int frame, column, row;
                if (CellOf(line.Entry.Paragraphs[i], 0, out frame, out column, out row)) {
                    string number = PageNumber != null ? PageNumber(frame) : (frame + 1).ToString();
                    if (number != last) {
                        pages = pages == null ? number : pages + ", " + number;
                        last = number;
                    }
                }
            }
            return pages;
        }

        /// <summary>The mark before the text and the characters of a line.</summary>
        void Characters(RichFlowLine o, Placed l, RichPar p) {
            RichLine line = l.Line;
            int start = l.X + line.Indent;
            if (p.Bullet && line.At == 0) {
                Plain(o, p.Task == 1 ? "\u2610" : p.Task == 2 ? "\u2611" : "\u2022", start - 2, -1, false);
            } else if (p.Number && line.At == 0) {
                Plain(o, p.Label, start - RichLayout.MarkWidth(p), -1, false);
            } else if (p.Label != null && line.At == 0) {
                BigFont font = p.Size > 1 ? BigFont.Get(p.Size, false) : null;
                int column = start - RichLayout.MarkWidth(p);
                for (int i = 0; i < p.Label.Length; i++) {
                    int width = font == null ? 1 : font.WidthOf(p.Label[i]);
                    o.Chars.Add(new RichFlowChar { Index = -1, Column = column, Width = width, Ch = p.Label[i], Size = p.Size, Bold = font == null, Color = RichLayout.HeadingColor(p.Kind), Back = -1 });
                    column += width;
                }
            }
            bool heading = p.Kind >= 1 && p.Kind <= 6;
            for (int i = 0; i < line.Length; i++) {
                int c = line.At + i;
                if (p.Text[c] == '\n') {
                    continue;
                }
                int fg, bg, style = p.Style[c];
                RichLayout.Colors(p, c, out fg, out bg);
                if ((style & RichDocument.Note) != 0) {
                    string mark = RichDocument.NoteMark(RichDocument.NoteNumber(p, c), false);
                    for (int d = 0; d < mark.Length; d++) {
                        o.Chars.Add(new RichFlowChar { Index = c, Column = start + line.X[i] + d, Width = 1, Ch = mark[d], Size = 1, Color = 0x5599FF, Back = -1 });
                    }
                    continue;
                }
                o.Chars.Add(new RichFlowChar {
                    Index = c, Column = start + line.X[i], Width = line.X[i + 1] - line.X[i], Ch = p.Text[c] == '\t' ? ' ' : p.Size <= 1 ? RichDocument.ScriptChar(p.Text[c], style) : p.Text[c], Size = p.Size,
                    Bold = (style & RichDocument.Bold) != 0 || heading && p.Size == 1, Italic = (style & RichDocument.Italic) != 0,
                    Underline = (style & RichDocument.Underline) != 0 || RichDocument.IsLink(style), Strike = (style & RichDocument.Strike) != 0, Color = fg, Back = bg });
            }
            if (line.Hyphen) {
                int fg, bg, last = line.At + line.Length - 1, style = p.Style[last];
                RichLayout.Colors(p, last, out fg, out bg);
                BigFont font = p.Size > 1 ? BigFont.Get(p.Size, false) : null;
                o.Chars.Add(new RichFlowChar {
                    Index = -1, Column = start + line.X[line.Length], Width = font == null ? 1 : font.WidthOf('-'), Ch = '-', Size = p.Size,
                    Bold = (style & RichDocument.Bold) != 0 || heading && p.Size == 1, Italic = (style & RichDocument.Italic) != 0, Color = fg, Back = bg });
            }
        }

        /// <summary>The paragraph and character at a cell of a frame (the end of the line right of its text); false where
        /// no line stands.</summary>
        public bool PositionAt(int frame, int column, int row, out int paragraph, out int character) {
            paragraph = 0;
            character = 0;
            if (frame < 0 || frame >= _frames.Count) {
                return false;
            }
            List<Placed> lines = _lines[frame];
            for (int i = 0; i < lines.Count; i++) {
                Placed l = lines[i];
                if (l.Line.Own != null || row < l.Y || row >= l.Y + l.Line.Height || column < l.X || column >= l.X + l.Width) {
                    continue;
                }
                int x = column - l.X - l.Line.Indent, k = 0;
                while (k < l.Line.Length && l.Line.X[k + 1] <= x) {
                    k++;
                }
                paragraph = l.Line.Par;
                character = l.Line.At + k;
                return true;
            }
            return false;
        }

        /// <summary>The heading that the line of a table of contents at a cell of a frame names; false where none is.</summary>
        public bool ContentsAt(int frame, int column, int row, out int heading) {
            heading = -1;
            if (frame < 0 || frame >= _frames.Count) {
                return false;
            }
            List<Placed> lines = _lines[frame];
            for (int i = 0; i < lines.Count; i++) {
                Placed l = lines[i];
                if (row == l.Y && column >= l.X && column < l.X + l.Width && l.Line.Target >= 0) {
                    heading = l.Line.Target;
                    return true;
                }
            }
            return false;
        }

        /// <summary>The frame and cell of a character of a paragraph (where the caret before it stands); false when it was
        /// not placed.</summary>
        public bool CellOf(int paragraph, int character, out int frame, out int column, out int row) {
            frame = 0;
            column = 0;
            row = 0;
            bool found = false;
            for (int i = 0; i < _lines.Count; i++) {
                for (int k = 0; k < _lines[i].Count; k++) {
                    Placed l = _lines[i][k];
                    if (l.Line.Own == null && l.Line.Par == paragraph && l.Line.At <= character && character <= l.Line.At + l.Line.Length) {
                        frame = i;                      // the last such line: the end of one is the start of the next
                        column = l.X + l.Line.Indent + l.Line.X[character - l.Line.At];
                        row = l.Y;
                        found = true;
                    }
                }
            }
            return found;
        }
    }
}
