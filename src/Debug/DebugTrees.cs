// The trees of a debugger apart from their windows: the variables of the selected frame and the registers of the
// board's devices. A DebugTreeWindow (DebugViews.cs) or a dialog binds one to a TreeView.
using System;
using System.Globalization;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What a debugger tree shows and does, for any tree view (a window's or a dialog's): Bind gives the view its
    /// nodes and actions; Refresh of the view builds again when the session changed.</summary>
    public abstract class DebugTree {
        readonly DebugKit _base;
        int _kv = -1, _sv = -1;
        /// <summary>The kit the nodes come from.</summary>
        protected DebugKit _kit {
            get { return _base; }
        }
        /// <summary>The app of the kit.</summary>
        protected UiApp App {
            get { return _base.App; }
        }
        /// <summary>The tree view bound last.</summary>
        protected TreeView Tree;
        /// <summary>A branch opened or closed by the user.</summary>
        protected Action<TreeNode, bool> Folded;

        /// <summary>Nodes of a kit.</summary>
        protected DebugTree(DebugKit kit) {
            _base = kit;
        }

        /// <summary>Gives a tree view its nodes and actions.</summary>
        public virtual void Bind(TreeView tree) {
            Tree = tree;
            tree.Build = delegate() { return _base.Fresh(ref _kv, ref _sv) ? tree.Roots : Roots(); };
            tree.Fold = delegate(TreeNode n, bool open) {
                if (Folded != null) {
                    Folded(n, open);
                }
                int k = tree.Nav.Selected;
                tree.Refresh();
                tree.Nav.Selected = Math.Min(k, Math.Max(0, tree.Rows.Count - 1));
            };
            tree.Nav.Activate = delegate(int k) {
                if (tree.Activate != null) {
                    tree.Activate(k);
                }
            };
            tree.KeyHook = KeyFirst;
            tree.AfterMouse = Mouse;
        }

        /// <summary>The root nodes as they are now.</summary>
        protected abstract List<TreeNode> Roots();

        /// <summary>A key that goes before the program's bindings; true when taken.</summary>
        public virtual bool KeyFirst(KeyEvent e) {
            return false;
        }

        /// <summary>A mouse event after the tree handled it.</summary>
        protected virtual void Mouse(KeyEvent e) {
        }

        /// <summary>Build anew at the next Refresh although the session did not change.</summary>
        protected void Again() {
            _sv = -1;
        }

        /// <summary>The node of row k (null: none).</summary>
        protected TreeNode Node(int k) {
            List<TreeNode> rows = Tree.Rows;
            return k >= 0 && k < rows.Count ? rows[k] : null;
        }

        /// <summary>The selected row.</summary>
        protected int Selected {
            get { return Tree.Nav.Selected; }
        }
    }

    /// <summary>The variables of the selected frame as a tree (members open with Right or a click); Enter sets a value.</summary>
    public sealed class VariableTree : DebugTree {
        bool _registersSeeded;          // the register scope is opened once, so that closing it stays
        readonly HashSet<string> _open = new HashSet<string>();
        readonly Dictionary<string, DebugVariable> _vars = new Dictionary<string, DebugVariable>();
        readonly ChangeAges<string, string> _ages = new ChangeAges<string, string>();

        /// <summary>The variables of a kit.</summary>
        public VariableTree(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a tree view its nodes and actions.</summary>
        public override void Bind(TreeView tree) {
            base.Bind(tree);
            Folded = delegate(TreeNode n, bool open) {
                string path = n.Tag as string;
                if (path != null && open) {
                    _open.Add(path);
                } else if (path != null) {
                    _open.Remove(path);
                }
                Again();
            };
            tree.Activate = delegate(int k) {
                TreeNode n = Node(k);
                DebugVariable v;
                if (n != null && n.Tag is string && _vars.TryGetValue((string)n.Tag, out v)) {
                    Edit(v);
                }
            };
        }

        /// <summary>= sets the selected variable or register, like Enter.</summary>
        public override bool KeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt) {
                TreeNode n = Node(Selected);
                DebugVariable v;
                if (n != null && n.Tag is string && _vars.TryGetValue((string)n.Tag, out v)) {
                    Edit(v);
                    return true;
                }
            }
            return false;
        }

        /// <summary>The top variables (or scopes) of the selected frame.</summary>
        protected override List<TreeNode> Roots() {
            List<TreeNode> l = new List<TreeNode>();
            _vars.Clear();
            DebugSession s = _kit.Session;
            List<DebugVariable> top = s != null && s.ShowsData ? s.Variables(null) : null;
            if (top == null) {
                List<string> why = _kit.EmptyText(s, false, "variables");
                for (int i = 0; i < why.Count; i++) {
                    l.Add(new TreeNode(why[i]));
                }
                return l;
            }
            for (int i = 0; !_registersSeeded && i < top.Count; i++) {
                if (top[i].Name == "Registers") {       // without source variables (assembler) the registers are what there is to see
                    _open.Add("/Registers");
                    _registersSeeded = true;
                }
            }
            Add(l, null, top, "", 0);
            return l;
        }

        /// <summary>Adds nodes for variables; open ones get their members (up to 8 levels deep).</summary>
        void Add(List<TreeNode> into, TreeNode parent, List<DebugVariable> vars, string path, int depth) {
            DebugSession s = _kit.Session;
            for (int i = 0; vars != null && i < vars.Count; i++) {
                DebugVariable v = vars[i];
                string p = path + "/" + v.Name;
                TreeNode n = new TreeNode(v.Name + (v.Value.Length > 0 ? " = " + v.Value : "") + (v.Type != null ? "  (" + v.Type + ")" : ""));
                n.Tag = p;
                n.Heat = _ages.Note(p, v.Value, s.Tick, _kit.FadeSteps);
                n.Icon = n.Heat > 0 ? '•' : ' ';
                _vars[p] = v;
                if (v.HasChildren && depth < 8) {
                    if (_open.Contains(p)) {
                        n.Open = true;
                        Add(null, n, s.Variables(v), p, depth + 1);
                    } else {
                        n.HasLazyChildren = true;
                    }
                }
                if (parent != null) {
                    parent.Add(n);
                } else {
                    into.Add(n);
                }
            }
        }

        /// <summary>Asks for a new value of a variable and sets it.</summary>
        void Edit(DebugVariable v) {
            DebugSession s = _kit.Session;
            if (s == null || !v.Editable) {
                return;
            }
            string x = App.InputBox("Set variable", "~V~alue of " + v.Name, v.Value);
            if (x == null) {
                return;
            }
            if (!s.SetVariable(v, x)) {
                App.Message = "Cannot set " + v.Name + " to " + x;
                return;
            }
            s.Changed();
        }
    }

    /// <summary>The devices of the board and their registers. Checked registers are read at each stop and sample; one
    /// whose read changes the device shows ??????? until a click or Enter reads it once.</summary>
    public sealed class PeripheralTree : DebugTree {
        readonly HashSet<string> _open = new HashSet<string>();
        readonly ChangeAges<string, ulong> _ages = new ChangeAges<string, ulong>();
        readonly Dictionary<string, ulong> _once = new Dictionary<string, ulong>();      // values read on request
        readonly Dictionary<string, int> _onceTick = new Dictionary<string, int>();     // the stop or sample they were read at

        /// <summary>The peripherals of a kit.</summary>
        public PeripheralTree(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a tree view its nodes and actions.</summary>
        public override void Bind(TreeView tree) {
            base.Bind(tree);
            Folded = delegate(TreeNode n, bool open) {
                string name = n.Tag as string;
                if (name != null && open) {
                    _open.Add(name);
                } else if (name != null) {
                    _open.Remove(name);
                }
                Again();
            };
            tree.Activate = delegate(int k) {
                TreeNode n = Node(k);
                DebugIoRegister r = n != null ? n.Tag as DebugIoRegister : null;
                if (r == null) {
                    return;
                }
                if (!_kit.WatchedIo.Contains(r.Key)) {
                    Watch(r);
                } else if (r.Effects) {
                    Fetch(r);
                } else {
                    Write(r);
                }
            };
            tree.LineMenu = RowMenu;
        }

        /// <summary>One node per device, its registers below.</summary>
        protected override List<TreeNode> Roots() {
            List<TreeNode> l = new List<TreeNode>();
            DebugSession s = _kit.Session;
            List<DebugPeripheral> devices = s != null ? s.Peripherals() : null;
            if (devices == null || devices.Count == 0 || !s.ShowsData) {
                List<string> why = _kit.EmptyText(s, false, "peripherals");
                for (int i = 0; i < why.Count; i++) {
                    l.Add(new TreeNode(why[i]));
                }
                if (s != null && s.ShowsData) {
                    l.Clear();
                    l.Add(new TreeNode("The board has no devices with registers."));
                }
                return l;
            }
            for (int i = 0; i < devices.Count; i++) {
                DebugPeripheral d = devices[i];
                TreeNode n = new TreeNode(d.Name + "  " + d.Title + (d.Checked ? "" : "  (unchecked)"));
                n.Tag = d.Name;
                if (_open.Contains(d.Name)) {
                    n.Open = true;
                    for (int k = 0; k < d.Registers.Count; k++) {
                        n.Add(Row(s, d.Registers[k]));
                    }
                } else {
                    n.HasLazyChildren = true;
                }
                l.Add(n);
            }
            return l;
        }

        /// <summary>The row of a register: its check box, name, address and value.</summary>
        TreeNode Row(DebugSession s, DebugIoRegister r) {
            bool watched = _kit.WatchedIo.Contains(r.Key);
            string value = "";
            int heat = 0;
            ulong v;
            int digits = r.Width * 2;
            if (watched && !r.Readable) {
                value = " (write only)";
            } else if (watched && r.Effects) {
                if (_once.TryGetValue(r.Key, out v)) {
                    heat = _ages.Note(r.Key, v, s.Tick, _kit.FadeSteps);
                    value = " = " + v.ToString("X" + digits) + (_onceTick[r.Key] == s.Tick ? "" : " (old)");
                } else {
                    value = " = ???????";
                }
            } else if (watched) {
                if (s.ReadIo(r, out v)) {
                    heat = _ages.Note(r.Key, v, s.Tick, _kit.FadeSteps);
                    value = " = " + v.ToString("X" + digits);
                } else {
                    value = " = ..";
                }
            }
            // the value stands before the address, which a narrow pane cuts first
            string at = r.Io ? "port " + r.Address.ToString("X2") : s.Hex(r.Address);
            TreeNode n = new TreeNode((watched ? "[x] " : "[ ] ") + r.Name + value + "  " + at);
            n.Tag = r;
            n.Heat = heat;
            n.Icon = heat > 0 ? '•' : ' ';
            return n;
        }

        /// <summary>Checks or unchecks a register.</summary>
        void Watch(DebugIoRegister r) {
            if (!_kit.WatchedIo.Remove(r.Key)) {
                _kit.WatchedIo.Add(r.Key);
            }
            _once.Remove(r.Key);
            if (_kit.WatchedIoChanged != null) {
                _kit.WatchedIoChanged();
            }
            Changed();
        }

        /// <summary>Builds the rows again now.</summary>
        void Changed() {
            Again();
            Tree.Refresh();
        }

        /// <summary>Reads a register once, and the one it latches right after it.</summary>
        void Fetch(DebugIoRegister r) {
            DebugSession s = _kit.Session;
            if (s == null || !r.Readable) {
                return;
            }
            if (s.State != DebugState.Paused) {
                App.Message = "Pause the program to read " + r.Name;
                return;
            }
            Once(s, r);
            if (r.Latches == null) {
                return;
            }
            List<DebugPeripheral> devices = s.Peripherals();
            for (int i = 0; devices != null && i < devices.Count; i++) {
                for (int k = 0; k < devices[i].Registers.Count; k++) {
                    DebugIoRegister other = devices[i].Registers[k];
                    if (other.Name == r.Latches && r.Key.StartsWith(devices[i].Name + ".", StringComparison.Ordinal)) {
                        Once(s, other);
                    }
                }
            }
        }

        /// <summary>One read with side effects; the value stays until the next request.</summary>
        void Once(DebugSession s, DebugIoRegister r) {
            s.FetchIo(r, delegate(bool ok, ulong value) {
                if (!ok) {
                    App.Message = "Cannot read " + r.Name;
                    return;
                }
                _once[r.Key] = value;
                _onceTick[r.Key] = s.Tick;
                Changed();
            });
        }

        /// <summary>Asks for a value and writes it.</summary>
        void Write(DebugIoRegister r) {
            DebugSession s = _kit.Session;
            if (s == null || !r.Writable || s.State != DebugState.Paused) {
                return;
            }
            string x = App.InputBox("Write register", "~V~alue for " + r.Name + " (hex; 10. decimal)", "");
            ulong v;
            if (x == null) {
                return;
            }
            if (!s.ParseNumber(x, out v) || !s.WriteIo(r, v)) {
                App.Message = "Cannot write " + x + " to " + r.Name;
                return;
            }
            _once.Remove(r.Key);
            s.Changed();
        }

        /// <summary>Space checks or unchecks the selected register, = writes a value to it.</summary>
        public override bool KeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt) {
                TreeNode n = Node(Selected);
                if (n != null && n.Tag is DebugIoRegister) {
                    Write((DebugIoRegister)n.Tag);
                    return true;
                }
            }
            if (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt) {
                TreeNode n = Node(Selected);
                if (n != null && n.Tag is DebugIoRegister) {
                    Watch((DebugIoRegister)n.Tag);
                    return true;
                }
            }
            return false;
        }

        /// <summary>A click on a ??????? register reads it once.</summary>
        protected override void Mouse(KeyEvent e) {
            Rect r = Tree.Bounds;
            if (e.Mouse == MouseKind.Press && e.Button == 0 && r.Contains(e.X, e.Y) && e.X < r.X + r.W - 1) {
                TreeNode n = Node(Tree.Nav.Top + e.Y - r.Y);
                DebugIoRegister reg = n != null ? n.Tag as DebugIoRegister : null;
                if (reg != null && reg.Effects && _kit.WatchedIo.Contains(reg.Key)) {
                    Fetch(reg);
                }
            }
        }

        /// <summary>The right-click menu of a register.</summary>
        Menu RowMenu(int k) {
            TreeNode n = Node(k);
            DebugIoRegister r = n != null ? n.Tag as DebugIoRegister : null;
            if (r == null) {
                return null;
            }
            App.Command("debug.io.watch", delegate() { Watch(r); });
            App.Command("debug.io.read", delegate() { Fetch(r); });
            App.Command("debug.io.write", delegate() { Write(r); });
            App.Command("debug.io.info", delegate() { App.Message = r.Name + ": " + r.Text; });
            return new Menu("")
                .Add("~C~heck / uncheck", "Space", "debug.io.watch", "Read this register at each stop")
                .Add("Read ~o~nce", "Enter", "debug.io.read", "Read it now, side effects included")
                .Add("~W~rite value...", "=", "debug.io.write", "Write a value to the register")
                .Add("~M~eaning", "", "debug.io.info", "What the register is for");
        }
    }
}
