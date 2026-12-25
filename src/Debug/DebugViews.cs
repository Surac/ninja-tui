// The windows of a debugger (DebugKit makes them): registers, disassembly, memory, call stack, threads, variables,
// watches and breakpoints. They read a DebugSession and fetch again when it changed; values that differ from the
// stop before are marked ("•" and bold). Lists take the list keys (ListNav), Enter acts on the selected line, a
// right click opens its menu. Disassembly and memory are windows of their own: addresses, bytes and text with the
// execution marker, breakpoints and an editable byte cursor.
using System;
using System.Globalization;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The window of a debugger list: a ListViewWindow whose list a DebugRows fills.</summary>
    public class DebugListWindow : ListViewWindow {
        /// <summary>The rows and actions.</summary>
        public readonly DebugRows Rows;

        /// <summary>A pane with a title over the rows.</summary>
        public DebugListWindow(DebugKit kit, string title, DebugRows rows) : base(kit.App, title, null) {
            Rows = rows;
            rows.Bind(List);
            AutoRefresh = true;
        }

        /// <summary>The rows see a key before the program's bindings.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            return Rows.KeyFirst(e) || base.OnKeyFirst(e);
        }
    }

    /// <summary>The registers: name, hex and decimal (or the register's own text); Enter sets a value.</summary>
    public sealed class RegistersWindow : DebugListWindow {
        /// <summary>The registers pane of a kit.</summary>
        public RegistersWindow(DebugKit kit) : base(kit, "Registers", new RegisterRows(kit)) {
        }

        /// <summary>The hex text of a register's value with Bits / 4 digits.</summary>
        public static string Hex(DebugRegister r) {
            return RegisterRows.Hex(r);
        }
    }

    /// <summary>The call stack of the selected thread; Enter selects a frame (variables, watches and the editor follow).</summary>
    public sealed class CallStackWindow : DebugListWindow {
        /// <summary>The call stack pane of a kit.</summary>
        public CallStackWindow(DebugKit kit) : base(kit, "Call stack", new FrameRows(kit)) {
        }
    }

    /// <summary>The threads; Enter selects one (the call stack shows its frames).</summary>
    public sealed class ThreadsWindow : DebugListWindow {
        /// <summary>The threads pane of a kit.</summary>
        public ThreadsWindow(DebugKit kit) : base(kit, "Threads", new ThreadRows(kit)) {
        }
    }

    /// <summary>The watch expressions with their values in the selected frame; Ins adds one, Del removes, Enter edits.</summary>
    public sealed class WatchWindow : DebugListWindow {
        /// <summary>The watch pane of a kit.</summary>
        public WatchWindow(DebugKit kit) : base(kit, "Watch", new WatchRows(kit)) {
        }
    }

    /// <summary>The breakpoints of the kit: Space turns one on or off, Del removes it, Enter shows where it is.</summary>
    public sealed class BreakpointsWindow : DebugListWindow {
        /// <summary>The breakpoints pane of a kit.</summary>
        public BreakpointsWindow(DebugKit kit) : base(kit, "Breakpoints", new BreakpointRows(kit)) {
        }

        /// <summary>The text of a breakpoint's place: file name and line, or its address.</summary>
        public string Place(DebugBreakpoint b) {
            return ((BreakpointRows)Rows).Place(b);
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

    /// <summary>The disassembly as a window: a shell around a DisassemblyBox.</summary>
    public sealed class DisassemblyWindow : Window {
        /// <summary>The control that fills the window.</summary>
        public readonly DisassemblyBox Box;

        /// <summary>The disassembly window of a kit.</summary>
        public DisassemblyWindow(DebugKit kit) {
            App = kit.App;
            Box = new DisassemblyBox(kit, 0, 0, 1, 1);
            Box.Host = this;
            Title = "Disassembly";
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:disassembly";
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        DisassemblyBox Laid() {
            Box.App = App;
            Box.Bounds = Inner;
            return Box;
        }

        /// <summary>bytes shown per instruction before they are cut</summary>
        public int MaxBytes {
            get { return Box.MaxBytes; }
            set { Box.MaxBytes = value; }
        }

        /// <summary>the recorded trace is woven in</summary>
        public bool ShowTrace {
            get { return Box.ShowTrace; }
            set { Box.ShowTrace = value; }
        }

        /// <summary>The instruction of the selected row (null: none).</summary>
        public DebugInstruction Selected {
            get { return Box.Selected; }
        }

        /// <summary>Shows the code at an address.</summary>
        public void GoTo(ulong address) {
            Laid().GoTo(address);
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return Laid().MenuAt(x, y);
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Laid().Draw(s);
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Laid().OnKeyFirst(e);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Laid().OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Laid().OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Box.StatusText();
        }
    }

    /// <summary>The memory as a window: a shell around a MemoryBox.</summary>
    public sealed class MemoryWindow : Window {
        /// <summary>The control that fills the window.</summary>
        public readonly MemoryBox Box;

        /// <summary>The memory window of a kit.</summary>
        public MemoryWindow(DebugKit kit) {
            App = kit.App;
            Box = new MemoryBox(kit, 0, 0, 1, 1);
            Box.Host = this;
            Title = "Memory";
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:memory";
        }

        /// <summary>The box, laid into the window as it is now.</summary>
        MemoryBox Laid() {
            Box.App = App;
            Box.Bounds = Inner;
            return Box;
        }

        /// <summary>the address of the first byte shown</summary>
        public ulong Address {
            get { return Box.Address; }
            set { Box.Address = value; }
        }

        /// <summary>the address of the byte cursor</summary>
        public ulong Cursor {
            get { return Box.Cursor; }
            set { Box.Cursor = value; }
        }

        /// <summary>Bytes per row in the window as it is now.</summary>
        public int PerRow {
            get { return Laid().PerRow; }
        }

        /// <summary>Shows an address in the first row with the cursor on it.</summary>
        public void GoTo(ulong address) {
            Laid().GoTo(address);
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Laid().Draw(s);
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Laid().OnKeyFirst(e);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Laid().OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Laid().OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Box.StatusText();
        }
    }
}
