// The lists of a debugger apart from their windows: registers, call stack, threads, watches and breakpoints, each with
// its columns, rows, keys and menu. A DebugListWindow (DebugViews.cs) or a dialog binds one to a ListView.
using System;
using System.Globalization;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>What a debugger list shows and does, for any list view (a window's or a dialog's): Bind gives the view
    /// its columns, rows and actions; Refresh of the view fetches again when the session changed.</summary>
    public abstract class DebugRows {
        readonly DebugKit _base;
        int _kv = -1, _sv = -1;
        /// <summary>The kit the rows come from.</summary>
        protected DebugKit _kit {
            get { return _base; }
        }
        /// <summary>The app of the kit.</summary>
        protected UiApp App {
            get { return _base.App; }
        }
        /// <summary>The list view bound last.</summary>
        protected ListView List;

        /// <summary>Rows of a kit.</summary>
        protected DebugRows(DebugKit kit) {
            _base = kit;
        }

        /// <summary>Gives a list view its columns, rows and actions.</summary>
        public virtual void Bind(ListView list) {
            List = list;
            list.Mode = ListViewMode.Details;
            list.Columns.Clear();
            list.Widths.Clear();
            list.EmptyText = new List<string>();
            list.KeyHook = delegate(KeyEvent e) { return KeyFirst(e) || Key(e); };
            list.Source = delegate() { return _base.Fresh(ref _kv, ref _sv) ? list.Items : Items(); };
        }

        /// <summary>The rows as they are now.</summary>
        protected abstract List<ListViewItem> Items();

        /// <summary>A key that goes before the program's bindings; true when taken.</summary>
        public virtual bool KeyFirst(KeyEvent e) {
            return false;
        }

        /// <summary>A key of the list; true when taken.</summary>
        public virtual bool Key(KeyEvent e) {
            return false;
        }
    }

    /// <summary>The registers: name, hex and decimal (or the register's own text); Enter sets a value.</summary>
    public sealed class RegisterRows : DebugRows {
        readonly ChangeAges<string, ulong> _ages = new ChangeAges<string, ulong>();

        /// <summary>The registers rows of a kit.</summary>
        public RegisterRows(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a list view its columns, rows and actions.</summary>
        public override void Bind(ListView list) {
            base.Bind(list);
            list.Columns.Add("Register");
            list.Columns.Add("Hex");
            list.Columns.Add("Decimal");
            list.Widths.Add(10);
            list.Widths.Add(12);
            list.ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = list.SelectedItem; Edit(it.Tag as DebugRegister); };
            list.ItemMenu = Menu;
        }

        /// <summary>= sets the selected register, like Enter.</summary>
        public override bool KeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt && List.SelectedItem != null) {
                Edit(List.SelectedItem.Tag as DebugRegister);
                return true;
            }
            return false;
        }

        /// <summary>The hex text of a register's value with Bits / 4 digits.</summary>
        public static string Hex(DebugRegister r) {
            return r.Value.ToString("X" + Math.Max(1, (r.Bits + 3) / 4));
        }

        /// <summary>The rows; a register whose value changed is marked, fading over the next stops.</summary>
        protected override List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            List<DebugRegister> regs = s != null && s.ShowsData ? s.Registers() : null;
            List.EmptyText = _kit.EmptyText(s, regs != null, "registers");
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
            string v = App.InputBox("Set Register", "~V~alue of " + r.Name + " (hex; 10. decimal)", Hex(r));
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
                .Add("~S~et Value...", "Enter", "debug.reg.edit", "Give the register a new value")
                .Separator()
                .Add("Show in ~M~emory", "", "debug.reg.memory", "The memory at the address the register holds")
                .Add("Show in ~D~isassembly", "", "debug.reg.disasm", "The code at the address the register holds");
        }
    }

    /// <summary>The call stack of the selected thread; Enter selects a frame (variables, watches and the editor follow).</summary>
    public sealed class FrameRows : DebugRows {

        /// <summary>The call stack rows of a kit.</summary>
        public FrameRows(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a list view its columns, rows and actions.</summary>
        public override void Bind(ListView list) {
            base.Bind(list);
            list.Columns.Add("Function");
            list.Columns.Add("Location");
            list.Widths.Add(18);
            list.ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = list.SelectedItem; _kit.SelectFrame((int)it.Tag); };
        }

        /// <summary>One row per frame, the selected one with ▶.</summary>
        protected override List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            List<DebugFrame> frames = s != null && s.State == DebugState.Paused ? s.Frames() : null;
            List.EmptyText = _kit.EmptyText(s, frames != null, "frames");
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
    public sealed class ThreadRows : DebugRows {

        /// <summary>The threads rows of a kit.</summary>
        public ThreadRows(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a list view its columns, rows and actions.</summary>
        public override void Bind(ListView list) {
            base.Bind(list);
            list.Columns.Add("Thread");
            list.Columns.Add("Name");
            list.Columns.Add("State");
            list.Widths.Add(8);
            list.Widths.Add(24);
            list.ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = list.SelectedItem;
                DebugSession s = _kit.Session;
                if (s != null) {
                    s.Thread = (int)it.Tag;
                    s.Frame = 0;
                    s.Changed();
                }
            };
        }

        /// <summary>One row per thread, the selected one with ▶.</summary>
        protected override List<ListViewItem> Items() {
            List<ListViewItem> l = new List<ListViewItem>();
            DebugSession s = _kit.Session;
            List<DebugThread> threads = s != null && s.State == DebugState.Paused ? s.Threads() : null;
            List.EmptyText = _kit.EmptyText(s, threads != null, "threads");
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
    public sealed class WatchRows : DebugRows {
        readonly ChangeAges<string, string> _ages = new ChangeAges<string, string>();

        /// <summary>The watch rows of a kit.</summary>
        public WatchRows(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a list view its columns, rows and actions.</summary>
        public override void Bind(ListView list) {
            base.Bind(list);
            list.Columns.Add("Expression");
            list.Columns.Add("Value");
            list.Widths.Add(16);
            list.EmptyText.Add("Ins adds an expression");
            list.AddItem = delegate() { Edit(-1); };
            list.DeleteItem = delegate(ListViewItem it) {
                _kit.Watches.RemoveAt((int)it.Tag);
                _kit.Touch();
            };
            list.ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = list.SelectedItem; Edit((int)it.Tag); };
            list.ItemMenu = Menu;
        }

        /// <summary>= gives the selected expression a new value.</summary>
        public override bool KeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == '=' && !e.Ctrl && !e.Alt && List.SelectedItem != null) {
                SetValue((int)List.SelectedItem.Tag);
                return true;
            }
            return false;
        }

        /// <summary>Asks for a new value of what an expression names and sets it (at a stop).</summary>
        void SetValue(int k) {
            DebugSession s = _kit.Session;
            if (s == null || s.State != DebugState.Paused || k < 0 || k >= _kit.Watches.Count) {
                return;
            }
            string x = _kit.Watches[k];
            string v = App.InputBox("Set Value", "~V~alue of " + x, "");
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
                .Add("~S~et Value...", "=", "debug.watch.set", "Give what the expression names a new value")
                .Add("~E~dit Expression...", "Enter", "debug.watch.edit", "Change the expression");
        }

        /// <summary>One row per expression; a value that differs from the stop before is marked.</summary>
        protected override List<ListViewItem> Items() {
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
            string x = App.InputBox(k < 0 ? "Add Watch" : "Edit Watch", "~E~xpression", k < 0 ? "" : _kit.Watches[k]);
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
    public sealed class BreakpointRows : DebugRows {

        /// <summary>The breakpoints rows of a kit.</summary>
        public BreakpointRows(DebugKit kit) : base(kit) {
        }

        /// <summary>Gives a list view its columns, rows and actions.</summary>
        public override void Bind(ListView list) {
            base.Bind(list);
            list.Columns.Add("Breakpoint");
            list.Columns.Add("Condition");
            list.Columns.Add("Hits");
            list.Widths.Add(22);
            list.Widths.Add(14);
            list.EmptyText.Add("F9 in an editor or the");
            list.EmptyText.Add("disassembly sets one");
            list.DeleteItem = delegate(ListViewItem it) {
                _kit.Breakpoints.Remove(it.Tag as DebugBreakpoint);
                _kit.BreakpointsChanged();
            };
            list.ItemActivate += delegate(object sender, EventArgs args) { ListViewItem it = list.SelectedItem; _kit.ShowBreakpoint(it.Tag as DebugBreakpoint); };
            list.ItemMenu = Menu;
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
        protected override List<ListViewItem> Items() {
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
        public override bool Key(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt && List.SelectedItem != null) {
                Flip(List.SelectedItem.Tag as DebugBreakpoint);
                return true;
            }
            return false;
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
                string c = App.InputBox("Breakpoint Condition", "~S~top Only When (Empty: Always)", b.Condition ?? "");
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
                string c = App.InputBox("Hit Count", "~S~top from Hit Number (Empty: Every Hit)", b.FromHit > 1 ? b.FromHit.ToString() : "");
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
                    .Add("~H~it Count...", "", "debug.bp.hits", "Stop only from the N-th hit on")
                    .Separator()
                    .Add("~R~emove", "Del", "debug.bp.remove", "Remove the breakpoint");
            }
            m.Add("Remove ~A~ll", "", "debug.clearbreaks", "Remove every breakpoint");
            return m;
        }
    }
}
