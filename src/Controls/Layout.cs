// Automatic dialog layout (ideas from WPF Grid/StackPanel, Qt box layouts with stretch and CSS flexbox): a dialog is a
// tree of nodes (stack, grid, spacer, leaf); every node reports a minimum and a preferred size, extra room is shared by
// weights (Star), and the dialog sizes itself to its content within the terminal. DialogBuilder makes a Dialog from a tree
// and arranges it again whenever the terminal changes its size; Dialog.Icon gets a column at the left. An IconControl
// is a leaf like any other control.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>One node of the layout tree.</summary>
    public abstract class LNode {
        /// <summary>weight along the parent's main axis (0: keeps its preferred size)</summary>
        public int Grow { get; set; }
        /// <summary>fills the parent's cross axis (else keeps its preferred size)</summary>
        public bool FillCross { get; set; }
        /// <summary>Smallest width, set by Measure.</summary>
        public int MinW { get; set; }
        /// <summary>Smallest height, set by Measure.</summary>
        public int MinH { get; set; }
        /// <summary>Preferred width, set by Measure.</summary>
        public int PrefW { get; set; }
        /// <summary>Preferred height, set by Measure.</summary>
        public int PrefH { get; set; }
        /// <summary>The node takes part in the layout (false: hidden, takes no room).</summary>
        public bool Visible { get; set; } = true;

        /// <summary>Decides what is visible for this much room (responsive nodes), before measuring.</summary>
        public virtual void Prepare(int availW, int availH) {
        }

        /// <summary>Computes MinW, MinH, PrefW and PrefH.</summary>
        public abstract void Measure();

        /// <summary>Places the node in a rectangle (relative to the dialog's top-left corner).</summary>
        public abstract void Arrange(int x, int y, int w, int h);

        /// <summary>Adds the controls of the visible leaves in tree order (which is the Tab order).</summary>
        public abstract void Collect(List<Control> list);
    }

    /// <summary>A node that holds one control.</summary>
    public sealed class LLeaf : LNode {
        /// <summary>The control the node places.</summary>
        public Control C { get; set; }
        /// <summary>the control takes all the width it is given</summary>
        public bool FillW { get; set; }
        /// <summary>... and all the height</summary>
        public bool FillH { get; set; }
        readonly int _w, _h;                // the preferred size: the control's size when the leaf was made

        /// <summary>Leaf for a control; its size now is its preferred size (arranging changes the control, not the preference).</summary>
        public LLeaf(Control c) {
            C = c;
            _w = c.Width;
            _h = c.Height;
        }

        /// <summary>A leaf that stretches in width.</summary>
        public LLeaf Wide() {
            FillW = true;
            FillCross = true;           // in a vertical stack it takes the stack's width
            return this;
        }

        /// <summary>A leaf that stretches in height (weight 1 along a vertical stack).</summary>
        public LLeaf Tall() {
            FillH = true;
            Grow = 1;
            return this;
        }

        /// <summary>A leaf that takes all the room along the main axis of a horizontal stack (weight 1) and stretches in width.</summary>
        public LLeaf Stretch() {
            FillW = true;
            Grow = 1;
            return this;
        }

        /// <summary>The control's size is the preferred size; a stretching control may shrink to 10 columns / 3 rows.</summary>
        public override void Measure() {
            PrefW = _w;
            PrefH = _h;
            MinW = FillW ? Math.Min(_w, 10) : _w;
            MinH = FillH ? Math.Min(_h, 3) : _h;
        }

        /// <summary>Sets the control's place and size.</summary>
        public override void Arrange(int x, int y, int w, int h) {
            C.Left = x;
            C.Top = y;
            C.Width = FillW ? w : Math.Min(PrefW, w);
            C.Height = FillH ? h : Math.Min(PrefH, h);
        }

        /// <summary>Adds the control.</summary>
        public override void Collect(List<Control> list) {
            if (Visible) {
                list.Add(C);
            }
        }
    }

    /// <summary>Empty room that takes extra space.</summary>
    public sealed class LSpacer : LNode {

        /// <summary>Spacer with a weight.</summary>
        public LSpacer(int grow) {
            Grow = grow;
        }

        /// <summary>Nothing to measure.</summary>
        public override void Measure() {
            MinW = MinH = PrefW = PrefH = 0;
        }

        /// <summary>Nothing to place.</summary>
        public override void Arrange(int x, int y, int w, int h) {
        }

        /// <summary>No controls.</summary>
        public override void Collect(List<Control> list) {
        }
    }

    /// <summary>Shows its content only when the room is at least minW x minH (a second column, a live preview).</summary>
    public sealed class LResponsive : LNode {
        /// <summary>The node shown when there is room.</summary>
        public LNode Inner { get; set; }
        /// <summary>Width the room needs for the node to show.</summary>
        public int NeedW { get; set; }
        /// <summary>Height the room needs for the node to show.</summary>
        public int NeedH { get; set; }
        /// <summary>shown when the room is SMALLER than needed (the narrow variant of a wide one)</summary>
        public bool Below { get; set; }

        /// <summary>Responsive wrapper.</summary>
        public LResponsive(LNode inner, int needW, int needH) {
            Inner = inner;
            NeedW = needW;
            NeedH = needH;
            Grow = inner.Grow;
            FillCross = inner.FillCross;
        }

        /// <summary>Visible when the room is large enough.</summary>
        public override void Prepare(int availW, int availH) {
            Visible = Below ? !(availW >= NeedW && availH >= NeedH) : availW >= NeedW && availH >= NeedH;
            Inner.Visible = Visible;
            if (Visible) {
                Inner.Prepare(availW, availH);
            }
        }

        /// <summary>The content's sizes, or nothing when hidden.</summary>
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

        /// <summary>Places the content.</summary>
        public override void Arrange(int x, int y, int w, int h) {
            if (Visible) {
                Inner.Arrange(x, y, w, h);
            }
        }

        /// <summary>The content's controls.</summary>
        public override void Collect(List<Control> list) {
            if (Visible) {
                Inner.Collect(list);
            }
        }
    }

    /// <summary>Children one after another (vertical or horizontal) with a gap; extra room goes to the children with a weight.</summary>
    public sealed class LStack : LNode {
        /// <summary>The children in order.</summary>
        public readonly List<LNode> Items = new List<LNode>();
        /// <summary>Stack top to bottom (else left to right).</summary>
        public bool Vertical { get; set; }
        /// <summary>Cells between two children.</summary>
        public int Gap { get; set; }
        /// <summary>the gap may shrink down to this when the room is short (-1: it never shrinks)</summary>
        public int GapMin { get; set; } = -1;

        /// <summary>Stack with a direction and a gap between children.</summary>
        public LStack(bool vertical, int gap) {
            Vertical = vertical;
            Gap = gap;
        }

        /// <summary>A stack whose gap shrinks (down to gapMin) before its children do when the room is short.</summary>
        public LStack(bool vertical, int gap, int gapMin) {
            Vertical = vertical;
            Gap = gap;
            GapMin = gapMin;
        }

        /// <summary>The smallest gap the stack accepts.</summary>
        int LeastGap {
            get { return GapMin >= 0 ? Math.Min(GapMin, Gap) : Gap; }
        }

        /// <summary>Adds a child and returns the stack.</summary>
        public LStack Add(LNode n) {
            Items.Add(n);
            return this;
        }

        /// <summary>Adds a control as a leaf and returns the leaf.</summary>
        public LLeaf Add(Control c) {
            LLeaf l = new LLeaf(c);
            Items.Add(l);
            return l;
        }

        /// <summary>Passes the room on.</summary>
        public override void Prepare(int availW, int availH) {
            for (int i = 0; i < Items.Count; i++) {
                Items[i].Prepare(availW, availH);
            }
        }

        /// <summary>Main axis: sums plus gaps; cross axis: the widest child.</summary>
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

        /// <summary>
        /// Gives each child its main-axis share: its preferred size plus a weighted part of the extra room (or less, down to
        /// the minimum, when the room is short).
        /// </summary>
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

        /// <summary>The children's controls.</summary>
        public override void Collect(List<Control> list) {
            for (int i = 0; i < Items.Count; i++) {
                if (Items[i].Visible) {
                    Items[i].Collect(list);
                }
            }
        }
    }

    /// <summary>A frame around a node (a group box): one cell of room on every side, the frame follows its members when drawn.</summary>
    public sealed class LFrame : LNode {
        /// <summary>The node inside the frame.</summary>
        public LNode Inner { get; set; }
        /// <summary>The group box drawn as the frame.</summary>
        public GroupBox Box { get; set; }

        /// <summary>Frame node for a group box around the inner node.</summary>
        public LFrame(GroupBox box, LNode inner) {
            Box = box;
            Inner = inner;
            Grow = inner.Grow;
            FillCross = inner.FillCross;
        }

        /// <summary>Passes the room on.</summary>
        public override void Prepare(int availW, int availH) {
            Inner.Visible = Visible;
            Inner.Prepare(availW - 2, availH - 2);
        }

        /// <summary>The content plus the frame.</summary>
        public override void Measure() {
            Inner.Measure();
            MinW = Inner.MinW + 2;
            MinH = Inner.MinH + 2;
            PrefW = Inner.PrefW + 2;
            PrefH = Inner.PrefH + 2;
        }

        /// <summary>The content inside the frame.</summary>
        public override void Arrange(int x, int y, int w, int h) {
            Inner.Arrange(x + 1, y + 1, Math.Max(0, w - 2), Math.Max(0, h - 2));
            Box.Fit();
        }

        /// <summary>The frame, then the content.</summary>
        public override void Collect(List<Control> list) {
            if (Visible) {
                list.Add(Box);
                Inner.Collect(list);
            }
        }
    }

    /// <summary>A node that places its controls itself (a picture with drawers that fold): a preferred size and a callback.</summary>
    public sealed class LCustom : LNode {
        readonly Action<int, int, int, int> _arrange;
        readonly Control[] _controls;

        /// <summary>Custom node with a preferred size, an arrange callback (x, y, w, h) and the controls it places.</summary>
        public LCustom(int prefW, int prefH, Action<int, int, int, int> arrange, params Control[] controls) {
            PrefW = MinW = prefW;
            PrefH = MinH = prefH;
            _arrange = arrange;
            _controls = controls;
        }

        /// <summary>The sizes are fixed at creation.</summary>
        public override void Measure() {
        }

        /// <summary>Calls the callback.</summary>
        public override void Arrange(int x, int y, int w, int h) {
            _arrange(x, y, w, h);
        }

        /// <summary>The controls it places.</summary>
        public override void Collect(List<Control> list) {
            if (Visible) {
                list.AddRange(_controls);
            }
        }
    }

    /// <summary>Rows and columns: a column is Auto (as wide as its widest cell), a fixed number or Star ("*" or "2*": shares the rest).</summary>
    public sealed class LGrid : LNode {
        readonly List<LNode[]> _rows = new List<LNode[]>();
        readonly List<int> _rowGrow = new List<int>();
        readonly int[] _colFixed;           // fixed width, or -1
        readonly int[] _colStar;            // star weight, or 0
        /// <summary>Columns between two grid columns.</summary>
        public int HGap { get; set; } = 2;
        /// <summary>Rows between two grid rows.</summary>
        public int VGap { get; set; } = 0;
        int[] _colPref, _colMin, _rowPref, _rowMin;

        /// <summary>Grid with a column spec such as "A,*" or "A,2*,10".</summary>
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

        /// <summary>Adds a row of cells (null: an empty cell); rowGrow is the row's weight for extra height.</summary>
        public LGrid Row(int rowGrow, params LNode[] cells) {
            _rows.Add(cells);
            _rowGrow.Add(rowGrow);
            return this;
        }

        /// <summary>Adds a row of controls.</summary>
        public LGrid Row(params Control[] cells) {
            LNode[] n = new LNode[cells.Length];
            for (int i = 0; i < cells.Length; i++) {
                n[i] = cells[i] == null ? null : new LLeaf(cells[i]);
            }
            return Row(0, n);
        }

        /// <summary>Passes the room on.</summary>
        public override void Prepare(int availW, int availH) {
            for (int r = 0; r < _rows.Count; r++) {
                for (int c = 0; c < _rows[r].Length; c++) {
                    if (_rows[r][c] != null) {
                        _rows[r][c].Prepare(availW, availH);
                    }
                }
            }
        }

        /// <summary>Column widths from the widest cells, row heights from the tallest.</summary>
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

        /// <summary>Shares extra width among the star columns and extra height among the rows with a weight.</summary>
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

        /// <summary>The cells' controls, row by row.</summary>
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

    /// <summary>
    /// Makes a dialog from a layout tree: sizes it to the content (or to the whole terminal when Fill is set), places the
    /// controls and arranges again when the terminal changes its size.
    /// </summary>
    public static class DialogBuilder {

        /// <summary>Builds the dialog; padding is the room between the frame and the content.</summary>
        public static Dialog Build(string title, LNode root, UiApp app, bool fill) {
            Dialog d = new Dialog(title, 10, 5);
            d.Center(10, 5, app);
            d.Relayout = delegate(Dialog dd) {
                Arrange(dd, root, app, fill);
            };
            Arrange(d, root, app, fill);
            return d;
        }

        /// <summary>Measures for the room the terminal gives, picks the dialog's size and places the controls.</summary>
        public static void Arrange(Dialog d, LNode root, UiApp app, bool fill) {
            int sw = app.Screen.Width;
            int sh = app.Screen.Height;
            int maxW = Math.Max(30, Math.Min(sw - 2, Dialog.MaxWidth(app.Screen)));     // at most 75 % of the screen (small terminals: all of it)
            int maxH = Math.Max(8, Math.Min(sh - 3, Dialog.MaxHeight(app.Screen)));    // at most 85 %, between menu bar and footer line
            // Dialog.Icon: an icon column at the left (under the title), the tree to the right of it
            int icon = d.Icon != null && TextIcons.IndexOf(d.Icon) >= 0 && maxW - (TextIcons.Width + 2) >= 30 ? TextIcons.Width + 2 : 0;
            root.Visible = true;
            root.Prepare(maxW - 4 - icon, maxH - 4);
            root.Measure();
            int w = fill ? maxW : Math.Min(maxW, Math.Max(root.PrefW + 4 + icon, 40));
            if (!fill && sw >= w + 40) {
                w = Math.Min(maxW, w * 3 / 2);                // a wide terminal: 1.5 times the width, Star parts take it
            }
            int h = fill ? maxH : Math.Min(maxH, root.PrefH + 4);         // a blank row below the title and above the frame, like every dialog
            List<Control> controls = new List<Control>();
            root.Collect(controls);
            if (icon > 0) {
                h = Math.Max(h, Math.Min(maxH, TextIcons.Height + 2));
                if (d.IconView == null || TextIcons.Names[d.IconView.Icon] != d.Icon) {
                    d.IconView = new IconControl(2, 1, d.Icon);
                }
                controls.Add(d.IconView);
            }
            Control focus = d.Focus;
            d.ControlList.Clear();
            d.Focus = null;
            for (int i = 0; i < controls.Count; i++) {
                d.Add(controls[i]);
            }
            if (focus != null && controls.Contains(focus)) {
                d.Focus = focus;
            }
            root.Arrange(2 + icon, 2, w - 4 - icon, h - 4);
            int x = Math.Max(0, (sw - w) / 2);
            int y = Math.Max(1, (sh - h) / 2);
            d.Bounds = new Rect(x, y, w, h);
        }
    }
}
