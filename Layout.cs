// Automatic dialog layout (ideas from WPF Grid/StackPanel, Qt box layouts with stretch and CSS flexbox): a dialog is a
// tree of nodes (stack, grid, spacer, leaf); every node reports a minimum and a preferred size, extra room is shared by
// weights (Star), and the dialog sizes itself to its content within the terminal. DialogBuilder makes a Dialog from a tree
// and arranges it again whenever the terminal changes its size.
using System;
using System.Collections.Generic;

namespace NjTui {

    // One node of the layout tree.
    public abstract class LNode {
        public int Grow;                    // weight along the parent's main axis (0: keeps its preferred size)
        public bool FillCross;              // fills the parent's cross axis (else keeps its preferred size)
        public int MinW, MinH, PrefW, PrefH;
        public bool Visible = true;

        // Decides what is visible for this much room (responsive nodes), before measuring.
        public virtual void Prepare(int availW, int availH) {
        }

        // Computes MinW, MinH, PrefW and PrefH.
        public abstract void Measure();

        // Places the node in a rectangle (relative to the dialog's top-left corner).
        public abstract void Arrange(int x, int y, int w, int h);

        // Adds the controls of the visible leaves in tree order (which is the Tab order).
        public abstract void Collect(List<Control> list);
    }

    // A node that holds one control.
    public sealed class LLeaf : LNode {
        public Control C;
        public bool FillW;                  // the control takes all the width it is given
        public bool FillH;                  // ... and all the height
        readonly int _w, _h;                // the preferred size: the control's size when the leaf was made

        // Leaf for a control; its size now is its preferred size (arranging changes the control, not the preference).
        public LLeaf(Control c) {
            C = c;
            _w = c.W;
            _h = c.H;
        }

        // A leaf that stretches in width.
        public LLeaf Wide() {
            FillW = true;
            FillCross = true;           // in a vertical stack it takes the stack's width
            return this;
        }

        // A leaf that stretches in height (weight 1 along a vertical stack).
        public LLeaf Tall() {
            FillH = true;
            Grow = 1;
            return this;
        }

        // A leaf that takes all the room along the main axis of a horizontal stack (weight 1) and stretches in width.
        public LLeaf Stretch() {
            FillW = true;
            Grow = 1;
            return this;
        }

        // The control's size is the preferred size; a stretching control may shrink to 10 columns / 3 rows.
        public override void Measure() {
            PrefW = _w;
            PrefH = _h;
            MinW = FillW ? Math.Min(_w, 10) : _w;
            MinH = FillH ? Math.Min(_h, 3) : _h;
        }

        // Sets the control's place and size.
        public override void Arrange(int x, int y, int w, int h) {
            C.RX = x;
            C.RY = y;
            C.W = FillW ? w : Math.Min(PrefW, w);
            C.H = FillH ? h : Math.Min(PrefH, h);
        }

        // Adds the control.
        public override void Collect(List<Control> list) {
            if (Visible) {
                list.Add(C);
            }
        }
    }

    // Empty room that takes extra space.
    public sealed class LSpacer : LNode {

        // Spacer with a weight.
        public LSpacer(int grow) {
            Grow = grow;
        }

        // Nothing to measure.
        public override void Measure() {
            MinW = MinH = PrefW = PrefH = 0;
        }

        // Nothing to place.
        public override void Arrange(int x, int y, int w, int h) {
        }

        // No controls.
        public override void Collect(List<Control> list) {
        }
    }

    // Shows its content only when the room is at least minW x minH (a second column, a live preview).
    public sealed class LResponsive : LNode {
        public LNode Inner;
        public int NeedW, NeedH;
        public bool Below;                  // shown when the room is SMALLER than needed (the narrow variant of a wide one)

        // Responsive wrapper.
        public LResponsive(LNode inner, int needW, int needH) {
            Inner = inner;
            NeedW = needW;
            NeedH = needH;
            Grow = inner.Grow;
            FillCross = inner.FillCross;
        }

        // Visible when the room is large enough.
        public override void Prepare(int availW, int availH) {
            Visible = Below ? !(availW >= NeedW && availH >= NeedH) : availW >= NeedW && availH >= NeedH;
            Inner.Visible = Visible;
            if (Visible) {
                Inner.Prepare(availW, availH);
            }
        }

