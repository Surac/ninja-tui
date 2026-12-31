// A RichMemo that sets its text into a chain of boxes, one after the other, and is written in right there (RichFlow lays
// the text out): the text of linked text frames and of columns. The caret, the selection, the keys and the mouse follow
// the text from box to box.
using System;
using System.Collections.Generic;

namespace NjTui {

    public sealed partial class RichMemo {
        Rect[] _chain;                          // the boxes, counted from the control's top left corner (null: no chain)
        RichFlow _flow;
        RichDocument _flowDoc;
        int _flowVersion;
        int _chainX = -1;                       // the column Up and Down keep

        /// <summary>The boxes the text runs through, counted from the control's top left corner; null (the default): the
        /// text fills the control as usual. With boxes the control draws and takes clicks only inside them, and Bar, Ruler
        /// and PageSetup do not count.</summary>
        public IReadOnlyList<Rect> Chain {
            get { return _chain; }
            set {
                Rect[] boxes = null;
                if (value != null) {
                    boxes = new Rect[value.Count];
                    for (int i = 0; i < boxes.Length; i++) {
                        boxes[i] = value[i];
                        if (_chain == null || _chain.Length != boxes.Length || _chain[i].W != boxes[i].W || _chain[i].H != boxes[i].H) {
                            _flow = null;       // only a new size changes the layout, a new place does not
                        }
                    }
                }
                _chain = boxes;
            }
        }

        /// <summary>True when the text does not fit into the boxes of Chain.</summary>
        public bool ChainOverflow {
            get { return _chain != null && Flow().Overflow; }
        }

        /// <summary>The text set into the boxes, as it is now.</summary>
        RichFlow Flow() {
            if (_flow == null || _flowDoc != _doc || _flowVersion != _doc.Version) {
                _flow = new RichFlow(_doc);
                _flow.DrawImage = _layout.DrawImage;
                _flow.Fill(delegate(int i) {
                    return i < _chain.Length ? new RichFrame(Math.Max(1, _chain[i].W), Math.Max(1, _chain[i].H)) : null;
                });
                _flowDoc = _doc;
                _flowVersion = _doc.Version;
            }
            return _flow;
        }

        /// <summary>Where the caret stands, counted from the control's top left corner; false when its place got no box.</summary>
        internal bool ChainCaret(out int x, out int y) {
            x = 0;
            y = 0;
            int box, line;
            if (_chain == null || !Flow().Locate(_row, _col, out box, out line)) {
                return false;
            }
            int column, row;
            _flow.CellAt(box, line, _col, out column, out row);
            x = _chain[box].X + Math.Min(column, Math.Max(0, _chain[box].W - 1));
            y = _chain[box].Y + row;
            return true;
        }

