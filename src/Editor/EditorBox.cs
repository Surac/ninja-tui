// The text editor as a control: lines, cursor, blocks, undo/redo, search and replace, WordStar keys (Ctrl+K, Ctrl+Q) as in
// the Turbo Pascal IDE, syntax colors and line markers (breakpoints, execution point, errors). EditorWindow (Editor.cs) is
// a window around it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>What a program marks on a text; all views of the text share it.</summary>
    sealed class TextMarks {
        public bool ReadOnly;
        public int ExecLine = -1;
        public int ErrorLine = -1;
        public string ErrorText = "";
        public Func<int, bool> IsBreakLine;
        public Action<int> BreakClick;
    }

    /// <summary>What the mouse does while its button is down in the editor.</summary>
    enum EditorDrag {
        /// <summary>Nothing</summary>
        None,
        /// <summary>It selects text</summary>
        Select,
        /// <summary>It scrolls by the overview</summary>
        Overview
    }

    /// <summary>The text editor as a control: for a dialog, or in an EditorWindow.</summary>
    public sealed partial class EditorBox : Control, ISplittable {
        TextMarks _marks = new TextMarks();
        /// <summary>Called when the box took a file name (load, save under a new name): a host can show it.</summary>
        public event Action Named;
        /// <summary>The text lines (shared by all views of the text).</summary>
        public List<string> Lines { get; set; } = new List<string>();
        /// <summary>Null: unnamed</summary>
        public string FileName { get; set; }
        bool[] _modified = new bool[1]; // shared by all views of the text
        long[] _revision = new long[1]; // counts the changes, shared like _modified
        /// <summary>Shared by all views of the text</summary>
        public FileFormat Format { get; set; } = new FileFormat();
        List<EditorBox> _views;      // the views of this text (split editor); null: only this one
        /// <inheritdoc/>
        public override bool TakesEnter {
            get { return !ReadOnly; }
        }

        /// <summary>The text cannot be changed.</summary>
        public bool ReadOnly {
            get { return _marks.ReadOnly; }
            set { _marks.ReadOnly = value; }
        }
        /// <summary>Shown in an empty editor (the application's first steps); null: nothing</summary>
        public static string[] EmptyHint;
        /// <summary>The language module: colours, breakpoint margin, folding (through its LanguageService)</summary>
        public SourceKind Kind { get; set; } = SourceKinds.Plain;

        /// <summary>The kind of text; setting it picks the first module of that kind.</summary>
        public Lang Language {
            get { return Kind.Lang; }
            set { Kind = SourceKinds.ForLang(value); }
        }
        /// <summary>Cursor line (0-based).</summary>
        public int CurL { get; set; }
        /// <summary>Cursor column (0-based, in characters).</summary>
        public int CurC { get; set; }
        /// <summary>First visible line.</summary>
        public int TopL { get; set; }
        /// <summary>With word wrap: first visible row of line TopL</summary>
        public int TopSub { get; set; }
        /// <summary>First visible column (horizontal scroll).</summary>
        public int LeftCol { get; set; }
        /// <summary>Selection anchor (-1: no selection)</summary>
        public int AnchorL { get; set; } = -1;
        /// <summary>Selection anchor column.</summary>
        public int AnchorC { get; set; }
        /// <summary>Overwrite mode instead of insert mode.</summary>
        public bool Overwrite { get; set; }
        /// <summary>The editor settings (shared by all editor windows of the program).</summary>
        public EditorOptions Options { get; set; }
        /// <summary>Line (0-based) has a breakpoint</summary>
        public Func<int, bool> IsBreakLine {
            get { return _marks.IsBreakLine; }
            set { _marks.IsBreakLine = value; }
        }
        /// <summary>Click into the breakpoint margin of a line (0-based); null: no margin</summary>
        public Action<int> BreakClick {
            get { return _marks.BreakClick; }
            set { _marks.BreakClick = value; }
        }
        /// <summary>Enter in a read-only text: the line (0-based), e.g. a dump jumping to the source</summary>
        public event Action<int> LineEnter;
        /// <summary>Execution point</summary>
        public int ExecLine {
            get { return _marks.ExecLine; }
            set { _marks.ExecLine = value; }
        }
        /// <summary>Last compiler error</summary>
        public int ErrorLine {
            get { return _marks.ErrorLine; }
            set { _marks.ErrorLine = value; }
        }
        /// <summary>Its message, shown after the end of the line</summary>
        public string ErrorText {
            get { return _marks.ErrorText; }
            set { _marks.ErrorText = value; }
        }
        List<UndoStep> _undo = new List<UndoStep>();   // shared by all views of the text
        List<UndoStep> _redo = new List<UndoStep>();
        int _group;
        string _lastKind = "";
        int _prefix;                    // 'K' or 'Q' after Ctrl+K / Ctrl+Q
        readonly int[] _markL = new int[10];
        readonly int[] _markC = new int[10];
        int _lastL;
        int _lastC;
        int _wantCol = -1;              // column kept by up/down moves
        EditorDrag _drag;
        /// <summary>Empty editor.</summary>
        public EditorBox(UiApp app, EditorOptions options) {
            App = app;
            Options = options;
            Lines.Add("");
            for (int i = 0; i < 10; i++) {
                _markL[i] = -1;
            }
        }

        /// <summary>Rows above the text: the ruler.</summary>
        public int RulerRows {
            get { return Options != null && Options.Ruler && Bounds.H > 4 ? 1 : 0; }
        }

        /// <summary>The control below the ruler: gutter and text.</summary>
        Rect Inner {
            get {
                int t = RulerRows;
                return new Rect(Bounds.X, Bounds.Y + t, Bounds.W, Math.Max(0, Bounds.H - t));
            }
        }

        /// <summary>The views of this text that share its lines, this one included.</summary>
        public List<EditorBox> Sharing {
            get { return _views != null ? _views : new List<EditorBox> { this }; }
        }

        /// <summary>True when the text has changes that are not saved (all views of a text share it).</summary>
        public bool Modified {
            get { return _modified[0]; }
            set {
                _modified[0] = value;
                if (value) {
                    _revision[0]++;
                } else if (App != null && Host is IBackedUp backed) {
                    App.DropBackup(backed);
                }
            }
        }

        /// <summary>Grows with every change of the text (all views of a text share it).</summary>
        public long Revision {
            get { return _revision[0]; }
        }

        /// <summary>Colors and folds the text (in all its views) as another language; the folds of the old one open.</summary>
        public void SetLanguage(SourceKind k) {
            List<EditorBox> views = Sharing;
            for (int i = 0; i < views.Count; i++) {
                views[i].Kind = k;
                views[i].UnfoldAll();
            }
        }

        /// <summary>
        /// Makes another editor a second view of this text (split editor): the same lines, undo and save state, its
        /// own cursor and scroll position.
        /// </summary>
        public void ShareWith(EditorBox other) {
            if (_views == null) {
                _views = new List<EditorBox>();
                _views.Add(this);
            }
            other.Lines = Lines;
            other._undo = _undo;
            other._redo = _redo;
            other._modified = _modified;
            other._revision = _revision;
            other._marks = _marks;
            other.Format = Format;
            other._views = _views;
            _views.Add(other);
            other.FileName = FileName;
            other.Kind = Kind;
            other.CurL = CurL;
            other.CurC = CurC;
            other.TopL = TopL;
        }

        /// <summary>The program's spelling checker (null: none): misspelled words are marked, a right click offers its
        /// suggestions. Set it where the text is prose.</summary>
        public ISpellChecker Spelling { get; set; }

        /// <inheritdoc/>
        public Control NewView() {
            EditorBox second = new EditorBox(App, Options);
            second.Host = Host;
            second.Spelling = Spelling;
            ShareWith(second);
            second.MoveTo(CurL, CurC, false);
            second.LineEnter += delegate(int line) {
                if (LineEnter != null) {
                    LineEnter(line);
                }
            };
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
            Spelling = ((EditorBox)first).Spelling;
            CurL = Math.Max(0, Math.Min(CurL, Lines.Count - 1));
            CurC = Math.Max(0, Math.Min(CurC, Lines[CurL].Length));
            if (AnchorL >= Lines.Count) {
                AnchorL = -1;
            }
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <summary>Gives the other views the file name after a save under a new name.</summary>
        void ShareName() {
            if (_views == null) {
                if (Named != null) {
                    Named();
                }
                return;
            }
            for (int i = 0; i < _views.Count; i++) {
                _views[i].FileName = FileName;
                _views[i].Kind = Kind;
                if (_views[i].Named != null) {
                    _views[i].Named();
                }
            }
        }

        /// <summary>Vertical scroll bar: lines of the file.</summary>
        public void VScroll(out int total, out int top, out int visible) {
            if (OverviewWidth > 0) {
                total = 0;              // the overview takes the scroll bar's place
                top = 0;
                visible = 0;
                return;
            }
            total = Lines.Count;
            top = TopL;
            visible = TextArea.H;
        }

        /// <summary>Scrolls by the vertical bar (the cursor stays where it is).</summary>
        public void SetVTop(int top) {
            TopL = Math.Max(0, Math.Min(Lines.Count - 1, top));
            TopSub = 0;
        }

        /// <summary>Horizontal scroll bar: the longest line (with word wrap everything is in view).</summary>
        public void HScroll(out int total, out int left, out int visible) {
            visible = TextArea.W;
            if (Options.WordWrap) {
                total = visible;
                left = 0;
                return;
            }
            total = Math.Max(LongestLine(false) + 1, LeftCol + visible);
            left = LeftCol;
        }

        int _longest;                   // the longest line of a large text, as of _longestAt
        long _longestAt = -1;

        /// <summary>
        /// The length of the longest line. In a text of more than 20000 lines the scan costs a few milliseconds, so the
        /// scroll bar (exact false) takes a result up to a second old, never shorter than the cursor line.
        /// </summary>
        int LongestLine(bool exact) {
            if (!exact && Lines.Count > 20000 && _longestAt >= 0 && Environment.TickCount64 - _longestAt < 1000) {
                return Math.Max(_longest, CurL < Lines.Count ? Lines[CurL].Length : 0);
            }
            int longest = 0;
            for (int i = 0; i < Lines.Count; i++) {
                if (Lines[i].Length > longest) {
                    longest = Lines[i].Length;
                }
            }
            _longest = longest;
            _longestAt = Environment.TickCount64;
            return longest;
        }

        /// <summary>Scrolls by the horizontal bar.</summary>
        public void SetHLeft(int left) {
            if (Options.WordWrap) {
                return;
            }
            int total = Math.Max(LongestLine(true) + 1, LeftCol + TextArea.W);
            LeftCol = Math.Max(0, Math.Min(Math.Max(0, total - TextArea.W), left));
        }

        /// <summary>Loads a file (a missing file gives an empty buffer with that name).</summary>
        public void Load(string path) {
            FileName = Path.GetFullPath(path);
            if (Named != null) {
                Named();
            }
            Kind = SourceKinds.Of(path);
            Lines.Clear();
            Format.Encoding = "utf-8";
            Format.LineEnd = "\n";
            Format.FinalNewline = -1;
            Format.TrimTrailing = false;
            FileSystem files = FileSystem.Of(FileName);
            Format.DiskTime = files.LastWriteTime(FileName);
            if (files.Exists(FileName)) {
                string enc;
                string text = TextEncoding.Decode(files.ReadAll(FileName), out enc);
                Format.Encoding = enc;
                Format.LineEnd = TextEncoding.DetectLineEnd(text);
                SetText(text);
            } else {
                Lines.Add("");
            }
            ApplyEditorConfig(path, files.Exists(FileName));
            Modified = false;
            _undo.Clear();
            _redo.Clear();
        }

        /// <summary>Reads the file again with a chosen encoding (the bytes on the disk are not changed); false without a file.</summary>
        public bool ReloadAs(string enc) {
            if (FileName == null || !FileSystem.Of(FileName).Exists(FileName)) {
                return false;
            }
            string text = TextEncoding.DecodeAs(FileSystem.Of(FileName).ReadAll(FileName), enc);
            int l = CurL;
            int c = CurC;
            SetText(text);
            Format.Encoding = enc;
            Format.LineEnd = TextEncoding.DetectLineEnd(text);
            Format.DiskTime = FileSystem.Of(FileName).LastWriteTime(FileName);
            Modified = false;
            _undo.Clear();
            _redo.Clear();
            CurL = Math.Min(l, Lines.Count - 1);
            CurC = Math.Min(c, Lines[CurL].Length);
            return true;
        }

        /// <summary>True when the file was changed on disk since it was loaded or saved.</summary>
        public bool ChangedOnDisk {
            get {
                return FileName != null && FileSystem.Of(FileName).Exists(FileName) && FileSystem.Of(FileName).LastWriteTime(FileName) != Format.DiskTime;
            }
        }

        /// <summary>Reads the file again, the cursor stays where it was as far as the new text allows.</summary>
        public void Reload() {
            int l = CurL;
            int c = CurC;
            int top = TopL;
            Load(FileName);
            CurL = Math.Min(l, Lines.Count - 1);
            CurC = Math.Min(c, Lines[CurL].Length);
            TopL = Math.Min(top, Lines.Count - 1);
            AnchorL = -1;
        }

        /// <summary>
        /// Applies the .editorconfig files above the file: tab and indent settings for this window, storage settings for
        /// the text (an existing file keeps the encoding and line ends it has unless the config names them).
        /// </summary>
        void ApplyEditorConfig(string path, bool exists) {
            Dictionary<string, string> p = EditorConfig.For(path);
            if (p.Count == 0 || Options == null) {
                return;
            }
            string v;
            EditorOptions o = Options.Clone();
            int n;
            if (p.TryGetValue("indent_style", out v)) {
                o.UseTabs = v == "tab";
            }
            if (p.TryGetValue("tab_width", out v) && int.TryParse(v, out n) && n > 0 && n <= 16) {
                o.TabSize = n;
            }
            if (p.TryGetValue("indent_size", out v)) {
                if (int.TryParse(v, out n) && n > 0 && n <= 16) {
                    o.IndentSize = n;
                    if (!p.ContainsKey("tab_width") && o.UseTabs) {
                        o.TabSize = n;
                    }
                } else if (v == "tab") {
                    o.IndentSize = o.TabSize;
                }
            }
            Options = o;
            if (p.TryGetValue("end_of_line", out v)) {
                Format.LineEnd = v == "crlf" ? "\r\n" : v == "cr" ? "\r" : "\n";
            }
            if (p.TryGetValue("charset", out v)) {
                string c = v == "utf-8-bom" ? "utf-8-bom" : v == "utf-16le" ? "utf-16le" : v == "utf-16be" ? "utf-16be" : v == "latin1" ? "latin1" : v == "utf-8" ? "utf-8" : null;
                if (c != null && !(exists && Format.Encoding != "utf-8" && c == "utf-8")) {
                    Format.Encoding = c;
                }
            }
            if (p.TryGetValue("insert_final_newline", out v)) {
                Format.FinalNewline = v == "true" ? 1 : v == "false" ? 0 : -1;
            }
            Format.TrimTrailing = p.TryGetValue("trim_trailing_whitespace", out v) && v == "true";
        }

        /// <summary>The bytes Save writes: trailing blanks and the final line end as configured, line ends and encoding of the file.</summary>
        public byte[] FileBytes() {
            string text;
            if (Format.TrimTrailing) {
                List<string> l = new List<string>(Lines.Count);
                for (int i = 0; i < Lines.Count; i++) {
                    l.Add(Lines[i].TrimEnd(' ', '\t'));
                }
                text = string.Join("\n", l);
            } else {
                text = GetText();
            }
            if (Format.FinalNewline == 1 && text.Length > 0 && !text.EndsWith("\n")) {
                text += "\n";
            } else if (Format.FinalNewline == 0) {
                text = text.TrimEnd('\n');
            }
            if (Format.LineEnd != "\n") {
                text = text.Replace("\n", Format.LineEnd);
            }
            return TextEncoding.Encode(text, Format.Encoding);
        }

        /// <summary>Replaces the whole text (no undo: the old undo steps, which fit only the old text, are dropped).</summary>
        public void SetText(string text) {
            _folds.Clear();
            _hidden = new bool[0];
            Bookmarks.Clear();
            _undo.Clear();
            _redo.Clear();
            _lastKind = "";
            AnchorL = -1;
            Lines.Clear();
            string[] ls = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            Lines.AddRange(ls);
            if (Lines.Count == 0) {
                Lines.Add("");
            }
            CurL = Math.Min(CurL, Lines.Count - 1);
            CurC = Math.Min(CurC, Lines[CurL].Length);
        }

        /// <summary>The whole text with LF line ends.</summary>
        public string GetText() {
            return string.Join("\n", Lines);
        }

        /// <summary>Writes the file; false with a message on failure.</summary>
        public bool Save() {
            if (FileName == null) {
                return false;
            }
            char bad;
            if (App != null && !TextEncoding.CanEncode(GetText(), Format.Encoding, out bad)) {
                string what = char.IsSurrogate(bad) || bad < ' ' ? "U+" + ((int)bad).ToString("X4") : "'" + bad + "' (U+" + ((int)bad).ToString("X4") + ")";
                if (App.MessageBox("Encoding", TextEncoding.DisplayName(Format.Encoding) + " cannot hold every character of the text\n(first: " + what + "); those become '?'.\nSave anyway?", "~S~ave", "Cancel") != 0) {
                    return false;
                }
            }
            try {
                FileSystem.Of(FileName).WriteAll(FileName, FileBytes());
            } catch (IOException ex) {
                App.MessageBox("Error", "Cannot write " + FileName + ":\n" + ex.Message, "O~K~");
                return false;
            } catch (UnauthorizedAccessException ex) {
                App.MessageBox("Error", "Cannot write " + FileName + ":\n" + ex.Message, "O~K~");
                return false;
            } catch (ArgumentException ex) {
                App.MessageBox("Error", "Cannot write " + FileName + ":\n" + ex.Message, "O~K~");
                return false;
            } catch (NotSupportedException ex) {
                App.MessageBox("Error", "Cannot write " + FileName + ":\n" + ex.Message, "O~K~");
                return false;
            }
            Format.DiskTime = FileSystem.Of(FileName).LastWriteTime(FileName);
            Modified = false;
            ShareName();
            if (App != null) {
                App.OnFileSaved(FileName);
            }
            return true;
        }

        // ---- positions ----

        /// <summary>Screen column of a character index in a line (tabs expanded).</summary>
        public int ColOf(string s, int idx) {
            int col = 0;
            for (int i = 0; i < idx && i < s.Length; i++) {
                col = s[i] == '\t' ? (col / Options.TabSize + 1) * Options.TabSize : col + 1;
            }
            return col + Math.Max(0, idx - s.Length);
        }

        /// <summary>Character index at a screen column.</summary>
        public int IdxOf(string s, int col) {
            int c = 0;
            for (int i = 0; i < s.Length; i++) {
                int next = s[i] == '\t' ? (c / Options.TabSize + 1) * Options.TabSize : c + 1;
                if (next > col) {
                    return i;
                }
                c = next;
            }
            return s.Length;
        }

        /// <summary>True when a selection exists.</summary>
        public bool HasSelection {
            get { return AnchorL >= 0 && (AnchorL != CurL || AnchorC != CurC); }
        }

        /// <summary>Start and end of the selection, ordered.</summary>
        public void SelRange(out int l1, out int c1, out int l2, out int c2) {
            if (AnchorL < CurL || (AnchorL == CurL && AnchorC <= CurC)) {
                l1 = AnchorL;
                c1 = AnchorC;
                l2 = CurL;
                c2 = CurC;
            } else {
                l1 = CurL;
                c1 = CurC;
                l2 = AnchorL;
                c2 = AnchorC;
            }
        }

        /// <summary>
        /// Text position under a screen cell (line, column); margin: the cell is in the breakpoint margin. False when
        /// the cell is outside the text area.
        /// </summary>
        public bool PosAt(int x, int y, out int line, out int col, out bool margin) {
            Rect r = Inner;
            line = CurL;
            col = CurC;
            margin = false;
            if (!r.Contains(x, y)) {
                return false;
            }
            int from, to;
            bool onText = RowAt(y - r.Y, out line, out from, out to);
            int left = Options.WordWrap ? ColOf(Lines[line], from) : LeftCol;
            col = IdxOf(Lines[line], Math.Max(0, x - TextArea.X) + left);
            if (Options.WordWrap) {
                col = Math.Max(from, Math.Min(col, to));
            }
            col = Math.Min(col, Lines[line].Length);
            margin = HasBreakMargin && x < r.X + 2 && onText && from == 0;
            return true;
        }

        /// <summary>True when a text position lies inside the selection.</summary>
        public bool InSelection(int line, int col) {
            if (!HasSelection) {
                return false;
            }
            int l1, c1, l2, c2;
            SelRange(out l1, out c1, out l2, out c2);
            bool afterStart = line > l1 || (line == l1 && col >= c1);
            bool beforeEnd = line < l2 || (line == l2 && col <= c2);
            return afterStart && beforeEnd;
        }

        /// <summary>Selected text ("" without selection).</summary>
        public string SelectedText() {
            if (!HasSelection) {
                return "";
            }
            int l1, c1, l2, c2;
            SelRange(out l1, out c1, out l2, out c2);
            return TextRange(l1, c1, l2, c2);
        }

        /// <summary>Moves a position into the text: the cursor may stand behind the end of a line, text positions may not.</summary>
        void ClampPos(ref int l, ref int c) {
            l = Math.Max(0, Math.Min(l, Lines.Count - 1));
            c = Math.Max(0, Math.Min(c, Lines[l].Length));
        }

        /// <summary>Text between two positions.</summary>
        string TextRange(int l1, int c1, int l2, int c2) {
            ClampPos(ref l1, ref c1);
            ClampPos(ref l2, ref c2);
            if (l1 > l2 || (l1 == l2 && c1 > c2)) {
                return "";
            }
            if (l1 == l2) {
                return Lines[l1].Substring(c1, c2 - c1);
            }
            StringBuilder sb = new StringBuilder();
            sb.Append(Lines[l1].Substring(c1)).Append('\n');
            for (int l = l1 + 1; l < l2; l++) {
                sb.Append(Lines[l]).Append('\n');
            }
            sb.Append(Lines[l2].Substring(0, c2));
            return sb.ToString();
        }

        /// <summary>Word under the cursor (for Ctrl+F1 and Find).</summary>
        public string WordAtCursor() {
            string s = Lines[CurL];
            int a = Math.Min(CurC, s.Length);
            int b = a;
            while (a > 0 && WordChar(s[a - 1])) {
                a--;
            }
            while (b < s.Length && WordChar(s[b])) {
                b++;
            }
            return s.Substring(a, b - a);
        }

        /// <summary>Characters of words.</summary>
        static bool WordChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '%' || c == '$' || c == '?' || c == '@' || c == '-' || c == '>' || c == '!';
        }

        // ---- changes (all go through Insert and Delete for undo) ----

        /// <summary>Inserts text (may contain LF) at a position; returns the end position.</summary>
        void RawInsert(int l, int c, string text, out int el, out int ec) {
            _wantCol = -1;              // after a change, Up and Down start from the caret again
            string[] parts = text.Split('\n');
            string line = Lines[l];
            if (c > line.Length) {
                line = line + new string(' ', c - line.Length);
            }
            string head = line.Substring(0, c);
            string tail = line.Substring(c);
            if (parts.Length == 1) {
                Lines[l] = head + text + tail;
                el = l;
                ec = c + text.Length;
                return;
            }
            Lines[l] = head + parts[0];
            List<string> add = new List<string>();
            for (int i = 1; i < parts.Length; i++) {
                add.Add(parts[i]);
            }
            el = l + parts.Length - 1;
            ec = parts[parts.Length - 1].Length;
            add[add.Count - 1] = add[add.Count - 1] + tail;
            Lines.InsertRange(l + 1, add);
            MarksChanged(l, add.Count);
        }

        /// <summary>Removes the text between two positions and returns it.</summary>
        string RawDelete(int l1, int c1, int l2, int c2) {
            _wantCol = -1;              // after a change, Up and Down start from the caret again
            string removed = TextRange(l1, c1, l2, c2);
            string head = Lines[l1].Substring(0, c1);
            string tail = Lines[l2].Substring(c2);
            Lines[l1] = head + tail;
            if (l2 > l1) {
                Lines.RemoveRange(l1 + 1, l2 - l1);
                MarksChanged(l1, -(l2 - l1));
            }
            return removed;
        }

        /// <summary>Starts a new undo group unless the change continues the last one of the same kind.</summary>
        void UndoGroup(string kind) {
            if (!HasSelection) {
                AnchorL = -1;           // the anchor of a click or a selection closed up: a change must not open it again
            }
            if (!Options.GroupUndo || kind != _lastKind || kind == "") {
                _group++;
            }
            _lastKind = kind;
        }

        /// <summary>Inserts text with undo; the cursor moves behind it.</summary>
        public void Insert(string text, string kind) {
            if (ReadOnly || text.Length == 0) {
                return;
            }
            UndoGroup(kind);
            int l = CurL;
            int c = CurC;
            if (c > Lines[l].Length) {
                // virtual space behind the line end
                string pad = new string(' ', c - Lines[l].Length);
                AddUndo(true, l, Lines[l].Length, pad);
            }
            UndoStep u = AddUndo(true, l, c, text);
            int el, ec;
            RawInsert(l, c, text, out el, out ec);
            CurL = el;
            CurC = ec;
            Modified = true;
            _redo.Clear();
        }

        /// <summary>Raised after a character or Enter was typed (not for pasted or inserted text); Paragraph is the line.
        /// A handler may correct the text with Replace.</summary>
        public event Action<RichTyped> Typed;

        /// <summary>Reports the character typed at a column of a line.</summary>
        void ReportTyped(char c, int line, int column) {
            if (Typed != null && line >= 0 && line < Lines.Count && column >= 0 && column <= Lines[line].Length) {
                Typed(RichMemo.TypedAt(Lines[line], line, column, c));
            }
        }

        /// <summary>Replaces characters of one line in an undo step of its own; the cursor stays at its place in the text.
        /// False when the range is not inside the line or the new text holds a line break.</summary>
        public bool Replace(int line, int column, int length, string text) {
            if (ReadOnly || line < 0 || line >= Lines.Count || column < 0 || length < 0 || text == null
                    || column + length > Lines[line].Length || text.IndexOf('\n') >= 0) {
                return false;
            }
            int l = CurL, c = CurC;
            if (length > 0) {
                Delete(line, column, line, column + length, "correct");
            }
            if (text.Length > 0) {
                CurL = line;
                CurC = column;
                Insert(text, length > 0 ? "correct" : "type");
            }
            CurL = l;
            CurC = l == line && c > column ? (c >= column + length ? c + text.Length - length : column + text.Length) : c;
            return true;
        }

        /// <summary>Deletes a range with undo; the cursor goes to its start.</summary>
        public void Delete(int l1, int c1, int l2, int c2, string kind) {
            ClampPos(ref l1, ref c1);
            ClampPos(ref l2, ref c2);
            if (ReadOnly || l1 > l2 || (l1 == l2 && c1 >= c2)) {
                return;
            }
            UndoGroup(kind);
            UndoStep u = AddUndo(false, l1, c1, TextRange(l1, c1, l2, c2));
            RawDelete(l1, c1, l2, c2);
            CurL = l1;
            CurC = c1;
            Modified = true;
            _redo.Clear();
        }

        /// <summary>Records one change.</summary>
        UndoStep AddUndo(bool insert, int l, int c, string text) {
            UndoStep u = new UndoStep();
            u.Insert = insert;
            u.L = l;
            u.C = c;
            u.Text = text;
            u.Group = _group;
            u.CurL = CurL;
            u.CurC = CurC;
            _undo.Add(u);
            return u;
        }

        /// <summary>End position of a text inserted at (l, c).</summary>
        static void EndOf(int l, int c, string text, out int el, out int ec) {
            int nl = text.LastIndexOf('\n');
            if (nl < 0) {
                el = l;
                ec = c + text.Length;
                return;
            }
            int n = 0;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\n') {
                    n++;
                }
            }
            el = l + n;
            ec = text.Length - nl - 1;
        }

        /// <summary>Reverses the last group of changes.</summary>
        public void Undo() {
            if (_undo.Count == 0) {
                return;
            }
            int g = _undo[_undo.Count - 1].Group;
            while (_undo.Count > 0 && _undo[_undo.Count - 1].Group == g) {
                UndoStep u = _undo[_undo.Count - 1];
                _undo.RemoveAt(_undo.Count - 1);
                if (u.Insert) {
                    int el, ec;
                    EndOf(u.L, u.C, u.Text, out el, out ec);
                    RawDelete(u.L, u.C, el, ec);
                } else {
                    int el, ec;
                    RawInsert(u.L, u.C, u.Text, out el, out ec);
                }
                CurL = u.CurL;
                CurC = u.CurC;
                _redo.Add(u);
            }
            AnchorL = -1;
            _lastKind = "";
            Modified = true;
        }

        /// <summary>Repeats the last undone group.</summary>
        public void Redo() {
            if (_redo.Count == 0) {
                return;
            }
            int g = _redo[_redo.Count - 1].Group;
            while (_redo.Count > 0 && _redo[_redo.Count - 1].Group == g) {
                UndoStep u = _redo[_redo.Count - 1];
                _redo.RemoveAt(_redo.Count - 1);
                int el, ec;
                if (u.Insert) {
                    RawInsert(u.L, u.C, u.Text, out el, out ec);
                    CurL = el;
                    CurC = ec;
                } else {
                    EndOf(u.L, u.C, u.Text, out el, out ec);
                    RawDelete(u.L, u.C, el, ec);
                    CurL = u.L;
                    CurC = u.C;
                }
                _undo.Add(u);
            }
            AnchorL = -1;
            _lastKind = "";
            Modified = true;
        }

        /// <summary>Deletes the selection (if any); true when something was deleted.</summary>
        public bool DeleteSelection() {
            if (!HasSelection) {
                return false;
            }
            int l1, c1, l2, c2;
            SelRange(out l1, out c1, out l2, out c2);
            Delete(l1, c1, l2, c2, "");
            AnchorL = -1;
            return true;
        }

        // ---- clipboard ----

        /// <summary>Copies the selection.</summary>
        public void Copy() {
            if (!HasSelection) {
                return;
            }
            TextClipboard.Set(SelectedText());
        }

        /// <summary>Copies and deletes the selection.</summary>
        public void Cut() {
            if (!HasSelection || ReadOnly) {
                return;
            }
            Copy();
            DeleteSelection();
        }

        /// <summary>Inserts the clipboard (replacing the selection).</summary>
        public void Paste(string text) {
            if (ReadOnly) {
                return;
            }
            if (!Options.PersistentBlocks) {
                DeleteSelection();
                AnchorL = -1;                   // no selection afterwards: the next key would replace the pasted text
                Insert(text, "");
                return;
            }
            AnchorL = CurL;                     // persistent blocks: the pasted text becomes the block
            AnchorC = CurC;
            Insert(text, "");
        }

        // ---- cursor ----

        /// <summary>Selects the whole text (Ctrl+A).</summary>
        public void SelectAll() {
            AnchorL = 0;
            AnchorC = 0;
            CurL = Lines.Count - 1;
            CurC = Lines[CurL].Length;
            _lastKind = "";
        }

        /// <summary>Moves the cursor; with select the selection grows, otherwise it ends.</summary>
        public void MoveTo(int l, int c, bool select) {
            if (select) {
                if (AnchorL < 0 || !HasSelection) {
                    AnchorL = CurL;
                    AnchorC = CurC;
                }
            } else if (!Options.PersistentBlocks) {
                AnchorL = -1;
            }
            l = Math.Max(0, Math.Min(Lines.Count - 1, l));
            c = Math.Max(0, c);
            if (c > Lines[l].Length) {
                c = Lines[l].Length;
            }
            if (CharPairs.Inside(Lines[l], c)) {
                c--;                            // not between the two halves of a character outside the BMP
            }
            CurL = l;
            CurC = c;
            _wantCol = -1;                      // Up and Down start from where the caret was put
            _lastKind = "";
        }

        /// <summary>True when the editor shows a breakpoint margin (source languages with a click handler).</summary>
        public bool HasBreakMargin {
            get { return BreakClick != null && Kind.Code && Inner.W > 12; }
        }

        /// <summary>Columns of the gutter: breakpoint margin and line numbers (0 when both are off).</summary>
        public int GutterWidth {
            get {
                int w = HasBreakMargin ? 2 : 0;
                if (!Options.LineNumbers) {
                    return w;
                }
                int digits = 1;
                for (int n = Lines.Count; n >= 10; n /= 10) {
                    digits++;                   // asked on every draw: no string for it
                }
                digits = Math.Max(3, digits);
                return Inner.W > w + digits + 8 ? w + digits + 1 : w;
            }
        }

        // ---- word wrap ----

        /// <summary>
        /// Character indices where the screen rows of a line start: several with word wrap (breaking after blanks
        /// where possible), else only 0.
        /// </summary>
        public List<int> RowStarts(string s, int width) {
            List<int> starts = new List<int>();
            starts.Add(0);
            if (Options.WrapGuide > 1 && Options.WrapAtGuide && Options.WrapGuide < width) {
                width = Options.WrapGuide;      // word wrap at the guide column
            }
            if (!Options.WordWrap || width < 2) {
                return starts;
            }
            int rowCol = 0;
            int lastBreak = -1;
            int lastBreakCol = 0;               // the column at lastBreak
            int col = 0;
            int lead = 0;                       // the blanks of the indent are no break points: a row of only indent helps nobody
            while (lead < s.Length && (s[lead] == ' ' || s[lead] == '\t')) {
                lead++;
            }
            for (int i = 0; i < s.Length; i++) {
                int next = s[i] == '\t' ? (col / Options.TabSize + 1) * Options.TabSize : col + 1;
                if (next - rowCol > width) {
                    int last = starts[starts.Count - 1];
                    int start = lastBreak > last ? lastBreak : i;
                    if (start > last) {
                        starts.Add(start);
                        rowCol = start == lastBreak ? lastBreakCol : col;       // (a scan from the line start for each row is slow on a long line)
                    }
                    lastBreak = -1;
                }
                if ((s[i] == ' ' || s[i] == '\t') && i >= lead) {
                    lastBreak = i + 1;
                    lastBreakCol = next;
                }
                col = next;
            }
            return starts;
        }

        /// <summary>Row (index into RowStarts) that shows character index c.</summary>
        static int RowOf(List<int> starts, int c) {
            int k = 0;
            while (k + 1 < starts.Count && starts[k + 1] <= c) {
                k++;
            }
            return k;
        }

        /// <summary>Screen rows from the top of the window to row k of line l; stops counting above limit.</summary>
        int RowsFromTop(int l, int k, int width, int limit) {
            int n = -TopSub;
            for (int i = TopL; i < l && i < Lines.Count; i++) {
                n += RowStarts(Lines[i], width).Count;
                if (n > limit) {
                    return n;
                }
            }
            return n + k;
        }

        /// <summary>The part of the interior that shows text (right of the gutter).</summary>
        public Rect TextArea {
            get {
                Rect r = Inner;
                int g = GutterWidth;
                return new Rect(r.X + g, r.Y, r.W - g - OverviewWidth, r.H);
            }
        }

        /// <inheritdoc/>
        public void Laid() {
            CurL = Math.Max(0, Math.Min(CurL, Lines.Count - 1));     // another view may have removed lines
            CurC = Math.Min(CurC, Lines[CurL].Length);
            if (AnchorL >= Lines.Count) {
                AnchorL = -1;
            }
            ScrollToCursor();                   // keys may have come before the first layout
        }

        /// <summary>Keeps the cursor inside the window (not before the window has its size: Resized does it then).</summary>
        public void ScrollToCursor() {
            Rect r = TextArea;
            if (r.W < 1 || r.H < 1) {
                return;
            }
            CurL = Math.Max(0, Math.Min(CurL, Lines.Count - 1));     // another view may have removed lines
            CurC = Math.Max(0, Math.Min(CurC, Lines[CurL].Length));
            if (Options.WordWrap) {
                LeftCol = 0;
                if (TopL >= Lines.Count) {
                    TopL = Math.Max(0, Lines.Count - 1);
                }
                List<int> st = RowStarts(Lines[CurL], r.W);
                int row = RowOf(st, CurC);
                int topRows = RowStarts(Lines[TopL], r.W).Count;
                if (TopSub >= topRows) {
                    TopSub = topRows - 1;
                }
                if (CurL < TopL || (CurL == TopL && row < TopSub)) {
                    TopL = CurL;
                    TopSub = row;
                    return;
                }
                if (RowsFromTop(CurL, row, r.W, r.H) >= r.H) {
                    // the cursor row becomes the last row of the window
                    int need = r.H - 1;
                    int l = CurL;
                    int k = row;
                    while (need > 0) {
                        if (k > 0) {
                            k--;
                        } else if (l > 0) {
                            l--;
                            k = RowStarts(Lines[l], r.W).Count - 1;
                        } else {
                            break;
                        }
                        need--;
                    }
                    TopL = l;
                    TopSub = k;
                }
                return;
            }
            TopSub = 0;
            if (CurL < TopL) {
                TopL = CurL;
            }
            if (HasFolds) {
                if (VisCount(TopL, CurL, r.H) >= r.H) {
                    TopL = VisMove(CurL, -(r.H - 1));
                }
            } else if (CurL >= TopL + r.H) {
                TopL = CurL - r.H + 1;
            }
            int col = ColOf(Lines[CurL], CurC);
            if (col < LeftCol) {
                LeftCol = col;
            }
            if (col >= LeftCol + r.W) {
                LeftCol = col - r.W + 1;
            }
            if (TopL < 0) {
                TopL = 0;
            }
        }

        /// <summary>Shows a line near the middle of the window (jumps from messages and the debugger).</summary>
        public void GotoLine(int l, int c) {
            l = Math.Max(0, Math.Min(Lines.Count - 1, l));
            _lastL = CurL;
            _lastC = CurC;
            AnchorL = -1;
            CurL = l;
            CurC = Math.Min(Math.Max(0, c), Lines[l].Length);
            CenterCursor();
            _centerAtDraw = true;       // a window not laid out yet (just opened) centers again at its first paint
        }

        bool _centerAtDraw;

        /// <summary>Shows the cursor line near the middle when it is out of view, and the cursor column.</summary>
        void CenterCursor() {
            Rect r = Inner;
            if (CurL < TopL || CurL >= TopL + r.H) {
                TopL = Math.Max(0, CurL - r.H / 2);
                TopSub = 0;
            }
            ScrollToCursor();
        }

        /// <summary>Moves one word left or right.</summary>
        void WordMove(int dir, bool select) {
            int l = CurL;
            int c = CurC;
            if (dir < 0) {
                if (c == 0) {
                    if (l > 0) {
                        MoveTo(l - 1, Lines[l - 1].Length, select);
                    }
                    return;
                }
                string s = Lines[l];
                c = Math.Min(c, s.Length);
                while (c > 0 && !char.IsLetterOrDigit(s[c - 1]) && s[c - 1] != '_') {
                    c--;
                }
                while (c > 0 && (char.IsLetterOrDigit(s[c - 1]) || s[c - 1] == '_')) {
                    c--;
                }
                MoveTo(l, c, select);
            } else {
                string s = Lines[l];
                if (c >= s.Length) {
                    if (l + 1 < Lines.Count) {
                        MoveTo(l + 1, 0, select);
                    }
                    return;
                }
                while (c < s.Length && (char.IsLetterOrDigit(s[c]) || s[c] == '_')) {
                    c++;
                }
                while (c < s.Length && !char.IsLetterOrDigit(s[c]) && s[c] != '_') {
                    c++;
                }
                MoveTo(l, c, select);
            }
        }

        /// <summary>Moves vertically keeping the wanted screen column.</summary>
        void VertMove(int dl, bool select) {
            if (Options.WordWrap) {
                WrapMove(dl, select);
                return;
            }
            if (_wantCol < 0) {
                _wantCol = ColOf(Lines[CurL], CurC);
            }
            int l = HasFolds ? VisMove(CurL, dl) : Math.Max(0, Math.Min(Lines.Count - 1, CurL + dl));
            int keep = _wantCol;
            MoveTo(l, IdxOf(Lines[l], keep), select);
            _wantCol = keep;
        }

        /// <summary>Moves by screen rows with word wrap, keeping the wanted column inside the row.</summary>
        void WrapMove(int dl, bool select) {
            int w = TextArea.W;
            List<int> st = RowStarts(Lines[CurL], w);
            int k = RowOf(st, CurC);
            if (_wantCol < 0) {
                _wantCol = ColOf(Lines[CurL], CurC) - ColOf(Lines[CurL], st[k]);
            }
            int keep = _wantCol;
            int l = CurL;
            int steps = Math.Abs(dl);
            for (int i = 0; i < steps; i++) {
                if (dl > 0) {
                    if (k + 1 < st.Count) {
                        k++;
                    } else if (l + 1 < Lines.Count) {
                        l++;
                        st = RowStarts(Lines[l], w);
                        k = 0;
                    } else {
                        break;
                    }
                } else {
                    if (k > 0) {
                        k--;
                    } else if (l > 0) {
                        l--;
                        st = RowStarts(Lines[l], w);
                        k = st.Count - 1;
                    } else {
                        break;
                    }
                }
            }
            string s = Lines[l];
            int c = IdxOf(s, ColOf(s, st[k]) + keep);
            int end = k + 1 < st.Count ? st[k + 1] - 1 : s.Length;
            c = Math.Max(st[k], Math.Min(c, end));
            MoveTo(l, c, select);
            _wantCol = keep;
        }

        // ---- column selection (Alt+Shift+arrows): a rectangle of screen columns over several lines; typing, Backspace and Delete
        // work on every line of it, a rectangle of width 0 is a cursor on each line ----

        /// <summary>A column selection is active.</summary>
        public bool ColSel { get; set; }
        int _colAnchorL;                    // its corner opposite the cursor: line and screen column
        int _colAnchorCol;
        int _colCur;                        // the cursor's screen column (may lie beyond a short line's end)

        /// <summary>Starts or extends the column selection by an arrow key (dl lines, dc columns).</summary>
        void ColMove(int dl, int dc) {
            if (!ColSel) {
                ColSel = true;
                AnchorL = -1;
                _colAnchorL = CurL;
                _colAnchorCol = ColOf(Lines[CurL], CurC);
                _colCur = _colAnchorCol;
            }
            int l = Math.Max(0, Math.Min(Lines.Count - 1, CurL + dl));
            _colCur = Math.Max(0, _colCur + dc);
            CurL = l;
            CurC = IdxOf(Lines[l], _colCur);
        }

        /// <summary>The lines and screen columns of the rectangle.</summary>
        void ColRect(out int l1, out int l2, out int c1, out int c2) {
            l1 = Math.Min(_colAnchorL, CurL);
            l2 = Math.Min(Lines.Count - 1, Math.Max(_colAnchorL, CurL));      // another view may have removed lines
            l1 = Math.Min(l1, l2);
            c1 = Math.Min(_colAnchorCol, _colCur);
            c2 = Math.Max(_colAnchorCol, _colCur);
        }

        /// <summary>The text of the rectangle, one line per line of it.</summary>
        string ColText() {
            int l1, l2, c1, c2;
            ColRect(out l1, out l2, out c1, out c2);
            StringBuilder b = new StringBuilder();
            for (int l = l1; l <= l2; l++) {
                string s = Lines[l];
                int i1 = IdxOf(s, c1);
                int i2 = IdxOf(s, c2);
                b.Append(s.Substring(i1, Math.Max(0, i2 - i1)));
                if (l < l2) {
                    b.Append('\n');
                }
            }
            return b.ToString();
        }

        /// <summary>Removes the rectangle's text from every line (a width of 0 removes cnt characters before or at the column).</summary>
        void ColDelete(int before, int after) {
            int l1, l2, c1, c2;
            ColRect(out l1, out l2, out c1, out c2);
            int caretLine = CurL;               // a deletion moves the caret; it is a corner of the rectangle
            for (int l = l2; l >= l1; l--) {
                string s = Lines[l];
                if (c1 == c2 && ColOf(s, s.Length) < c1) {
                    continue;                   // the line ends before the column: nothing there to delete
                }
                int i1 = IdxOf(s, c1);
                int i2 = IdxOf(s, c2);
                if (c1 == c2) {
                    i1 = Math.Max(0, i1 - before);
                    i2 = Math.Min(s.Length, i2 + after);
                }
                if (i2 > i1) {
                    Delete(l, i1, l, i2, "colsel");
                }
            }
            int col = c1 == c2 ? Math.Max(0, c1 - before) : c1;
            CurL = caretLine;
            _colAnchorCol = col;
            _colCur = col;
            CurC = IdxOf(Lines[CurL], col);
        }

        /// <summary>Types text into every line of the rectangle: the rectangle's text is replaced, short lines are filled with blanks.</summary>
        void ColType(string text) {
            int l1, l2, c1, c2;
            ColRect(out l1, out l2, out c1, out c2);
            if (c2 > c1) {
                ColDelete(0, 0);
            }
            for (int l = l1; l <= l2; l++) {
                string s = Lines[l];
                int w = ColOf(s, s.Length);
                if (w < c1) {
                    Insert2(l, s.Length, new string(' ', c1 - w) + text);
                } else {
                    Insert2(l, IdxOf(s, c1), text);
                }
            }
            int col = c1 + text.Length;
            _colAnchorCol = col;
            _colCur = col;
            CurC = IdxOf(Lines[CurL], col);
        }

        /// <summary>Inserts text at a position of a line as one change.</summary>
        void Insert2(int l, int c, string text) {
            int sl = CurL;
            int sc = CurC;
            CurL = l;
            CurC = c;
            Insert(text, "colsel");
            CurL = sl;
            CurC = sc;
        }

        /// <summary>Keys while a column selection exists; true when the key was used.</summary>
        bool ColKey(KeyEvent e) {
            if (e.Code == KeyCode.Up || e.Code == KeyCode.Down || e.Code == KeyCode.Left || e.Code == KeyCode.Right) {
                if (e.Alt && e.Shift) {
                    ColMove(e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : 0, e.Code == KeyCode.Left ? -1 : e.Code == KeyCode.Right ? 1 : 0);
                    return true;
                }
                ColSel = false;
                return false;
            }
            if (ReadOnly) {
                ColSel = false;
                return false;
            }
            if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) {
                ColType(e.Ch.ToString());
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (char.ToUpperInvariant(e.Ch) == 'C' || char.ToUpperInvariant(e.Ch) == 'X')) {
                TextClipboard.Set(ColText());
                if (char.ToUpperInvariant(e.Ch) == 'X') {
                    ColDelete(0, 0);
                }
                return true;
            }
            if (e.Code == KeyCode.Backspace && !e.Ctrl && !e.Alt) {
                ColDelete(1, 0);
                return true;
            }
            if (e.Code == KeyCode.Del && !e.Ctrl && !e.Alt && !e.Shift) {
                ColDelete(0, 1);
                return true;
            }
            if (e.Code == KeyCode.Esc) {
                ColSel = false;
                return true;
            }
            ColSel = false;
            return false;
        }

        // ---- folding: a block of deeper indented lines below a line is hidden; the line shows a marker ----

        readonly Dictionary<int, int> _folds = new Dictionary<int, int>();   // header line to its last hidden line
        bool[] _hidden = new bool[0];       // per line: hidden by a fold (built when needed)
        int _foldLines = -1;                // the number of lines the folds were made for

        /// <summary>Marked lines (Alt+K), they move with the text</summary>
        public readonly HashSet<int> Bookmarks = new HashSet<int>();

        /// <summary>
        /// Lines after line at moved by delta (lines inserted after it, or the lines at+1..at-delta removed): folds and
        /// bookmarks follow; a fold whose header was edited or whose lines went is dropped.
        /// </summary>
        void MarksChanged(int at, int delta) {
            SemanticLayer.Find(Lines)?.Moved(at, delta, Lines);
            if (_folds.Count > 0) {
                List<KeyValuePair<int, int>> old = new List<KeyValuePair<int, int>>(_folds);
                _folds.Clear();
                for (int i = 0; i < old.Count; i++) {
                    int h = old[i].Key;
                    int e = old[i].Value;
                    if (h == at || (delta < 0 && h > at && h <= at - delta)) {
                        continue;
                    }
                    int nh = h > at ? h + delta : h;
                    int ne = e > at ? (delta < 0 ? Math.Max(at, e + delta) : e + delta) : e;
                    if (ne > nh) {
                        _folds[nh] = ne;
                    }
                }
                _hidden = new bool[0];
            }
            if (Bookmarks.Count > 0) {
                List<int> old = new List<int>(Bookmarks);
                Bookmarks.Clear();
                for (int i = 0; i < old.Count; i++) {
                    int b = old[i];
                    if (delta < 0 && b > at && b <= at - delta) {
                        continue;
                    }
                    Bookmarks.Add(b > at ? b + delta : b);
                }
            }
            for (int i = 0; _views != null && i < _views.Count; i++) {
                EditorBox v = _views[i];
                if (v == this) {
                    continue;
                }
                // the caret, the selection and the view of another view stay on their text
                if (v.CurL > at) {
                    v.CurL = Math.Max(at, v.CurL + delta);
                }
                if (v.AnchorL > at) {
                    v.AnchorL = Math.Max(at, v.AnchorL + delta);
                }
                if (v.TopL > at) {
                    v.TopL = Math.Max(at, v.TopL + delta);
                }
            }
            _foldLines = Lines.Count;
        }

        /// <summary>Alt+K: sets or removes the bookmark of the cursor line.</summary>
        public void ToggleBookmark() {
            if (!Bookmarks.Remove(CurL)) {
                Bookmarks.Add(CurL);
            }
        }

        /// <summary>Alt+. and Alt+,: the cursor goes to the next (or previous) bookmark, round the end.</summary>
        public void GotoBookmark(int dir) {
            if (Bookmarks.Count == 0) {
                App.Message = "No bookmarks (Alt+K sets one)";
                return;
            }
            List<int> l = new List<int>(Bookmarks);
            l.Sort();
            int target = -1;
            if (dir > 0) {
                for (int i = 0; i < l.Count && target < 0; i++) {
                    if (l[i] > CurL) {
                        target = l[i];
                    }
                }
                if (target < 0) {
                    target = l[0];
                }
            } else {
                for (int i = l.Count - 1; i >= 0 && target < 0; i--) {
                    if (l[i] < CurL) {
                        target = l[i];
                    }
                }
                if (target < 0) {
                    target = l[l.Count - 1];
                }
            }
            if (Hidden(target)) {
                UnfoldAll();
            }
            GotoLine(target, 0);
        }

        /// <summary>True while any fold exists.</summary>
        public bool HasFolds {
            get {
                return _folds.Count > 0;
            }
        }

        /// <summary>Forgets the folds when lines were added or removed (their numbers no longer fit).</summary>
        void CheckFolds() {
            if (_foldLines != Lines.Count) {
                _folds.Clear();
                _hidden = new bool[0];
                _foldLines = Lines.Count;
            }
        }

        /// <summary>The hidden-line table, built from the folds.</summary>
        void BuildHidden() {
            CheckFolds();
            if (_hidden.Length != Lines.Count) {
                _hidden = new bool[Lines.Count];
                foreach (KeyValuePair<int, int> f in _folds) {
                    for (int i = f.Key + 1; i <= f.Value && i < Lines.Count; i++) {
                        _hidden[i] = true;
                    }
                }
            }
        }

        /// <summary>True when a fold hides the line.</summary>
        public bool Hidden(int l) {
            if (_folds.Count == 0 && _foldLines == Lines.Count) {
                return false;
            }
            BuildHidden();
            return l >= 0 && l < _hidden.Length && _hidden[l];
        }

        /// <summary>The next visible line after l in a direction (dir 1 or -1); l itself when there is none.</summary>
        int VisStep(int l, int dir) {
            int n = l + dir;
            while (n >= 0 && n < Lines.Count && Hidden(n)) {
                n += dir;
            }
            return n >= 0 && n < Lines.Count ? n : l;
        }

        /// <summary>The visible line n steps from l (negative: up); stops at the ends.</summary>
        int VisMove(int l, int n) {
            int dir = n < 0 ? -1 : 1;
            for (int i = Math.Abs(n); i > 0; i--) {
                int m = VisStep(l, dir);
                if (m == l) {
                    break;
                }
                l = m;
            }
            return l;
        }

        /// <summary>How many visible lines lie from line a up to (not including) line b; counting stops at limit.</summary>
        int VisCount(int a, int b, int limit) {
            int n = 0;
            for (int i = a; i < b && i < Lines.Count && n < limit; i++) {
                if (!Hidden(i)) {
                    n++;
                }
            }
            return n;
        }

        /// <summary>
        /// The last line of the foldable block that line l opens; -1 when it opens none. The language service decides
        /// (LanguageService.BlockEnd).
        /// </summary>
        public int BlockEnd(int l) {
            if (l < 0 || l >= Lines.Count) {
                return -1;
            }
            return Service.BlockEnd(Lines, l, Options.TabSize);
        }

        /// <summary>The language service of the text's kind (LanguageServices.For).</summary>
        public LanguageService Service {
            get { return LanguageServices.For(Kind ?? SourceKinds.Plain); }
        }

        /// <summary>
        /// Longest time ToggleFold and FoldAll look for blocks: a long text full of brackets that never close would
        /// make the search take the square of its lines.
        /// </summary>
        const int FoldSearchMs = 500;

        /// <summary>The fold at the cursor line or the nearest block around it: folds it, or opens it when it is folded.</summary>
        public void ToggleFold() {
            CheckFolds();
            int l = CurL;
            if (_folds.ContainsKey(l)) {
                _folds.Remove(l);
                _hidden = new bool[0];
                return;
            }
            int end = BlockEnd(l);
            long stop = Environment.TickCount64 + FoldSearchMs;
            while (end < 0 && l > 0 && Environment.TickCount64 < stop) {
                l--;
                end = BlockEnd(l);
                if (end < CurL) {
                    end = -1;
                }
            }
            if (end < 0) {
                App.Message = "No block to fold here";
                return;
            }
            _folds[l] = end;
            _hidden = new bool[0];
            CurL = l;
            CurC = Math.Min(CurC, Lines[l].Length);
        }

        /// <summary>Folds every block that is not inside another one.</summary>
        public void FoldAll() {
            CheckFolds();
            _folds.Clear();
            int l = 0;
            long stop = Environment.TickCount64 + FoldSearchMs;
            while (l < Lines.Count && Environment.TickCount64 < stop) {
                int end = BlockEnd(l);
                if (end > l) {
                    _folds[l] = end;
                    l = end + 1;
                } else {
                    l++;
                }
            }
            _hidden = new bool[0];
            FixCursorFold();
        }

        /// <summary>Opens every fold.</summary>
        public void UnfoldAll() {
            _folds.Clear();
            _hidden = new bool[0];
        }

        /// <summary>A cursor inside a folded block moves to the line that holds the fold.</summary>
        void FixCursorFold() {
            if (_folds.Count == 0) {
                return;
            }
            foreach (KeyValuePair<int, int> f in _folds) {
                if (CurL > f.Key && CurL <= f.Value) {
                    CurL = f.Key;
                    CurC = Math.Min(CurC, Lines[CurL].Length);
                    AnchorL = -1;
                }
            }
            if (Hidden(TopL)) {
                TopL = VisStep(TopL, -1);
            }
        }

        /// <summary>Screen row of the window to line and row: false below the text.</summary>
        bool RowAt(int y, out int line, out int start, out int end) {
            int w = TextArea.W;
            int l = TopL;
            int k = Options.WordWrap ? TopSub : 0;
            line = Math.Max(0, Lines.Count - 1);
            start = 0;
            end = Lines[line].Length;
            while (l < Lines.Count) {
                List<int> st = RowStarts(Lines[l], w);
                for (; k < st.Count; k++) {
                    if (y == 0) {
                        line = l;
                        start = st[k];
                        end = k + 1 < st.Count ? st[k + 1] - 1 : Lines[l].Length;
                        return true;
                    }
                    y--;
                }
                k = 0;
                l++;
                while (l < Lines.Count && Hidden(l)) {
                    l++;
                }
            }
            return false;
        }

        // ---- keys ----

        /// <summary>Editing and movement keys, WordStar prefixes.</summary>
        public override bool OnKey(KeyEvent e) {
            bool r = Key(e);
            if (r) {
                FixCursorFold();
                ScrollToCursor();
            }
            return r;
        }

        /// <summary>The key handler proper.</summary>
        bool Key(KeyEvent e) {
            if (_prefix != 0) {
                int p = _prefix;
                _prefix = 0;
                App.Hint = "";
                if (e.Code != KeyCode.Char) {
                    return true;
                }
                char c = char.ToUpperInvariant(e.Ch);
                return p == 'K' ? CtrlK(c) : CtrlQ(c);
            }
            if (ColSel && ColKey(e)) {
                return true;
            }
            if (!ColSel && e.Alt && e.Shift && (e.Code == KeyCode.Up || e.Code == KeyCode.Down || e.Code == KeyCode.Left || e.Code == KeyCode.Right)) {
                ColMove(e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1 : 0, e.Code == KeyCode.Left ? -1 : e.Code == KeyCode.Right ? 1 : 0);
                return true;
            }
            bool shift = e.Shift;
            bool vert = e.Code == KeyCode.Up || e.Code == KeyCode.Down || e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn
                || e.Is('E', true, false) || e.Is('R', true, false);
            if (!vert) {
                _wantCol = -1;
            }
            int h = Inner.H;
            if (e.Code == KeyCode.Paste) {
                Paste(e.Text);
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt) {
                switch (char.ToUpperInvariant(e.Ch)) {
                    case 'K': _prefix = 'K'; App.Hint = "^K"; return true;
                    case 'Q': _prefix = 'Q'; App.Hint = "^Q"; return true;
                    case 'S': MoveTo(CurL, CharPairs.Step(Lines[CurL], Math.Min(CurC, Lines[CurL].Length), -1), shift); return true;
                    case 'D': MoveTo(CurL, CharPairs.Step(Lines[CurL], CurC, 1), shift); return true;
                    case 'E': VertMove(-1, shift); return true;
                    case 'X': Cut(); return true;                       // cut, copy, paste as in other programs
                    case 'C': Copy(); return true;
                    case 'V': Paste(TextClipboard.Get()); return true;
                    case 'A': SelectAll(); return true;                 // the keys of other programs: select all,
                    case 'F': App.Execute("search.find"); return true;  // find, replace, go to line
                    case 'R': App.Execute("search.replace"); return true;
                    case 'G': App.Execute("search.goto"); return true;
                    case 'H': BackChar(); return true;
                    case 'Y': DeleteLine(); return true;
                    case 'T': DeleteWord(); return true;
                    case 'N': { int l = CurL, c = CurC; Insert("\n", ""); CurL = l; CurC = c; } return true;
                    case 'Z': Undo(); return true;
                    case 'U': Undo(); return true;
                }
            }
            switch (e.Code) {
                case KeyCode.Left:
                    int l1, c1, l2, c2;
                    if (!e.Ctrl && !shift && HasSelection) {
                        SelRange(out l1, out c1, out l2, out c2);
                        MoveTo(l1, c1, false);          // a selection closes up at its start, as in Windows text boxes
                    } else if (e.Ctrl) {
                        WordMove(-1, shift);
                    } else if (CurC > 0) {
                        MoveTo(CurL, CharPairs.Step(Lines[CurL], Math.Min(CurC, Lines[CurL].Length), -1), shift);
                    } else if (CurL > 0) {
                        MoveTo(CurL - 1, Lines[CurL - 1].Length, shift);
                    }
                    return true;
                case KeyCode.Right:
                    if (!e.Ctrl && !shift && HasSelection) {
                        SelRange(out l1, out c1, out l2, out c2);
                        MoveTo(l2, c2, false);          // Right closes it up at its end
                    } else if (e.Ctrl) {
                        WordMove(1, shift);
                    } else if (CurC < Lines[CurL].Length) {
                        MoveTo(CurL, CharPairs.Step(Lines[CurL], CurC, 1), shift);
                    } else if (CurL + 1 < Lines.Count) {
                        MoveTo(CurL + 1, 0, shift);
                    }
                    return true;
                case KeyCode.Up:
                    if (e.Ctrl) {
                        if (TopL > 0) {
                            TopL--;
                        }
                        return true;
                    }
                    VertMove(-1, shift);
                    return true;
                case KeyCode.Down:
                    if (e.Ctrl) {
                        if (TopL + 1 < Lines.Count) {
                            TopL++;
                        }
                        if (CurL < TopL) {
                            VertMove(1, false);
                        }
                        return true;
                    }
                    VertMove(1, shift);
                    return true;
                case KeyCode.PgUp:
                    if (e.Ctrl) {
                        MoveTo(0, 0, shift);
                        return true;
                    }
                    TopL = Math.Max(0, TopL - h);
                    VertMove(-h, shift);
                    return true;
                case KeyCode.PgDn:
                    if (e.Ctrl) {
                        MoveTo(Lines.Count - 1, Lines[Lines.Count - 1].Length, shift);
                        return true;
                    }
                    TopL = Math.Min(Math.Max(0, Lines.Count - h), TopL + h);
                    VertMove(h, shift);
                    return true;
                case KeyCode.Home:
                    if (e.Ctrl) {
                        MoveTo(0, 0, shift);        // start of the document
                        return true;
                    }
                    {
                        // first press: first non-blank character; second: column 0
                        string s = Lines[CurL];
                        int ind = 0;
                        while (ind < s.Length && (s[ind] == ' ' || s[ind] == '\t')) {
                            ind++;
                        }
                        MoveTo(CurL, CurC == ind ? 0 : ind, shift);
                    }
                    return true;
                case KeyCode.End:
                    if (e.Ctrl) {
                        MoveTo(Lines.Count - 1, Lines[Lines.Count - 1].Length, shift);     // end of the document
                        return true;
                    }
                    MoveTo(CurL, Lines[CurL].Length, shift);
                    return true;
                case KeyCode.Ins:
                    if (e.Ctrl) {
                        Copy();
                    } else if (e.Shift) {
                        Paste(TextClipboard.Get());
                    } else {
                        Overwrite = !Overwrite;
                    }
                    return true;
                case KeyCode.Del:
                    if (e.Shift) {
                        Cut();
                    } else if (e.Ctrl) {
                        DeleteSelection();
                    } else {
                        DelChar();
                    }
                    return true;
                case KeyCode.Backspace:
                    if (e.Alt) {
                        if (e.Shift) {
                            Redo();
                        } else {
                            Undo();
                        }
                        return true;
                    }
                    if (e.Ctrl) {
                        WordMove(-1, true);
                        DeleteSelection();
                        return true;
                    }
                    if (!BackPair()) {
                        BackChar();
                    }
                    return true;
                case KeyCode.Enter:
                    if (e.Alt || e.Ctrl) {
                        return false;
                    }
                    NewLine();
                    if (!ReadOnly && CurL > 0) {
                        ReportTyped('\n', CurL - 1, Lines[CurL - 1].Length);
                    }
                    return true;
                case KeyCode.Tab:
                    if (e.Ctrl || e.Alt) {
                        return false;
                    }
                    if (HasSelection && AnchorL != CurL) {
                        Indent(e.Shift ? -1 : 1);
                        return true;
                    }
                    if (e.Shift) {
                        if (!ReadOnly) {
                            Indent(-1);         // Shift+Tab takes the cursor line one step left
                        }
                        return true;
                    }
                    if (SnippetTab() || TabComplete()) {
                        return true;
                    }
                    TabKey();
                    return true;
                case KeyCode.Char:
                    if (e.Ctrl || e.Alt) {
                        return false;
                    }
                    TypeChar(e.Ch);
                    return true;
            }
            return false;
        }

        /// <summary>Ctrl+K block commands.</summary>
        bool CtrlK(char c) {
            switch (c) {
                case 'B': AnchorL = CurL; AnchorC = CurC; return true;
                case 'K': if (AnchorL < 0) { AnchorL = 0; AnchorC = 0; } return true;
                case 'H': AnchorL = -1; return true;
                case 'Y': DeleteSelection(); return true;
                case 'C': if (HasSelection) { string t = SelectedText(); AnchorL = -1; Paste(t); } return true;
                case 'V':
                    if (HasSelection) {
                        string t = SelectedText();
                        int l1, c1, l2, c2;
                        SelRange(out l1, out c1, out l2, out c2);
                        bool after = CurL > l2 || (CurL == l2 && CurC >= c2);
                        int tl = CurL;
                        int tc = CurC;
                        if (CurL >= l1 && CurL <= l2 && !(CurL == l1 && CurC <= c1) && !(CurL == l2 && CurC >= c2)) {
                            return true;
                        }
                        int keepAnchorL = AnchorL;
                        Delete(l1, c1, l2, c2, "");
                        if (after) {
                            // the deleted block shifts the target
                            int lines = l2 - l1;
                            if (tl == l2) {
                                tc = c1 + (tc - c2);
                            }
                            tl -= lines;
                        }
                        CurL = tl;
                        CurC = tc;
                        AnchorL = CurL;
                        AnchorC = CurC;
                        Insert(t, "");
                    }
                    return true;
                case 'L': AnchorL = CurL; AnchorC = 0; MoveTo(CurL, Lines[CurL].Length, true); if (CurL + 1 < Lines.Count) { MoveTo(CurL + 1, 0, true); } return true;
                case 'T': SelectWord(); return true;
                case 'I': Indent(1); return true;
                case 'U': Indent(-1); return true;
                case 'N': CaseBlock(true); return true;
                case 'O': CaseBlock(false); return true;
                case 'S': App.Execute("file.save"); return true;
                case 'R': App.Execute("edit.readblock"); return true;
                case 'W': App.Execute("edit.writeblock"); return true;
            }
            if (c >= '0' && c <= '9') {
                _markL[c - '0'] = CurL;
                _markC[c - '0'] = CurC;
                App.Message = "Marker " + c + " set";
            }
            return true;
        }

        /// <summary>Ctrl+Q quick movement and search commands.</summary>
        bool CtrlQ(char c) {
            int h = Inner.H;
            switch (c) {
                case 'S': MoveTo(CurL, 0, false); return true;
                case 'D': MoveTo(CurL, Lines[CurL].Length, false); return true;
                case 'E': MoveTo(TopL, CurC, false); return true;
                case 'X': MoveTo(Math.Min(Lines.Count - 1, TopL + h - 1), CurC, false); return true;
                case 'R': MoveTo(0, 0, false); return true;
                case 'C': MoveTo(Lines.Count - 1, Lines[Lines.Count - 1].Length, false); return true;
                case 'B': if (AnchorL >= 0) { int l1, c1, l2, c2; SelRange(out l1, out c1, out l2, out c2); GotoKeep(l1, c1); } return true;
                case 'K': if (AnchorL >= 0) { int l1, c1, l2, c2; SelRange(out l1, out c1, out l2, out c2); GotoKeep(l2, c2); } return true;
                case 'Y': if (CurC < Lines[CurL].Length) { Delete(CurL, CurC, CurL, Lines[CurL].Length, ""); } return true;
                case 'F': App.Execute("search.find"); return true;
                case 'A': App.Execute("search.replace"); return true;
                case 'P': GotoLine(_lastL, _lastC); return true;
                case '[': MatchPair(); return true;
                case ']': MatchPair(); return true;
            }
            if (c >= '0' && c <= '9' && _markL[c - '0'] >= 0) {
                GotoLine(Math.Min(_markL[c - '0'], Lines.Count - 1), _markC[c - '0']);
            }
            return true;
        }

        /// <summary>Moves the cursor but keeps the selection.</summary>
        void GotoKeep(int l, int c) {
            CurL = l;
            CurC = c;
        }

        /// <summary>
        /// Edit &gt; Select next occurrence (Alt+;): with no selection the word under the cursor is selected; with one the next
        /// place (wrapping around) where the same text stands is selected, so typing replaces it.
        /// </summary>
        public void SelectNextOccurrence() {
            if (AnchorL < 0 || (AnchorL == CurL && AnchorC == CurC)) {
                SelectWord();
                if (AnchorL == CurL && AnchorC == CurC) {
                    App.Message = "No word under the cursor";
                }
                return;
            }
            int l1, c1, l2, c2;
            SelRange(out l1, out c1, out l2, out c2);
            if (l1 != l2) {
                App.Message = "Select next occurrence needs a selection within one line";
                return;
            }
            string needle = TextRange(l1, c1, l2, c2);     // clamped: another view may have shortened the line
            if (needle.Length == 0) {
                return;
            }
            int n = Lines.Count;
            for (int k = 0; k <= n; k++) {
                int l = (l2 + k) % n;
                int from = k == 0 ? c2 : 0;
                string text = Lines[l];
                int at = from <= text.Length ? text.IndexOf(needle, from, StringComparison.Ordinal) : -1;
                if (k == n) {
                    at = text.IndexOf(needle, 0, Math.Min(c1, text.Length), StringComparison.Ordinal);
                }
                if (at >= 0) {
                    AnchorL = l;
                    AnchorC = at;
                    CurL = l;
                    CurC = at + needle.Length;
                    return;
                }
            }
            App.Message = "No other occurrence";
        }

        string _compPrefix;                 // word completion: what was typed
        List<string> _compList;             // the candidates
        int _compIdx;                       // the candidate in the text now
        int _compL, _compC;                 // where the completion ends

        /// <summary>True for a character of a word (letters, digits, _ and $).</summary>
        public static bool IsWordChar(char c) {
            return char.IsLetterOrDigit(c) || c == '_' || c == '$';
        }

        /// <summary>
        /// Alt+/: completes the word before the cursor with a word that starts the same way in this text or in another open
        /// one (the nearest first); each further press takes the next candidate, then the typed word again.
        /// </summary>
        public void CompleteWord() {
            if (ReadOnly) {
                return;
            }
            string line = Lines[CurL];
            bool again = _compList != null && _compL == CurL && _compC == CurC;
            if (!again) {
                CurC = Math.Min(CurC, line.Length);
                int st = CurC;
                while (st > 0 && IsWordChar(line[st - 1])) {
                    st--;
                }
                if (st == CurC) {
                    return;
                }
                _compPrefix = line.Substring(st, CurC - st);
                _compList = CompletionWords(_compPrefix, st);
                _compIdx = -1;
                _compStart = st;
            }
            if (_compList.Count == 0) {
                App.Message = "No completion for " + _compPrefix;
                return;
            }
            _compIdx = (_compIdx + 1) % (_compList.Count + 1);
            string word = _compIdx < _compList.Count ? _compList[_compIdx] : _compPrefix;
            int endC = again ? _compC : CurC;
            _lastKind = "";
            if (endC > _compStart) {
                Delete(CurL, _compStart, CurL, endC, "complete");
            }
            Insert(word, "complete");
            _compL = CurL;
            _compC = CurC;
        }

        int _compStart;

        /// <summary>
        /// Ctrl+Space: a list of what completes the word before the cursor (snippets, keywords, symbols and words, from the
        /// language service) below the cursor; the chosen one replaces the typed part, a snippet is expanded.
        /// </summary>
        public void CompleteList() {
            if (ReadOnly) {
                return;
            }
            int st;
            string prefix = PrefixAtCursor(out st);
            if (prefix.Length == 0 && !(LanguageServices.Index != null && LanguageServices.Index.IsMemberPlace(this, CurL, st))) {
                App.Message = "Type the start of a word, then Ctrl+Space lists what completes it";
                return;
            }
            List<CompletionItem> items = Service.Complete(this, prefix, CurL, st);
            if (items.Count == 0) {
                App.Message = prefix.Length > 0 ? "No completion for " + prefix : "No members known here";
                return;
            }
            ShowCompletions(items, st);
        }

        /// <summary>The word part left of the cursor and the column it starts at ("" when the cursor is not after a word character).</summary>
        public string PrefixAtCursor(out int start) {
            string line = Lines[CurL];
            int st = Math.Min(CurC, line.Length);
            int end = st;
            while (st > 0 && IsWordChar(line[st - 1])) {
                st--;
            }
            start = st;
            return line.Substring(st, end - st);
        }

        /// <summary>The identifier (letters, digits, _ and $) under or left of the cursor ("" when there is none), for Go to definition and Find references.</summary>
        public string NameAtCursor() {
            string line = Lines[CurL];
            int st = Math.Min(CurC, line.Length);
            int end = st;
            while (st > 0 && IsWordChar(line[st - 1])) {
                st--;
            }
            while (end < line.Length && IsWordChar(line[end])) {
                end++;
            }
            return line.Substring(st, end - st);
        }

        /// <summary>A popup below the cursor with the nearest 15 items (label, what it is); Enter takes one.</summary>
        void ShowCompletions(List<CompletionItem> items, int st) {
            Menu m = new Menu("Complete");
            int l = CurL;
            int c = CurC;
            string prefix = Lines[l].Substring(st, c - st);
            for (int i = 0; i < items.Count && i < 15; i++) {      // more would not fit below the cursor
                CompletionItem item = items[i];
                MenuItem it = new MenuItem(item.Label.Replace("~", "~~"), item.Detail ?? "", null, item.Info ?? "Complete " + prefix + " to " + item.Label);
                it.Run = delegate() {
                    if (CurL != l || CurC != c || ReadOnly) {
                        return;                                 // the text changed meanwhile
                    }
                    TakeCompletion(item, st);
                };
                m.Add(it);
            }
            if (items.Count > 15) {
                App.Message = "15 of " + items.Count + " proposals: type more to narrow them";
            }
            App.OpenPopup(m, Math.Max(0, App.Screen.CursorX - prefix.Length), App.Screen.CursorY, true);
        }

        /// <summary>Replaces the word part from column st to the cursor with an item (a snippet is expanded).</summary>
        public void TakeCompletion(CompletionItem item, int st) {
            if (ReadOnly || st > CurC) {
                return;
            }
            _lastKind = "";
            if (item.Snippet != null) {
                ExpandSnippet(st, item.Snippet);
                return;
            }
            Delete(CurL, st, CurL, CurC, "complete");
            Insert(item.Label, "complete");
        }

        /// <summary>
        /// Tab after a word part (two characters or more, Options.TabComplete): one proposal is taken at once; with more,
        /// the part they all share is added and the list opens. False: nothing completes it (Tab then indents).
        /// </summary>
        bool TabComplete() {
            if (!Options.TabComplete || ReadOnly || HasSelection) {
                return false;
            }
            string line = Lines[CurL];
            if (CurC < line.Length && IsWordChar(line[CurC])) {
                return false;                                   // inside a word
            }
            int st;
            string prefix = PrefixAtCursor(out st);
            if (prefix.Length < 2 || char.IsDigit(prefix[0])) {
                return false;
            }
            List<CompletionItem> items = Service.Complete(this, prefix, CurL, st);
            if (items.Count == 0) {
                return false;
            }
            if (items.Count == 1) {
                TakeCompletion(items[0], st);
                return true;
            }
            string common = items[0].Label;
            for (int i = 1; i < items.Count && common.Length > prefix.Length; i++) {
                int n = 0;
                while (n < common.Length && n < items[i].Label.Length && common[n] == items[i].Label[n]) {
                    n++;
                }
                common = common.Substring(0, n);
            }
            if (common.Length > prefix.Length) {
                _lastKind = "";
                Insert(common.Substring(prefix.Length), "complete");
            }
            ShowCompletions(items, st);
            return true;
        }

        /// <summary>
        /// The words that complete prefix (typed in the cursor line from column st): this text from the cursor line
        /// outwards, then the other open texts.
        /// </summary>
        public List<string> CompletionWords(string prefix, int st) {
            List<string> found = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            seen.Add(prefix);
            // this text: the lines above the cursor line going up, then the ones below going down; other texts after
            List<List<string>> texts = new List<List<string>>();
            texts.Add(Lines);
            for (int i = 0; i < App.Windows.Count; i++) {
                EditorWindow o = App.Windows[i] as EditorWindow;
                if (o != null && o.Current.Lines != Lines && !texts.Contains(o.Current.Lines)) {
                    texts.Add(o.Current.Lines);
                }
            }
            for (int ti = 0; ti < texts.Count; ti++) {
                List<string> src = texts[ti];
                int from = ti == 0 ? CurL : src.Count - 1;
                for (int k = from; k >= 0; k--) {
                    CollectWords(found, src[k], prefix, seen, ti == 0 && k == CurL ? st : -1);
                }
                if (ti == 0) {
                    for (int k = CurL + 1; k < src.Count; k++) {
                        CollectWords(found, src[k], prefix, seen, -1);
                    }
                } else {
                    for (int k = src.Count - 1; k > from; k--) {
                        CollectWords(found, src[k], prefix, seen, -1);
                    }
                }
            }
            return found;
        }

        /// <summary>Adds to into the words of a line that begin with a prefix and are longer than it; a word that ends at skipFrom is the typed one.</summary>
        void CollectWords(List<string> into, string line, string prefix, HashSet<string> seen, int skipFrom) {
            int i = 0;
            while (i < line.Length) {
                if (!IsWordChar(line[i])) {
                    i++;
                    continue;
                }
                int j = i;
                while (j < line.Length && IsWordChar(line[j])) {
                    j++;
                }
                if (i != skipFrom && j - i > prefix.Length && string.CompareOrdinal(line, i, prefix, 0, prefix.Length) == 0) {
                    string w = line.Substring(i, j - i);
                    if (seen.Add(w)) {
                        into.Add(w);
                    }
                }
                i = j;
            }
        }

        /// <summary>The opening and closing characters of the pairs the language adds, for example "()[]{}" (null: none).</summary>
        string PairChars {
            get {
                return Options.AutoPairs ? Service.Pairs : null;
            }
        }

        /// <summary>
        /// Typing a closing character in front of the same one moves over it; typing an opening character adds the closing
        /// one (also around a selection). True when the character was handled.
        /// </summary>
        bool TypePair(char ch) {
            string pairs = PairChars;
            if (pairs == null || Overwrite) {
                return false;
            }
            string line = Lines[CurL];
            char next = CurC < line.Length ? line[CurC] : '\0';
            char prev = CurC > 0 ? line[CurC - 1] : '\0';
            for (int i = 0; i + 1 < pairs.Length; i += 2) {
                char open = pairs[i];
                char close = pairs[i + 1];
                if (ch == close && next == close && !HasSelection) {
                    CurC++;
                    return true;
                }
                if (ch != open) {
                    continue;
                }
                bool quote = open == close;
                if (quote && (char.IsLetterOrDigit(prev) || prev == '_' || prev == ch)) {
                    return false;           // an apostrophe in a word, or the second quote of an empty string
                }
                if (HasSelection) {
                    int l1, c1, l2, c2;
                    SelRange(out l1, out c1, out l2, out c2);
                    string sel = TextRange(l1, c1, l2, c2);
                    DeleteSelection();
                    AnchorL = -1;
                    Insert(open + sel + close, "type");
                    return true;
                }
                if (next == '\0' || char.IsWhiteSpace(next) || next == ')' || next == ']' || next == '}' || next == ',' || next == ';') {
                    Insert(open.ToString() + close, "type");
                    CurC--;
                    return true;
                }
                return false;
            }
            return false;
        }

        /// <summary>Backspace between an empty pair removes both characters. True when it did.</summary>
        bool BackPair() {
            string pairs = PairChars;
            if (pairs == null || HasSelection || ReadOnly || CurC == 0 || CurC >= Lines[CurL].Length) {
                return false;
            }
            string line = Lines[CurL];
            for (int i = 0; i + 1 < pairs.Length; i += 2) {
                if (line[CurC - 1] == pairs[i] && line[CurC] == pairs[i + 1]) {
                    Delete(CurL, CurC - 1, CurL, CurC + 1, "back");
                    return true;
                }
            }
            return false;
        }

        /// <summary>The position of the bracket that matches the one at or before the cursor; false when there is none.</summary>
        bool MatchBracket(out int bl, out int bc, out int ml, out int mc) {
            bl = CurL;
            bc = -1;
            ml = -1;
            mc = -1;
            const string brackets = "()[]{}";
            string line = Lines[CurL];
            if (CurC < line.Length && brackets.IndexOf(line[CurC]) >= 0) {
                bc = CurC;
            } else if (CurC > 0 && CurC <= line.Length && brackets.IndexOf(line[CurC - 1]) >= 0) {
                bc = CurC - 1;
            }
            if (bc < 0) {
                return false;
            }
            int k = brackets.IndexOf(line[bc]);
            char self = brackets[k];
            char other = brackets[k ^ 1];
            int dir = k % 2 == 0 ? 1 : -1;
            int depth = 0;
            int l = bl;
            int c = bc;
            int budget = 100000;
            while (budget-- > 0) {
                string t = Lines[l];
                if (c >= 0 && c < t.Length) {
                    if (t[c] == self) {
                        depth++;
                    } else if (t[c] == other) {
                        depth--;
                        if (depth == 0) {
                            ml = l;
                            mc = c;
                            return true;
                        }
                    }
                }
                c += dir;
                if (c < 0 || c >= t.Length) {
                    l += dir;
                    if (l < 0 || l >= Lines.Count) {
                        return false;
                    }
                    c = dir > 0 ? 0 : Lines[l].Length - 1;
                    if (c < 0) {
                        c = 0;
                        if (dir < 0) {
                            c = -1;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>Types a character (insert or overwrite; replaces a non-persistent selection).</summary>
        void TypeChar(char ch) {
            if (ReadOnly) {
                return;
            }
            if (HasSelection && !Options.PersistentBlocks) {
                DeleteSelection();
            }
            AnchorL = Options.PersistentBlocks ? AnchorL : -1;
            if (TypePair(ch)) {
                return;
            }
            if (Overwrite && CurC < Lines[CurL].Length) {
                UndoGroup("type");
                int n = CharPairs.Step(Lines[CurL], CurC, 1) - CurC;
                AddUndo(false, CurL, CurC, Lines[CurL].Substring(CurC, n));
                RawDelete(CurL, CurC, CurL, CurC + n);
                _lastKind = "type";
            }
            Insert(ch.ToString(), char.IsWhiteSpace(ch) ? "space" : "type");
            ReportTyped(ch, CurL, CurC - ch.ToString().Length);
        }

        /// <summary>Enter: new line with the indentation of the current one.</summary>
        void NewLine() {
            if (ReadOnly) {
                if (LineEnter != null) {
                    LineEnter(CurL);
                }
                return;
            }
            if (!Options.PersistentBlocks) {
                DeleteSelection();
            }
            string ind = "";
            if (Options.AutoIndent) {
                string s = Lines[CurL];
                int i = 0;
                while (i < s.Length && i < CurC && (s[i] == ' ' || s[i] == '\t')) {
                    i++;
                }
                ind = s.Substring(0, i);
            }
            Insert("\n" + ind, "");
        }

        // Tab: a tab character or spaces up to the next stop.
        /// <summary>Repeated places: they take over the text of their first place when Tab leaves it</summary>
        List<SnipStop> _snipMirrors;
        List<SnipStop> _snip;           // the places of the snippet being filled in, null: none
        int _snipAt;                    // the place the cursor is in
        int _snipLines;                 // the number of lines when the snippet was expanded (a changed number ends it)
        int _snipLineLen;               // the length of the line of the current place at the last Tab

        /// <summary>Tab: expands the snippet whose prefix stands before the cursor, or goes to the next place of the snippet in progress.</summary>
        bool SnippetTab() {
            if (ReadOnly) {
                return false;
            }
            if (_snip != null) {
                if (Lines.Count != _snipLines || _snipAt + 1 >= _snip.Count) {
                    _snip = null;
                    return false;
                }
                // text typed in the place moves the later places of the same line
                SnipStop cur = _snip[_snipAt];
                int delta = Lines[cur.Line].Length - _snipLineLen;
                for (int i = _snipAt + 1; i < _snip.Count; i++) {
                    if (_snip[i].Line == cur.Line && _snip[i].Col >= cur.Col) {
                        _snip[i].Col += delta;
                    }
                }
                for (int i = 0; i < _snipMirrors.Count; i++) {
                    if (_snipMirrors[i].Line == cur.Line && _snipMirrors[i].Col >= cur.Col) {
                        _snipMirrors[i].Col += delta;
                    }
                }
                cur.Len += delta;
                SnipMirror(cur);
                _snipAt++;
                SnipGo();
                return true;
            }
            string line = Lines[CurL];
            CurC = Math.Min(CurC, line.Length);
            int st = CurC;
            while (st > 0 && IsWordChar(line[st - 1])) {
                st--;
            }
            if (st == CurC || HasSelection) {
                return false;
            }
            string body = Service.Snippet(line.Substring(st, CurC - st));
            if (body == null) {
                return false;
            }
            ExpandSnippet(st, body);
            return true;
        }

        /// <summary>Replaces the text from column st to the cursor with a snippet body and puts the cursor on its first place.</summary>
        public void ExpandSnippet(int st, string body) {
            string line = Lines[CurL];
            string indent = line.Substring(0, line.Length - line.TrimStart().Length);
            List<SnipStop> stops = new List<SnipStop>();
            string text = Snippets.Expand(body, indent, Options.UseTabs ? "\t" : new string(' ', Options.IndentSize), stops);
            int l0 = CurL;
            Delete(CurL, st, CurL, CurC, "snippet");
            Insert(text, "snippet");
            for (int i = 0; i < stops.Count; i++) {
                if (stops[i].Line == 0) {
                    stops[i].Col += st;
                }
                stops[i].Line += l0;
            }
            _snipMirrors = new List<SnipStop>();
            for (int i = stops.Count - 1; i >= 0; i--) {
                if (stops[i].Mirror) {
                    _snipMirrors.Add(stops[i]);
                    stops.RemoveAt(i);
                }
            }
            if (stops.Count == 0) {
                return;
            }
            _snip = stops;
            _snipAt = 0;
            _snipLines = Lines.Count;
            SnipGo();
        }

        /// <summary>The repeated places of a number get the text now in its first place.</summary>
        void SnipMirror(SnipStop first) {
            string text = Lines[first.Line].Substring(Math.Min(first.Col, Lines[first.Line].Length), Math.Max(0, Math.Min(first.Len, Lines[first.Line].Length - Math.Min(first.Col, Lines[first.Line].Length))));
            for (int i = 0; i < _snipMirrors.Count; i++) {
                SnipStop m = _snipMirrors[i];
                if (m.Index != first.Index || m.Line >= Lines.Count) {
                    continue;
                }
                int col = Math.Min(m.Col, Lines[m.Line].Length);
                int end = Math.Min(col + m.Len, Lines[m.Line].Length);
                int before = Lines[m.Line].Length;
                Delete(m.Line, col, m.Line, end, "snippet");
                CurL = m.Line;
                CurC = col;
                Insert(text, "snippet");
                int d = text.Length - m.Len;
                m.Len = text.Length;
                for (int k = 0; k < _snip.Count; k++) {
                    if (_snip[k].Line == m.Line && _snip[k].Col > m.Col) {
                        _snip[k].Col += d;
                    }
                }
                for (int k = 0; k < _snipMirrors.Count; k++) {
                    if (_snipMirrors[k] != m && _snipMirrors[k].Line == m.Line && _snipMirrors[k].Col > m.Col) {
                        _snipMirrors[k].Col += d;
                    }
                }
                if (m.Line == first.Line && m.Col < first.Col) {
                    first.Col += d;
                }
            }
        }

        /// <summary>Puts the cursor on the current place (its default text selected); the last place ends the snippet.</summary>
        void SnipGo() {
            SnipStop s = _snip[_snipAt];
            _snipLineLen = Lines[s.Line].Length;
            int col = Math.Min(s.Col, Lines[s.Line].Length);
            if (s.Len > 0) {
                AnchorL = s.Line;
                AnchorC = col;
                CurL = s.Line;
                CurC = Math.Min(col + s.Len, Lines[s.Line].Length);
            } else {
                AnchorL = -1;
                CurL = s.Line;
                CurC = col;
            }
            if (_snipAt + 1 >= _snip.Count) {
                _snip = null;
            }
            ScrollToCursor();
        }

        void TabKey() {
            if (Options.UseTabs) {
                TypeChar('\t');
                return;
            }
            int col = ColOf(Lines[CurL], CurC);
            int next = (col / Options.IndentSize + 1) * Options.IndentSize;
            Insert(new string(' ', next - col), "space");
        }

        /// <summary>Delete: character right of the cursor (joins lines at the end).</summary>
        void DelChar() {
            if (DeleteSelection()) {
                return;
            }
            if (CurC < Lines[CurL].Length) {
                Delete(CurL, CurC, CurL, CharPairs.Step(Lines[CurL], CurC, 1), "del");
            } else if (CurL + 1 < Lines.Count) {
                Delete(CurL, Lines[CurL].Length, CurL + 1, 0, "del");
            }
        }

        /// <summary>Backspace: character left of the cursor (joins lines at the start).</summary>
        void BackChar() {
            if (DeleteSelection()) {
                return;
            }
            if (CurC > Lines[CurL].Length) {
                CurC = Lines[CurL].Length;
                return;
            }
            if (CurC > 0) {
                Delete(CurL, CharPairs.Step(Lines[CurL], CurC, -1), CurL, CurC, "back");
            } else if (CurL > 0) {
                Delete(CurL - 1, Lines[CurL - 1].Length, CurL, 0, "back");
            }
        }

        /// <summary>Removes the cursor line (Ctrl+Y in the box, Ctrl+Shift+K in the key scheme).</summary>
        public void DeleteLine() {
            AnchorL = -1;
            if (CurL + 1 < Lines.Count) {
                Delete(CurL, 0, CurL + 1, 0, "");
            } else {
                Delete(CurL, 0, CurL, Lines[CurL].Length, "");
            }
        }

        /// <summary>Ctrl+T: removes the word right of the cursor.</summary>
        void DeleteWord() {
            string s = Lines[CurL];
            if (CurC >= s.Length) {
                DelChar();
                return;
            }
            int e = CurC;
            if (char.IsLetterOrDigit(s[e]) || s[e] == '_') {
                while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '_')) {
                    e++;
                }
            } else {
                e++;
            }
            while (e < s.Length && s[e] == ' ') {
                e++;
            }
            Delete(CurL, CurC, CurL, e, "");
        }

        /// <summary>Selects the word at the cursor.</summary>
        void SelectWord() {
            string s = Lines[CurL];
            int a = Math.Min(CurC, s.Length);
            int b = a;
            while (a > 0 && (char.IsLetterOrDigit(s[a - 1]) || s[a - 1] == '_')) {
                a--;
            }
            while (b < s.Length && (char.IsLetterOrDigit(s[b]) || s[b] == '_')) {
                b++;
            }
            AnchorL = CurL;
            AnchorC = a;
            CurC = b;
        }

        /// <summary>
        /// Indents (dir 1) or unindents (-1) the selected lines (or the current line).
        /// Edit → Indent/Outdent lines: the cursor line or the selected lines one indentation step right or left.
        /// </summary>
        public void ShiftLines(int dir) {
            if (ReadOnly) {
                return;
            }
            Indent(dir);
        }

        /// <summary>The line comment of the file's language ("" when it has none).</summary>
        public string LineComment() {
            return Service.LineComment ?? "";
        }

        /// <summary>
        /// Edit → Toggle line comment: when every non-empty line of the cursor line or the selection starts with the
        /// language's comment, the comments go; else every non-empty line gets one in front of its text.
        /// </summary>
        public void ToggleComment() {
            string mark = LineComment();
            if (ReadOnly || mark.Length == 0) {
                if (mark.Length == 0 && App != null) {
                    App.Message = "This kind of file has no line comments";
                }
                return;
            }
            int l1 = CurL;
            int l2 = CurL;
            if (HasSelection) {
                int c1, c2;
                SelRange(out l1, out c1, out l2, out c2);
                if (c2 == 0 && l2 > l1) {
                    l2--;
                }
            }
            bool all = true;
            int col = int.MaxValue;
            for (int l = l1; l <= l2; l++) {
                string t = Lines[l];
                int k = 0;
                while (k < t.Length && (t[k] == ' ' || t[k] == '\t')) {
                    k++;
                }
                if (k == t.Length) {
                    continue;
                }
                if (k < col) {
                    col = k;
                }
                if (string.CompareOrdinal(t, k, mark, 0, mark.Length) != 0) {
                    all = false;
                }
            }
            if (col == int.MaxValue) {
                return;
            }
            _group++;
            _redo.Clear();
            _lastKind = "comment";
            int keepL = CurL;
            int keepC = CurC;
            for (int l = l1; l <= l2; l++) {
                string t = Lines[l];
                int k = 0;
                while (k < t.Length && (t[k] == ' ' || t[k] == '\t')) {
                    k++;
                }
                if (k == t.Length) {
                    continue;
                }
                if (all) {
                    int n = mark.Length;
                    if (k + n < t.Length && t[k + n] == ' ') {
                        n++;
                    }
                    AddUndo(false, l, k, t.Substring(k, n));
                    Lines[l] = t.Substring(0, k) + t.Substring(k + n);
                    if (l == keepL) {
                        keepC = keepC > k ? Math.Max(k, keepC - n) : keepC;
                    }
                    if (l == AnchorL && AnchorC > k) {
                        AnchorC = Math.Max(k, AnchorC - n);   // the selection keeps its text
                    }
                } else {
                    string add = mark + " ";
                    AddUndo(true, l, col, add);
                    Lines[l] = t.Substring(0, col) + add + t.Substring(col);
                    if (l == keepL && keepC >= col) {
                        keepC += add.Length;
                    }
                    if (l == AnchorL && AnchorC > col) {
                        AnchorC += add.Length;
                    }
                }
            }
            _lastKind = "";
            CurL = keepL;
            CurC = Math.Min(keepC, Lines[keepL].Length);
            if (AnchorL >= 0) {
                AnchorC = Math.Min(AnchorC, Lines[AnchorL].Length);
            }
            Modified = true;
        }

        void Indent(int dir) {
            if (ReadOnly) {
                return;
            }
            int l1 = CurL;
            int l2 = CurL;
            if (HasSelection) {
                int c1, c2;
                SelRange(out l1, out c1, out l2, out c2);
                if (c2 == 0 && l2 > l1) {
                    l2--;
                }
            }
            _group++;
            _redo.Clear();
            _lastKind = "indent";
            bool changed = false;
            for (int l = l1; l <= l2; l++) {
                if (dir > 0) {
                    if (Lines[l].Length == 0) {
                        continue;
                    }
                    string add = Options.UseTabs ? "\t" : new string(' ', Options.IndentSize);
                    AddUndo(true, l, 0, add);
                    Lines[l] = add + Lines[l];
                    Shifted(l, add.Length);
                    changed = true;
                } else {
                    string s = Lines[l];
                    int n = 0;
                    if (s.StartsWith("\t", StringComparison.Ordinal)) {
                        n = 1;
                    } else {
                        while (n < Options.IndentSize && n < s.Length && s[n] == ' ') {
                            n++;
                        }
                    }
                    if (n > 0) {
                        AddUndo(false, l, 0, s.Substring(0, n));
                        Lines[l] = s.Substring(n);
                        Shifted(l, -n);
                        changed = true;
                    }
                }
            }
            _lastKind = "";
            CurC = Math.Min(CurC, Lines[CurL].Length);
            if (AnchorL >= 0) {
                AnchorC = Math.Min(AnchorC, Lines[AnchorL].Length);
            }
            if (changed) {
                Modified = true;
            }
        }

        /// <summary>
        /// The cursor and the selection anchor keep their place in the text when line l gets delta characters at its
        /// start (a position at the line start stays there, so whole selected lines stay selected).
        /// </summary>
        void Shifted(int l, int delta) {
            if (CurL == l && CurC > 0) {
                CurC = Math.Max(0, CurC + delta);
            }
            if (AnchorL == l && AnchorC > 0) {
                AnchorC = Math.Max(0, AnchorC + delta);
            }
        }

        /// <summary>Upper-case (true) or lower-case (false) the selection.</summary>
        void CaseBlock(bool upper) {
            if (!HasSelection) {
                return;
            }
            int l1, c1, l2, c2;
            SelRange(out l1, out c1, out l2, out c2);
            string t = TextRange(l1, c1, l2, c2);
            string n = upper ? t.ToUpperInvariant() : t.ToLowerInvariant();
            int al = AnchorL, ac = AnchorC, cl = CurL, cc = CurC;
            Delete(l1, c1, l2, c2, "");
            _lastKind = "";
            Insert(n, "case");
            AnchorL = al;
            AnchorC = ac;
            CurL = cl;
            CurC = cc;
        }

        /// <summary>Ctrl+Q [ / ]: jumps to the matching bracket.</summary>
        void MatchPair() {
            string s = Lines[CurL];
            if (CurC >= s.Length) {
                return;
            }
            char c = s[CurC];
            string open = "([{";
            string close = ")]}";
            int k = open.IndexOf(c);
            int dir = 1;
            char other;
            if (k >= 0) {
                other = close[k];
            } else {
                k = close.IndexOf(c);
                if (k < 0) {
                    return;
                }
                other = open[k];
                dir = -1;
            }
            int depth = 0;
            int l = CurL;
            int i = CurC;
            while (l >= 0 && l < Lines.Count) {
                string line = Lines[l];
                while (i >= 0 && i < line.Length) {
                    if (line[i] == c) {
                        depth++;
                    } else if (line[i] == other) {
                        depth--;
                        if (depth == 0) {
                            GotoLine(l, i);
                            return;
                        }
                    }
                    i += dir;
                }
                l += dir;
                if (l >= 0 && l < Lines.Count) {
                    i = dir > 0 ? 0 : Lines[l].Length - 1;
                }
            }
        }

        // ---- search ----

        /// <summary>
        /// Selects the next match (backward: the one before) from the cursor, or from the start or end of the text
        /// (fromStart); with Wrap the search goes on at the other end. InSelection is not used here (the match becomes
        /// the selection). False when there is none.
        /// </summary>
        public bool Find(SearchOptions o, bool fromStart) {
            if (o.Find.Length == 0) {
                return false;
            }
            bool inSelection = o.InSelection;
            o.InSelection = false;
            List<SearchHit> hits = FindAll(o);
            o.InSelection = inSelection;
            if (hits == null || hits.Count == 0) {
                return false;
            }
            int l = CurL, c = CurC;
            if (!fromStart && o.Backward && HasSelection) {
                int l1, c1, l2, c2;
                SelRange(out l1, out c1, out l2, out c2);
                l = l1;
                c = c1;
            }
            SearchHit best = null;
            if (fromStart) {
                best = hits[o.Backward ? hits.Count - 1 : 0];
            } else if (!o.Backward) {
                for (int i = 0; i < hits.Count && best == null; i++) {
                    SearchHit h = hits[i];
                    bool empty = h.Line == h.EndLine && h.Column == h.EndColumn;
                    if (h.Line > l || h.Line == l && (h.Column > c || h.Column == c && !empty)) {
                        best = h;
                    }
                }
            } else {
                for (int i = hits.Count - 1; i >= 0 && best == null; i--) {
                    SearchHit h = hits[i];
                    if ((h.EndLine < l || h.EndLine == l && h.EndColumn <= c) && (h.Line < l || h.Line == l && h.Column < c)) {
                        best = h;
                    }
                }
            }
            if (best == null && o.Wrap) {
                best = hits[o.Backward ? hits.Count - 1 : 0];
            }
            if (best == null) {
                return false;
            }
            AnchorL = best.Line;
            AnchorC = best.Column;
            CurL = best.EndLine;
            CurC = best.EndColumn;
            Rect r = Inner;
            if (CurL < TopL || CurL >= TopL + r.H) {
                TopL = Math.Max(0, CurL - r.H / 2);
            }
            ScrollToCursor();
            return true;
        }

        /// <summary>
        /// The matches of a plain text in one line or in the whole text (start and length), with IndexOf: the regex
        /// parser takes quadratic time for a long escaped text.
        /// </summary>
        static void MatchesIn(string s, string find, SearchOptions o, List<int> at, List<int> len) {
            at.Clear();
            len.Clear();
            StringComparison cmp = o.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            int k = s.IndexOf(find, 0, cmp);
            while (k >= 0) {
                int e = k + find.Length;
                bool whole = !o.WholeWords || ((k == 0 || !IsWordChar(s[k - 1]) || !IsWordChar(find[0]))
                    && (e >= s.Length || !IsWordChar(s[e]) || !IsWordChar(find[find.Length - 1])));
                int next = k + 1;
                if (whole) {
                    at.Add(k);
                    len.Add(find.Length);
                    next = e;                   // matches do not overlap (as with Regex.Matches)
                }
                k = next < s.Length ? s.IndexOf(find, next, cmp) : -1;
            }
        }

        /// <summary>Regular expression for the search settings (null with a message when invalid).</summary>
        public Regex MakeRegex(SearchOptions o) {
            try {
                return Expression(o, ref _rx, ref _rxPattern, ref _rxOptions);
            } catch (ArgumentException ex) {
                App.MessageBox("Error", "Invalid regular expression:\n" + ex.Message, "O~K~");
                return null;
            }
        }

        /// <summary>The regular expression of the search settings, kept while pattern and options stay; an invalid one
        /// throws ArgumentException.</summary>
        internal static Regex Expression(SearchOptions o, ref Regex kept, ref string keptPattern, ref RegexOptions keptOptions) {
            string p = o.Regex ? o.Find : Regex.Escape(o.Find);
            if (o.WholeWords) {
                p = "\\b(?:" + p + ")\\b";
            }
            RegexOptions ro = RegexOptions.Multiline | (o.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
            if (kept == null || keptPattern != p || keptOptions != ro) {
                kept = new Regex(p, ro);         // Find and Replace all ask for it once per match
                keptPattern = p;
                keptOptions = ro;
            }
            return kept;
        }

        Regex _rx;                              // the last search expression, with its pattern and options
        string _rxPattern;
        RegexOptions _rxOptions;

        /// <summary>Replaces the selected match (which Find selected) with the replacement text.</summary>
        public void ReplaceSelection(SearchOptions o) {
            if (ReadOnly) {
                return;
            }
            int l1 = CurL, c1 = CurC, l2 = CurL, c2 = CurC;
            if (HasSelection) {
                SelRange(out l1, out c1, out l2, out c2);
            }
            string rep = o.Regex || o.Extended ? SearchOptions.Unescape(o.Replace) : o.Replace;
            Regex re = o.Regex ? MakeRegex(o) : null;
            if (re != null) {
                bool across = o.SpansLines;
                string whole = across ? TextRange(l1, c1, l2, c2) : Lines[l1];      // a line: look-arounds see their context
                Match m = re.Match(whole, across ? 0 : Math.Min(c1, whole.Length));
                if (m.Success && m.Index == (across ? 0 : c1)) {
                    rep = m.Result(rep);
                }
            }
            _group++;
            _redo.Clear();
            _lastKind = "";
            if (l1 != l2) {
                Delete(l1, c1, l2, c2, "");
                Insert(rep, "");
            } else {
                Exchange(l1, c1, c2 - c1, rep);
                CurL = l1;
                CurC = c1 + rep.Length;
            }
            AnchorL = -1;
        }

        /// <summary>Puts rep in place of length characters of a line, as part of the current undo group.</summary>
        void Exchange(int l, int c, int length, string rep) {
            if (length > 0) {
                AddUndo(false, l, c, TextRange(l, c, l, c + length));
                RawDelete(l, c, l, c + length);
            }
            if (rep.Length > 0) {
                if (c > Lines[l].Length) {
                    AddUndo(true, l, Lines[l].Length, new string(' ', c - Lines[l].Length));
                }
                AddUndo(true, l, c, rep);
                int el, ec;
                RawInsert(l, c, rep, out el, out ec);
            }
            Modified = true;
        }

        /// <summary>
        /// Replaces every match of the whole text (fromStart), else from the cursor to the end (backward: to the
        /// start), with InSelection those in the selection, in one undo step; the matches are those of the text as it
        /// was. Returns their number.
        /// </summary>
        public int ReplaceAll(SearchOptions o, bool fromStart) {
            if (ReadOnly || o.Find.Length == 0) {
                return 0;
            }
            int l1 = CurL, c1 = CurC, l2 = CurL, c2 = CurC;
            if (HasSelection) {
                SelRange(out l1, out c1, out l2, out c2);
            }
            List<SearchHit> hits = FindAll(o);
            if (hits == null) {
                return 0;
            }
            if (!fromStart && !(o.InSelection && HasSelection)) {
                hits.RemoveAll(delegate(SearchHit h) {
                    return o.Backward ? h.EndLine > l2 || h.EndLine == l2 && h.EndColumn > c2 : h.Line < l1 || h.Line == l1 && h.Column < c1;
                });
            }
            if (hits.Count == 0) {
                return 0;
            }
            _group++;
            _redo.Clear();
            _lastKind = "";
            int endL = -1, endC = 0;
            for (int i = hits.Count - 1; i >= 0; i--) {             // from the end: the places before stay as they are
                SearchHit h = hits[i];
                int nl, nc;
                EndOf(h.Line, h.Column, h.Replacement, out nl, out nc);
                if (h.Line == h.EndLine) {
                    Exchange(h.Line, h.Column, h.EndColumn - h.Column, h.Replacement);
                } else {
                    AddUndo(false, h.Line, h.Column, TextRange(h.Line, h.Column, h.EndLine, h.EndColumn));
                    RawDelete(h.Line, h.Column, h.EndLine, h.EndColumn);
                    Exchange(h.Line, h.Column, 0, h.Replacement);
                }
                if (endL < 0) {
                    endL = nl;                                      // the cursor goes behind the last replacement
                    endC = nc;
                } else if (endL == h.EndLine) {
                    endC = nc + endC - h.EndColumn;                 // which the ones before it push along
                    endL = nl;
                } else {
                    endL += nl - h.EndLine;
                }
            }
            if (o.Backward) {
                endL = hits[0].Line;
                endC = hits[0].Column;
            }
            CurL = Math.Max(0, Math.Min(endL, Lines.Count - 1));
            CurC = Math.Max(0, Math.Min(endC, Lines[CurL].Length));
            AnchorL = -1;
            Rect r = Inner;
            if (CurL < TopL || CurL >= TopL + r.H) {
                TopL = Math.Max(0, CurL - r.H / 2);
            }
            ScrollToCursor();
            return hits.Count;
        }

        /// <summary>Cursor position, changed mark and read-only mark for the status bar.</summary>
        public string StatusInfo() {
            string r = "Ln " + (CurL + 1) + ", Col " + (ColOf(Lines[CurL], CurC) + 1);
            if (Overwrite) {
                r = "Overwrite  " + r;
            }
            if (Modified) {
                r = "Modified  " + r;
            }
            if (ReadOnly) {
                r += "  read-only";
            }
            if (!Format.IsDefault) {
                r += "  " + Format.Label;
            }
            return r;
        }

        /// <summary>
        /// The status bar parts of an edit window, like other editors show them (rightmost first): position and
        /// selection, state, line ends, encoding, language, indentation and the size of the text; a click on a part
        /// changes it (go to line, line ends, encoding, language, editor options).
        /// </summary>
        public void StatusSegments(List<StatusSegment> into, Theme t) {
            string pos = "Ln " + (CurL + 1) + ", Col " + (ColOf(Lines[CurL], CurC) + 1);
            if (HasSelection) {
                int l1, c1, l2, c2;
                SelRange(out l1, out c1, out l2, out c2);
                int chars = SelectedText().Length;
                pos += l2 > l1 ? " (" + chars + " selected, " + (l2 - l1 + (c2 > 0 ? 1 : 0)) + " lines)" : " (" + chars + " selected)";
            } else if (ColSel) {
                int cl1, cl2, cc1, cc2;
                ColRect(out cl1, out cl2, out cc1, out cc2);
                pos += " (block " + (cl2 - cl1 + 1) + "x" + Math.Max(0, cc2 - cc1) + ")";
            }
            StatusSegment p = new StatusSegment(pos, t.TabActive);
            p.Command = "search.goto";
            into.Add(p);
            string state = ReadOnly ? "read-only" : Overwrite ? "OVR" : "";
            if (Modified) {
                state = state.Length > 0 ? "Modified " + state : "Modified";
            }
            if (state.Length > 0) {
                into.Add(new StatusSegment(state, t.TabActive));
            }
            StatusSegment eol = new StatusSegment(Format.LineEnd == "\r\n" ? "CRLF" : Format.LineEnd == "\r" ? "CR" : "LF", t.TabActive);
            eol.Command = "edit.lineend";
            into.Add(eol);
            StatusSegment enc = new StatusSegment(EncodingLabel(Format.Encoding), t.TabActive);
            enc.Command = "edit.encoding";
            into.Add(enc);
            StatusSegment lang = new StatusSegment(SourceKinds.DisplayName(Kind), t.TabActive);
            lang.Command = "edit.language";
            lang.Optional = true;
            into.Add(lang);
            StatusSegment ind = new StatusSegment((Options.UseTabs ? "Tabs: " + Options.TabSize : "Spaces: " + Options.IndentSize), t.TabActive);
            ind.Command = "options.editor";
            ind.Optional = true;
            into.Add(ind);
            StatusSegment size = new StatusSegment(Lines.Count + (Lines.Count == 1 ? " line" : " lines"), t.TabActive);
            size.Optional = true;
            into.Add(size);
        }

        /// <summary>The status bar name of an encoding.</summary>
        public static string EncodingLabel(string enc) {
            return TextEncoding.Label(enc);
        }

        // ---- drawing ----

        /// <summary>Columns of the leading blanks of a line; -1 for a line of blanks only.</summary>
        int LeadWidth(string text) {
            int col = 0;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == ' ') {
                    col++;
                } else if (text[i] == '\t') {
                    col = (col / Options.TabSize + 1) * Options.TabSize;
                } else {
                    return col;
                }
            }
            return -1;
        }

        /// <summary>Indent guide depth of a line: its leading blanks, for a blank line the smaller depth of the nearest text lines around it.</summary>
        int GuideDepth(int l) {
            int w = LeadWidth(Lines[l]);
            if (w >= 0) {
                return w;
            }
            int up = 0;
            for (int i = l - 1; i >= 0 && i >= l - 200; i--) {
                int u = LeadWidth(Lines[i]);
                if (u >= 0) {
                    up = u;
                    break;
                }
            }
            int down = 0;
            for (int i = l + 1; i < Lines.Count && i <= l + 200; i++) {
                int d = LeadWidth(Lines[i]);
                if (d >= 0) {
                    down = d;
                    break;
                }
            }
            return Math.Min(up, down);
        }

        /// <summary>The wrap guide: a thin line in the blank cells of the guide column (text that is longer stays visible).</summary>
        void DrawGuide(Screen s, Rect r, Theme t) {
            if (Options.WrapGuide <= 0) {
                return;
            }
            int x = Options.WrapGuide - (Options.WordWrap ? 0 : LeftCol);
            if (x < 0 || x >= r.W) {
                return;
            }
            for (int y = 0; y < r.H; y++) {
                if (s.CharAt(r.X + x, r.Y + y) == ' ') {
                    s.Put(r.X + x, r.Y + y, s.Ascii ? '|' : '│', t.EditComment);
                }
            }
        }

        /// <summary>
        /// The ruler above the text: a dot per column, | every 5, the tens digit every 10, the cursor column and the
        /// wrap guide marked.
        /// </summary>
        void DrawRuler(Screen s, Rect r, int gw, Theme t) {
            if (RulerRows == 0) {
                return;
            }
            int y = r.Y - 1;
            int left = Options.WordWrap ? 0 : LeftCol;
            Rect clip = s.Clip;
            s.Clip = new Rect(r.X - gw, y, r.W + gw, 1);     // the ruler row lies above the content's clip
            s.Fill(new Rect(r.X - gw, y, r.W + gw, 1), ' ', t.EditComment);
            int cur = ColOf(Lines[CurL], CurC);
            if (Options.WordWrap) {
                // a wrapped row starts at screen column 0: mark the cursor's place within its row
                List<int> starts = RowStarts(Lines[CurL], r.W);
                cur -= ColOf(Lines[CurL], starts[RowOf(starts, CurC)]);
            }
            for (int x = 0; x < r.W; x++) {
                int col = left + x + 1;             // 1-based column
                char c;
                if (col % 10 == 0) {
                    c = (char)('0' + (col / 10) % 10);
                } else if (col % 5 == 0) {
                    c = s.Ascii ? '+' : '┼';
                } else {
                    c = s.Ascii ? '.' : '·';
                }
                byte a = t.EditComment;
                if (col - 1 == cur) {
                    a = t.EditSel;
                }
                if (Options.WrapGuide > 0 && col - 1 == Options.WrapGuide) {
                    c = s.Ascii ? 'v' : '▼';
                    a = t.EditKeyword;
                }
                s.Put(r.X + x, y, c, a);
            }
            s.Clip = clip;
        }

        /// <summary>The key of the line state cache: a line's text (by reference, lines are immutable strings) and the state before it.</summary>
        struct LineStateKey : IEquatable<LineStateKey> {
            public readonly string Text;
            public readonly int In;

            /// <summary>Key of a line and its incoming state.</summary>
            public LineStateKey(string text, int input) {
                Text = text;
                In = input;
            }

            /// <summary>Same string object and same state.</summary>
            public bool Equals(LineStateKey o) {
                return ReferenceEquals(Text, o.Text) && In == o.In;
            }

            public override bool Equals(object o) {
                return o is LineStateKey && Equals((LineStateKey)o);
            }

            public override int GetHashCode() {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Text) * 31 + In;
            }
        }

        /// <summary>Above this many lines the editor works in large-file mode</summary>
        public const int LargeLines = 50000;
        /// <summary>Large-file mode: lines above the view scanned for the highlight state</summary>
        public const int LargeScanWindow = 3000;
        readonly Dictionary<LineStateKey, int> _stateCache = new Dictionary<LineStateKey, int>();
        SourceKind _stateKind;
        // the last scan per line number: the line's text (the same string object: lines are replaced, not changed),
        // the state before and after it; a frame then needs no hashing for the lines that did not change
        byte[] _scanAttrs = new byte[1024];      // work buffers of DrawContent
        byte[] _rowAttrs = new byte[256];
        static readonly List<int> _oneRow = new List<int> { 0 };     // RowStarts of an unwrapped line
        string[] _scanRef = new string[0];
        int[] _scanIn = new int[0];
        int[] _scanOut = new int[0];
        // colours of the lines drawn lately, per line text and state before it, with the state after it: drawing again
        // (the cursor moved, the screen was redrawn) takes them instead of running the highlighter
        readonly Dictionary<LineStateKey, (byte[] Attrs, int Out)> _paintCache = new Dictionary<LineStateKey, (byte[] Attrs, int Out)>();
        SourceKind _paintKind;
        Theme _paintTheme;

        /// <summary>Draws the visible lines with colors, selection and markers; with word wrap a line takes several rows.</summary>
        public override void Draw(Screen s) {
            if (_centerAtDraw) {
                _centerAtDraw = false;
                CenterCursor();
            }
            CheckFolds();
            CurL = Math.Max(0, Math.Min(CurL, Lines.Count - 1));     // another view may have removed lines
            CurC = Math.Min(CurC, Lines[CurL].Length);
            TopL = Math.Max(0, Math.Min(TopL, Lines.Count - 1));
            if (Hidden(TopL)) {
                TopL = VisStep(TopL, -1);
            }
            if (AnchorL >= Lines.Count) {
                AnchorL = -1;
            }
            Rect r = TextArea;
            Theme t = App.Theme;
            int state = Service.StartState(this);
            int gw = GutterWidth;
            bool margin = HasBreakMargin;
            LanguageService svc = Service;
            if (svc.Stateful && Options.Highlight) {
                // state of the lines above: C block comments, assembler arch lines, open regions of a grammar; the state
                // after a line is remembered per line text and state before it, so only changed lines are scanned again
                if (_stateKind != Kind || _stateCache.Count > 8 * Lines.Count + 10000) {
                    _stateCache.Clear();
                    _stateKind = Kind;
                    _scanRef = new string[0];
                }
                if (_scanRef.Length < TopL) {
                    int n = Math.Max(TopL, Lines.Count) + 64;
                    Array.Resize(ref _scanRef, n);
                    Array.Resize(ref _scanIn, n);
                    Array.Resize(ref _scanOut, n);
                }
                byte[] tmp = _scanAttrs;
                // large files: scan only a window above the view (an open block comment further up is not seen)
                int scanFrom = Lines.Count > LargeLines ? Math.Max(0, TopL - LargeScanWindow) : 0;
                for (int l = scanFrom; l < TopL && l < Lines.Count; l++) {
                    string ln = Lines[l];
                    if ((object)_scanRef[l] == (object)ln && _scanIn[l] == state) {
                        state = _scanOut[l];
                        continue;
                    }
                    _scanRef[l] = ln;
                    _scanIn[l] = state;
                    LineStateKey key = new LineStateKey(ln, state);
                    int outState;
                    if (_stateCache.TryGetValue(key, out outState)) {
                        state = outState;
                        _scanOut[l] = state;
                        continue;
                    }
                    if (tmp.Length < ln.Length) {
                        tmp = new byte[ln.Length * 2];
                    }
                    _scanAttrs = tmp;
                    svc.Paint(ln, tmp, t, ref state);
                    _stateCache[key] = state;
                    _scanOut[l] = state;
                }
            }
            int sl1 = -1, sc1 = 0, sl2 = -1, sc2 = 0;
            if (HasSelection) {
                SelRange(out sl1, out sc1, out sl2, out sc2);
            }
            int colL1 = 0, colL2 = -1, colC1 = 0, colC2 = 0;
            if (ColSel) {
                ColRect(out colL1, out colL2, out colC1, out colC2);
            }
            int brL = -1, brC = -1, mtL = -1, mtC = -1;
            if (Options.AutoPairs && !HasSelection) {
                int bl0, bc0;
                if (MatchBracket(out bl0, out bc0, out mtL, out mtC)) {
                    brL = bl0;
                    brC = bc0;
                } else {
                    mtL = -1;
                }
            }
            SemanticLayer semantic = null;
            SemanticProvider names = Options.Highlight && Options.Semantic ? svc.Semantics : null;
            if (names != null) {
                semantic = SemanticLayer.Of(Lines);
                semantic.Look(this, names, TopL, TopL + r.H);
            }
            byte[] attrs = _rowAttrs;
            int cursorY = -1;
            int cursorX = 0;
            int y = 0;
            int line = TopL;
            int sub = Options.WordWrap ? TopSub : 0;
            while (y < r.H) {
                if (line >= Lines.Count) {
                    s.Fill(new Rect(r.X - gw, r.Y + y, r.W + gw, 1), ' ', t.EditText);
                    y++;
                    continue;
                }
                int l = line;
                string text = Lines[l];
                if (attrs.Length < text.Length + 1) {
                    attrs = _rowAttrs = new byte[text.Length * 2 + 1];
                }
                if (Options.Highlight && svc.Colors) {
                    if (_paintKind != Kind || _paintTheme != t || _paintCache.Count > 4 * r.H + 1000) {
                        _paintCache.Clear();
                        _paintKind = Kind;
                        _paintTheme = t;
                    }
                    LineStateKey pk = new LineStateKey(text, state);
                    (byte[] Attrs, int Out) done;
                    if (_paintCache.TryGetValue(pk, out done)) {
                        Array.Copy(done.Attrs, attrs, text.Length);
                        state = done.Out;
                    } else {
                        svc.Paint(text, attrs, t, ref state);
                        byte[] keep = new byte[text.Length];
                        Array.Copy(attrs, keep, text.Length);
                        _paintCache[pk] = (keep, state);
                    }
                } else {
                    for (int i = 0; i < text.Length; i++) {
                        attrs[i] = t.EditText;
                    }
                }
                if (semantic != null) {
                    semantic.Paint(l, text, attrs, t);
                }
                byte lineAttr = t.EditText;
                bool marked = false;
                bool isBreak = IsBreakLine != null && IsBreakLine(l);
                if (l == ExecLine) {
                    lineAttr = t.EditExec;
                    marked = true;
                } else if (isBreak) {
                    lineAttr = t.EditBreak;
                    marked = true;
                } else if (l == ErrorLine) {
                    lineAttr = t.EditError;
                    marked = true;
                }
                List<int> starts = Options.WordWrap ? RowStarts(text, r.W) : _oneRow;
                int k = Math.Min(sub, starts.Count - 1);
                for (; k < starts.Count && y < r.H; k++, y++) {
                    int from = starts[k];
                    int to = k + 1 < starts.Count ? starts[k + 1] : text.Length;
                    bool lastRow = k + 1 == starts.Count;
                    int left = Options.WordWrap ? ColOf(text, from) : LeftCol;
                    if (gw > 0) {
                        // breakpoint margin, then the line number (first row of a line only)
                        string g = "";
                        if (margin) {
                            g = k > 0 ? "  " : l == ExecLine ? (s.Ascii ? "> " : "▶ ") : isBreak ? (s.Ascii ? "* " : "● ") : "  ";
                        }
                        byte ga = l == CurL ? t.EditText : t.EditComment;
                        s.Fill(new Rect(r.X - gw, r.Y + y, gw, 1), ' ', ga);
                        s.Text(r.X - gw, r.Y + y, g, ga);
                        if (k == 0) {
                            // the line number, right aligned before one blank, digit by digit (no strings per frame)
                            int x = r.X - 2;
                            for (int v = l + 1; v > 0 && x >= r.X - gw + g.Length; v /= 10, x--) {
                                s.Put(x, r.Y + y, (char)('0' + v % 10), ga);
                            }
                            if (Bookmarks.Contains(l)) {
                                s.Put(r.X - 1, r.Y + y, s.Ascii ? '#' : '◆', t.EditKeyword);
                            }
                        }
                        if (margin && k == 0 && (isBreak || l == ExecLine)) {
                            s.Put(r.X - gw, r.Y + y, g[0], l == ExecLine ? t.EditExec : t.EditBreak);
                        }
                    }
                    s.Fill(new Rect(r.X, r.Y + y, r.W, 1), ' ', lineAttr);
                    int col = ColOf(text, from);
                    List<SearchHit> marks = Marked();
                    int mark = 0;
                    for (int i = from; i <= to; i++) {
                        bool inSel = sl1 >= 0 && (l > sl1 || (l == sl1 && i >= sc1)) && (l < sl2 || (l == sl2 && i < sc2));
                        if (i == to) {
                            // the line end: selected (a blank in the selection colour) and, with ShowWhitespace, a mark
                            bool eolSel = i == text.Length && inSel && l < sl2;
                            bool eolMark = Options.ShowWhitespace && lastRow && l < Lines.Count - 1;
                            if (eolSel || eolMark) {
                                int x0 = col - left;
                                if (x0 >= 0 && x0 < r.W) {
                                    char m = eolMark ? (s.Ascii ? '$' : '↵') : ' ';
                                    s.Put(r.X + x0, r.Y + y, m, eolSel ? t.EditSel : marked ? lineAttr : t.EditComment);
                                }
                            }
                            break;
                        }
                        char ch = text[i];
                        int w = ch == '\t' ? (col / Options.TabSize + 1) * Options.TabSize - col : 1;
                        byte a = inSel ? t.EditSel : marked ? lineAttr : attrs[i];
                        if (marks != null && !inSel && InHit(marks, l, i, ref mark)) {
                            a = t.EditExec;
                        }
                        if (ColSel && l >= colL1 && l <= colL2 && ((colC1 == colC2 && col == colC1) || (col >= colC1 && col < colC2))) {
                            a = t.EditSel;
                        }
                        if (mtL >= 0 && ((l == brL && i == brC) || (l == mtL && i == mtC))) {
                            a = t.EditSel;
                        }
                        char shown = ch == '\t' ? ' ' : ch;
                        if (Options.ShowWhitespace && (ch == ' ' || ch == '\t')) {
                            shown = ch == ' ' ? (s.Ascii ? '.' : '·') : (s.Ascii ? '>' : '→');
                            if (!inSel && !marked) {
                                a = t.EditComment;
                            }
                        }
                        for (int n = 0; n < w; n++) {
                            int x = col + n - left;
                            if (x >= 0 && x < r.W) {
                                s.Put(r.X + x, r.Y + y, n == 0 ? shown : ' ', a);
                            }
                        }
                        col += w;
                    }
                    if (Spelling != null) {
                        int next = 0, at, length;
                        while (SpellWords.Next(text, ref next, out at, out length) && at < to) {
                            // a word the cursor stands behind is still being typed
                            if (at + length <= from || l == CurL && CurC == at + length || sl1 >= 0 && l >= sl1 && l <= sl2 || !Spelling.IsMisspelled(text.Substring(at, length))) {
                                continue;
                            }
                            for (int i = Math.Max(at, from); i < Math.Min(at + length, to); i++) {
                                int x = ColOf(text, i) - left;
                                if (x >= 0 && x < r.W) {
                                    // the text keeps its colour; the background is the theme's for a misspelled word
                                    byte on = (byte)((s.AttrAt(r.X + x, r.Y + y) & 0x0F) | (t.Spelling & 0xF0));
                                    s.Put(r.X + x, r.Y + y, s.CodeAt(r.X + x, r.Y + y), on);
                                    s.SetBgRgb(r.X + x, r.Y + y, t.SpellingRgb);
                                }
                            }
                        }
                    }
                    if (Options.IndentGuides && k == 0) {
                        // in a selection or a marked line the guide keeps the colours of the cell under it
                        int depth = GuideDepth(l);
                        for (int c = 0; c < depth; c += Math.Max(1, Options.IndentSize)) {
                            int x = c - left;
                            char under = x >= 0 && x < r.W ? s.CharAt(r.X + x, r.Y + y) : ' ';
                            if (x >= 0 && x < r.W && under != '↵' && !(s.Ascii && under == '$')) {
                                byte ca = s.AttrAt(r.X + x, r.Y + y);
                                s.Put(r.X + x, r.Y + y, s.Ascii ? '|' : '│', ca == t.EditText ? t.EditComment : ca);
                            }
                        }
                    }
                    int foldEnd;
                    if (lastRow && _folds.TryGetValue(l, out foldEnd)) {
                        int x0 = ColOf(text, text.Length) - left + 2;
                        string m = (s.Ascii ? "... " : "⋯ ") + (foldEnd - l) + " lines";
                        if (x0 >= 0 && x0 < r.W - 2) {
                            s.Text(r.X + x0, r.Y + y, m.Length > r.W - x0 ? m.Substring(0, r.W - x0) : m, t.EditComment);
                        }
                    }
                    if (lastRow && l == ErrorLine && ErrorText.Length > 0) {
                        int x0 = ColOf(text, text.Length) - left + 3;
                        string m = (s.Ascii ? "<- " : "◂ ") + ErrorText;
                        if (x0 >= 0 && x0 < r.W - 4) {
                            s.Text(r.X + x0, r.Y + y, m.Length > r.W - x0 ? m.Substring(0, r.W - x0 - 1) + "…" : m, lineAttr);
                        }
                    }
                    if (l == CurL && CurC >= from && (CurC < to || lastRow || (k + 1 < starts.Count && CurC < starts[k + 1]))) {
                        if (cursorY < 0) {
                            cursorY = y;
                            cursorX = ColOf(text, CurC) - left;
                        }
                    }
                }
                sub = 0;
                line++;
                while (line < Lines.Count && Hidden(line)) {
                    line++;
                }
            }
            DrawOverview(s, t);
            DrawGuide(s, r, t);
            DrawRuler(s, r, gw, t);
            if (EmptyHint != null && Lines.Count == 1 && Lines[0].Length == 0 && !ReadOnly) {
                // an empty text says what to do next, in the comment color, two lines below the cursor; a line that is
                // too long continues below its text column (after the key)
                int row = 2;
                int width = Math.Max(10, r.W - 2);
                for (int i = 0; i < EmptyHint.Length && row < r.H; i++) {
                    string h = EmptyHint[i];
                    int gap = h.IndexOf("  ", StringComparison.Ordinal);
                    int indent = 0;
                    if (gap > 0) {
                        indent = gap;
                        while (indent < h.Length && h[indent] == ' ') {
                            indent++;
                        }
                    }
                    if (indent > width / 2) {
                        indent = 0;
                    }
                    bool first = true;
                    while (h.Length > 0 && row < r.H) {
                        int room = first ? width : width - indent;
                        string part = h;
                        if (part.Length > room) {
                            int cut = part.LastIndexOf(' ', room);
                            if (cut <= (first ? indent : 0)) {
                                cut = room;
                            }
                            part = h.Substring(0, cut);
                            h = h.Substring(cut).TrimStart();
                        } else {
                            h = "";
                        }
                        s.Text(r.X + 1 + (first ? 0 : indent), r.Y + row, part, t.EditComment);
                        row++;
                        first = false;
                    }
                }
            }
            if (Focused && (Host == null || App.Modal.Count == 0) && !App.MenuActive) {
                s.CursorX = r.X + (cursorY >= 0 ? cursorX : ColOf(Lines[CurL], CurC) - LeftCol);
                s.CursorY = r.Y + (cursorY >= 0 ? cursorY : CurL - TopL);
                s.CursorBlock = Overwrite;
            }
        }

        /// <summary>Mouse: click sets the cursor, drag selects, double click selects a word, the wheel scrolls.</summary>
        public override Menu MenuAt(int x, int y) {
            if (!Bounds.Contains(x, y)) {
                return null;
            }
            Menu m = new Menu("Edit");
            int sl, from, to, sa, slen;
            if (Spelling != null && !ReadOnly && TextArea.Contains(x, y) && RowAt(y - TextArea.Y, out sl, out from, out to)) {
                int left = Options.WordWrap ? ColOf(Lines[sl], from) : LeftCol;
                if (SpellWords.At(Spelling, Lines[sl], IdxOf(Lines[sl], x - TextArea.X + left), out sa, out slen)) {
                    int line = sl, start = sa, end = sa + slen;
                    SpellWords.Offer(m, Spelling, Lines[sl].Substring(sa, slen), delegate(string word) {
                        AnchorL = -1;
                        ColSel = false;
                        _lastKind = "";                 // the correction is one step of undo of its own
                        Delete(line, start, line, end, "spell");
                        Insert(word, "spell");
                        _lastKind = "";
                    });
                }
            }
            m.Add("~U~ndo", "Ctrl+Z", null, "take the last change back").Do(Undo).When(delegate() { return !ReadOnly; });
            m.Add("~R~edo", "Ctrl+Y", null, "do the undone change again").Do(Redo).When(delegate() { return !ReadOnly; });
            m.Separator();
            m.Add("Cu~t~", "Ctrl+X", null, "the selection to the clipboard and away").Do(Cut).When(delegate() { return !ReadOnly && HasSelection; });
            m.Add("~C~opy", "Ctrl+C", null, "the selection to the clipboard").Do(Copy).When(delegate() { return HasSelection; });
            m.Add("~P~aste", "Ctrl+V", null, "the clipboard at the cursor").Do(delegate() { Paste(TextClipboard.Get()); }).When(delegate() { return !ReadOnly; });
            m.Separator();
            m.Add("Select ~A~ll", "Ctrl+A", null, "the whole text").Do(SelectAll);
            return m;
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            Rect r = Inner;
            if (e.Mouse == MouseKind.WheelUp) {
                TopL = HasFolds ? VisMove(TopL, -3) : Math.Max(0, TopL - 3);
                TopSub = 0;
                return true;
            }
            if (e.Mouse == MouseKind.WheelDown) {
                TopL = HasFolds ? VisMove(TopL, 3) : Math.Max(0, Math.Min(Lines.Count - 1, TopL + 3));
                TopSub = 0;
                return true;
            }
            if (_drag == EditorDrag.Overview) {
                if (e.Mouse == MouseKind.Release) {
                    _drag = EditorDrag.None;
                    App.Capture = null;
                } else {
                    OverviewDrag(e.Y - r.Y);
                }
                return true;
            }
            if (!r.Contains(e.X, e.Y) && _drag != EditorDrag.Select) {
                return false;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && OverviewWidth > 0 && e.X >= TextArea.X + TextArea.W) {
                _drag = EditorDrag.Overview;
                App.Capture = this;
                OverviewPress(e.Y - r.Y);
                return true;
            }
            int l, from, to;
            bool onText = RowAt(e.Y - r.Y, out l, out from, out to);
            int left = Options.WordWrap ? ColOf(Lines[l], from) : LeftCol;
            int c = IdxOf(Lines[l], Math.Max(0, e.X - TextArea.X) + left);
            if (Options.WordWrap) {
                c = Math.Max(from, Math.Min(c, to));
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && HasBreakMargin && e.X < r.X + 2 && onText && from == 0) {
                BreakClick(l);
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0) {
                bool dbl = e.Clicks >= 2;
                ColSel = false;                 // a click ends a column selection
                MoveTo(l, c, e.Shift);
                if (dbl) {
                    SelectWord();
                    return true;
                }
                if (!e.Shift) {
                    AnchorL = CurL;             // Shift+click keeps the anchor MoveTo set: the selection grows to the click
                    AnchorC = CurC;
                }
                _drag = EditorDrag.Select;
                App.Capture = this;
                return true;
            }
            if (e.Mouse == MouseKind.Drag && _drag == EditorDrag.Select) {
                if (e.Y < r.Y || e.Y >= r.Y + r.H) {
                    // dragged above or below the window: the selection grows one line past the shown ones (not to the end)
                    int edge, ef, et;
                    RowAt(e.Y < r.Y ? 0 : r.H - 1, out edge, out ef, out et);
                    l = HasFolds ? VisStep(edge, e.Y < r.Y ? -1 : 1) : Math.Max(0, Math.Min(Lines.Count - 1, edge + (e.Y < r.Y ? -1 : 1)));
                    c = e.Y < r.Y ? 0 : Lines[l].Length;
                }
                CurL = l;
                CurC = Math.Min(c, Lines[l].Length);
                ScrollToCursor();
                return true;
            }
            if (e.Mouse == MouseKind.Release && _drag == EditorDrag.Select) {
                _drag = EditorDrag.None;
                App.Capture = null;
                return true;
            }
            return true;
        }
    }
}