        // The content's sizes, or nothing when hidden.
        public override void Measure() {
            if (!Visible) {
                MinW = MinH = PrefW = PrefH = 0;
                return;
            }
            Inner.Measure();
            MinW = Inner.MinW;
            MinH = Inner.MinH;
            PrefW = Inner.PrefW;
            PrefH = Inner.PrefH;
        }

        // Places the content.
        public override void Arrange(int x, int y, int w, int h) {
            if (Visible) {
                Inner.Arrange(x, y, w, h);
            }
        }

        // The content's controls.
        public override void Collect(List<Control> list) {
            if (Visible) {
                Inner.Collect(list);
            }
        }
    }

    // Children one after another (vertical or horizontal) with a gap; extra room goes to the children with a weight.
    public sealed class LStack : LNode {
        public readonly List<LNode> Items = new List<LNode>();
        public bool Vertical;
        public int Gap;
        public int GapMin = -1;             // the gap may shrink down to this when the room is short (-1: it never shrinks)

        // Stack with a direction and a gap between children.
        public LStack(bool vertical, int gap) {
            Vertical = vertical;
            Gap = gap;
        }

        // A stack whose gap shrinks (down to gapMin) before its children do when the room is short.
        public LStack(bool vertical, int gap, int gapMin) {
            Vertical = vertical;
            Gap = gap;
            GapMin = gapMin;
        }

        // The smallest gap the stack accepts.
        int LeastGap {
            get { return GapMin >= 0 ? Math.Min(GapMin, Gap) : Gap; }
        }

        // Adds a child and returns the stack.
        public LStack Add(LNode n) {
            Items.Add(n);
            return this;
        }

        // Adds a control as a leaf and returns the leaf.
        public LLeaf Add(Control c) {
            LLeaf l = new LLeaf(c);
            Items.Add(l);
            return l;
        }

        // Passes the room on.
        public override void Prepare(int availW, int availH) {
            for (int i = 0; i < Items.Count; i++) {
                Items[i].Prepare(availW, availH);
            }
        }

        // Main axis: sums plus gaps; cross axis: the widest child.
        public override void Measure() {
            int n = 0;
            int mainMin = 0, mainPref = 0, crossMin = 0, crossPref = 0;
            for (int i = 0; i < Items.Count; i++) {
                LNode c = Items[i];
                if (!c.Visible) {
                    continue;
                }
                c.Measure();
                n++;
                mainMin += Vertical ? c.MinH : c.MinW;
                mainPref += Vertical ? c.PrefH : c.PrefW;
                crossMin = Math.Max(crossMin, Vertical ? c.MinW : c.MinH);
                crossPref = Math.Max(crossPref, Vertical ? c.PrefW : c.PrefH);
            }
            int gaps = n > 1 ? Gap * (n - 1) : 0;
            int least = n > 1 ? LeastGap * (n - 1) : 0;
            MinW = Vertical ? crossMin : mainMin + least;
            MinH = Vertical ? mainMin + least : crossMin;
            PrefW = Vertical ? crossPref : mainPref + gaps;
            PrefH = Vertical ? mainPref + gaps : crossPref;
        }