        /// <summary>The box at a screen cell (-1: none).</summary>
        internal int ChainBoxAt(int x, int y) {
            for (int i = 0; _chain != null && i < _chain.Length; i++) {
                if (x >= Bounds.X + _chain[i].X && x < Bounds.X + _chain[i].X + _chain[i].W && y >= Bounds.Y + _chain[i].Y && y < Bounds.Y + _chain[i].Y + _chain[i].H) {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The caret to the start of what a box shows, unless it stands in that box already.</summary>
        internal void ChainEnter(int box) {
            int at, line, par, col;
            if (_chain == null || Flow().Locate(_row, _col, out at, out line) && at == box) {
                return;
            }
            if (_flow.StartOf(box, out par, out col)) {
                Go(par, col, false, false);
            }
        }

        /// <summary>The boxes with their text, the selection and the caret; what lies between them stays as it is.</summary>
        void DrawChain(Screen s) {
            Theme t = App.Theme;
            RichFlow flow = Flow();
            int r0, c0, r1, c1;
            bool sel = Selection(out r0, out c0, out r1, out c1);
            for (int i = 0; i < _chain.Length; i++) {
                Rect r = new Rect(Bounds.X + _chain[i].X, Bounds.Y + _chain[i].Y, _chain[i].W, _chain[i].H);
                s.Fill(r, ' ', t.Input);
                flow.Draw(s, t, i, r.X, r.Y, 0, r.H, sel, r0, c0, r1, c1);
                if (flow.Overflow && i == _chain.Length - 1 && r.W > 0 && r.H > 0) {
                    s.Put(r.X + r.W - 1, r.Y + r.H - 1, s.Ascii ? '>' : '…', t.ListSel);
                }
            }
            int x, y;
            if (Focused && ChainCaret(out x, out y)) {
                x += Bounds.X;
                y += Bounds.Y;
                Rect clip = s.Clip;
                if (x >= clip.X && x < clip.X + clip.W && y >= clip.Y && y < clip.Y + clip.H) {
                    s.CursorX = x;
                    s.CursorY = y;
                    s.CursorBlock = false;
                }
            }
        }

        /// <summary>The keys that go by the lines as the boxes show them: Up, Down, PgUp, PgDn (a box), Home and End.</summary>
        bool ChainKey(KeyEvent e) {
            if (e.Ctrl || e.Alt || e.Code != KeyCode.Up && e.Code != KeyCode.Down && e.Code != KeyCode.PgUp && e.Code != KeyCode.PgDn && e.Code != KeyCode.Home && e.Code != KeyCode.End) {
                if (e.Code != KeyCode.Up && e.Code != KeyCode.Down) {
                    _chainX = -1;
                }
                return false;
            }
            int box, line, par, col;
            if (!Flow().Locate(_row, _col, out box, out line)) {
                return true;                    // the caret's place got no box: the line keys have nowhere to go
            }
            int x, row;
            _flow.CellAt(box, line, _col, out x, out row);
            if (e.Code == KeyCode.Home || e.Code == KeyCode.End) {
                _flow.PositionIn(box, line, e.Code == KeyCode.Home ? 0 : int.MaxValue, out par, out col);
                _chainX = -1;
            } else {
                if (_chainX >= 0) {
                    x = _chainX;
                }
                int dir = e.Code == KeyCode.Up || e.Code == KeyCode.PgUp ? -1 : 1;
                if (e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn) {
                    int to = box + dir;
                    if (to < 0 || to >= _chain.Length || !_flow.StartOf(to, out par, out col)) {
                        return true;
                    }
                } else {
                    if (!_flow.Step(ref box, ref line, dir, x)) {
                        return true;
                    }
                    _flow.PositionIn(box, line, x, out par, out col);
                }
                _chainX = x;
            }
            Go(par, col, e.Shift, false);
            return true;
        }

        /// <summary>A click in a box puts the caret there, a drag selects, a double click a word, a triple click the paragraph.</summary>
        bool ChainMouse(KeyEvent e) {
            bool press = e.Mouse == MouseKind.Press && e.Button == 0;
            if (!press && !(e.Mouse == MouseKind.Drag && App.Capture == this)) {
                if (e.Mouse == MouseKind.Release && App.Capture == this) {
                    App.Capture = null;
                    return true;
                }
                return false;
            }
            int box = ChainBoxAt(e.X, e.Y);
            if (box < 0 && !press) {            // dragged out of the boxes: the nearest one above
                for (int i = 0; i < _chain.Length; i++) {
                    if (box < 0 || e.Y >= Bounds.Y + _chain[i].Y && e.X >= Bounds.X + _chain[i].X) {
                        box = i;
                    }
                }
            }
            if (box < 0) {
                return false;
            }
            int line = Flow().LineNear(box, e.X - Bounds.X - _chain[box].X, e.Y - Bounds.Y - _chain[box].Y);
            if (line < 0) {
                return true;                    // an empty box
            }
            int par, col;
            _flow.PositionIn(box, line, e.X - Bounds.X - _chain[box].X, out par, out col);
            _chainX = -1;
            if (press) {
                App.Capture = this;
                Pick(par, col, e.Clicks, e.Shift);
            } else {
                Go(par, col, true, false);
            }
            return true;
        }
    }

    public sealed partial class RichFlow {
        /// <summary>The line the caret before a character stands on: its frame and number there.</summary>
        internal bool Locate(int par, int col, out int frame, out int line) {
            frame = 0;
            line = 0;
            bool found = false;
            for (int i = 0; i < _lines.Count; i++) {
                for (int k = 0; k < _lines[i].Count; k++) {
                    Placed l = _lines[i][k];
                    if (l.Line.Own == null && l.Line.Par == par && l.Line.At <= col && col <= l.Line.At + l.Line.Length) {
                        frame = i;                      // the last such line: the end of one is the start of the next
                        line = k;
                        found = true;
                    }
                }
            }
            return found;
        }

        /// <summary>The cell of the caret before character col of a line.</summary>
        internal void CellAt(int frame, int line, int col, out int column, out int row) {
            Placed l = _lines[frame][line];
            column = l.X + l.Line.Indent + l.Line.X[Math.Clamp(col - l.Line.At, 0, l.Line.Length)];
            row = l.Y + l.Line.Height - 1;
        }

        /// <summary>The character of a line at a column of its frame.</summary>
        internal void PositionIn(int frame, int line, int column, out int par, out int col) {
            Placed l = _lines[frame][line];
            par = l.Line.Par;
            int x = column == int.MaxValue ? int.MaxValue : column - l.X - l.Line.Indent, n = 0;
            System.Text.StringBuilder text = _layout.Document.Pars[par].Text;
            // the end of a line that goes on belongs to the next line: the caret stops before its last character
            int last = l.Line.At + l.Line.Length;
            int stop = last < text.Length && l.Line.Length > 0 ? l.Line.Length - 1 : l.Line.Length;
            while (n < stop && l.Line.X[n + 1] <= x) {
                n++;
            }
            col = CharPairs.Snap(text, l.Line.At + n);
        }

        /// <summary>The line of text at a cell of a frame, or the nearest one (-1: the frame has none).</summary>
        internal int LineNear(int frame, int column, int row) {
            if (frame < 0 || frame >= _lines.Count) {
                return -1;
            }
            int best = -1;
            long score = long.MaxValue;
            for (int k = 0; k < _lines[frame].Count; k++) {
                Placed l = _lines[frame][k];
                if (l.Line.Own != null) {
                    continue;
                }
                long rows = row < l.Y ? l.Y - row : Math.Max(0, row - (l.Y + l.Line.Height - 1));
                long columns = column < l.X ? l.X - column : Math.Max(0, column - (l.X + l.Width - 1));
                if (rows * 100000 + columns < score) {
                    score = rows * 100000 + columns;
                    best = k;
                }
            }
            return best;
        }

        /// <summary>The line above (dir -1) or below a line, at a column, on into the frame before or after.</summary>
        internal bool Step(ref int frame, ref int line, int dir, int column) {
            int y = _lines[frame][line].Y;
            for (int i = frame; i >= 0 && i < _lines.Count; i += dir) {
                int row = dir < 0 ? -1 : int.MaxValue;
                foreach (Placed l in _lines[i]) {
                    if (l.Line.Own == null && (i != frame || (dir < 0 ? l.Y < y : l.Y > y))) {
                        row = dir < 0 ? Math.Max(row, l.Y) : Math.Min(row, l.Y);
                    }
                }
                if (row >= 0 && row != int.MaxValue) {
                    line = LineNear(i, column, row);
                    frame = i;
                    return true;
                }
            }
            return false;
        }
    }
}
