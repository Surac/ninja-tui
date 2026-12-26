// The disassembly of a debug session as a control: margin with breakpoints and the execution row, address, bytes and
// instruction, with the recorded trace woven in on request. DisassemblyWindow (DebugViews.cs) is a window around it.
using System;
using System.Globalization;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The disassembly of a debug session, for a dialog or a window.</summary>
    public sealed class DisassemblyBox : Control, ISplittable {
        readonly DebugKit _kit;
        int _kv = -1, _sv = -1, _stops = -1;
        ulong _top;                     // the address of the first instruction shown
        bool _hasTop;
        int _sel;                       // the selected row
        readonly List<DebugInstruction> _rows = new List<DebugInstruction>();   // one per row (a label row repeats its instruction)
        readonly List<bool> _labelRow = new List<bool>();
        /// <summary>Bytes shown per instruction before "…"</summary>
        public int MaxBytes { get; set; } = 6;
        /// <summary>The recorded trace is woven in: before each instruction how often it ran and its last trace record</summary>
        public bool ShowTrace { get; set; }

        /// <summary>The disassembly of a kit at a position with a size in cells.</summary>
        public DisassemblyBox(DebugKit kit, int x, int y, int w, int h) {
            _kit = kit;
            App = kit.App;
            Left = x;
            Top = y;
            Width = w;
            Height = h;
        }

        /// <inheritdoc/>
        public Control NewView() {
            DisassemblyBox second = new DisassemblyBox(_kit, 0, 0, 1, 1);
            second.Host = Host;
            second.MaxBytes = MaxBytes;
            second.ShowTrace = ShowTrace;
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            DisassemblyBox f = (DisassemblyBox)first;
            MaxBytes = f.MaxBytes;
            ShowTrace = f.ShowTrace;
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <summary>The control's rectangle: where it was laid, else its size.</summary>
        Rect Rectangle {
            get { return Bounds.W > 0 ? Bounds : new Rect(Bounds.X, Bounds.Y, Width, Height); }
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
            int h = Math.Max(1, Rectangle.H);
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
        public override void Draw(Screen s) {
            Update();
            Rect r = Rectangle;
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
                byte a = ListNav.RowAttr(t, y == _sel, Focused, exec ? t.EditExec : t.Tool);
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
        public bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'g' || e.Ch == 'G' || e.Ch == '\x07')) {
                _kit.AskDisassemblyAddress();
                return true;
            }
            return false;
        }

        /// <summary>Up/Down/PgUp/PgDn move, Home goes to the program counter, Ctrl+G to an address, Enter to the source.</summary>
        public override bool OnKey(KeyEvent e) {
            Update();
            int h = Math.Max(1, Rectangle.H);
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
            if (e.Mouse == MouseKind.Press && e.Button == 0 && Rectangle.Contains(e.X, e.Y)) {
                _sel = Math.Min(e.Y - Rectangle.Y, _rows.Count - 1);
                return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            if (!Rectangle.Contains(x, y)) {
                return null;
            }
            _sel = Math.Min(y - Rectangle.Y, _rows.Count - 1);
            return new Menu("")
                .Add("Toggle ~B~reakpoint", "F9", "debug.toggle", "Set or remove a breakpoint on this address")
                .Add("~R~un to Here", "F4", "debug.cursor", "Run until the program reaches this address")
                .Separator()
                .Add("~G~o to Address...", "Ctrl+G", "debug.disasm.goto", "Show the code at an address")
                .Add("Go to ~P~rogram Counter", "Home", "debug.disasm.pc", "Show the code where the program stands")
                .Add("Show ~S~ource", "Enter", "debug.disasm.source", "The source line of this instruction")
                .Separator()
                .Add("~T~race in Disassembly", "", "debug.trace.weave", "How often each instruction ran and its last trace record").Check(delegate() { return ShowTrace; });
        }

        /// <summary>The address and source line of the selected instruction.</summary>
        public string StatusText() {
            DebugInstruction i = Selected;
            if (i == null || _kit.Session == null) {
                return "";
            }
            return "0x" + _kit.Session.Hex(i.Address) + (i.File != null ? "  " + System.IO.Path.GetFileName(i.File) + ":" + i.Line : "");
        }
    }
}