        // Gives each child its main-axis share: its preferred size plus a weighted part of the extra room (or less, down to
        // the minimum, when the room is short).
        public override void Arrange(int x, int y, int w, int h) {
            List<LNode> vis = new List<LNode>();
            for (int i = 0; i < Items.Count; i++) {
                if (Items[i].Visible) {
                    vis.Add(Items[i]);
                }
            }
            int n = vis.Count;
            int prefSum = 0;
            for (int i = 0; i < n; i++) {
                prefSum += Vertical ? vis[i].PrefH : vis[i].PrefW;
            }
            int gap = Gap;
            while (n > 1 && gap > LeastGap && prefSum + gap * (n - 1) > (Vertical ? h : w)) {
                gap--;                      // short of room: the gaps give way first
            }
            int avail = (Vertical ? h : w) - (n > 1 ? gap * (n - 1) : 0);
            int[] size = new int[n];
            int pref = 0, totalGrow = 0, slack = 0;
            for (int i = 0; i < n; i++) {
                size[i] = Vertical ? vis[i].PrefH : vis[i].PrefW;
                pref += size[i];
                totalGrow += vis[i].Grow;
                slack += size[i] - (Vertical ? vis[i].MinH : vis[i].MinW);
            }
            int extra = avail - pref;
            if (extra > 0 && totalGrow > 0) {
                int given = 0;
                int lastGrower = -1;
                for (int i = 0; i < n; i++) {
                    if (vis[i].Grow > 0) {
                        int add = extra * vis[i].Grow / totalGrow;
                        size[i] += add;
                        given += add;
                        lastGrower = i;
                    }
                }
                if (lastGrower >= 0) {
                    size[lastGrower] += extra - given;      // the rounding rest
                }
            } else if (extra < 0 && slack > 0) {
                int need = Math.Min(-extra, slack);
                int taken = 0;
                for (int i = 0; i < n; i++) {
                    int can = size[i] - (Vertical ? vis[i].MinH : vis[i].MinW);
                    int cut = need * can / slack;
                    size[i] -= cut;
                    taken += cut;
                }
                for (int i = 0; i < n && taken < need; i++) {
                    int can = size[i] - (Vertical ? vis[i].MinH : vis[i].MinW);
                    if (can > 0) {
                        size[i]--;
                        taken++;
                    }
                }
            }
            int pos = Vertical ? y : x;
            for (int i = 0; i < n; i++) {
                LNode c = vis[i];
                int crossAvail = Vertical ? w : h;
                int cross = c.FillCross ? crossAvail : Math.Min(Vertical ? c.PrefW : c.PrefH, crossAvail);
                if (Vertical) {
                    c.Arrange(x, pos, cross, size[i]);
                } else {
                    c.Arrange(pos, y, size[i], cross);
                }
                pos += size[i] + gap;
            }
        }

        // The children's controls.
        public override void Collect(List<Control> list) {
            for (int i = 0; i < Items.Count; i++) {
                if (Items[i].Visible) {
                    Items[i].Collect(list);
                }
            }
        }
    }

    // A frame around a node (a group box): one cell of room on every side, the frame follows its members when drawn.
    public sealed class LFrame : LNode {
        public LNode Inner;
        public GroupBox Box;

        // Frame node for a group box around the inner node.
        public LFrame(GroupBox box, LNode inner) {
            Box = box;
            Inner = inner;
            Grow = inner.Grow;
            FillCross = inner.FillCross;
        }

        // Passes the room on.
        public override void Prepare(int availW, int availH) {
            Inner.Visible = Visible;
            Inner.Prepare(availW - 2, availH - 2);
        }

        // The content plus the frame.
        public override void Measure() {
            Inner.Measure();
            MinW = Inner.MinW + 2;
            MinH = Inner.MinH + 2;
            PrefW = Inner.PrefW + 2;
            PrefH = Inner.PrefH + 2;
        }

        // The content inside the frame.
        public override void Arrange(int x, int y, int w, int h) {
            Inner.Arrange(x + 1, y + 1, Math.Max(0, w - 2), Math.Max(0, h - 2));
            Box.Fit();
        }

        // The frame, then the content.
        public override void Collect(List<Control> list) {
            if (Visible) {
                list.Add(Box);
                Inner.Collect(list);
            }
        }
    }

    // A node that places its controls itself (a picture with drawers that fold): a preferred size and a callback.
    public sealed class LCustom : LNode {
        readonly Action<int, int, int, int> _arrange;
        readonly Control[] _controls;

        // Custom node with a preferred size, an arrange callback (x, y, w, h) and the controls it places.
        public LCustom(int prefW, int prefH, Action<int, int, int, int> arrange, params Control[] controls) {
            PrefW = MinW = prefW;
            PrefH = MinH = prefH;
            _arrange = arrange;
            _controls = controls;
        }

        // The sizes are fixed at creation.
        public override void Measure() {
        }

        // Calls the callback.
        public override void Arrange(int x, int y, int w, int h) {
            _arrange(x, y, w, h);
        }

        // The controls it places.
        public override void Collect(List<Control> list) {
            if (Visible) {
                list.AddRange(_controls);
            }
        }
    }

