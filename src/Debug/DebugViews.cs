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

    /// <summary>The window of a debugger tree: a TreeWindow whose tree a DebugTree fills.</summary>
    public class DebugTreeWindow : TreeWindow {
        /// <summary>The nodes and actions.</summary>
        public readonly DebugTree Source;

        /// <summary>A pane with a title over the tree.</summary>
        public DebugTreeWindow(DebugKit kit, string title, DebugTree source) : base(kit.App, title, null) {
            Source = source;
            source.Bind(Tree);
            AutoRefresh = true;
        }

        /// <summary>The nodes see a key before the program's bindings.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            return Source.KeyFirst(e) || base.OnKeyFirst(e);
        }
    }

    /// <summary>Variables as a window: a TreeWindow whose tree a VariableTree fills.</summary>
    public sealed class VariablesWindow : DebugTreeWindow {
        /// <summary>The variables pane of a kit.</summary>
        public VariablesWindow(DebugKit kit) : base(kit, "Variables", new VariableTree(kit)) {
        }
    }

    /// <summary>Peripherals as a window: a TreeWindow whose tree a PeripheralTree fills.</summary>
    public sealed class PeripheralsWindow : DebugTreeWindow {
        /// <summary>The peripherals pane of a kit.</summary>
        public PeripheralsWindow(DebugKit kit) : base(kit, "Peripherals", new PeripheralTree(kit)) {
            HelpContext = "window:peripherals";
        }
    }

    /// <summary>The disassembly as a window: a shell around a DisassemblyBox, or two views of the code when split.</summary>
    public sealed class DisassemblyWindow : Window, ISplitView {
        readonly SplitBox _split;

        /// <summary>The box that holds the view or views, laid into the window as it is now.</summary>
        public SplitBox Splitter {
            get {
                _split.App = App;
                _split.Bounds = Inner;
                _split.Arrange();
                return _split;
            }
        }

        /// <summary>The view with the keys.</summary>
        public DisassemblyBox Box {
            get { return (DisassemblyBox)Splitter.Current; }
        }

        /// <summary>The disassembly window of a kit.</summary>
        public DisassemblyWindow(DebugKit kit) {
            App = kit.App;
            DisassemblyBox first = new DisassemblyBox(kit, 0, 0, 1, 1);
            first.Host = this;
            _split = new SplitBox(first);
            _split.Host = this;
            Title = "Disassembly";
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:disassembly";
        }

        /// <summary>Bytes shown per instruction before they are cut</summary>
        public int MaxBytes {
            get { return Box.MaxBytes; }
            set { Box.MaxBytes = value; }
        }

        /// <summary>The recorded trace is woven in</summary>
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
            Box.GoTo(address);
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            return Splitter.MenuAt(x, y);
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Box.OnKeyFirst(e);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Splitter.OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Splitter.OnMouse(e)) {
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
    public sealed class MemoryWindow : Window, ISplitView {
        SplitBox _split;

        /// <summary>The control that fills the window.</summary>
        public readonly MemoryBox Box;

        /// <summary>The memory window of a kit.</summary>
        public MemoryWindow(DebugKit kit) {
            App = kit.App;
            Box = new MemoryBox(kit, 0, 0, 1, 1);
            Box.Host = this;
            _split = new SplitBox(Box);
            _split.Host = this;
            Title = "Memory";
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:memory";
        }

        /// <summary>The box that holds the view or views, laid into the window as it is now.</summary>
        public SplitBox Splitter {
            get {
                _split.App = App;
                _split.Bounds = Inner;
                _split.Arrange();
                return _split;
            }
        }

        /// <summary>The view with the keys.</summary>
        MemoryBox Laid() {
            return (MemoryBox)Splitter.Current;
        }

        /// <summary>The address of the first byte shown</summary>
        public ulong Address {
            get { return Laid().Address; }
            set { Laid().Address = value; }
        }

        /// <summary>The address of the byte cursor</summary>
        public ulong Cursor {
            get { return Laid().Cursor; }
            set { Laid().Cursor = value; }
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
            Splitter.DrawState(s);
        }

        /// <inheritdoc/>
        public override bool OnKeyFirst(KeyEvent e) {
            return Laid().OnKeyFirst(e);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            return Splitter.OnKey(e) || base.OnKey(e);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (!Dragging && Splitter.OnMouse(e)) {
                return true;
            }
            return base.OnMouse(e);
        }

        /// <inheritdoc/>
        public override string StatusInfo() {
            return Laid().StatusText();
        }
    }
}
