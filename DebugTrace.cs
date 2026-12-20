// The trace windows of DebugKit: the instruction trace, the data trace and the mixed trace are one TraceWindow each,
// over the records a DebugSession gives (TraceCount, Trace). A trace can hold millions of records, so the window asks
// only for the rows it shows; it keeps the newest record in view while Follow is on.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NjTui {

    /// <summary>
    /// A trace of the debugged program: one row per record, oldest at the top; number, time stamp, then the
    /// instruction (address, label, text), the data access (R or W, address, value, the instruction that made it) or
    /// the event. In the mixed trace the accesses and events stand indented below their instruction. Records since the
    /// stop before are marked with •. Keys: arrows, PgUp/PgDn, Home, End (follow the newest), Ctrl+G a record number,
    /// Ctrl+F find, F3/Shift+F3 again, Enter shows the source, the code or the memory of the record.
    /// </summary>
    public sealed class TraceWindow : Window {
        readonly DebugKit _kit;
        /// <summary>the records shown</summary>
        public readonly DebugTraceKinds Kinds;
        /// <summary>the newest record stays in view (End turns it on, moving up turns it off)</summary>
        public bool Follow = true;
        /// <summary>bytes of an instruction shown when the window is wide (0: none)</summary>
        public int MaxBytes = 4;
        long _top;                      // the place (among the records of Kinds) of the first row
        long _sel;                      // the place of the selected record
        long _count;                    // TraceCount(Kinds) at the last fetch (-1: no trace)
        string _find = "";
        readonly List<DebugTraceRecord> _rows = new List<DebugTraceRecord>();

        /// <summary>A trace window of a kit for some kinds of records (Instructions, Data or All) under a title.</summary>
        public TraceWindow(DebugKit kit, DebugTraceKinds kinds, string title) {
            _kit = kit;
            Kinds = kinds;
            App = kit.App;
            Title = title;
            ColorRole = "tool";
            UseTheme(App.Theme);
            HelpContext = "window:trace";
        }

        /// <summary>The selected record (null: none).</summary>
        public DebugTraceRecord Selected {
            get {
                long k = _sel - _top;
                return k >= 0 && k < _rows.Count ? _rows[(int)k] : null;
            }
        }

        /// <summary>Rows in the window.</summary>
        int Height {
            get { return Math.Max(1, Inner.H); }
        }

        /// <summary>Asks the session for the count and the rows in view.</summary>
        void Fetch() {
            _rows.Clear();
            DebugSession s = _kit.Session;
            _count = s != null ? s.TraceCount(Kinds) : -1;
            if (s == null || _count <= 0) {
                _top = 0;
                _sel = 0;
                return;
            }
            int h = Height;
            if (Follow) {
                _sel = _count - 1;
            }
            _sel = Math.Max(0, Math.Min(_sel, _count - 1));
            if (_sel < _top) {
                _top = _sel;
            } else if (_sel >= _top + h) {
                _top = _sel - h + 1;
            }
            _top = Math.Max(0, Math.Min(_top, Math.Max(0, _count - h)));
            List<DebugTraceRecord> l = s.Trace(Kinds, _top, h);
            for (int i = 0; l != null && i < l.Count && i < h; i++) {
                _rows.Add(l[i]);
            }
        }

        /// <summary>Moves the selection to a place (Follow ends unless it is the newest record).</summary>
        void SelectPlace(long place) {
            if (_count <= 0) {
                return;
            }
            _sel = Math.Max(0, Math.Min(place, _count - 1));
            Follow = _sel == _count - 1;
            Fetch();
        }

        /// <summary>Selects the first record whose Number is at least n (records are in Number order).</summary>
        public void GoToNumber(long n) {
            DebugSession s = _kit.Session;
            Fetch();
            if (s == null || _count <= 0) {
                return;
            }
            long lo = 0, hi = _count - 1;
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
            SelectPlace(lo);
        }

        /// <summary>Asks for a record number and goes there.</summary>
        public void AskGoTo() {
            DebugTraceRecord r = Selected;
            string x = App.InputBox("Go to record", "~R~ecord number", r != null ? r.Number.ToString(CultureInfo.InvariantCulture) : "");
            long n;
            if (x == null) {
                return;
            }
            if (!long.TryParse(x.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                App.Message = "Not a record number: " + x;
                return;
            }
            GoToNumber(n);
        }

        /// <summary>Asks for a text (an address, an instruction, a value) and finds it after the selection.</summary>
        public void AskFind() {
            string x = App.InputBox("Find in trace", "~T~ext (address, instruction, event)", _find);
            if (x == null || x.Trim().Length == 0) {
                return;
            }
            _find = x.Trim();
            FindNext(false);
        }

        /// <summary>Finds the last searched text again, after the selection (back: before it), around the end.</summary>
        public void FindNext(bool back) {
            DebugSession s = _kit.Session;
            Fetch();
            if (s == null || _count <= 0) {
                return;
            }
            if (_find.Length == 0) {
                AskFind();
                return;
            }
            const int Chunk = 1024;
            long p = back ? _sel - 1 : _sel + 1;
            long left = _count;                 // records still to look at: all of them once, around the end
            while (left > 0) {
                if (p < 0 || p >= _count) {
                    p = back ? _count - 1 : 0;
                }
                long first = back ? Math.Max(0, p - Chunk + 1) : p;
                int n = (int)Math.Min(Math.Min(Chunk, left), back ? p - first + 1 : _count - p);
                if (back) {
                    first = p - n + 1;
                }
                List<DebugTraceRecord> l = s.Trace(Kinds, first, n);
                if (l == null || l.Count == 0) {
                    break;
                }
                for (int i = 0; i < l.Count; i++) {
                    int k = back ? l.Count - 1 - i : i;
                    if (Body(s, l[k], false).IndexOf(_find, StringComparison.OrdinalIgnoreCase) >= 0) {
                        SelectPlace(first + k);
                        return;
                    }
                }
                left -= l.Count;
                p = back ? first - 1 : first + l.Count;
            }
            App.Message = "Not found: " + _find;
        }

        /// <summary>Keeps the newest record in view again.</summary>
        public void FollowEnd() {
            Follow = true;
            Fetch();
        }

        /// <summary>Enter: the source line of an instruction (else its code), the memory of a data access.</summary>
        public void ShowRecord() {
            DebugTraceRecord r = Selected;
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
            DebugTraceRecord r = Selected;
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
            DebugTraceRecord r = Selected;
            if (r != null) {
                _kit.ShowMemory(r.Address);
            }
        }

        /// <summary>The text of a record after its number and time stamp; wide: with the instruction bytes.</summary>
        string Body(DebugSession s, DebugTraceRecord r, bool wide) {
            bool mixed = (Kinds & DebugTraceKinds.Instructions) != 0;
            bool ascii = App.Screen != null && App.Screen.Ascii;
            if (r.Kind == DebugTraceKind.Instruction) {
                string b = "";
                for (int k = 0; wide && r.Bytes != null && k < r.Bytes.Length && k < MaxBytes; k++) {
                    b += r.Bytes[k].ToString("X2") + " ";
                }
                if (wide && MaxBytes > 0) {
                    b = b.PadRight(MaxBytes * 3) + " ";
                }
                return s.Hex(r.Address) + "  " + b + (r.Label != null ? r.Label + ": " : "") + r.Text;
            }
            if (r.Kind == DebugTraceKind.Event) {
                return (mixed ? "  " : "") + (ascii ? "-- " : "— ") + r.Text;
            }
            bool write = r.Kind == DebugTraceKind.Write;
            string v = r.Value.ToString("X" + Math.Max(2, Math.Min(16, r.Size * 2)));
            string t = (write ? "W " : "R ") + s.Hex(r.Address) + (write ? (ascii ? " <- " : " ← ") : (ascii ? " -> " : " → ")) + v;
            if (mixed) {
                return "  " + (ascii ? "\\ " : "↳ ") + t + (r.Label != null ? "  " + r.Label : "");
            }
            return t + (r.HasPc ? "   at " + s.Hex(r.Pc) : "") + (r.Label != null ? "  " + r.Label : "");
        }

        /// <summary>Draws the rows: mark, number, time stamp, the record.</summary>
        public override void DrawContent(Screen s) {
            Fetch();
            Rect r = Inner;
            Theme t = App.Theme;
            DebugSession ses = _kit.Session;
            s.Fill(r, ' ', t.Tool);
            if (_rows.Count == 0) {
                List<string> why;
                if (ses != null && _count < 0) {
                    why = new List<string>();
                    why.Add("(the debugger records no trace)");
                } else if (ses != null && _count == 0) {
                    why = new List<string>();
                    why.Add(ses.TraceRecording() ? "(no records yet)" : "(not recording: right click > Record trace)");
                } else {
                    why = _kit.EmptyText(ses, false, "trace");
                }
                for (int i = 0; i < why.Count && i < r.H; i++) {
                    s.Text(r.X + 1, r.Y + i, why[i], t.Tool);
                }
                return;
            }
            int numW = Math.Max(1, _rows[_rows.Count - 1].Number.ToString(CultureInfo.InvariantCulture).Length);
            int cycW = 0;
            if (ses.TraceHasCycles) {
                cycW = _rows[_rows.Count - 1].Cycle.ToString(CultureInfo.InvariantCulture).Length;
            }
            bool wide = r.W >= 60;
            for (int y = 0; y < _rows.Count && y < r.H; y++) {
                DebugTraceRecord rec = _rows[y];
                bool fresh = rec.Number >= ses.TraceFrom;
                byte a = ListNav.RowAttr(t, _top + y == _sel, Active, rec.Kind == DebugTraceKind.Event ? t.ToolHot : t.Tool);
                s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', a);
                string line = (fresh ? (s.Ascii ? "*" : "•") : " ") + rec.Number.ToString(CultureInfo.InvariantCulture).PadLeft(numW) + "  ";
                if (cycW > 0) {
                    line += rec.Cycle.ToString(CultureInfo.InvariantCulture).PadLeft(cycW) + "  ";
                }
                line += Body(ses, rec, wide);
                s.Text(r.X, r.Y + y, line.Length > r.W ? line.Substring(0, r.W) : line, a);
                for (int j = 0; fresh && j < r.W; j++) {
                    s.SetStyle(r.X + j, r.Y + y, Screen.StyleBold);
                }
            }
        }

        /// <summary>Arrows, PgUp/PgDn, Home, End, Ctrl+G, Ctrl+F, F3, Shift+F3, Enter.</summary>
        public override bool OnKey(KeyEvent e) {
            Fetch();
            int h = Height;
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt) {
                if (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07') {
                    AskGoTo();
                    return true;
                }
                if (e.Ch == 'f' || e.Ch == 'F' || e.Ch == '\x06') {
                    AskFind();
                    return true;
                }
                return false;
            }
            if (e.Code == KeyCode.F3 && !e.Ctrl && !e.Alt) {
                FindNext(e.Shift);
                return true;
            }
            if (e.Ctrl || e.Alt) {
                return false;
            }
            switch (e.Code) {
                case KeyCode.Up: SelectPlace(_sel - 1); return true;
                case KeyCode.Down: SelectPlace(_sel + 1); return true;
                case KeyCode.PgUp: SelectPlace(_sel - (h - 1)); return true;
                case KeyCode.PgDn: SelectPlace(_sel + (h - 1)); return true;
                case KeyCode.Home: SelectPlace(0); return true;
                case KeyCode.End: FollowEnd(); return true;
                case KeyCode.Enter: ShowRecord(); return true;
            }
            return false;
        }

        /// <summary>A click selects a record, the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) {
                Fetch();
                long top = _top + (e.Mouse == MouseKind.WheelUp ? -3 : 3);
                top = Math.Max(0, Math.Min(top, Math.Max(0, _count - Height)));
                long off = _sel - _top;
                _top = top;
                SelectPlace(Math.Min(_count - 1, top + off));
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Inner.Contains(e.X, e.Y) && !Dragging) {
                Fetch();
                SelectPlace(Math.Min(_top + e.Y - Inner.Y, _count - 1));
                return true;
            }
            return base.OnMouse(e);
        }

        /// <summary>Right click: show the record, go to a record, find, follow, record or clear the trace.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (!Inner.Contains(x, y)) {
                return null;
            }
            Fetch();
            if (_count > 0) {
                SelectPlace(Math.Min(_top + y - Inner.Y, _count - 1));
            }
            DebugSession s = _kit.Session;
            return new Menu("")
                .Add("~S~how", "Enter", "debug.trace.show", "The source line of an instruction, the memory of a data access")
                .Add("Show ~c~ode", "", "debug.trace.code", "The instruction in the disassembly")
                .Add("Show in ~m~emory", "", "debug.trace.memory", "The address of the record in the memory window")
                .Separator()
                .Add("~G~o to record...", "Ctrl+G", "debug.trace.goto", "Select a record by its number")
                .Add("~F~ind...", "Ctrl+F", "debug.trace.find", "Find an address, an instruction or an event")
                .Add("Find ~n~ext", "F3", "debug.trace.next", "Find the text again")
                .Add("Follow n~e~west", "End", "debug.trace.follow", "Keep the newest record in view").Check(delegate() { return Follow; })
                .Separator()
                .Add("~R~ecord trace", "", "debug.trace.record", "Record the trace while the program runs").Check(delegate() { return s != null && s.TraceRecording(); })
                .Add("C~l~ear trace", "", "debug.trace.clear", "Forget the recorded trace");
        }

        /// <summary>The place of the selected record and its time stamp.</summary>
        public override string StatusInfo() {
            DebugTraceRecord r = Selected;
            if (r == null || _kit.Session == null) {
                return "";
            }
            string c = _kit.Session.TraceHasCycles ? "  cycle " + r.Cycle.ToString(CultureInfo.InvariantCulture) : "";
            return "#" + r.Number.ToString(CultureInfo.InvariantCulture) + " (" + (_sel + 1).ToString(CultureInfo.InvariantCulture) + " of " + _count.ToString(CultureInfo.InvariantCulture) + ")" + c;
        }
    }
}