    // Rows and columns: a column is Auto (as wide as its widest cell), a fixed number or Star ("*" or "2*": shares the rest).
    public sealed class LGrid : LNode {
        readonly List<LNode[]> _rows = new List<LNode[]>();
        readonly List<int> _rowGrow = new List<int>();
        readonly int[] _colFixed;           // fixed width, or -1
        readonly int[] _colStar;            // star weight, or 0
        public int HGap = 2;
        public int VGap = 0;
        int[] _colPref, _colMin, _rowPref, _rowMin;

        // Grid with a column spec such as "A,*" or "A,2*,10".
        public LGrid(string columns) {
            string[] p = columns.Split(',');
            _colFixed = new int[p.Length];
            _colStar = new int[p.Length];
            for (int i = 0; i < p.Length; i++) {
                string s = p[i].Trim();
                _colFixed[i] = -1;
                if (s.EndsWith("*", StringComparison.Ordinal)) {
                    _colStar[i] = s.Length == 1 ? 1 : int.Parse(s.Substring(0, s.Length - 1));
                } else if (s != "A") {
                    _colFixed[i] = int.Parse(s);
                }
            }
        }

        // Adds a row of cells (null: an empty cell); rowGrow is the row's weight for extra height.
        public LGrid Row(int rowGrow, params LNode[] cells) {
            _rows.Add(cells);
            _rowGrow.Add(rowGrow);
            return this;
        }

        // Adds a row of controls.
        public LGrid Row(params Control[] cells) {
            LNode[] n = new LNode[cells.Length];
            for (int i = 0; i < cells.Length; i++) {
                n[i] = cells[i] == null ? null : new LLeaf(cells[i]);
            }
            return Row(0, n);
        }

        // Passes the room on.
        public override void Prepare(int availW, int availH) {
            for (int r = 0; r < _rows.Count; r++) {
                for (int c = 0; c < _rows[r].Length; c++) {
                    if (_rows[r][c] != null) {
                        _rows[r][c].Prepare(availW, availH);
                    }
                }
            }
        }

        // Column widths from the widest cells, row heights from the tallest.
        public override void Measure() {
            int nc = _colFixed.Length;
            _colPref = new int[nc];
            _colMin = new int[nc];
            _rowPref = new int[_rows.Count];
            _rowMin = new int[_rows.Count];
            for (int r = 0; r < _rows.Count; r++) {
                for (int c = 0; c < nc && c < _rows[r].Length; c++) {
                    LNode n = _rows[r][c];
                    if (n == null || !n.Visible) {
                        continue;
                    }
                    n.Measure();
                    _colPref[c] = Math.Max(_colPref[c], n.PrefW);
                    _colMin[c] = Math.Max(_colMin[c], n.MinW);
                    _rowPref[r] = Math.Max(_rowPref[r], n.PrefH);
                    _rowMin[r] = Math.Max(_rowMin[r], n.MinH);
                }
            }
            for (int c = 0; c < nc; c++) {
                if (_colFixed[c] >= 0) {
                    _colPref[c] = _colMin[c] = _colFixed[c];
                }
            }
            int w = HGap * Math.Max(0, nc - 1);
            int wm = w;
            for (int c = 0; c < nc; c++) {
                w += _colPref[c];
                wm += _colMin[c];
            }
            int h = VGap * Math.Max(0, _rows.Count - 1);
            int hm = h;
            for (int r = 0; r < _rows.Count; r++) {
                h += _rowPref[r];
                hm += _rowMin[r];
            }
            PrefW = w;
            MinW = wm;
            PrefH = h;
            MinH = hm;
        }

