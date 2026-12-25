// The windows of a debugger (DebugKit makes them): registers, disassembly, memory, call stack, threads, variables,
// watches and breakpoints. They read a DebugSession and fetch again when it changed; values that differ from the
// stop before are marked ("•" and bold). Lists take the list keys (ListNav), Enter acts on the selected line, a
// right click opens its menu. Disassembly and memory are windows of their own: addresses, bytes and text with the
// execution marker, breakpoints and an editable byte cursor.
using System;
using System.Globalization;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The registers: name, hex and decimal (or the register's own text); Enter sets a value.</summary>
    public sealed class RegistersWindow : ListViewWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;
        readonly ChangeAges<string, ulong> _ages = new ChangeAges<string, ulong>();

        /// <summary>The registers pane of a kit.</summary>
        public RegistersWindow(DebugKit kit) : base(kit.App, "Registers", null, "Register", "Hex", "Decimal") {
            _kit = kit;
            Source = Items;
            List.Widths.Add(10);
            List.Widths.Add(12);
            AutoRefresh = true;
            ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = List.SelectedItem; Edit(it.Tag as DebugRegister); };
            ItemMenu = Menu;
        }

        /// <summary>Fetches the registers again when the session changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>= sets the selected register, like Enter.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt && List.SelectedItem != null) {
                Edit(List.SelectedItem.Tag as DebugRegister);
                return true;
            }
            return base.OnKeyFirst(e);
        }

        /// <summary>The hex text of a register's value with Bits / 4 digits.</summary>
        public static string Hex(DebugRegister r) {
            return r.Value.ToString("X" + Math.Max(1, (r.Bits + 3) / 4));
        }

        /// <summary>The rows; a register whose value changed is marked, fading over the next stops.</summary>
        List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            List<DebugRegister> regs = s != null && s.ShowsData ? s.Registers() : null;
            EmptyText = _kit.EmptyText(s, regs != null, "registers");
            if (regs == null) {
                return l;
            }
            for (int i = 0; i < regs.Count; i++) {
                DebugRegister r = regs[i];
                ListViewItem it = new ListViewItem(r.Name, r.Text ?? Hex(r), r.Text != null ? "" : r.Value.ToString());
                it.Heat = _ages.Note(r.Name, r.Value, s.Tick, _kit.FadeSteps);
                it.Tag = r;
                l.Add(it);
            }
            return l;
        }

        /// <summary>Asks for a new value of a register and sets it.</summary>
        void Edit(DebugRegister r) {
            DebugSession s = _kit.Session;
            if (r == null || s == null || !r.Editable) {
                return;
            }
            string v = App.InputBox("Set register", "~V~alue of " + r.Name + " (hex; 10. decimal)", Hex(r));
            ulong n;
            if (v == null) {
                return;
            }
            if (!s.ParseNumber(v, out n) || !s.SetRegister(r, n)) {
                App.Message = "Cannot set " + r.Name + " to " + v;
                return;
            }
            s.Changed();
        }

        /// <summary>The right-click menu of a register: set it, show its value as an address in memory or disassembly.</summary>
        Menu Menu(ListViewItem it) {
            DebugRegister r = it != null ? it.Tag as DebugRegister : null;
            if (r == null) {
                return null;
            }
            App.Command("debug.reg.edit", delegate() { Edit(r); });
            App.Command("debug.reg.memory", delegate() { _kit.ShowMemory(r.Value); });
            App.Command("debug.reg.disasm", delegate() { _kit.ShowDisassembly(r.Value); });
            return new Menu("")
                .Add("~S~et value...", "Enter", "debug.reg.edit", "Give the register a new value")
                .Add("Show in ~m~emory", "", "debug.reg.memory", "The memory at the address the register holds")
                .Add("Show in ~d~isassembly", "", "debug.reg.disasm", "The code at the address the register holds");
        }
    }

    /// <summary>The call stack of the selected thread; Enter selects a frame (variables, watches and the editor follow).</summary>
    public sealed class CallStackWindow : ListViewWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;

        /// <summary>The call stack pane of a kit.</summary>
        public CallStackWindow(DebugKit kit) : base(kit.App, "Call stack", null, "Function", "Location") {
            _kit = kit;
            Source = Items;
            List.Widths.Add(18);
            AutoRefresh = true;
            ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = List.SelectedItem; _kit.SelectFrame((int)it.Tag); };
        }

        /// <summary>Fetches the frames again when the session changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>One row per frame, the selected one with ▶.</summary>
        List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            List<DebugFrame> frames = s != null && s.State == DebugState.Paused ? s.Frames() : null;
            EmptyText = _kit.EmptyText(s, frames != null, "frames");
            if (frames == null) {
                return l;
            }
            for (int i = 0; i < frames.Count; i++) {
                DebugFrame f = frames[i];
                string where = f.File != null ? System.IO.Path.GetFileName(f.File) + (f.Line > 0 ? ":" + f.Line : "") : f.HasAddress ? s.Hex(f.Address) : "";
                ListViewItem it = new ListViewItem((i == s.Frame ? "▶ " : "  ") + f.Name, where);
                it.Tag = i;
                l.Add(it);
            }
            return l;
        }
    }

    /// <summary>The threads; Enter selects one (the call stack shows its frames).</summary>
    public sealed class ThreadsWindow : ListViewWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;

        /// <summary>The threads pane of a kit.</summary>
        public ThreadsWindow(DebugKit kit) : base(kit.App, "Threads", null, "Thread", "Name", "State") {
            _kit = kit;
            Source = Items;
            List.Widths.Add(8);
            List.Widths.Add(24);
            AutoRefresh = true;
            ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = List.SelectedItem;
                DebugSession s = _kit.Session;
                if (s != null) {
                    s.Thread = (int)it.Tag;
                    s.Frame = 0;
                    s.Changed();
                }
            };
        }

        /// <summary>Fetches the threads again when the session changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>One row per thread, the selected one with ▶.</summary>
        List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            List<DebugThread> threads = s != null && s.State == DebugState.Paused ? s.Threads() : null;
            EmptyText = _kit.EmptyText(s, threads != null, "threads");
            if (threads == null) {
                return l;
            }
            for (int i = 0; i < threads.Count; i++) {
                DebugThread th = threads[i];
                ListViewItem it = new ListViewItem((th.Id == s.Thread ? "▶ " : "  ") + th.Id, th.Name, th.State);
                it.Tag = th.Id;
                l.Add(it);
            }
            return l;
        }
    }

    /// <summary>The watch expressions with their values in the selected frame; Ins adds one, Del removes, Enter edits.</summary>
    public sealed class WatchWindow : ListViewWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;
        readonly ChangeAges<string, string> _ages = new ChangeAges<string, string>();

        /// <summary>The watch pane of a kit.</summary>
        public WatchWindow(DebugKit kit) : base(kit.App, "Watch", null, "Expression", "Value") {
            _kit = kit;
            Source = Items;
            List.Widths.Add(16);
            AutoRefresh = true;
            EmptyText.Add("Ins adds an expression");
            AddItem = delegate() { Edit(-1); };
            DeleteItem = delegate(ListViewItem it) {
                _kit.Watches.RemoveAt((int)it.Tag);
                _kit.Touch();
            };
            ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = List.SelectedItem; Edit((int)it.Tag); };
            ItemMenu = Menu;
        }

        /// <summary>= gives the selected expression a new value.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt && List.SelectedItem != null) {
                SetValue((int)List.SelectedItem.Tag);
                return true;
            }
            return base.OnKeyFirst(e);
        }

        /// <summary>Asks for a new value of what an expression names and sets it (at a stop).</summary>
        void SetValue(int k) {
            DebugSession s = _kit.Session;
            if (s == null || s.State != DebugState.Paused || k < 0 || k >= _kit.Watches.Count) {
                return;
            }
            string x = _kit.Watches[k];
            string v = App.InputBox("Set value", "~V~alue of " + x, "");
            if (v == null || v.Trim().Length == 0) {
                return;
            }
            if (!s.SetExpression(x, v.Trim())) {
                App.Message = "Cannot set " + x + " to " + v;
            }
        }

        /// <summary>The right-click menu of an expression.</summary>
        Menu Menu(ListViewItem it) {
            if (it == null) {
                return null;
            }
            int k = (int)it.Tag;
            App.Command("debug.watch.set", delegate() { SetValue(k); });
            App.Command("debug.watch.edit", delegate() { Edit(k); });
            return new Menu("")
                .Add("~S~et value...", "=", "debug.watch.set", "Give what the expression names a new value")
                .Add("~E~dit expression...", "Enter", "debug.watch.edit", "Change the expression");
        }

        /// <summary>Fetches the values again when the session or the list changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>One row per expression; a value that differs from the stop before is marked.</summary>
        List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            bool paused = s != null && s.State == DebugState.Paused;
            for (int i = 0; i < _kit.Watches.Count; i++) {
                string x = _kit.Watches[i];
                string v = "";
                if (paused) {
                    v = s.Evaluate(x) ?? "(cannot evaluate)";
                }
                ListViewItem it = new ListViewItem(x, v);
                it.Heat = paused ? _ages.Note(x, v, s.Tick, _kit.FadeSteps) : 0;
                it.Tag = i;
                l.Add(it);
            }
            return l;
        }

        /// <summary>Asks for an expression: a new one (k &lt; 0) or a change of watch k (empty removes it).</summary>
        void Edit(int k) {
            string x = App.InputBox(k < 0 ? "Add watch" : "Edit watch", "~E~xpression", k < 0 ? "" : _kit.Watches[k]);
            if (x == null) {
                return;
            }
            x = x.Trim();
            if (k < 0 && x.Length > 0) {
                _kit.Watches.Add(x);
            } else if (k >= 0 && x.Length > 0) {
                _kit.Watches[k] = x;
            } else if (k >= 0) {
                _kit.Watches.RemoveAt(k);
            }
            _kit.Touch();
        }
    }

    /// <summary>The breakpoints of the kit: Space turns one on or off, Del removes it, Enter shows where it is.</summary>
    public sealed class BreakpointsWindow : ListViewWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;

        /// <summary>The breakpoints pane of a kit.</summary>
        public BreakpointsWindow(DebugKit kit) : base(kit.App, "Breakpoints", null, "Breakpoint", "Condition", "Hits") {
            _kit = kit;
            Source = Items;
            List.Widths.Add(22);
            List.Widths.Add(14);
            AutoRefresh = true;
            EmptyText.Add("F9 in an editor or the");
            EmptyText.Add("disassembly sets one");
            DeleteItem = delegate(ListViewItem it) {
                _kit.Breakpoints.Remove(it.Tag as DebugBreakpoint);
                _kit.BreakpointsChanged();
            };
            ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = List.SelectedItem; _kit.ShowBreakpoint(it.Tag as DebugBreakpoint); };
            ItemMenu = Menu;
        }

        /// <summary>Fetches the list again when it or the session changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>The text of a breakpoint's place: file name and line, or its address.</summary>
        public string Place(DebugBreakpoint b) {
            if (b.IsAddress) {
                DebugSession s = _kit.Session;
                string at = "0x" + (s != null ? s.Hex(b.Address) : b.Address.ToString("X"));
                return b.Watch == DebugWatch.None ? at : b.Watch.ToString().ToLowerInvariant() + " " + at + (b.Length > 1 ? " (" + b.Length + " bytes)" : "");
            }
            return System.IO.Path.GetFileName(b.File ?? "") + ":" + b.Line;
        }

        /// <summary>One row per breakpoint: ● on, ○ off, "(not bound)" when the debugger did not take it.</summary>
        List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            for (int i = 0; i < _kit.Breakpoints.Count; i++) {
                DebugBreakpoint b = _kit.Breakpoints[i];
                ListViewItem it = new ListViewItem((b.Enabled ? "● " : "○ ") + Place(b) + (b.Verified ? "" : " (not bound)"), Rule(b), b.Hits > 0 ? b.Hits.ToString() : "");
                it.Tag = b;
                l.Add(it);
            }
            return l;
        }

        /// <summary>The Condition column: the expression and the hit it stops from.</summary>
        static string Rule(DebugBreakpoint b) {
            string s = b.Condition ?? "";
            if (s.Length > 0 && b.ConditionPlace != null) {
                s += " (" + b.ConditionPlace + ")";
            }
            if (b.FromHit > 1) {
                s += (s.Length > 0 ? ", " : "") + "from hit " + b.FromHit;
            }
            return s;
        }

        /// <summary>Space turns the selected breakpoint on or off; the other keys as in every list pane.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt && List.SelectedItem != null) {
                Flip(List.SelectedItem.Tag as DebugBreakpoint);
                return true;
            }
            return base.OnKey(e);
        }

        /// <summary>Turns a breakpoint on or off.</summary>
        void Flip(DebugBreakpoint b) {
            if (b != null) {
                b.Enabled = !b.Enabled;
                _kit.BreakpointsChanged();
            }
        }

        /// <summary>The right-click menu: on or off, condition, hit count, remove, remove all.</summary>
        Menu Menu(ListViewItem it) {
            DebugBreakpoint b = it != null ? it.Tag as DebugBreakpoint : null;
            App.Command("debug.bp.flip", delegate() { Flip(b); });
            App.Command("debug.bp.condition", delegate() {
                if (b == null) {
                    return;
                }
                string c = App.InputBox("Breakpoint condition", "~S~top only when (empty: always)", b.Condition ?? "");
                if (c != null) {
                    b.Condition = c.Trim().Length > 0 ? c.Trim() : null;
                    b.ConditionPlace = null;
                    _kit.BreakpointsChanged();
                }
            });
            App.Command("debug.bp.hits", delegate() {
                if (b == null) {
                    return;
                }
                string c = App.InputBox("Hit count", "~S~top from hit number (empty: every hit)", b.FromHit > 1 ? b.FromHit.ToString() : "");
                int n;
                if (c != null) {
                    b.FromHit = int.TryParse(c.Trim(), out n) && n > 1 ? n : 0;
                    _kit.BreakpointsChanged();
                }
            });
            App.Command("debug.bp.remove", delegate() {
                if (b != null) {
                    _kit.Breakpoints.Remove(b);
                    _kit.BreakpointsChanged();
                }
            });
            Menu m = new Menu("");
            if (b != null) {
                m.Add(b.Enabled ? "~D~isable" : "~E~nable", "Space", "debug.bp.flip", "Keep the breakpoint but let it stop or not")
                    .Add("~C~ondition...", "", "debug.bp.condition", "Stop only when an expression is true")
                    .Add("~H~it count...", "", "debug.bp.hits", "Stop only from the N-th hit on")
                    .Add("~R~emove", "Del", "debug.bp.remove", "Remove the breakpoint")
                    .Separator();
            }
            m.Add("Remove ~a~ll", "", "debug.clearbreaks", "Remove every breakpoint");
            return m;
        }
    }

    /// <summary>The variables of the selected frame as a tree (members open with Right or a click); Enter sets a value.</summary>
    public sealed class VariablesWindow : TreeWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;
        bool _registersSeeded;          // the register scope is opened once, so that closing it stays
        readonly HashSet<string> _open = new HashSet<string>();
        readonly Dictionary<string, DebugVariable> _vars = new Dictionary<string, DebugVariable>();
        readonly ChangeAges<string, string> _ages = new ChangeAges<string, string>();

        /// <summary>The variables pane of a kit.</summary>
        public VariablesWindow(DebugKit kit) : base(kit.App, "Variables", null) {
            _kit = kit;
            Build = Roots;
            AutoRefresh = true;
            Fold = delegate(TreeNode n, bool open) {
                string path = n.Tag as string;
                if (path != null && open) {
                    _open.Add(path);
                } else if (path != null) {
                    _open.Remove(path);
                }
                _sv = -1;
            };
            Activate = delegate(int k) {
                TreeNode n = Node(k);
                DebugVariable v;
                if (n != null && n.Tag is string && _vars.TryGetValue((string)n.Tag, out v)) {
                    Edit(v);
                }
            };
        }

        /// <summary>Builds the tree again when the session changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>= sets the selected variable or register, like Enter.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt) {
                TreeNode n = Node(Selected);
                DebugVariable v;
                if (n != null && n.Tag is string && _vars.TryGetValue((string)n.Tag, out v)) {
                    Edit(v);
                    return true;
                }
            }
            return base.OnKeyFirst(e);
        }

        /// <summary>The top variables (or scopes) of the selected frame.</summary>
        List<TreeNode> Roots() {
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

    /// <summary>
    /// The disassembly around the program counter: margin (▶ execution point, ● breakpoint), address, bytes, label and
    /// instruction. It follows the program counter at every stop; Ctrl+G goes to an address, Enter to the source line.
    /// </summary>
    /// <summary>The devices of the board and their registers. Checked registers are read at each stop and sample; one
    /// whose read changes the device shows ??????? until a click or Enter reads it once.</summary>
    public sealed class PeripheralsWindow : TreeWindow {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1;
        readonly HashSet<string> _open = new HashSet<string>();
        readonly ChangeAges<string, ulong> _ages = new ChangeAges<string, ulong>();
        readonly Dictionary<string, ulong> _once = new Dictionary<string, ulong>();      // values read on request
        readonly Dictionary<string, int> _onceTick = new Dictionary<string, int>();     // the stop or sample they were read at

        /// <summary>The peripherals pane of a kit.</summary>
        public PeripheralsWindow(DebugKit kit) : base(kit.App, "Peripherals", null) {
            _kit = kit;
            HelpContext = "window:peripherals";
            Build = Roots;
            AutoRefresh = true;
            Fold = delegate(TreeNode n, bool open) {
                string name = n.Tag as string;
                if (name != null && open) {
                    _open.Add(name);
                } else if (name != null) {
                    _open.Remove(name);
                }
                _sv = -1;
            };
            Activate = delegate(int k) {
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
            LineMenu = RowMenu;
        }

        /// <summary>Fetches the registers again when the session or the selection changed.</summary>
        public override void Refresh() {
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            base.Refresh();
        }

        /// <summary>One node per device, its registers below.</summary>
        List<TreeNode> Roots() {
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
            _sv = -1;
            Refresh();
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
        public override bool OnKeyFirst(KeyEvent e) {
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
            return base.OnKeyFirst(e);
        }

        /// <summary>A click on a ??????? register reads it once.</summary>
        public override bool OnMouse(KeyEvent e) {
            bool taken = base.OnMouse(e);
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Inner.Contains(e.X, e.Y) && e.X < Inner.X + Inner.W - 1) {
                int k = Tree.Nav.Top + e.Y - Tree.Bounds.Y;
                TreeNode n = Node(k);
                DebugIoRegister r = n != null ? n.Tag as DebugIoRegister : null;
                if (r != null && r.Effects && _kit.WatchedIo.Contains(r.Key)) {
                    Fetch(r);
                }
            }
            return taken;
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

    public sealed class DisassemblyWindow : Window {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1, _stops = -1;
        ulong _top;                     // the address of the first instruction shown
        bool _hasTop;
        int _sel;                       // the selected row
        readonly List<DebugInstruction> _rows = new List<DebugInstruction>();   // one per row (a label row repeats its instruction)
        readonly List<bool> _labelRow = new List<bool>();
        /// <summary>bytes shown per instruction before "…"</summary>
        public int MaxBytes = 6;
        /// <summary>the recorded trace is woven in: before each instruction how often it ran and its last trace record</summary>
        public bool ShowTrace;

        /// <summary>The disassembly window of a kit.</summary>
        public DisassemblyWindow(DebugKit kit) {
            _kit = kit;
            App = kit.App;
            Title = "Disassembly";
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:disassembly";
        }

        /// <summary>The instruction of the selected row (null: none).</summary>
        public DebugInstruction Selected {
            get { return _sel >= 0 && _sel < _rows.Count ? _rows[_sel] : null; }
        }

        /// <summary>Shows the code at an address (selected, a few instructions before it in view).</summary>
        public void GoTo(ulong address) {
            DebugSession s = _kit.Session;
            List<DebugInstruction> l = s != null ? s.Disassemble(address, 3, 0) : null;
            _top = l != null && l.Count > 0 ? l[0].Address : address;
            _hasTop = true;
            Fetch();
            Select(address);
        }

        /// <summary>Selects the row of an address when it is in view.</summary>
        void Select(ulong address) {
            for (int i = 0; i < _rows.Count; i++) {
                if (_rows[i].Address == address && !_labelRow[i]) {
                    _sel = i;
                    return;
                }
            }
        }

        /// <summary>True when an address is in view (not on the last row, so the next step stays visible).</summary>
        bool Shows(ulong address) {
            for (int i = 0; i < _rows.Count - 1; i++) {
                if (_rows[i].Address == address) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Fetches the rows from _top for the window's height.</summary>
        void Fetch() {
            _rows.Clear();
            _labelRow.Clear();
            DebugSession s = _kit.Session;
            int h = Math.Max(1, Inner.H);
            List<DebugInstruction> l = s != null && _hasTop ? s.Disassemble(_top, 0, h) : null;
            for (int i = 0; l != null && i < l.Count && _rows.Count < h; i++) {
                if (l[i].Label != null) {
                    _rows.Add(l[i]);
                    _labelRow.Add(true);
                }
                if (_rows.Count < h) {
                    _rows.Add(l[i]);
                    _labelRow.Add(false);
                }
            }
            _sel = Math.Max(0, Math.Min(_sel, _rows.Count - 1));
        }

        /// <summary>Fetches again when the session changed; at a new stop the program counter comes into view.</summary>
        void Update() {
            DebugSession s = _kit.Session;
            if (_kit.Fresh(ref _kv, ref _sv)) {
                return;
            }
            if (s == null || s.State != DebugState.Paused) {
                _rows.Clear();
                _labelRow.Clear();
                return;
            }
            if (s.Stops != _stops && s.HasPc) {
                _stops = s.Stops;
                if (!_hasTop) {
                    GoTo(s.Pc);
                    return;
                }
                Fetch();
                if (!Shows(s.Pc)) {
                    GoTo(s.Pc);
                    return;
                }
                Select(s.Pc);
                return;
            }
            Fetch();
        }

        /// <summary>Moves the view by n instructions (negative: up).</summary>
        void Scroll(int n) {
            DebugSession s = _kit.Session;
            if (s == null || !_hasTop || n == 0) {
                return;
            }
            List<DebugInstruction> l = n < 0 ? s.Disassemble(_top, -n, 0) : s.Disassemble(_top, 0, n);
            if (l != null && l.Count > 0) {
                _top = n < 0 ? l[0].Address : l[l.Count - 1].Address;
            }
            Fetch();
        }

        /// <summary>Draws the rows: margin, address, bytes, text; the execution row in the execution colour.</summary>
        public override void DrawContent(Screen s) {
            Update();
            Rect r = Inner;
            Theme t = App.Theme;
            DebugSession ses = _kit.Session;
            s.Fill(r, ' ', t.Tool);
            if (_rows.Count == 0) {
                List<string> why = _kit.EmptyText(ses, false, "disassembly");
                for (int i = 0; i < why.Count && i < r.H; i++) {
                    s.Text(r.X + 1, r.Y + i, why[i], t.Tool);
                }
                return;
            }
            int bw = 0;
            for (int i = 0; i < _rows.Count; i++) {
                bw = Math.Max(bw, Math.Min(_rows[i].Bytes != null ? _rows[i].Bytes.Length : 0, Math.Max(0, MaxBytes)) * 3);
            }
            int hw = 0, lw = 0;
            for (int i = 0; ShowTrace && i < _rows.Count; i++) {
                if (_rows[i].TraceHits > 0) {
                    hw = Math.Max(hw, _rows[i].TraceHits.ToString(CultureInfo.InvariantCulture).Length);
                    lw = Math.Max(lw, _rows[i].TraceLast.ToString(CultureInfo.InvariantCulture).Length);
                }
            }
            int tw = hw > 0 ? hw + lw + 4 : 0;                  // "x12 #3456 "
            bool showBytes = r.W - 2 - tw - ses.AddressDigits - 2 >= bw + 1 + 16;      // a narrow window keeps the instructions, not the bytes
            for (int y = 0; y < _rows.Count && y < r.H; y++) {
                DebugInstruction ins = _rows[y];
                bool exec = !_labelRow[y] && ses.HasPc && ins.Address == ses.Pc;
                DebugBreakpoint bp = _labelRow[y] ? null : _kit.BreakpointAt(ins.Address);
                byte a = ListNav.RowAttr(t, y == _sel, Active, exec ? t.EditExec : t.Tool);
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', a);
                if (_labelRow[y]) {
                    s.Text(r.X + 2, r.Y + y, ins.Label + ":", a);
                    continue;
                }
                char mark = exec ? (s.Ascii ? '>' : '▶') : bp != null ? (bp.Enabled ? (s.Ascii ? '*' : '●') : (s.Ascii ? 'o' : '○')) : ' ';
                s.Put(r.X, r.Y + y, mark, bp != null && !exec ? t.EditBreak : a);
                string bytes = "";
                byte[] code = ins.Bytes ?? new byte[0];     // a session may leave the bytes out
                for (int k = 0; k < code.Length && k < MaxBytes; k++) {
                    bytes += code[k].ToString("X2") + " ";
                }
                if (code.Length > MaxBytes && bytes.Length > 0) {
                    bytes = bytes.Substring(0, bytes.Length - 1) + "…";
                }
                string ran = "";
                if (tw > 0) {
                    ran = ins.TraceHits > 0
                        ? "x" + ins.TraceHits.ToString(CultureInfo.InvariantCulture).PadRight(hw) + " #" + ins.TraceLast.ToString(CultureInfo.InvariantCulture).PadRight(lw) + " "
                        : new string(' ', tw);
                }
                string line = ran + ses.Hex(ins.Address) + "  " + (showBytes ? bytes.PadRight(bw) + " " : "") + ins.Text;
                s.Text(r.X + 2, r.Y + y, line.Length > r.W - 2 ? line.Substring(0, Math.Max(0, r.W - 2)) : line, a);
            }
        }

        /// <summary>Takes Ctrl+G (go to an address) before the program's key bindings.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                _kit.AskDisassemblyAddress();
                return true;
            }
            return false;
        }

        /// <summary>Up/Down/PgUp/PgDn move, Home goes to the program counter, Ctrl+G to an address, Enter to the source.</summary>
        public override bool OnKey(KeyEvent e) {
            Update();
            int h = Math.Max(1, Inner.H);
            if (e.Ctrl || e.Alt) {
                if (e.Ctrl && e.Code == KeyCode.Char && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                    _kit.AskDisassemblyAddress();
                    return true;
                }
                return false;
            }
            switch (e.Code) {
                case KeyCode.Up:
                    if (_sel > 0) {
                        _sel--;
                    } else {
                        Scroll(-1);
                    }
                    return true;
                case KeyCode.Down:
                    if (_sel < _rows.Count - 1) {
                        _sel++;
                    } else {
                        Scroll(1);
                    }
                    return true;
                case KeyCode.PgUp: Scroll(-(h - 1)); return true;
                case KeyCode.PgDn: Scroll(h - 1); return true;
                case KeyCode.Home:
                    if (_kit.Session != null && _kit.Session.HasPc) {
                        GoTo(_kit.Session.Pc);
                    }
                    return true;
                case KeyCode.Enter:
                    if (Selected != null) {
                        _kit.ShowSource(Selected.File, Selected.Line);
                    }
                    return true;
            }
            return false;
        }

        /// <summary>A click selects a row, the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Scroll(e.Mouse == MouseKind.WheelUp ? -3 : 3);
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Inner.Contains(e.X, e.Y) && !Dragging) {
                _sel = Math.Min(e.Y - Inner.Y, _rows.Count - 1);
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>Right click: breakpoint, run to here, go to an address or the program counter, the source line.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (!Inner.Contains(x, y)) {
                return null;
            }
            _sel = Math.Min(y - Inner.Y, _rows.Count - 1);
            return new Menu("")
                .Add("Toggle ~b~reakpoint", "F9", "debug.toggle", "Set or remove a breakpoint on this address")
                .Add("~R~un to here", "F4", "debug.cursor", "Run until the program reaches this address")
                .Add("~T~race in disassembly", "", "debug.trace.weave", "How often each instruction ran and its last trace record").Check(delegate() { return ShowTrace; })
                .Separator()
                .Add("~G~o to address...", "Ctrl+G", "debug.disasm.goto", "Show the code at an address")
                .Add("Go to ~p~rogram counter", "Home", "debug.disasm.pc", "Show the code where the program stands")
                .Add("Show ~s~ource", "Enter", "debug.disasm.source", "The source line of this instruction");
        }

        /// <summary>The address and source line of the selected instruction.</summary>
        public override string StatusInfo() {
            DebugInstruction i = Selected;
            if (i == null || _kit.Session == null) {
                return "";
            }
            return "0x" + _kit.Session.Hex(i.Address) + (i.File != null ? "  " + System.IO.Path.GetFileName(i.File) + ":" + i.Line : "");
        }
    }

    /// <summary>
    /// Memory as address, hex bytes and characters (16, 8 or 4 bytes a row, as many as fit); changed bytes are marked and fade over the next
    /// stops, unreadable ones show "??". Hex digits overwrite the byte at the cursor, Ctrl+G goes to
    /// an address (or a register, a symbol).
    /// </summary>
    public sealed class MemoryWindow : Window {
        readonly DebugKit _kit;
        /// <summary>the address of the first byte shown</summary>
        public ulong Address;
        /// <summary>the address of the byte cursor</summary>
        public ulong Cursor;
        bool _low;                      // the next hex digit is the low half of the byte
        readonly ChangeAges<ulong, byte> _ages = new ChangeAges<ulong, byte>();

        /// <summary>The memory window of a kit.</summary>
        public MemoryWindow(DebugKit kit) {
            _kit = kit;
            App = kit.App;
            Title = "Memory";
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:memory";
        }

        /// <summary>Bytes per row: 16, 8 or 4, whichever fits the width.</summary>
        public int PerRow {
            get {
                int digits = _kit.Session != null ? _kit.Session.AddressDigits : 8;
                int[] n = { 16, 8, 4 };
                for (int i = 0; i < n.Length; i++) {
                    if (digits + 2 + n[i] * 3 + 1 + n[i] + 1 <= Inner.W) {
                        return n[i];
                    }
                }
                return 4;
            }
        }

        /// <summary>Shows an address in the first row (aligned to the row) with the cursor on it.</summary>
        public void GoTo(ulong address) {
            int per = PerRow;
            Address = address - address % (ulong)per;
            Cursor = address;
            _low = false;
        }

        /// <summary>Keeps the cursor in view.</summary>
        void Fit() {
            int per = PerRow;
            ulong page = (ulong)(per * Math.Max(1, Inner.H));
            if (Cursor < Address) {
                Address = Cursor - Cursor % (ulong)per;
            } else if (Cursor >= Address + page) {
                ulong row = Cursor - Cursor % (ulong)per;
                Address = row >= page - (ulong)per ? row - (page - (ulong)per) : 0;
            }
        }

        /// <summary>Draws the rows; the cursor byte in the selection colour, changed bytes in the fading colour.</summary>
        public override void DrawContent(Screen s) {
            Rect r = Inner;
            Theme t = App.Theme;
            s.Fill(r, ' ', t.Tool);
            DebugSession ses = _kit.Session;
            if (ses == null || !ses.ShowsData) {
                List<string> why = _kit.EmptyText(ses, false, "memory");
                for (int i = 0; i < why.Count && i < r.H; i++) {
                    s.Text(r.X + 1, r.Y + i, why[i], t.Tool);
                }
                return;
            }
            int per = PerRow;
            byte[] buf = new byte[per * r.H];
            // bytes that are peripheral registers are not read here: reading them may change the device
            bool[] skip = Registers(ses, buf.Length);
            int got = 0;
            int from = 0;
            while (from < buf.Length) {
                if (skip[from]) {
                    from++;
                    got = from;
                    continue;
                }
                int to = from;
                while (to < buf.Length && !skip[to]) {
                    to++;
                }
                byte[] part = new byte[to - from];
                int n = ses.ReadMemory(Address + (ulong)from, part);
                Array.Copy(part, 0, buf, from, n);
                if (n < part.Length) {
                    got = from + n;
                    break;
                }
                got = to;
                from = to;
            }
            int hx = r.X + ses.AddressDigits + 2;
            int cx = hx + per * 3 + 1;
            for (int y = 0; y < r.H; y++) {
                ulong row = Address + (ulong)(y * per);
                if (row < Address) {
                    break;                                  // past the end of the address space
                }
                s.Text(r.X, r.Y + y, ses.Hex(row), t.Tool);
                for (int k = 0; k < per; k++) {
                    int i = y * per + k;
                    ulong a = row + (ulong)k;
                    bool cur = a == Cursor;
                    byte at = cur ? (Active ? t.ListFocusSel : t.ListIdleSel) : t.Tool;
                    if (i >= got) {
                        s.Text(hx + k * 3, r.Y + y, "??", at);
                        s.Put(cx + k, r.Y + y, ' ', at);
                        continue;
                    }
                    if (skip[i]) {
                        s.Text(hx + k * 3, r.Y + y, "--", at);
                        s.Put(cx + k, r.Y + y, ' ', at);
                        continue;
                    }
                    byte b = buf[i];
                    int heat = _ages.Note(a, b, ses.Tick, _kit.FadeSteps);
                    s.Text(hx + k * 3, r.Y + y, b.ToString("X2"), at);
                    s.Put(cx + k, r.Y + y, b >= 32 && b < 127 ? (char)b : '.', at);
                    if (heat > 0) {
                        // the cursor keeps its colour; the marker shows its byte changed as well
                        if (!cur) {
                            NjTui.Heat.Paint(s, hx + k * 3, r.Y + y, 2, heat);
                            NjTui.Heat.Paint(s, cx + k, r.Y + y, 1, heat);
                        }
                        s.Put(hx + k * 3 - 1, r.Y + y, s.Ascii ? '*' : '•', t.Tool);
                    }
                }
            }
        }

        /// <summary>Which of the count bytes from Address belong to peripheral registers.</summary>
        bool[] Registers(DebugSession s, int count) {
            bool[] skip = new bool[count];
            List<DebugPeripheral> devices = s.Peripherals();
            for (int i = 0; devices != null && i < devices.Count; i++) {
                for (int k = 0; k < devices[i].Registers.Count; k++) {
                    DebugIoRegister g = devices[i].Registers[k];
                    for (int b = 0; !g.Io && b < g.Width; b++) {
                        ulong a = g.Address + (ulong)b;
                        if (a >= Address && a - Address < (ulong)count) {
                            skip[(int)(a - Address)] = true;
                        }
                    }
                }
            }
            return skip;
        }

        /// <summary>Moves the cursor by n bytes (no wrap below 0).</summary>
        void Move(long n) {
            if (n < 0 && (ulong)(-n) > Cursor) {
                Cursor = 0;
            } else {
                Cursor = (ulong)((long)Cursor + n);
            }
            _low = false;
            Fit();
        }

        /// <summary>Takes Ctrl+G (go to an address) before the program's key bindings.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                _kit.AskMemoryAddress();
                return true;
            }
            return false;
        }

        /// <summary>Arrows, PgUp/PgDn, Home/End move the cursor; hex digits overwrite the byte; Ctrl+G goes to an address.</summary>
        public override bool OnKey(KeyEvent e) {
            int per = PerRow;
            int page = per * Math.Max(1, Inner.H - 1);
            if (e.Ctrl && e.Code == KeyCode.Char && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                _kit.AskMemoryAddress();
                return true;
            }
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Left: Move(-1); return true;
                case KeyCode.Right: Move(1); return true;
                case KeyCode.Up: Move(-per); return true;
                case KeyCode.Down: Move(per); return true;
                case KeyCode.PgUp: Move(-page); return true;
                case KeyCode.PgDn: Move(page); return true;
                case KeyCode.Home: Move(-(long)(Cursor % (ulong)per)); return true;
                case KeyCode.End: Move(per - 1 - (long)(Cursor % (ulong)per)); return true;
                case KeyCode.Char:
                    int d = HexDigit(e.Ch);
                    if (d >= 0) {
                        Type(d);
                        return true;
                    }
                    break;
            }
            return false;
        }

        /// <summary>The value of a hex digit, -1 for another character.</summary>
        static int HexDigit(char c) {
            if (c >= '0' && c <= '9') {
                return c - '0';
            }
            if (c >= 'a' && c <= 'f') {
                return c - 'a' + 10;
            }
            if (c >= 'A' && c <= 'F') {
                return c - 'A' + 10;
            }
            return -1;
        }

        /// <summary>Writes one hex digit into the cursor byte (high half, then low half, then the next byte).</summary>
        void Type(int d) {
            DebugSession s = _kit.Session;
            if (s == null || s.State != DebugState.Paused) {
                return;
            }
            byte[] b = new byte[1];
            if (s.ReadMemory(Cursor, b) < 1) {
                App.Message = "Cannot read 0x" + s.Hex(Cursor);
                return;
            }
            b[0] = _low ? (byte)((b[0] & 0xF0) | d) : (byte)((b[0] & 0x0F) | (d << 4));
            if (!s.WriteMemory(Cursor, b)) {
                App.Message = "Cannot write 0x" + s.Hex(Cursor);
                return;
            }
            if (_low) {
                Move(1);
            } else {
                _low = true;
            }
            s.Changed();
        }

        /// <summary>A click puts the cursor on a byte, the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            int per = PerRow;
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                long n = (e.Mouse == MouseKind.WheelUp ? -3 : 3) * per;
                if (n < 0 && (ulong)(-n) > Address) {
                    Address = 0;
                } else {
                    Address = (ulong)((long)Address + n);
                }
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Inner.Contains(e.X, e.Y) && !Dragging && _kit.Session != null) {
                int hx = Inner.X + _kit.Session.AddressDigits + 2;
                int cx = hx + per * 3 + 1;
                int k = e.X >= cx ? e.X - cx : e.X >= hx ? (e.X - hx) / 3 : -1;      // left of the bytes (the address): no byte
                if (k >= 0 && k < per) {
                    Cursor = Address + (ulong)((e.Y - Inner.Y) * per + k);
                    _low = false;
                }
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>The cursor's address and byte.</summary>
        public override string StatusInfo() {
            DebugSession s = _kit.Session;
            byte[] b = new byte[1];
            if (s != null && s.Live && s.State == DebugState.Running) {
                return s.LiveNote;
            }
            if (s == null || s.State != DebugState.Paused || s.ReadMemory(Cursor, b) < 1) {
                return "";
            }
            return "0x" + s.Hex(Cursor) + " = 0x" + b[0].ToString("X2") + " (" + b[0] + ")";
        }
    }
}
