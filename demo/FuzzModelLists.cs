// The models of --fuzz-model for the controls one chooses from: list view, tree view, combo box and tab control.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using NjTui;

namespace TuiDemo {

    /// <summary>The list behaviour as ListNav.cs describes it: a selection, a view of some rows and type-ahead.</summary>
    sealed class ListModel {
        public int Selected, Top, Rows, Page;
        public Func<int> Count;
        public Func<int, string> Label;
        string _typed = "";
        readonly Stopwatch _since = new Stopwatch();

        /// <summary>Selects an item and scrolls it into view.</summary>
        public void Move(int to) {
            Selected = Math.Max(0, Math.Min(Count() - 1, to));
            Fit(true);
        }

        /// <summary>Keeps the view inside the list; with keep the selection stays visible.</summary>
        public void Fit(bool keep) {
            Selected = Math.Min(Selected, Count() - 1);
            if (keep) {
                Top = Math.Min(Top, Selected);
                Top = Math.Max(Top, Selected - Rows + 1);
            }
            Top = Math.Max(0, Math.Min(Top, Count() - Rows));
        }

        /// <summary>A letter: within a second letters form a prefix, the same letter again goes to the next match.</summary>
        public void Type(char c) {
            if (!_since.IsRunning || _since.ElapsedMilliseconds > 1000) {
                _typed = "";
            }
            _since.Restart();
            if (!(_typed.Length == 1 && char.ToUpperInvariant(_typed[0]) == char.ToUpperInvariant(c))) {
                _typed += c;
            }
            int first = _typed.Length > 1 ? 0 : 1;
            for (int n = first; n < Count() + first; n++) {
                int k = (Selected + n) % Count();
                if (Label(k).StartsWith(_typed, StringComparison.OrdinalIgnoreCase)) {
                    Move(k);
                    return;
                }
            }
        }

        /// <summary>One of the moving keys: its name, its bytes and what it does.</summary>
        public string Key(Random r, out string what) {
            switch (r.Next(6)) {
                case 0: what = "Up"; Move(Selected - 1); return "\x1b[A";
                case 1: what = "Down"; Move(Selected + 1); return "\x1b[B";
                case 2: what = "PgUp"; Move(Selected - Page); return "\x1b[5~";
                case 3: what = "PgDn"; Move(Selected + Page); return "\x1b[6~";
                case 4: what = "Home"; Move(0); return "\x1b[H";
                default: what = "End"; Move(Count() - 1); return "\x1b[F";
            }
        }

        /// <summary>A word of one to three of the letters a, b, c.</summary>
        public static string Word(Random r) {
            string s = "";
            for (int i = r.Next(1, 4); i > 0; i--) {
                s += "abc"[r.Next(3)];
            }
            return s;
        }
    }

    /// <summary>A list view in details mode: keys, type-ahead, clicks and the wheel.</summary>
    sealed class ListSubject : Subject {
        ListView _list;
        readonly ListModel _m = new ListModel();
        readonly List<string> _items = new List<string>();
        readonly Random _make;