        // Shares extra width among the star columns and extra height among the rows with a weight.
        public override void Arrange(int x, int y, int w, int h) {
            int nc = _colFixed.Length;
            int[] cw = new int[nc];
            int starTotal = 0;
            int sum = HGap * Math.Max(0, nc - 1);
            for (int c = 0; c < nc; c++) {
                cw[c] = _colPref[c];
                sum += cw[c];
                starTotal += _colStar[c];
            }
            int extra = w - sum;
            if (extra > 0 && starTotal > 0) {
                int given = 0;
                int last = -1;
                for (int c = 0; c < nc; c++) {
                    if (_colStar[c] > 0) {
                        int add = extra * _colStar[c] / starTotal;
                        cw[c] += add;
                        given += add;
                        last = c;
                    }
                }
                cw[last] += extra - given;
            } else if (extra < 0) {
                int need = -extra;
                for (int c = nc - 1; c >= 0 && need > 0; c--) {
                    int can = cw[c] - _colMin[c];
                    int cut = Math.Min(can, need);
                    cw[c] -= cut;
                    need -= cut;
                }
            }
            int nr = _rows.Count;
            int[] rh = new int[nr];
            int rowTotal = 0;
            int hsum = VGap * Math.Max(0, nr - 1);
            for (int r = 0; r < nr; r++) {
                rh[r] = _rowPref[r];
                hsum += rh[r];
                rowTotal += _rowGrow[r];
            }
            int hExtra = h - hsum;
            if (hExtra > 0 && rowTotal > 0) {
                int given = 0;
                int last = -1;
                for (int r = 0; r < nr; r++) {
                    if (_rowGrow[r] > 0) {
                        int add = hExtra * _rowGrow[r] / rowTotal;
                        rh[r] += add;
                        given += add;
                        last = r;
                    }
                }
                rh[last] += hExtra - given;
            }
            int py = y;
            for (int r = 0; r < nr; r++) {
                int px = x;
                for (int c = 0; c < nc; c++) {
                    LNode n = c < _rows[r].Length ? _rows[r][c] : null;
                    if (n != null && n.Visible) {
                        n.Arrange(px, py, cw[c], rh[r]);
                    }
                    px += cw[c] + HGap;
                }
                py += rh[r] + VGap;
            }
        }

        // The cells' controls, row by row.
        public override void Collect(List<Control> list) {
            for (int r = 0; r < _rows.Count; r++) {
                for (int c = 0; c < _rows[r].Length; c++) {
                    if (_rows[r][c] != null && _rows[r][c].Visible) {
                        _rows[r][c].Collect(list);
                    }
                }
            }
        }
    }

    // Makes a dialog from a layout tree: sizes it to the content (or to the whole terminal when Fill is set), places the
    // controls and arranges again when the terminal changes its size.
    public static class DialogBuilder {

        // Builds the dialog; padding is the room between the frame and the content.
        public static Dialog Build(string title, LNode root, UiApp app, bool fill) {
            Dialog d = new Dialog(title, 10, 5);
            d.Center(10, 5, app);
            d.Relayout = delegate(Dialog dd) {
                Arrange(dd, root, app, fill);
            };
            Arrange(d, root, app, fill);
            return d;
        }

        // Measures for the room the terminal gives, picks the dialog's size and places the controls.
        public static void Arrange(Dialog d, LNode root, UiApp app, bool fill) {
            int sw = app.Screen.Width;
            int sh = app.Screen.Height;
            int maxW = Math.Max(30, Math.Min(sw - 2, Dialog.MaxWidth(app.Screen)));     // at most 75 % of the screen (small terminals: all of it)
            int maxH = Math.Max(8, Math.Min(sh - 3, Dialog.MaxHeight(app.Screen)));    // at most 85 %, between menu bar and footer line
            root.Visible = true;
            root.Prepare(maxW - 4, maxH - 4);
            root.Measure();
            int w = fill ? maxW : Math.Min(maxW, Math.Max(root.PrefW + 4, 40));
            if (!fill && sw >= w + 40) {
                w = Math.Min(maxW, w * 3 / 2);                // a wide terminal: 1.5 times the width, Star parts take it
            }
            int h = fill ? maxH : Math.Min(maxH, root.PrefH + 4);         // a blank row below the title and above the frame, like every dialog
            List<Control> controls = new List<Control>();
            root.Collect(controls);
            Control focus = d.Focus;
            d.Controls.Clear();
            d.Focus = null;
            for (int i = 0; i < controls.Count; i++) {
                d.Add(controls[i]);
            }
            if (focus != null && controls.Contains(focus)) {
                d.Focus = focus;
            }
            root.Arrange(2, 2, w - 4, h - 4);
            int x = Math.Max(0, (sw - w) / 2);
            int y = Math.Max(1, (sh - h) / 2);
            d.Bounds = new Rect(x, y, w, h);
        }
    }
}
