// The traces of DebugKit: the instruction trace, the data trace and the mixed trace are one TraceTable each (in a
// TraceWindow or a dialog), filling a ColumnBox with the records a DebugSession gives (TraceCount, Trace). A trace can hold millions of records, so the
// window asks only for the rows it shows; it keeps the newest record in view while Follow is on.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NjTui {

    /// <summary>
    /// A trace of the debugged program as a table (ColumnBox), oldest record at the top. Instruction trace: number,
    /// cycle, address, bytes, label, instruction. Data trace: number, cycle, R or W, address, value, label, the
    /// instruction that made the access. Mixed trace: number, cycle, address, bytes, then the instruction, or below
    /// it, marked ↳, its data accesses and events. Records since the stop before are marked with •. Besides the keys of
    /// ColumnWindow: Ctrl+G takes a record number, Enter shows the source, the code or the memory of the record.
    /// </summary>
    public sealed class TraceTable {
        readonly DebugKit _kit;
        ColumnBox _box;
        /// <summary>The records shown</summary>
        public readonly DebugTraceKinds Kinds;
        DebugSession _shaped;           // the session the columns were set up for

        /// <summary>The records of a kit's session of some kinds (Instructions, Data or All).</summary>
        public TraceTable(DebugKit kit, DebugTraceKinds kinds) {
            _kit = kit;
            Kinds = kinds;
        }

        /// <summary>Gives a column box the trace: columns, rows, Enter, Ctrl+G, the right-click menu and the status text.</summary>
        public void Bind(ColumnBox box) {
            _box = box;
            box.Follow = true;
            box.GoToLabel = "~R~ecord Number";
            List<TextColumn> Columns = box.Columns;
            Columns.Add(new TextColumn("#", 4, true));
            Columns.Add(new TextColumn("Cycle", 6, true));
            if (Kinds == DebugTraceKinds.Data) {
                Columns.Add(new TextColumn("R/W", 3, false));
                Columns.Add(new TextColumn("Address", 8, false));
                Columns.Add(new TextColumn("Value", 8, false));
                Columns.Add(new TextColumn("Label", 10, false));
                Columns.Add(new TextColumn("At", 8, false));
            } else {
                Columns.Add(new TextColumn("Address", 8, false));
                Columns.Add(new TextColumn("Bytes", 12, false));
                if ((Kinds & DebugTraceKinds.Data) == 0) {
                    Columns.Add(new TextColumn("Label", 10, false));
                }
                Columns.Add(new TextColumn((Kinds & DebugTraceKinds.Data) != 0 ? "Instruction / Access" : "Instruction", 20, false));
            }
            box.Count = TraceCount;
            box.Rows = TraceRows;
            box.Activate = delegate(ColumnRow r) { ShowRecord(); };
            box.NumberOf = delegate(ColumnRow r) { return ((DebugTraceRecord)r.Tag).Number; };
            box.PlaceOf = PlaceOfNumber;
            box.EmptyText = Empty;
            box.RowInfo = Info;
            box.RowMenu = delegate(ColumnRow r) { return TraceMenu(); };
        }

        /// <summary>The selected record (null: none).</summary>
        public DebugTraceRecord SelectedRecord {
            get { return _box.Selected != null ? _box.Selected.Tag as DebugTraceRecord : null; }
        }

        /// <summary>The number of records; sizes the columns to the session (address digits, cycles) once.</summary>
        long TraceCount() {
            DebugSession s = _kit.Session;
            if (s == null) {
                return -1;
            }
            if (s != _shaped) {
                _shaped = s;
                _box.Columns[1].Hidden = !s.TraceHasCycles;
                for (int c = 0; c < _box.Columns.Count; c++) {
                    if (_box.Columns[c].Title == "Address" || _box.Columns[c].Title == "At") {
                        _box.Columns[c].Width = s.AddressDigits;
                    }
                }
            }
            long n = s.TraceCount(Kinds);
            if (n > 0) {
                _box.Columns[0].Width = Math.Max(_box.Columns[0].Width, n.ToString(CultureInfo.InvariantCulture).Length);
            }
            return n;
        }

        /// <summary>The rows of count records from a place.</summary>
        List<ColumnRow> TraceRows(long first, int count) {
            DebugSession s = _kit.Session;
            List<DebugTraceRecord> l = s != null ? s.Trace(Kinds, first, count) : null;
            List<ColumnRow> rows = new List<ColumnRow>();
            for (int i = 0; l != null && i < l.Count; i++) {
                rows.Add(Row(s, l[i]));
            }
            return rows;
        }

        /// <summary>The cells of one record.</summary>
        ColumnRow Row(DebugSession s, DebugTraceRecord r) {
            bool ascii = _kit.App.Screen != null && _kit.App.Screen.Ascii;
            string num = r.Number.ToString(CultureInfo.InvariantCulture);
            string cyc = r.Cycle.ToString(CultureInfo.InvariantCulture);
            if (cyc.Length > _box.Columns[1].Width) {
                _box.Columns[1].Width = cyc.Length;
            }
            bool data = r.Kind == DebugTraceKind.Read || r.Kind == DebugTraceKind.Write;
            string value = data ? r.Value.ToString("X" + Math.Max(2, Math.Min(16, r.Size * 2))) : "";
            string rw = r.Kind == DebugTraceKind.Write ? "W" : "R";
            string ev = (ascii ? "-- " : "— ") + r.Text;
            ColumnRow row;
            if (Kinds == DebugTraceKinds.Data) {
                row = new ColumnRow(num, cyc, data ? rw : "", data ? s.Hex(r.Address) : ev, value, r.Label ?? "", r.HasPc ? s.Hex(r.Pc) : "");
            } else if (data) {
                string arrow = r.Kind == DebugTraceKind.Write ? (ascii ? " <- " : " ← ") : (ascii ? " -> " : " → ");
                row = new ColumnRow(num, cyc, "", "", (ascii ? "\\ " : "↳ ") + rw + " " + s.Hex(r.Address) + arrow + value + (r.Label != null ? "  " + r.Label : ""));
            } else if (r.Kind == DebugTraceKind.Event) {
                row = (Kinds & DebugTraceKinds.Data) != 0 ? new ColumnRow(num, cyc, "", "", ev) : new ColumnRow(num, cyc, "", "", "", ev);
            } else {
                string bytes = "";
                for (int k = 0; r.Bytes != null && k < r.Bytes.Length; k++) {
                    bytes += (k > 0 ? " " : "") + r.Bytes[k].ToString("X2");
                }
                row = (Kinds & DebugTraceKinds.Data) != 0
                    ? new ColumnRow(num, cyc, s.Hex(r.Address), bytes, (r.Label != null ? r.Label + ": " : "") + r.Text)
                    : new ColumnRow(num, cyc, s.Hex(r.Address), bytes, r.Label ?? "", r.Text);
            }
            row.Tag = r;
            row.Marked = r.Number >= s.TraceFrom;
            row.Accent = r.Kind == DebugTraceKind.Event;
            return row;
        }

        /// <summary>The place of the first record whose Number is at least n (records are in Number order).</summary>
        long PlaceOfNumber(long n) {
            DebugSession s = _kit.Session;
            long count = s != null ? s.TraceCount(Kinds) : 0;
            long lo = 0, hi = Math.Max(0, count - 1);
            while (lo < hi) {
                long mid = lo + (hi - lo) / 2;
                List<DebugTraceRecord> l = s.Trace(Kinds, mid, 1);
                if (l == null || l.Count == 0) {
                    break;
                }
                if (l[0].Number < n) {
                    lo = mid + 1;
                } else {
                    hi = mid;
                }
            }
            return lo;
        }

        /// <summary>Why there are no rows.</summary>
        List<string> Empty() {
            DebugSession s = _kit.Session;
            List<string> why = new List<string>();
            if (s == null) {
                return _kit.EmptyText(s, false, "trace");
            }
            long n = s.TraceCount(Kinds);
            if (n < 0) {
                why.Add("(the debugger records no trace)");
            } else if (s.TraceRecording()) {
                why.Add("(no records yet)");
            } else {
                why.Add("(not recording: Debug > Record Trace)");
            }
            return why;
        }

        /// <summary>The number of the selected record, its place and its time stamp.</summary>
        string Info(ColumnRow row) {
            DebugTraceRecord r = row.Tag as DebugTraceRecord;
            DebugSession s = _kit.Session;
            if (r == null || s == null) {
                return "";
            }
            string c = s.TraceHasCycles ? "  cycle " + r.Cycle.ToString(CultureInfo.InvariantCulture) : "";
            return "#" + r.Number.ToString(CultureInfo.InvariantCulture) + " (" + (_box.SelectedPlace + 1).ToString(CultureInfo.InvariantCulture) + " of " + s.TraceCount(Kinds).ToString(CultureInfo.InvariantCulture) + ")" + c;
        }

        /// <summary>Selects the first record whose Number is at least n.</summary>
        public void GoToNumber(long n) {
            _box.Follow = false;
            _box.SelectPlace(PlaceOfNumber(n));
        }

        /// <summary>Enter: the source line of an instruction (else its code), the memory of a data access.</summary>
        public void ShowRecord() {
            DebugTraceRecord r = SelectedRecord;
            if (r == null) {
                return;
            }
            if (r.Kind == DebugTraceKind.Read || r.Kind == DebugTraceKind.Write) {
                _kit.ShowMemory(r.Address);
            } else if (r.File != null && r.Line > 0) {
                _kit.ShowSource(r.File, r.Line);
            } else if (r.Kind == DebugTraceKind.Instruction) {
                _kit.ShowDisassembly(r.Address);
            }
        }

        /// <summary>The code of the selected record: its instruction, or the instruction that made the data access.</summary>
        public void ShowCode() {
            DebugTraceRecord r = SelectedRecord;
            if (r == null) {
                return;
            }
            if (r.Kind == DebugTraceKind.Instruction) {
                _kit.ShowDisassembly(r.Address);
            } else if (r.HasPc) {
                _kit.ShowDisassembly(r.Pc);
            }
        }

        /// <summary>The memory at the address of the selected record.</summary>
        public void ShowData() {
            DebugTraceRecord r = SelectedRecord;
            if (r != null) {
                _kit.ShowMemory(r.Address);
            }
        }

        /// <summary>The right-click menu of a record: show it, go to a record, find, follow, record or clear the trace.</summary>
        Menu TraceMenu() {
            DebugSession s = _kit.Session;
            return new Menu("")
                .Add("~S~how", "Enter", "debug.trace.show", "The source line of an instruction, the memory of a data access")
                .Add("Show ~C~ode", "", "debug.trace.code", "The instruction in the disassembly")
                .Add("Show in ~M~emory", "", "debug.trace.memory", "The address of the record in the memory window")
                .Separator()
                .Add("~G~o to Record...", "Ctrl+G", "debug.trace.goto", "Select a record by its number")
                .Add("~F~ind...", "Ctrl+F", "debug.trace.find", "Find an address, an instruction or an event")
                .Add("Find ~N~ext", "F3", "debug.trace.next", "Find the text again")
                .Separator()
                .Add("Cop~y~ Row", "Ctrl+C", "debug.trace.copy", "The cells of the record, with tabs between them")
                .Separator()
                .Add("Follow N~e~west", "End", "debug.trace.follow", "Keep the newest record in view").Check(delegate() { return _box.Follow; })
                .Add("~R~ecord Trace", "", "debug.trace.record", "Record the trace while the program runs").Check(delegate() { return s != null && s.TraceRecording(); })
                .Add("C~l~ear Trace", "", "debug.trace.clear", "Forget the recorded trace");
        }
    }

    /// <summary>A trace window: a shell around a TraceTable in a ColumnWindow.</summary>
    public sealed class TraceWindow : ColumnWindow {
        /// <summary>The trace the window shows.</summary>
        public readonly TraceTable Trace;

        /// <summary>A trace window of a kit for some kinds of records under a title.</summary>
        public TraceWindow(DebugKit kit, DebugTraceKinds kinds, string title) : base(kit.App, title) {
            Trace = new TraceTable(kit, kinds);
            Trace.Bind(Box);
            HelpContext = "window:trace";
        }

        /// <summary>The records shown</summary>
        public DebugTraceKinds Kinds {
            get { return Trace.Kinds; }
        }

        /// <summary>The selected record (null: none).</summary>
        public DebugTraceRecord SelectedRecord {
            get { return Trace.SelectedRecord; }
        }

        /// <summary>Selects the first record whose Number is at least n.</summary>
        public void GoToNumber(long n) {
            Trace.GoToNumber(n);
        }

        /// <summary>Enter: the source line of an instruction (else its code), the memory of a data access.</summary>
        public void ShowRecord() {
            Trace.ShowRecord();
        }

        /// <summary>The instruction of the selected record in the disassembly.</summary>
        public void ShowCode() {
            Trace.ShowCode();
        }

        /// <summary>The memory at the address of the selected record.</summary>
        public void ShowData() {
            Trace.ShowData();
        }
    }
}
