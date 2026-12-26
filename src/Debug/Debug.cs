// The data side of the debugger windows: a DebugSession is what a program gives the windows of DebugKit (registers,
// disassembly, memory, call stack, variables, watches, breakpoints, threads, console). It is shaped like the Debug
// Adapter Protocol but in the process: the program derives from it and answers from its own debugger (a simulator,
// an emulator, a DAP client, a Forth system); the library knows no CPU, no language and no protocol. The windows ask
// again after every Changed; a stop (Stopped) also marks what changed since the stop before.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Where a debugged program is.</summary>
    public enum DebugState {
        /// <summary>No program runs</summary>
        Idle,
        /// <summary>The program runs</summary>
        Running,
        /// <summary>The program stands at a stop (breakpoint, step, pause)</summary>
        Paused,
        /// <summary>The program has ended</summary>
        Ended
    }

    /// <summary>One frame of the call stack.</summary>
    public sealed class DebugFrame {
        /// <summary>The function, word or routine</summary>
        public string Name { get; set; } = "";
        /// <summary>The source file (null: none known)</summary>
        public string File { get; set; }
        /// <summary>The line in File, counted from 1 (0: none)</summary>
        public int Line { get; set; }
        /// <summary>The code address of the frame (when HasAddress)</summary>
        public ulong Address { get; set; }
        /// <summary>Address is known</summary>
        public bool HasAddress { get; set; }
        /// <summary>The program's own data</summary>
        public object Tag { get; set; }
    }

    /// <summary>One thread (or core, or task) of the debugged program.</summary>
    public sealed class DebugThread {
        /// <summary>The program's number of the thread</summary>
        public int Id { get; set; }
        /// <summary>Its name</summary>
        public string Name { get; set; } = "";
        /// <summary>What it does now ("stopped at breakpoint", "running")</summary>
        public string State { get; set; } = "";
    }

    /// <summary>A variable, a scope (Locals, Globals) or a member of a structured value.</summary>
    public sealed class DebugVariable {
        /// <summary>The name</summary>
        public string Name { get; set; } = "";
        /// <summary>The value as text</summary>
        public string Value { get; set; } = "";
        /// <summary>The type (null: none shown)</summary>
        public string Type { get; set; }
        /// <summary>It has members (DebugSession.Variables gives them)</summary>
        public bool HasChildren { get; set; }
        /// <summary>The value can be set (DebugSession.SetVariable)</summary>
        public bool Editable { get; set; }
        /// <summary>The program's own data (a reference into its debugger)</summary>
        public object Tag { get; set; }
    }

    /// <summary>A register of the CPU (or of a device).</summary>
    public sealed class DebugRegister {
        /// <summary>The name</summary>
        public string Name { get; set; } = "";
        /// <summary>The value</summary>
        public ulong Value { get; set; }
        /// <summary>The width in bits (the hex column shows Bits / 4 digits)</summary>
        public int Bits { get; set; } = 32;
        /// <summary>A text instead of the numbers (flags such as "NV-BDIZC"; null: hex and decimal)</summary>
        public string Text { get; set; }
        /// <summary>The value can be set (DebugSession.SetRegister)</summary>
        public bool Editable { get; set; } = true;
    }

    /// <summary>One disassembled instruction.</summary>
    public sealed class DebugInstruction {
        /// <summary>Its address</summary>
        public ulong Address { get; set; }
        /// <summary>Its bytes</summary>
        public byte[] Bytes { get; set; } = new byte[0];
        /// <summary>The instruction as text ("ld a, (hl)")</summary>
        public string Text { get; set; } = "";
        /// <summary>A label that starts here (null: none)</summary>
        public string Label { get; set; }
        /// <summary>The source file of the instruction (null: none)</summary>
        public string File { get; set; }
        /// <summary>The line in File, counted from 1 (0: none)</summary>
        public int Line { get; set; }
        /// <summary>How often the recorded trace ran it (0: never, or no trace)</summary>
        public long TraceHits { get; set; }
        /// <summary>The trace record number of its last run, when TraceHits is not 0</summary>
        public long TraceLast { get; set; }
    }

    /// <summary>A breakpoint on a source line or on an address.</summary>
    public sealed class DebugBreakpoint {
        /// <summary>What a watchpoint reacts to (None: a plain breakpoint); a watchpoint is an address breakpoint on data (IsAddress is true)</summary>
        public DebugWatch Watch { get; set; }
        /// <summary>The number of bytes a watchpoint covers, starting at Address</summary>
        public int Length { get; set; } = 1;
        /// <summary>The source file (line breakpoints)</summary>
        public string File { get; set; }
        /// <summary>The line in File, counted from 1</summary>
        public int Line { get; set; }
        /// <summary>The address (address breakpoints)</summary>
        public ulong Address { get; set; }
        /// <summary>An address breakpoint, not a line one</summary>
        public bool IsAddress { get; set; }
        /// <summary>It stops the program (false: kept but off)</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>Stops only when this expression is true (null or empty: always)</summary>
        public string Condition { get; set; }
        /// <summary>Who evaluates the condition, as the debugger said: "target", "host" or null (not known)</summary>
        public string ConditionPlace { get; set; }
        /// <summary>The debugger's number of the breakpoint, 0: none yet</summary>
        public int AdapterId { get; set; }
        /// <summary>The program stops from this hit on (0 or 1: at every hit)</summary>
        public int FromHit { get; set; }
        /// <summary>How often it was hit (the program counts)</summary>
        public int Hits { get; set; }
        /// <summary>The debugger accepted it (false: shown as not bound)</summary>
        public bool Verified { get; set; } = true;
    }

    /// <summary>What a watchpoint (a breakpoint on data) reacts to.</summary>
    public enum DebugWatch {
        /// <summary>Not a watchpoint: the breakpoint stops at code</summary>
        None,
        /// <summary>Stops when the program writes the bytes (gdb: watch)</summary>
        Write,
        /// <summary>Stops when the program reads the bytes (gdb: rwatch)</summary>
        Read,
        /// <summary>Stops when the program reads or writes the bytes (gdb: awatch)</summary>
        Access
    }

    /// <summary>What a trace record holds.</summary>
    public enum DebugTraceKind {
        /// <summary>An executed instruction</summary>
        Instruction,
        /// <summary>A data read</summary>
        Read,
        /// <summary>A data write</summary>
        Write,
        /// <summary>Something else that happened (an interrupt, a stop, a device event)</summary>
        Event
    }

    /// <summary>The kinds of records a trace view shows (DebugSession.TraceCount and Trace).</summary>
    [Flags]
    public enum DebugTraceKinds {
        /// <summary>No records</summary>
        None = 0,
        /// <summary>Executed instructions</summary>
        Instructions = 1,
        /// <summary>Data reads</summary>
        Reads = 2,
        /// <summary>Data writes</summary>
        Writes = 4,
        /// <summary>Events</summary>
        Events = 8,
        /// <summary>Reads and writes</summary>
        Data = Reads | Writes,
        /// <summary>Everything, in the order it happened (the mixed trace)</summary>
        All = Instructions | Reads | Writes | Events
    }

    /// <summary>One record of the execution trace: an instruction, a data access or an event.</summary>
    public sealed class DebugTraceRecord {
        /// <summary>Its place in the whole trace, counted from 0 (oldest first)</summary>
        public long Number { get; set; }
        /// <summary>What it is</summary>
        public DebugTraceKind Kind { get; set; }
        /// <summary>The time stamp (cycle, clock tick) when DebugSession.TraceHasCycles</summary>
        public ulong Cycle { get; set; }
        /// <summary>The address of the instruction, or of the data</summary>
        public ulong Address { get; set; }
        /// <summary>A data access: the address of the instruction that made it (when HasPc)</summary>
        public ulong Pc { get; set; }
        /// <summary>Pc is known</summary>
        public bool HasPc { get; set; }
        /// <summary>A data access: the value read or written</summary>
        public ulong Value { get; set; }
        /// <summary>A data access: its width in bytes (1, 2, 4, 8)</summary>
        public int Size { get; set; } = 1;
        /// <summary>An instruction: its bytes (null: not shown)</summary>
        public byte[] Bytes { get; set; }
        /// <summary>An instruction as text, or the text of an event</summary>
        public string Text { get; set; } = "";
        /// <summary>A label at the address (null: none)</summary>
        public string Label { get; set; }
        /// <summary>The source file (null: none known)</summary>
        public string File { get; set; }
        /// <summary>The line in File, counted from 1 (0: none)</summary>
        public int Line { get; set; }
    }

    /// <summary>
    /// What the debugger windows read and what the debug commands call; a program derives from it. Every method has
    /// a default that does nothing or knows nothing, so a debugger offers only what it has (a window shows
    /// "not available" for a null answer).
    /// </summary>
    /// <summary>A device of the target's board with its registers.</summary>
    public sealed class DebugPeripheral {
        /// <summary>The name on the board</summary>
        public string Name { get; set; }
        /// <summary>The chip or device type</summary>
        public string Title { get; set; }
        /// <summary>The read side effects were checked against the data sheet</summary>
        public bool Checked { get; set; }
        /// <summary>The registers in the order of their addresses</summary>
        public readonly List<DebugIoRegister> Registers = new List<DebugIoRegister>();
    }

    /// <summary>One peripheral register.</summary>
    public sealed class DebugIoRegister {
        /// <summary>device.register: the key a selection is kept by</summary>
        public string Key { get; set; }
        /// <summary>The name</summary>
        public string Name { get; set; }
        /// <summary>The address in memory or port space</summary>
        public ulong Address { get; set; }
        /// <summary>The address is a port</summary>
        public bool Io { get; set; }
        /// <summary>Bytes of one access: 1, 2 or 4</summary>
        public int Width { get; set; }
        /// <summary>It can be read</summary>
        public bool Readable { get; set; }
        /// <summary>It can be written</summary>
        public bool Writable { get; set; }
        /// <summary>Reading changes the device: read only on request</summary>
        public bool Effects { get; set; }
        /// <summary>Reading it latches this register, which is read right after (name, or null)</summary>
        public string Latches { get; set; }
        /// <summary>What it means</summary>
        public string Text { get; set; }
    }

    /// <summary>A program under a debugger: what the debug windows show and steer.</summary>
    public abstract class DebugSession {
        /// <summary>Gives what a watch expression names a new value; false when that cannot be done.</summary>
        public virtual bool SetExpression(string expression, string value) {
            return false;
        }

        /// <summary>The devices of the board (null: the session knows none).</summary>
        public virtual List<DebugPeripheral> Peripherals() {
            return null;
        }

        /// <summary>The value of a register without read side effects at this stop or sample; false while it is not there.</summary>
        public virtual bool ReadIo(DebugIoRegister r, out ulong value) {
            value = 0;
            return false;
        }

        /// <summary>Reads a register once, with its side effects; done gets false when it could not be read.</summary>
        public virtual void FetchIo(DebugIoRegister r, Action<bool, ulong> done) {
            done(false, 0);
        }

        /// <summary>Writes a register; false when it cannot be written.</summary>
        public virtual bool WriteIo(DebugIoRegister r, ulong value) {
            return false;
        }

        /// <summary>Where the program is</summary>
        public DebugState State { get; set; } = DebugState.Idle;
        /// <summary>Why it stopped ("breakpoint", "step", "pause", "exception: ...")</summary>
        public string StopReason { get; set; } = "";
        /// <summary>Counts Changed calls; windows fetch again when it differs from what they have</summary>
        public int Version { get; set; }
        /// <summary>Counts stops; windows mark what changed since the stop before</summary>
        public int Stops { get; set; }
        /// <summary>Counts stops and samples of the running program; the fading marks of changed values age by it</summary>
        public int Tick { get; set; }
        static int _ticks;          // one count for all sessions: a mark never sees an older tick
        /// <summary>The running program is sampled: the windows show the values of the last sample</summary>
        public bool Live { get; set; }
        /// <summary>What the live view does at the moment (the windows show it in the status line)</summary>
        public string LiveNote { get; set; } = "";
        /// <summary>The windows have values to show: the program stands, or runs and is sampled</summary>
        public bool ShowsData {
            get { return State == DebugState.Paused || State == DebugState.Running && Live; }
        }

        /// <summary>A sample of the running program arrived: counts it and tells the windows.</summary>
        public void Sampled() {
            Tick = System.Threading.Interlocked.Increment(ref _ticks);
            Changed();
        }

        /// <summary>The selected thread (Threads; the frames are those of this thread)</summary>
        public int Thread { get; set; }
        /// <summary>The selected frame, 0 is the top one (variables and watches are read in it)</summary>
        public int Frame { get; set; }
        /// <summary>The program counter at the stop (when HasPc)</summary>
        public ulong Pc { get; set; }
        /// <summary>Pc is known (the disassembly follows it)</summary>
        public bool HasPc { get; set; }
        /// <summary>Hex digits of an address (4 for a 16-bit CPU, 8 for 32 bits, 16 for 64 bits)</summary>
        public int AddressDigits { get; set; } = 8;
        /// <summary>The breakpoints (DebugKit hands its list over when the session is attached)</summary>
        public List<DebugBreakpoint> Breakpoints { get; set; } = new List<DebugBreakpoint>();
        /// <summary>Trace records from this Number on came after the stop before (Stopped sets it; the windows mark them)</summary>
        public long TraceFrom { get; set; } = long.MaxValue;
        long _traceAtStop = -1;         // TraceCount(All) at the last stop
        /// <summary>The trace records carry time stamps (DebugTraceRecord.Cycle; the trace windows show a column)</summary>
        public bool TraceHasCycles { get; set; }
        /// <summary>Called by Changed (DebugKit: the editors show the execution line, the windows repaint)</summary>
        public event Action Updated;

        /// <summary>Tells the windows that something changed (state, frame, data).</summary>
        public void Changed() {
            Version++;
            if (Updated != null) {
                Updated();
            }
        }

        /// <summary>The program stopped: sets State, StopReason, the top frame and TraceFrom, counts the stop, tells the windows.</summary>
        public void Stopped(string reason) {
            State = DebugState.Paused;
            StopReason = reason ?? "";
            Frame = 0;
            Stops++;
            Tick = System.Threading.Interlocked.Increment(ref _ticks);
            long n = TraceCount(DebugTraceKinds.All);
            TraceFrom = _traceAtStop >= 0 && n >= _traceAtStop ? _traceAtStop : long.MaxValue;
            _traceAtStop = n;
            Changed();
        }

        /// <summary>The program runs again: sets State and tells the windows.</summary>
        public void Resumed() {
            State = DebugState.Running;
            StopReason = "";
            Changed();
        }

        /// <summary>The program ended: sets State and tells the windows.</summary>
        public void Ended(string reason) {
            State = DebugState.Ended;
            StopReason = reason ?? "";
            HasPc = false;
            Changed();
        }

        /// <summary>Lets the program run to the next stop.</summary>
        public virtual void Continue() {
        }

        /// <summary>Stops the running program.</summary>
        public virtual void Pause() {
        }

        /// <summary>Ends the debugged program.</summary>
        public virtual void Stop() {
        }

        /// <summary>Starts the debugged program again.</summary>
        public virtual void Restart() {
        }

        /// <summary>One step into calls: one source line, or one instruction when instruction is set (the disassembly has the focus).</summary>
        public virtual void StepInto(bool instruction) {
        }

        /// <summary>One step over calls: one source line, or one instruction when instruction is set.</summary>
        public virtual void StepOver(bool instruction) {
        }

        /// <summary>Runs until the current function returns.</summary>
        public virtual void StepOut() {
        }

        /// <summary>Runs to a source line (line counted from 1).</summary>
        public virtual void RunToLine(string file, int line) {
        }

        /// <summary>Runs to an address.</summary>
        public virtual void RunToAddress(ulong address) {
        }

        /// <summary>The breakpoint list changed (added, removed, enabled, condition): the program passes it on.</summary>
        public virtual void BreakpointsChanged() {
        }

        /// <summary>The threads (null: the program has one).</summary>
        public virtual List<DebugThread> Threads() {
            return null;
        }

        /// <summary>The frames of the selected thread, the top one first (null: none known).</summary>
        public virtual List<DebugFrame> Frames() {
            return null;
        }

        /// <summary>The variables of the selected frame (parent null: its scopes or top variables), or the members of parent.</summary>
        public virtual List<DebugVariable> Variables(DebugVariable parent) {
            return null;
        }

        /// <summary>Sets a variable from a text; false when the debugger refuses.</summary>
        public virtual bool SetVariable(DebugVariable v, string value) {
            return false;
        }

        /// <summary>The value of an expression in the selected frame as text (watches, console); null: cannot be evaluated.</summary>
        public virtual string Evaluate(string expression) {
            return null;
        }

        /// <summary>The registers (null: none).</summary>
        public virtual List<DebugRegister> Registers() {
            return null;
        }

        /// <summary>Sets a register; false when the debugger refuses.</summary>
        public virtual bool SetRegister(DebugRegister r, ulong value) {
            return false;
        }

        /// <summary>Reads memory into buffer from address; returns how many bytes from the start could be read (0: none).</summary>
        public virtual int ReadMemory(ulong address, byte[] buffer) {
            return 0;
        }

        /// <summary>Writes bytes to memory; false when the debugger refuses.</summary>
        public virtual bool WriteMemory(ulong address, byte[] data) {
            return false;
        }

        /// <summary>
        /// Disassembles around an address: up to before instructions that end at it, the one at it, then up to after
        /// more, in address order (null: no disassembler).
        /// </summary>
        public virtual List<DebugInstruction> Disassemble(ulong address, int before, int after) {
            return null;
        }

        /// <summary>The number of trace records of these kinds (-1: no trace; the trace windows say so).</summary>
        public virtual long TraceCount(DebugTraceKinds kinds) {
            return -1;
        }

        /// <summary>
        /// Trace records of these kinds, oldest first: count of them from place first (a place among the records of
        /// these kinds, as TraceCount counts them). The mixed view asks for All and gets the data accesses and events
        /// after the instruction they belong to.
        /// </summary>
        public virtual List<DebugTraceRecord> Trace(DebugTraceKinds kinds, long first, int count) {
            return null;
        }

        /// <summary>True while the debugger records a trace.</summary>
        public virtual bool TraceRecording() {
            return false;
        }

        /// <summary>Starts or ends recording the trace; false when the debugger cannot.</summary>
        public virtual bool SetTraceRecording(bool on) {
            return false;
        }

        /// <summary>Forgets the recorded trace.</summary>
        public virtual void ClearTrace() {
        }

        /// <summary>The hex text of an address with AddressDigits digits.</summary>
        public string Hex(ulong address) {
            return address.ToString("X" + AddressDigits);
        }

        /// <summary>
        /// Reads a number or an address typed by the user: hex with 0x, $ or a trailing h, decimal with a trailing . or
        /// a leading #; other text is evaluated first (a register, a symbol, also one that looks like a hex number),
        /// and read as hex digits when Evaluate has no answer. False when nothing fits.
        /// </summary>
        public bool ParseNumber(string text, out ulong value) {
            value = 0;
            if (text == null || text.Trim().Length == 0) {
                return false;
            }
            string s = text.Trim();
            bool marked = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || s[0] == '$' || s[0] == '#' || s.EndsWith(".") || s.EndsWith("h", StringComparison.OrdinalIgnoreCase);
            if (marked && Literal(s, out value)) {
                return true;
            }
            string v = Evaluate(s);
            if (v != null && Literal(v.Trim().Split(' ')[0], out value)) {
                return true;
            }
            return Literal(s, out value);
        }

        /// <summary>A number in one of the forms of ParseNumber, without evaluation.</summary>
        static bool Literal(string text, out ulong value) {
            value = 0;
            if (text == null) {
                return false;
            }
            string s = text.Trim().Replace("_", "");
            if (s.Length == 0) {
                return false;
            }
            bool dec = false;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
                s = s.Substring(2);
            } else if (s[0] == '$') {
                s = s.Substring(1);
            } else if (s.EndsWith("h", StringComparison.OrdinalIgnoreCase)) {
                s = s.Substring(0, s.Length - 1);
            } else if (s.EndsWith(".") || s[0] == '#') {
                s = s.Trim('.', '#');
                dec = true;
            }
            System.Globalization.NumberStyles style = dec ? System.Globalization.NumberStyles.None : System.Globalization.NumberStyles.AllowHexSpecifier;
            return s.Length > 0 && ulong.TryParse(s, style, System.Globalization.CultureInfo.InvariantCulture, out value);
        }
    }
}