        public ListSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "list view"; } }

        public override void Build(UiApp app, Dialog d) {
            _list = new ListView(2, 1, 40, 9);
            _list.Columns.Add("Name");
            _list.Widths.Add(30);
            for (int i = _make.Next(1, 30); i > 0; i--) {
                _items.Add(ListModel.Word(_make));
                _list.Items.Add(new ListViewItem(_items[_items.Count - 1]));
            }
            _list.SelectedIndex = 0;
            _m.Count = delegate() { return _items.Count; };
            _m.Label = delegate(int k) { return _items[k]; };
            _m.Rows = 8;
            _m.Page = 7;
            d.Add(_list);
            d.FocusOn(_list);
        }

        public override string Step(Random r, out string what) {
            _m.Rows = _list.Bounds.H - 1;       // the dialog may stretch the view; one row is the head
            _m.Page = _m.Rows - 1;
            _m.Fit(false);
            int pick = r.Next(100);
            if (pick < 40) {
                return _m.Key(r, out what);
            }
            if (pick < 65) {
                char c = "abcABC"[r.Next(6)];
                what = "letter " + c;
                _m.Type(c);
                return c.ToString();
            }
            if (pick < 85) {
                int row = r.Next(_m.Rows);
                what = "click row " + row;
                if (_m.Top + row < _items.Count) {
                    _m.Move(_m.Top + row);
                }
                return Click(_list.Bounds.X + 2, _list.Bounds.Y + 1 + row);
            }
            bool down = r.Next(2) == 0;
            what = down ? "wheel down" : "wheel up";
            _m.Top += down ? 3 : -3;
            _m.Fit(false);
            return "\x1b[<" + (down ? 65 : 64) + ";" + (_list.Bounds.X + 3) + ";" + (_list.Bounds.Y + 3) + "M";
        }

        public override string Check() {
            if (_list.SelectedIndex != _m.Selected) {
                return "selection: expected " + _m.Selected + ", is " + _list.SelectedIndex + " of " + _items.Count + ", bounds " + _list.Bounds.H;
            }
            return null;
        }
    }

    /// <summary>A tree: moving, opening and closing with arrows, + - * and the mouse, type-ahead.</summary>
    sealed class TreeSubject : Subject {
        /// <summary>A node of the model.</summary>
        sealed class Node {
            public string Text;
            public bool Open;
            public Node Parent;
            public readonly List<Node> Children = new List<Node>();
            public TreeNode Real;
        }

        TreeView _tree;
        int _clicked = -1;
        readonly ListModel _m = new ListModel();
        readonly List<Node> _roots = new List<Node>(), _shown = new List<Node>();
        readonly Random _make;

        public TreeSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "tree"; } }

        /// <summary>A node with random children, down to three levels.</summary>
        Node Make(Node parent, int depth) {
            Node n = new Node();
            n.Text = ListModel.Word(_make);
            n.Parent = parent;
            n.Real = new TreeNode(n.Text);
            for (int i = depth < 2 && _make.Next(2) == 0 ? _make.Next(1, 4) : 0; i > 0; i--) {
                Node c = Make(n, depth + 1);
                n.Children.Add(c);
                n.Real.Add(c.Real);
            }
            return n;
        }

        /// <summary>The visible nodes in their order.</summary>
        void Show(List<Node> nodes) {
            for (int i = 0; i < nodes.Count; i++) {
                _shown.Add(nodes[i]);
                if (nodes[i].Open) {
                    Show(nodes[i].Children);
                }
            }
        }

        /// <summary>Lists the visible nodes again after one opened or closed; the selection keeps its node's row.</summary>
        void Relist() {
            _shown.Clear();
            Show(_roots);
            _m.Fit(true);
        }

        public override void Build(UiApp app, Dialog d) {
            _tree = new TreeView(2, 1, 40, 8);
            for (int i = _make.Next(1, 7); i > 0; i--) {
                Node n = Make(null, 0);
                _roots.Add(n);
                _tree.Roots.Add(n.Real);
            }
            _m.Count = delegate() { return _shown.Count; };
            _m.Label = delegate(int k) { return _shown[k].Text; };
            _m.Rows = 8;
            _m.Page = 7;
            Relist();
            _tree.Nav.Selected = 0;
            d.Add(_tree);
            d.FocusOn(_tree);
        }

        /// <summary>Opens a node and everything below it.</summary>
        static void OpenAll(Node n) {
            n.Open = n.Children.Count > 0;
            for (int i = 0; i < n.Children.Count; i++) {
                OpenAll(n.Children[i]);
            }
        }

        public override string Step(Random r, out string what) {
            _m.Rows = _tree.Bounds.H;
            _m.Page = _m.Rows - 1;
            _m.Fit(false);
            int pick = r.Next(100);
            Node at = _shown[_m.Selected];
            if (pick < 30) {
                return _m.Key(r, out what);
            }
            if (pick < 45) {
                bool right = r.Next(2) == 0;
                what = right ? "Right" : "Left";
                if (right && at.Children.Count > 0) {
                    if (!at.Open) {
                        at.Open = true;
                        Relist();
                    } else {
                        _m.Move(_m.Selected + 1);
                    }
                } else if (!right) {
                    if (at.Open) {
                        at.Open = false;
                        Relist();
                    } else if (at.Parent != null) {
                        _m.Move(_shown.IndexOf(at.Parent));
                    }
                }
                return right ? "\x1b[C" : "\x1b[D";
            }
            if (pick < 58) {
                char c = "+-*"[r.Next(3)];
                what = "key " + c;
                if (c == '*') {
                    OpenAll(at);
                } else {
                    at.Open = c == '+' && at.Children.Count > 0;
                }
                Relist();
                return c.ToString();
            }
            if (pick < 72) {
                char c = "abcABC"[r.Next(6)];
                what = "letter " + c;
                _m.Type(c);
                return c.ToString();
            }
            if (pick < 92) {
                int row = r.Next(_m.Rows), k = _m.Top + row;
                what = "click row " + row;
                if (k >= _shown.Count) {
                    return Click(_tree.Bounds.X + 30, _tree.Bounds.Y + row);
                }
                if (row == _clicked) {              // two clicks in one row may count as a double click
                    what = "nothing";
                    return "";
                }
                _clicked = row;
                Node n = _shown[k];
                int depth = 0;
                for (Node p = n.Parent; p != null; p = p.Parent) {
                    depth++;
                }
                bool mark = n.Children.Count > 0 && r.Next(2) == 0;
                _m.Move(k);
                if (mark) {
                    what = "click mark of row " + row;
                    n.Open = !n.Open;
                    Relist();
                    return Click(_tree.Bounds.X + 1 + depth * 2, _tree.Bounds.Y + row);
                }
                return Click(_tree.Bounds.X + 30, _tree.Bounds.Y + row);
            }
            bool down = r.Next(2) == 0;
            what = down ? "wheel down" : "wheel up";
            _m.Top += down ? 3 : -3;
            _m.Fit(false);
            return "\x1b[<" + (down ? 65 : 64) + ";" + (_tree.Bounds.X + 3) + ";" + (_tree.Bounds.Y + 3) + "M";
        }

        public override string Check() {
            if (_tree.Nav.Top != _m.Top) {
                return "top: expected " + _m.Top + ", is " + _tree.Nav.Top + " of " + _shown.Count + ", selected " + _tree.Nav.Selected + ", rows " + _tree.Bounds.H;
            }
            TreeNode has = _tree.SelectedNode;
            if (has != _shown[_m.Selected].Real) {
                return "selection: expected row " + _m.Selected + " \"" + _shown[_m.Selected].Text + "\", is row " + _tree.Nav.Selected;
            }
            for (int i = 0; i < _shown.Count; i++) {
                if (_shown[i].Real.Open != _shown[i].Open) {
                    return "open state: row " + i + " expected " + _shown[i].Open;
                }
            }
            return null;
        }
    }

    /// <summary>A combo box: choosing in place and in the dropped list with its filter.</summary>
    sealed class ComboSubject : Subject {
        ComboBox _combo;
        readonly List<string> _items = new List<string>(), _shown = new List<string>();
        readonly List<int> _map = new List<int>();
        readonly Random _make;
        int _chosen, _pick;
        bool _open;
        string _filter = "";

        public ComboSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "combo box"; } }

        public override void Build(UiApp app, Dialog d) {
            _combo = new ComboBox(2, 1, 30);
            for (int i = _make.Next(1, 9); i > 0; i--) {
                _items.Add(ListModel.Word(_make));
                _combo.Items.Add(_items[_items.Count - 1]);
            }
            _combo.SelectedIndex = 0;
            d.Add(_combo);
            d.FocusOn(_combo);
        }

        /// <summary>The entries that hold the filter text.</summary>
        void Filter() {
            _map.Clear();
            for (int i = 0; i < _items.Count; i++) {
                if (_items[i].IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0) {
                    _map.Add(i);
                }
            }
            _pick = 0;
        }

        public override string Step(Random r, out string what) {
            int key = r.Next(6);
            string[] names = { "Up", "Down", "Home", "End", "letter", "Enter" };
            char c = "abc"[r.Next(3)];
            what = names[key] + (key == 4 ? " " + c : "") + (_open ? " in the list" : "");
            if (_open && r.Next(8) == 0) {
                what = "Esc in the list";
                _open = false;
                return "\x1b";
            }
            if (_open && r.Next(12) == 0) {             // a new terminal size closes the list
                int w = r.Next(2) == 0 ? 80 : 101, h = r.Next(2) == 0 ? 24 : 48;
                if (w != Term.Width || h != Term.Height) {
                    what = "resize to " + w + "x" + h;
                    _open = false;
                    Term.Resize(w, h);
                    return null;
                }
            }
            if (_open) {
                int n = _map.Count;
                switch (key) {
                    case 0: _pick = Math.Max(0, _pick - 1); return "\x1b[A";
                    case 1: _pick = Math.Max(0, Math.Min(n - 1, _pick + 1)); return "\x1b[B";
                    case 2: _pick = 0; return "\x1b[H";
                    case 3: _pick = Math.Max(0, n - 1); return "\x1b[F";
                    case 4:
                        _filter += c;
                        Filter();
                        return c.ToString();
                }
                _open = false;
                if (_pick < n) {
                    _chosen = _map[_pick];
                }
                return "\r";
            }
            switch (key) {
                case 0: _chosen = Math.Max(0, _chosen - 1); return "\x1b[A";
                case 1: _chosen = Math.Min(_items.Count - 1, _chosen + 1); return "\x1b[B";
                case 2: _chosen = 0; return "\x1b[H";
                case 3: _chosen = _items.Count - 1; return "\x1b[F";
                case 4:
                    for (int n = 1; n <= _items.Count; n++) {
                        int k = (_chosen + n) % _items.Count;
                        if (_items[k][0] == c) {
                            _chosen = k;
                            break;
                        }
                    }
                    return c.ToString();
            }
            what = "Enter opens";
            _open = true;
            _filter = "";
            Filter();
            _pick = _chosen;
            return "\r";
        }

        public override string Check() {
            return _combo.SelectedIndex == _chosen ? null : "choice: expected " + _chosen + ", is " + _combo.SelectedIndex;
        }
    }

    /// <summary>A tab control with an input line on each of three pages: switching keeps what each page holds.</summary>
    sealed class TabSubject : Subject {
        TabControl _tabs;
        readonly InputLine[] _inputs = new InputLine[3];
        readonly string[] _text = { "", "", "" };
        int _front;
        bool _inPage;       // the focus is on the page's input line, else on the tab row

        public override string Name { get { return "tabs"; } }

        public override void Build(UiApp app, Dialog d) {
            _tabs = new TabControl(1, 1, 60, 8);
            for (int i = 0; i < 3; i++) {
                _inputs[i] = new InputLine(3, 3, 40, "");
                _tabs.AddPage("Page " + i, _inputs[i]);
            }
            _tabs.AddTo(d);
            d.FocusOn(_tabs);
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            if (pick < 12) {
                what = "Tab";
                _inPage = !_inPage;
                return "\t";
            }
            if (pick < 24) {
                bool next = r.Next(2) == 0;
                what = next ? "Ctrl+PgDn" : "Ctrl+PgUp";
                _front = (_front + (next ? 1 : 2)) % 3;
                _inPage = false;                    // the focused page goes away: the tab row takes the keys
                return next ? "\x1b[6;5~" : "\x1b[5;5~";
            }
            if (_inPage) {
                if (pick < 90 && _text[_front].Length < 30) {
                    char c = Letter(r);
                    what = "type " + c;
                    _text[_front] += c;
                    return "\x1b[F" + c;        // End first: where a click or a switch left the caret does not matter
                }
                what = "End, Backspace";
                _text[_front] = _text[_front].Length > 0 ? _text[_front].Substring(0, _text[_front].Length - 1) : "";
                return "\x1b[F\x7f";
            }
            int key = r.Next(4);
            string[] names = { "Left", "Right", "Home", "End" };
            what = names[key];
            _front = key == 0 ? (_front + 2) % 3 : key == 1 ? (_front + 1) % 3 : key == 2 ? 0 : 2;
            return "\x1b[" + "DCHF"[key];
        }

        public override string Check() {
            if (_tabs.Focused == _inPage) {
                return "focus: expected " + (_inPage ? "the page" : "the tab row");
            }
            if (_tabs.SelectedIndex != _front) {
                return "front tab: expected " + _front + ", is " + _tabs.SelectedIndex;
            }
            for (int i = 0; i < 3; i++) {
                if (_inputs[i].Text != _text[i]) {
                    return "page " + i + ": expected " + Quote(_text[i]) + ", holds " + Quote(_inputs[i].Text);
                }
            }
            return null;
        }
    }
}
