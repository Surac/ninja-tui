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

    /// <summary>A RichDocument wrapped into frames one after the other. A line uses every free stretch of its rows, from
    /// left to right, that is MinStretch columns or wider.</summary>
    public sealed class RichFlow {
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
            while (par < doc.Pars.Count) {
                RichFrame f = frame(_frames.Count);
                if (f == null || empty >= EmptyFrames) {
                    Overflow = true;
                    return;
                }
                _frames.Add(f);
                List<Placed> lines = new List<Placed>();
                _lines.Add(lines);
                int row = 0;
                while (par < doc.Pars.Count) {
                    RichPar p = doc.Pars[par];
                    if (p.Kind == (int)RichKind.Page) {
                        par++;                      // the text goes on in the next frame
                        break;
                    }
                    if (p.Kind == (int)RichKind.Contents) {
                        // the entries go on over frames; at counts those already placed
                        if (row >= f.Height) {
                            break;                  // the frame is full: the next one
                        }
                        List<int> headings = doc.ContentsOf(p.Depth);
                        foreach (Rect free in Free(f, row, 1)) {
                            Placed entry = new Placed();
                            entry.Line = _layout.MakeLine(par, 0, 0, free.W, 0);
                            entry.Line.Target = at < headings.Count ? headings[at] : -1;
                            entry.X = free.X;
                            entry.Y = row;
                            entry.Width = free.W;
                            lines.Add(entry);
                            at++;
                            break;
                        }
                        if (at >= headings.Count && at > 0) {
                            par++;
                            at = 0;
                        }
                        row++;
                        continue;
                    }
                    // an image is no higher than the frame, else it would never be placed
                    int rows = p.ImagePath != null ? Math.Max(1, Math.Min(p.ImageRows, f.Height)) : Math.Max(1, p.Size);
                    if (row + rows > f.Height) {
                        break;
                    }
                    bool placed = false;
                    if (p.ImagePath != null) {
                        Rect widest = new Rect(0, 0, 0, 0);
                        foreach (Rect free in Free(f, row, rows)) {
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
                    foreach (Rect free in Free(f, row, rows)) {
                        int indent, w, n = p.Text.Length;
                        RichLayout.Margins(p, at, free.W, out indent, out w);
                        if (indent >= free.W || at < n && RichLayout.CharWidth(p, at) > w) {
                            continue;
                        }
                        int end = RichLayout.Break(p, at, w, indent);
                        Placed line = new Placed();
                        line.Line = _layout.MakeLine(par, at, end - at, w, indent);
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
                empty = lines.Count == 0 ? empty + 1 : 0;
            }
        }

        /// <summary>The free stretches of rows rows from row on, left to right, MinStretch wide at least.</summary>
        static List<Rect> Free(RichFrame f, int row, int rows) {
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
            return lines.Count == 0 ? 0 : lines[lines.Count - 1].Y + lines[lines.Count - 1].Line.Height;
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
                if (doc.Pars[l.Line.Par].Kind == (int)RichKind.Contents) {
                    string page = null;
                    int hf, hc, hr;
                    if (l.Line.Target >= 0 && CellOf(l.Line.Target, 0, out hf, out hc, out hr)) {
                        page = PageNumber != null ? PageNumber(hf) : (hf + 1).ToString();
                    }
                    _layout.DrawEntry(s, t, l.Line, x + l.X, y + l.Y - firstRow, l.Width, page);
                    continue;
                }
                // DrawLine keeps a column of margin on both sides of the width it is given
                _layout.DrawLine(s, t, l.Line, x + l.X - 1, l.Width + 2, y + l.Y - firstRow, x, new Seal(), false, 0, 0, 0, 0);
            }
            s.Clip = clip;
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
                if (row < l.Y || row >= l.Y + l.Line.Height || column < l.X || column >= l.X + l.Width) {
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
                    if (l.Line.Par == paragraph && l.Line.At <= character && character <= l.Line.At + l.Line.Length) {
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
