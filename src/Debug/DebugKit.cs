// The debugger front end of the library, ready to use: the commands, keys, menu and tool buttons of a debugger, its
// windows (DebugViews.cs) placed in the workbench, the breakpoint margin and execution line of the editors, a debug
// console. The program attaches a DebugSession (its own debugger behind it) and keeps everything else: starting a
// program, its build, its files. Breakpoints and watches belong to the kit, so they exist before a session starts.
// The keys are those of the ninja IDE (F5 continue, F7 into, F8 over, F9 breakpoint, ...); while no session is
// attached (and KeysAlways is off) a key does what it did before BindKeys.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Debugger commands, keys, menu, windows and editor marks for a UiApp, around a DebugSession of the program.</summary>
    public sealed class DebugKit {
        /// <summary>The application the kit works in.</summary>
        public readonly UiApp App;
        /// <summary>The breakpoints (lines and addresses); the attached session gets this list.</summary>
        public readonly List<DebugBreakpoint> Breakpoints = new List<DebugBreakpoint>();
        /// <summary>The watch expressions.</summary>
        public readonly List<string> Watches = new List<string>();
        /// <summary>The peripheral registers the peripherals window reads (DebugIoRegister.Key)</summary>
        public readonly HashSet<string> WatchedIo = new HashSet<string>();
        /// <summary>WatchedIo changed: the program may keep it</summary>
        public event Action WatchedIoChanged;
        /// <summary>Raises WatchedIoChanged.</summary>
        internal void OnWatchedIoChanged() {
            if (WatchedIoChanged != null) {
                WatchedIoChanged();
            }
        }
        /// <summary>F5 or Debug &gt; Start without a session: the program starts one (and attaches it); null: nothing to start.</summary>
        public Action Start { get; set; }
        /// <summary>Opens a source file in an editor (the program's file handling); null: only open editors are found.</summary>
        public Func<string, EditorWindow> OpenSource { get; set; }
        /// <summary>The mark of a changed value lasts this many stops or samples, fading (1: only until the next)</summary>
        public int FadeSteps { get; set; } = 4;
        /// <summary>The debug keys always belong to the debugger; false: without a session they keep their earlier commands.</summary>
        public bool KeysAlways { get; set; }
        /// <summary>The editors get a breakpoint margin (a click sets or removes a breakpoint) and show the kit's breakpoints.</summary>
        public bool MarkEditors { get; set; } = true;
        /// <summary>At the first stop of a session the windows open in their places (ShowPanes).</summary>
        public bool PanesAtFirstStop { get; set; } = true;
        /// <summary>The registers window (made on first use; null before).</summary>
        public RegistersWindow Registers { get; set; }
        /// <summary>The disassembly window (made on first use).</summary>
        public DisassemblyWindow Disassembly { get; set; }
        /// <summary>The memory window (made on first use).</summary>
        public MemoryWindow Memory { get; set; }
        /// <summary>The peripherals window (null until made)</summary>
        public PeripheralsWindow Peripherals { get; set; }
        /// <summary>The call stack window (made on first use).</summary>
        public CallStackWindow CallStack { get; set; }
        /// <summary>The threads window (made on first use).</summary>
        public ThreadsWindow Threads { get; set; }
        /// <summary>The variables window (made on first use).</summary>
        public VariablesWindow Variables { get; set; }
        /// <summary>The watch window (made on first use).</summary>
        public WatchWindow Watch { get; set; }
        /// <summary>The breakpoints window (made on first use).</summary>
        public BreakpointsWindow BreakpointList { get; set; }
        /// <summary>The debug console: a line is evaluated in the selected frame (made on first use).</summary>
        public ReplWindow Console { get; set; }
        /// <summary>The instruction trace (made on first use)</summary>
        public TraceWindow InstructionTrace { get; set; }
        /// <summary>The data trace: reads and writes (made on first use)</summary>
        public TraceWindow DataTrace { get; set; }
        /// <summary>The mixed trace: instructions with their data accesses and the events (made on first use)</summary>
        public TraceWindow MixedTrace { get; set; }
        DebugSession _session;
        int _version;                   // counts changes of breakpoints, watches and the attached session
        int _shownStops = -1, _shownFrame = -1, _toldStops = -1;
        bool _panesShown;
        EditorWindow _execEditor;
        readonly HashSet<EditorWindow> _hooked = new HashSet<EditorWindow>();
        readonly Dictionary<string, string> _keyBefore = new Dictionary<string, string>();

        /// <summary>A kit for an application.</summary>
        public DebugKit(UiApp app) {
            App = app;
        }

        /// <summary>The attached session (null: none).</summary>
        public DebugSession Session {
            get { return _session; }
        }

        /// <summary>Attaches a session: it gets the breakpoints and tells the kit about every change.</summary>
        public void Attach(DebugSession s) {
            if (_session != null) {
                Detach();
            }
            _session = s;
            s.Breakpoints = Breakpoints;
            s.Updated += Update;
            _panesShown = false;
            _shownStops = -1;
            _toldStops = -1;
            s.BreakpointsChanged();
            Update();
        }

        /// <summary>Detaches the session: the execution line goes, the windows show that no session runs.</summary>
        public void Detach() {
            if (_session == null) {
                return;
            }
            _session.Updated -= Update;
            _session = null;
            ClearExec();
            Touch();
        }

        /// <summary>Tells the windows that breakpoints or watches changed (they fetch again).</summary>
        public void Touch() {
            _version++;
        }

        /// <summary>True when nothing changed since kv and sv were taken; else takes them anew (the windows ask before they fetch).</summary>
        internal bool Fresh(ref int kv, ref int sv) {
            int s = _session != null ? _session.Version : -2;
            if (kv == _version && sv == s) {
                return true;
            }
            kv = _version;
            sv = s;
            return false;
        }

        /// <summary>What a window shows when it has nothing (no session, running, ended, or nothing of that kind).</summary>
        internal List<string> EmptyText(DebugSession s, bool has, string what) {
            List<string> l = new List<string>();
            if (s == null) {
                l.Add("(no debug session)");
            } else if (s.State == DebugState.Running) {
                l.Add("(running: Alt+F5 pauses)");
            } else if (s.State == DebugState.Ended) {
                l.Add("(the program ended)");
            } else if (s.State == DebugState.Idle) {
                l.Add("(the program does not run)");
            } else if (!has) {
                l.Add("(no " + what + ")");
            }
            return l;
        }

        /// <summary>True while the program stands at a stop.</summary>
        public bool Paused() {
            return _session != null && _session.State == DebugState.Paused;
        }

        /// <summary>True while the program runs.</summary>
        public bool Running() {
            return _session != null && _session.State == DebugState.Running;
        }

        /// <summary>The session changed: the windows fetch again, the editor shows the execution line, a stop is told in the status line.</summary>
        void Update() {
            Touch();
            HookEditors();
            DebugSession s = _session;
            if (s == null) {
                return;
            }
            if (s.State == DebugState.Paused && s.Stops != _toldStops) {
                _toldStops = s.Stops;
                App.Message = "Stopped" + (s.StopReason.Length > 0 ? ": " + s.StopReason : "");
                if (PanesAtFirstStop && !_panesShown) {
                    _panesShown = true;
                    ShowPanes();
                }
            } else if (s.State == DebugState.Ended && _toldStops != -2) {
                _toldStops = -2;
                App.Message = "The program ended" + (s.StopReason.Length > 0 ? ": " + s.StopReason : "");
            }
            ShowExec();
        }

        /// <summary>Puts the execution line into the editor of the selected frame (opened when needed); at a new stop or frame the editor goes there.</summary>
        void ShowExec() {
            ClearExec();
            DebugSession s = _session;
            if (s == null || s.State != DebugState.Paused) {
                return;
            }
            List<DebugFrame> frames = s.Frames();
            DebugFrame f = frames != null && s.Frame >= 0 && s.Frame < frames.Count ? frames[s.Frame] : null;
            bool moved = s.Stops != _shownStops || s.Frame != _shownFrame;
            _shownStops = s.Stops;
            _shownFrame = s.Frame;
            if (f == null || f.File == null || f.Line <= 0) {
                if (moved && s.HasPc && Disassembly != null && App.Windows.Contains(Disassembly)) {
                    Disassembly.Current.GoTo(f != null && f.HasAddress ? f.Address : s.Pc);
                }
                return;
            }
            EditorWindow e = EditorOf(f.File, moved);
            if (e == null) {
                return;
            }
            _execEditor = e;
            e.Current.ExecLine = f.Line - 1;
            if (moved) {
                e.Current.GotoLine(f.Line - 1, 0);
            }
        }

        /// <summary>Takes the execution line out of the editor that has it.</summary>
        void ClearExec() {
            if (_execEditor != null) {
                _execEditor.Current.ExecLine = -1;
                _execEditor = null;
            }
        }

        /// <summary>True when two file names name the same file (full paths, case ignored on Windows).</summary>
        static bool SamePath(string a, string b) {
            if (a == null || b == null) {
                return false;
            }
            if (a == b) {
                return true;
            }
            try {
                StringComparison c = System.IO.Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return string.Equals(System.IO.Path.GetFullPath(a), System.IO.Path.GetFullPath(b), c);
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>The name breakpoints use for an editor's text: its file, else its title.</summary>
        public static string FileOf(EditorWindow e) {
            return e.Current.FileName ?? e.Title;
        }

        /// <summary>The open editor of a file; open: else the program opens it (OpenSource). Null when there is none.</summary>
        public EditorWindow EditorOf(string file, bool open) {
            for (int i = 0; i < App.Windows.Count; i++) {
                EditorWindow e = App.Windows[i] as EditorWindow;
                if (e != null && SamePath(FileOf(e), file)) {
                    return e;
                }
            }
            return open && OpenSource != null ? OpenSource(file) : null;
        }

        /// <summary>Gives the editors that have none a breakpoint margin that shows and toggles the kit's breakpoints.</summary>
        public void HookEditors() {
            if (!MarkEditors) {
                return;
            }
            for (int i = 0; i < App.Windows.Count; i++) {
                EditorWindow e = App.Windows[i] as EditorWindow;
                if (e == null || _hooked.Contains(e) || e.Current.BreakClick != null) {
                    continue;
                }
                _hooked.Add(e);
                EditorWindow ed = e;
                e.Current.IsBreakLine = delegate(int l) { return LineBreakpoint(FileOf(ed), l + 1) != null; };
                e.Current.BreakClick = delegate(int l) { ToggleLine(ed, l); };
            }
        }

        /// <summary>The breakpoint on a line of a file (line counted from 1), or null.</summary>
        public DebugBreakpoint LineBreakpoint(string file, int line) {
            for (int i = 0; i < Breakpoints.Count; i++) {
                DebugBreakpoint b = Breakpoints[i];
                if (!b.IsAddress && b.Line == line && SamePath(b.File, file)) {
                    return b;
                }
            }
            return null;
        }

        /// <summary>The breakpoint on an address, or null.</summary>
        public DebugBreakpoint BreakpointAt(ulong address) {
            for (int i = 0; i < Breakpoints.Count; i++) {
                if (Breakpoints[i].IsAddress && Breakpoints[i].Watch == DebugWatch.None && Breakpoints[i].Address == address) {
                    return Breakpoints[i];
                }
            }
            return null;
        }

        /// <summary>Sets or removes the breakpoint on a line of an editor (0-based).</summary>
        public void ToggleLine(EditorWindow e, int l) {
            DebugBreakpoint b = LineBreakpoint(FileOf(e), l + 1);
            if (b != null) {
                Breakpoints.Remove(b);
                App.Message = "Breakpoint removed";
            } else {
                b = new DebugBreakpoint();
                b.File = FileOf(e);
                b.Line = l + 1;
                Breakpoints.Add(b);
                App.Message = "Breakpoint at line " + (l + 1);
            }
            BreakpointsChanged();
        }

        /// <summary>Sets or removes the breakpoint on an address.</summary>
        public void ToggleAddress(ulong address) {
            DebugBreakpoint b = BreakpointAt(address);
            if (b != null) {
                Breakpoints.Remove(b);
                App.Message = "Breakpoint removed";
            } else {
                b = new DebugBreakpoint();
                b.IsAddress = true;
                b.Address = address;
                Breakpoints.Add(b);
                App.Message = "Breakpoint at 0x" + (_session != null ? _session.Hex(address) : address.ToString("X"));
            }
            BreakpointsChanged();
        }

        /// <summary>The watchpoint of this kind on the bytes at an address, or null.</summary>
        public DebugBreakpoint WatchAt(ulong address, int length, DebugWatch kind) {
            for (int i = 0; i < Breakpoints.Count; i++) {
                DebugBreakpoint b = Breakpoints[i];
                if (b.Watch == kind && b.Address == address && b.Length == length) {
                    return b;
                }
            }
            return null;
        }

        /// <summary>Sets a watchpoint on length bytes at an address, or removes the same one; the session gets it with the other breakpoints.</summary>
        public void ToggleWatch(ulong address, int length, DebugWatch kind) {
            length = Math.Max(1, length);
            DebugBreakpoint b = WatchAt(address, length, kind);
            if (b != null) {
                Breakpoints.Remove(b);
                App.Message = "Watchpoint removed";
            } else if (kind != DebugWatch.None) {
                b = new DebugBreakpoint();
                b.IsAddress = true;
                b.Address = address;
                b.Watch = kind;
                b.Length = length;
                Breakpoints.Add(b);
                App.Message = "Watchpoint (" + kind.ToString().ToLowerInvariant() + ") at 0x" + (_session != null ? _session.Hex(address) : address.ToString("X"));
            }
            BreakpointsChanged();
        }

        /// <summary>The breakpoint list changed: the session passes it on, the windows fetch again.</summary>
        public void BreakpointsChanged() {
            Touch();
            if (_session != null) {
                _session.BreakpointsChanged();
            }
        }

        /// <summary>Selects a frame of the call stack: variables, watches and the editor follow it.</summary>
        public void SelectFrame(int k) {
            if (_session != null) {
                _session.Frame = k;
                _session.Changed();
            }
        }

        /// <summary>Shows a source line (counted from 1) in its editor.</summary>
        public void ShowSource(string file, int line) {
            if (file == null || line <= 0) {
                App.Message = "No source line";
                return;
            }
            EditorWindow e = EditorOf(file, true);
            if (e == null) {
                App.Message = "Cannot open " + file;
                return;
            }
            App.Activate(e);
            e.Current.GotoLine(line - 1, 0);
        }

        /// <summary>Shows where a breakpoint is: its source line or its address in the disassembly.</summary>
        public void ShowBreakpoint(DebugBreakpoint b) {
            if (b == null) {
                return;
            }
            if (b.Watch != DebugWatch.None) {
                ShowMemory(b.Address);
            } else if (b.IsAddress) {
                ShowDisassembly(b.Address);
            } else {
                ShowSource(b.File, b.Line);
            }
        }

        /// <summary>Shows the memory window at an address.</summary>
        public void ShowMemory(ulong address) {
            if (Memory == null) {
                Memory = new MemoryWindow(this);
            }
            Show(Memory, DockSite.Bottom, 0, true);
            Memory.Current.GoTo(address);
        }

        /// <summary>Shows the disassembly window at an address.</summary>
        public void ShowDisassembly(ulong address) {
            if (Disassembly == null) {
                Disassembly = new DisassemblyWindow(this);
            }
            Show(Disassembly, DockSite.Editor, 0, true);
            Disassembly.Current.GoTo(address);
        }

        /// <summary>Asks for an address (number, register or symbol) and shows it in the disassembly.</summary>
        public void AskDisassemblyAddress() {
            ulong a;
            if (AskAddress(out a)) {
                ShowDisassembly(a);
            }
        }

        /// <summary>Asks for an address (number, register or symbol) and shows it in the memory window.</summary>
        public void AskMemoryAddress() {
            ulong a;
            if (AskAddress(out a)) {
                ShowMemory(a);
            }
        }

        /// <summary>Asks for an address; false when cancelled or not understood.</summary>
        bool AskAddress(out ulong a) {
            a = 0;
            if (_session == null) {
                App.Message = "No debug session";
                return false;
            }
            string s = App.InputBox("Go to Address", "~A~ddress, Register or Symbol", "");
            if (s == null) {
                return false;
            }
            if (!_session.ParseNumber(s, out a)) {
                App.Message = "Not an address: " + s;
                return false;
            }
            return true;
        }

        /// <summary>Opens a window in its place (site and group) or brings it to the front; focus: it gets the focus.</summary>
        void Show(Window w, DockSite site, int group, bool focus) {
            Window keep = App.ActiveWindow;
            if (!App.Windows.Contains(w)) {
                w.Dock = site;                  // not floating: the program's DefaultDock does not move it first
                App.AddWindow(w);
                App.DockWindow(w, site, group);
            }
            if (w.Dock == DockSite.Right) {
                App.RightHidden = false;
            } else if (w.Dock == DockSite.Bottom) {
                App.BottomHidden = false;
            }
            App.Activate(w);
            if (!focus && keep != null && keep != w && App.Windows.Contains(keep)) {
                App.Activate(keep);
            }
        }

        /// <summary>A window command: opens the window, brings it to the front, or closes it when it is in front with the focus.</summary>
        void Toggle(Window w, DockSite site, int group) {
            if (App.ActiveWindow == w) {
                App.CloseWindow(w);
                return;
            }
            Show(w, site, group, true);
        }

        /// <summary>
        /// Opens the debugger windows in their places, the focus stays: registers, variables and watches at the right,
        /// call stack, threads and breakpoints below them, memory, the console and (when the debugger has a trace) the
        /// mixed trace in the bottom panel, the disassembly
        /// in the editor area when the stop has no source line.
        /// </summary>
        public void ShowPanes() {
            Make();
            Window keep = App.ActiveWindow;
            Show(Registers, DockSite.Right, 0, false);
            Show(Variables, DockSite.Right, 0, false);
            Show(Watch, DockSite.Right, 0, false);
            Show(CallStack, DockSite.Right, 1, false);
            Show(Threads, DockSite.Right, 1, false);
            Show(BreakpointList, DockSite.Right, 1, false);
            Show(Memory, DockSite.Bottom, 0, false);
            Show(Console, DockSite.Bottom, 0, false);
            if (_session != null && _session.TraceCount(DebugTraceKinds.All) >= 0) {
                Show(MixedTrace, DockSite.Bottom, 0, false);
            }
            App.Activate(Registers);
            App.Activate(CallStack);
            App.Activate(Memory);
            DebugSession s = _session;
            if (s != null && s.HasPc) {
                Memory.Current.GoTo(s.Pc);
                List<DebugFrame> frames = s.Frames();
                bool source = frames != null && frames.Count > 0 && frames[0].File != null && frames[0].Line > 0;
                if (!source && s.Disassemble(s.Pc, 0, 0) != null) {
                    Show(Disassembly, DockSite.Editor, 0, false);
                    Disassembly.Current.GoTo(s.Pc);
                }
            }
            if (keep != null && App.Windows.Contains(keep)) {
                App.Activate(keep);
            }
        }

        /// <summary>Makes the windows that do not exist yet.</summary>
        void Make() {
            if (Registers == null) {
                Registers = new RegistersWindow(this);
            }
            if (Disassembly == null) {
                Disassembly = new DisassemblyWindow(this);
            }
            if (Memory == null) {
                Memory = new MemoryWindow(this);
            }
            if (Peripherals == null) {
                Peripherals = new PeripheralsWindow(this);
            }
            if (CallStack == null) {
                CallStack = new CallStackWindow(this);
            }
            if (Threads == null) {
                Threads = new ThreadsWindow(this);
            }
            if (Variables == null) {
                Variables = new VariablesWindow(this);
            }
            if (Watch == null) {
                Watch = new WatchWindow(this);
            }
            if (BreakpointList == null) {
                BreakpointList = new BreakpointsWindow(this);
            }
            if (InstructionTrace == null) {
                InstructionTrace = new TraceWindow(this, DebugTraceKinds.Instructions | DebugTraceKinds.Events, "Instruction Trace");
            }
            if (DataTrace == null) {
                DataTrace = new TraceWindow(this, DebugTraceKinds.Data, "Data Trace");
            }
            if (MixedTrace == null) {
                MixedTrace = new TraceWindow(this, DebugTraceKinds.All, "Mixed Trace");
            }
            if (Console == null) {
                Console = new ReplWindow(App, "Debug Console");
                Console.OnLine = Evaluate;
            }
        }

        /// <summary>A line of the debug console: its value in the selected frame.</summary>
        void Evaluate(string line) {
            if (line.Trim().Length == 0) {
                return;
            }
            if (!Paused()) {
                Console.Write("(the program does not stand at a stop)\n");
                return;
            }
            string v = _session.Evaluate(line.Trim());
            Console.Write((v ?? "cannot evaluate: " + line.Trim()) + "\n");
            _session.Changed();
        }

        /// <summary>
        /// Registers the commands: debug.continue (or start), debug.pause, debug.stop, debug.restart, debug.into,
        /// debug.over, debug.out, debug.cursor, debug.toggle, debug.clearbreaks, debug.panes, debug.windows (the WindowsMenu), the windows
        /// debug.registers, debug.disassembly, debug.memory, debug.calls, debug.threads, debug.variables, debug.watch,
        /// debug.breakpoints, debug.console, and debug.disasm.goto, debug.disasm.pc, debug.disasm.source, debug.memory.goto.
        /// </summary>
        public void AddCommands() {
            App.Command("debug.continue", delegate() {
                if (_session == null || _session.State == DebugState.Ended || _session.State == DebugState.Idle) {
                    if (Start != null) {
                        Start();
                    } else {
                        App.Message = "No program to debug";
                    }
                } else if (_session.State == DebugState.Paused) {
                    _session.Continue();
                }
            });
            App.Command("debug.pause", delegate() {
                if (Running()) {
                    _session.Pause();
                }
            });
            App.Command("debug.stop", delegate() {
                if (_session != null) {
                    _session.Stop();
                }
            });
            App.Command("debug.restart", delegate() {
                if (_session != null) {
                    _session.Restart();
                }
            });
            App.Command("debug.into", delegate() { Step(0); });
            App.Command("debug.over", delegate() { Step(1); });
            App.Command("debug.out", delegate() { Step(2); });
            App.Command("debug.cursor", RunToCursor);
            App.Command("debug.toggle", ToggleHere);
            App.Command("debug.clearbreaks", delegate() {
                if (Breakpoints.Count > 0 && App.Confirm("Breakpoints", "Remove all " + Breakpoints.Count + " breakpoints?", "~R~emove")) {
                    Breakpoints.Clear();
                    BreakpointsChanged();
                }
            });
            App.Command("debug.panes", ShowPanes);
            App.Command("debug.windows", delegate() { App.OpenPopup(WindowsMenu(), App.Screen.Width / 2 - 12, App.Screen.Height / 4); });
            App.Command("debug.registers", delegate() { Make(); Toggle(Registers, DockSite.Right, 0); });
            App.Command("debug.variables", delegate() { Make(); Toggle(Variables, DockSite.Right, 0); });
            App.Command("debug.watch", delegate() { Make(); Toggle(Watch, DockSite.Right, 0); });
            App.Command("debug.calls", delegate() { Make(); Toggle(CallStack, DockSite.Right, 1); });
            App.Command("debug.threads", delegate() { Make(); Toggle(Threads, DockSite.Right, 1); });
            App.Command("debug.breakpoints", delegate() { Make(); Toggle(BreakpointList, DockSite.Right, 1); });
            App.Command("debug.memory", delegate() { Make(); Toggle(Memory, DockSite.Bottom, 0); });
            App.Command("debug.peripherals", delegate() { Make(); Toggle(Peripherals, DockSite.Right, 0); });
            App.Command("debug.console", delegate() { Make(); Toggle(Console, DockSite.Bottom, 0); });
            App.Command("debug.disassembly", delegate() {
                Make();
                bool fresh = !App.Windows.Contains(Disassembly);
                Toggle(Disassembly, DockSite.Editor, 0);
                if (fresh && _session != null && _session.HasPc) {
                    Disassembly.Current.GoTo(_session.Pc);
                }
            });
            App.Command("debug.disasm.goto", AskDisassemblyAddress);
            App.Command("debug.disasm.pc", delegate() {
                if (_session != null && _session.HasPc) {
                    ShowDisassembly(_session.Pc);
                }
            });
            App.Command("debug.disasm.source", delegate() {
                DebugInstruction i = Disassembly != null ? Disassembly.Current.Selected : null;
                if (i != null) {
                    ShowSource(i.File, i.Line);
                }
            });
            App.Command("debug.memory.goto", AskMemoryAddress);
            App.Command("debug.itrace", delegate() { Make(); Toggle(InstructionTrace, DockSite.Bottom, 0); });
            App.Command("debug.dtrace", delegate() { Make(); Toggle(DataTrace, DockSite.Bottom, 0); });
            App.Command("debug.mtrace", delegate() { Make(); Toggle(MixedTrace, DockSite.Bottom, 0); });
            App.Command("debug.trace.show", delegate() { ActiveTrace().ShowRecord(); });
            App.Command("debug.trace.code", delegate() { ActiveTrace().ShowCode(); });
            App.Command("debug.trace.memory", delegate() { ActiveTrace().ShowData(); });
            App.Command("debug.trace.goto", delegate() { ActiveTrace().Box.AskGoTo(); });
            App.Command("debug.trace.find", delegate() { ActiveTrace().Box.AskFind(); });
            App.Command("debug.trace.next", delegate() { ActiveTrace().Box.FindNext(false); });
            App.Command("debug.trace.copy", delegate() { ActiveTrace().Box.CopyRow(); });
            App.Command("debug.trace.follow", delegate() {
                TraceWindow w = ActiveTrace();
                if (w.Box.Follow) {
                    w.Box.Follow = false;
                } else {
                    w.Box.FollowEnd();
                }
            });
            App.Command("debug.trace.record", delegate() {
                if (_session == null) {
                    App.Message = "No debug session";
                } else if (!_session.SetTraceRecording(!_session.TraceRecording())) {
                    App.Message = "The debugger cannot record a trace";
                } else {
                    App.Message = _session.TraceRecording() ? "Recording the trace" : "Not recording the trace";
                    Touch();
                }
            });
            App.Command("debug.trace.weave", delegate() {
                Make();
                Disassembly.Current.ShowTrace = !Disassembly.Current.ShowTrace;
                if (Disassembly.Current.ShowTrace && !App.PanelShown(Disassembly)) {
                    App.Execute("debug.disassembly");
                }
                Touch();
            });
            App.Command("debug.trace.clear", delegate() {
                if (_session != null) {
                    _session.ClearTrace();
                    Touch();
                }
            });
            Action prev = App.Idle;
            App.Idle = delegate() {
                if (prev != null) {
                    prev();
                }
                HookEditors();
            };
        }

        /// <summary>The trace window with the focus, else the mixed trace.</summary>
        TraceWindow ActiveTrace() {
            Make();
            TraceWindow w = App.ActiveWindow as TraceWindow;
            return w != null ? w : MixedTrace;
        }

        /// <summary>A step: 0 into, 1 over, 2 out; by instruction while the disassembly has the focus.</summary>
        void Step(int kind) {
            if (!Paused()) {
                App.Message = "The program does not stand at a stop";
                return;
            }
            bool ins = App.ActiveWindow is DisassemblyWindow;
            if (kind == 0) {
                _session.StepInto(ins);
            } else if (kind == 1) {
                _session.StepOver(ins);
            } else {
                _session.StepOut();
            }
        }

        /// <summary>Runs to the cursor line of the editor or the selected instruction of the disassembly.</summary>
        void RunToCursor() {
            if (!Paused()) {
                App.Message = "The program does not stand at a stop";
                return;
            }
            DisassemblyWindow d = App.ActiveWindow as DisassemblyWindow;
            if (d != null && d.Current.Selected != null) {
                _session.RunToAddress(d.Current.Selected.Address);
                return;
            }
            EditorWindow e = App.ActiveEditor();
            if (e != null) {
                _session.RunToLine(FileOf(e), e.Current.CurL + 1);
            }
        }

        /// <summary>Toggles a breakpoint on the selected instruction of the disassembly or the cursor line of the editor.</summary>
        void ToggleHere() {
            DisassemblyWindow d = App.ActiveWindow as DisassemblyWindow;
            if (d != null) {
                if (d.Current.Selected != null) {
                    ToggleAddress(d.Current.Selected.Address);
                }
                return;
            }
            EditorWindow e = App.ActiveEditor();
            if (e != null) {
                ToggleLine(e, e.Current.CurL);
            }
        }

        /// <summary>
        /// Binds the keys of the ninja IDE: F5 start or continue, Alt+F5 pause, Shift+F5 stop, Ctrl+Shift+F5 restart,
        /// F7 step into, F8 step over, Shift+F8 step out, F4 run to cursor, F9 breakpoint (the memory, disassembly
        /// and trace windows take Ctrl+G and their other keys themselves, before the program's bindings). Without a
        /// session (and KeysAlways off) a key runs the command it had before; F5 runs Start when the program set one.
        /// </summary>
        public void BindKeys() {
            BindKey("F5", "debug.continue");
            BindKey("Alt+F5", "debug.pause");
            BindKey("Shift+F5", "debug.stop");
            BindKey("Ctrl+Shift+F5", "debug.restart");
            BindKey("F7", "debug.into");
            BindKey("F8", "debug.over");
            BindKey("Shift+F8", "debug.out");
            BindKey("F4", "debug.cursor");
            BindKey("F9", "debug.toggle");
        }

        /// <summary>Binds a key to a debug command through a command that falls back to the key's earlier one.</summary>
        void BindKey(string key, string command) {
            string before = App.CommandOfKey(key);
            if (before != null && before.StartsWith("debug.key.", StringComparison.Ordinal)) {
                before = _keyBefore.ContainsKey(key) ? _keyBefore[key] : null;
            }
            if (before != null) {
                _keyBefore[key] = before;
            }
            string name = "debug.key." + key;
            App.CommandAlias[name] = before != null ? command + "|" + before : command;
            App.Command(name, delegate() {
                string b;
                bool mine = KeysAlways || _session != null || !_keyBefore.TryGetValue(key, out b);
                if (!mine && command == "debug.continue" && Start != null) {
                    mine = true;
                }
                App.Execute(mine ? command : _keyBefore[key]);
            });
            App.Bind(key, name);
        }

        /// <summary>The Debug menu: run control, steps, breakpoints and the windows.</summary>
        public Menu DebugMenu() {
            Menu m = new Menu("~D~ebug")
                .Add("~S~tart or Continue", "F5", "debug.continue", "Run the program to the next stop")
                .Add("~P~ause", "Alt+F5", "debug.pause", "Stop the running program where it is").When(Running, "The program does not run")
                .Add("S~t~op", "Shift+F5", "debug.stop", "End the debugged program").When(delegate() { return _session != null; }, "No debug session")
                .Add("~R~estart", "Ctrl+Shift+F5", "debug.restart", "Start the debugged program again").When(delegate() { return _session != null; }, "No debug session")
                .Separator()
                .Add("Step ~I~nto", "F7", "debug.into", "One line (or instruction in the disassembly), into calls").When(Paused, "The program does not stand at a stop")
                .Add("Step ~O~ver", "F8", "debug.over", "One line (or instruction in the disassembly), over calls").When(Paused, "The program does not stand at a stop")
                .Add("Step O~u~t", "Shift+F8", "debug.out", "Run until the current function returns").When(Paused, "The program does not stand at a stop")
                .Add("Run to ~C~ursor", "F4", "debug.cursor", "Run until the cursor line or the selected instruction").When(Paused, "The program does not stand at a stop")
                .Separator()
                .Add("Toggle ~B~reakpoint", "F9", "debug.toggle", "Set or remove a breakpoint on the cursor line or the selected instruction")
                .Add("Remove ~A~ll Breakpoints", "", "debug.clearbreaks", "Remove every breakpoint")
                .Separator()
                .Add("R~e~cord Trace", "", "debug.trace.record", "Record executed instructions and data accesses while the program runs").Check(delegate() { return _session != null && _session.TraceRecording(); })
                .Add("Wea~v~e Trace into Disassembly", "", "debug.trace.weave", "Weave the recorded trace into the disassembly").Check(delegate() { Make(); return Disassembly.Current.ShowTrace; })
                .Separator()
                .Add("Debug ~W~indows...", "", "debug.windows", "Open or close one of the debugger windows")
                .Add("Debug ~L~ayout", "", "debug.panes", "Open all debugger windows in their places");
            return m;
        }

        /// <summary>The menu of the debugger windows (Debug &gt; Debug windows opens it): a check marks the open ones.</summary>
        public Menu WindowsMenu() {
            return new Menu("Debug Windows").Add("Re~g~isters", "", "debug.registers", "The registers of the CPU").Check(delegate() { return App.PanelShown(Registers); })
                .Add("~D~isassembly", "", "debug.disassembly", "The code around the program counter").Check(delegate() { return App.PanelShown(Disassembly); })
                .Add("~M~emory", "", "debug.memory", "Memory as bytes and characters").Check(delegate() { return App.PanelShown(Memory); })
                .Add("Call Stac~k~", "", "debug.calls", "The calls that led to the stop").Check(delegate() { return App.PanelShown(CallStack); })
                .Add("Peri~p~herals", "", "debug.peripherals", "The registers of the board's devices").Check(delegate() { return App.PanelShown(Peripherals); })
                .Add("T~h~reads", "", "debug.threads", "The threads of the program").Check(delegate() { return App.PanelShown(Threads); })
                .Add("~V~ariables", "", "debug.variables", "The variables of the selected frame").Check(delegate() { return App.PanelShown(Variables); })
                .Add("~W~atch", "", "debug.watch", "Expressions and their values").Check(delegate() { return App.PanelShown(Watch); })
                .Add("~B~reakpoints", "", "debug.breakpoints", "All breakpoints").Check(delegate() { return App.PanelShown(BreakpointList); })
                .Add("Debug Co~n~sole", "", "debug.console", "Evaluate expressions at the stop").Check(delegate() { return App.PanelShown(Console); })
                .Separator()
                .Add("~I~nstruction Trace", "", "debug.itrace", "The executed instructions").Check(delegate() { return App.PanelShown(InstructionTrace); })
                .Add("Da~t~a Trace", "", "debug.dtrace", "The data reads and writes").Check(delegate() { return App.PanelShown(DataTrace); })
                .Add("Mi~x~ed Trace", "", "debug.mtrace", "Instructions with their data accesses and events").Check(delegate() { return App.PanelShown(MixedTrace); });
        }

        /// <summary>Adds tool buttons to the program's tool bar: continue, pause, stop, step into, over and out.</summary>
        public void AddToolButtons() {
            ToolButton go = new ToolButton("▶", "debug.continue", "Start or Continue", "F5", true);
            ToolButton pause = new ToolButton("‖", "debug.pause", "Pause", "Alt+F5", false);
            pause.Enabled = Running;
            ToolButton stop = new ToolButton("■", "debug.stop", "Stop", "Shift+F5", false);
            stop.Enabled = delegate() { return _session != null; };
            ToolButton into = new ToolButton("↓", "debug.into", "Step Into", "F7", false);
            into.Enabled = Paused;
            ToolButton over = new ToolButton("⤼", "debug.over", "Step Over", "F8", false);
            over.Enabled = Paused;
            ToolButton outb = new ToolButton("↑", "debug.out", "Step Out", "Shift+F8", false);
            outb.Enabled = Paused;
            App.ToolBar.Add(go);
            App.ToolBar.Add(pause);
            App.ToolBar.Add(stop);
            App.ToolBar.Add(into);
            App.ToolBar.Add(over);
            App.ToolBar.Add(outb);
        }
    }
}
