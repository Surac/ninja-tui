// The editor window around an EditorBox (EditorBox.cs), and the types both use.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>One reversible change of the text.</summary>
    sealed class UndoStep {
        /// <summary>True: Text was inserted at (L, C); false: Text was deleted from (L, C)</summary>
        public bool Insert;
        public int L;
        public int C;
        public string Text;
        public int Group;
        /// <summary>Cursor before the change</summary>
        public int CurL;
        public int CurC;
    }

    /// <summary>How a file is stored: shared by all views of one text, set from the file and from .editorconfig.</summary>
    public sealed class FileFormat {
        /// <summary>One of TextEncoding.Names</summary>
        public string Encoding { get; set; } = "utf-8";
        /// <summary>"\n", "\r\n" or "\r"</summary>
        public string LineEnd { get; set; } = "\n";
        /// <summary>1: Save makes sure the text ends with a line end, 0: without one, -1: as it is</summary>
        public int FinalNewline { get; set; } = -1;
        /// <summary>Save removes spaces and tabs at the line ends</summary>
        public bool TrimTrailing { get; set; }
        /// <summary>Write time of the file when it was last loaded or saved (UTC)</summary>
        public DateTime DiskTime { get; set; }

        /// <summary>True for the defaults (UTF-8, LF): nothing worth showing.</summary>
        public bool IsDefault {
            get { return Encoding == "utf-8" && LineEnd == "\n"; }
        }

        /// <summary>Short text for the status bar, for example "UTF-8 CRLF".</summary>
        public string Label {
            get { return Encoding.ToUpperInvariant() + " " + (LineEnd == "\r\n" ? "CRLF" : LineEnd == "\r" ? "CR" : "LF"); }
        }
    }

    /// <summary>Options shared by all editors.</summary>
    public sealed class EditorOptions {
        /// <summary>A copy for one file (EditorConfig changes tab and indent settings of a single file only).</summary>
        public EditorOptions Clone() {
            return (EditorOptions)MemberwiseClone();
        }

        /// <summary>Columns between tab stops.</summary>
        public int TabSize { get; set; } = 8;
        /// <summary>Tab inserts spaces up to the next tab stop</summary>
        public bool UseTabs { get; set; } = false;
        /// <summary>Columns of one indent level.</summary>
        public int IndentSize { get; set; } = 4;
        /// <summary>Enter indents the new line like the line above.</summary>
        public bool AutoIndent { get; set; } = true;
        /// <summary>Syntax colors on.</summary>
        public bool Highlight { get; set; } = true;
        /// <summary>Undo takes back a run of edits of the same kind in one step.</summary>
        public bool GroupUndo { get; set; } = true;
        /// <summary>The selection stays when the cursor moves (Borland persistent blocks).</summary>
        public bool PersistentBlocks { get; set; } = false;
        /// <summary>A gutter with line numbers left of the text</summary>
        public bool LineNumbers { get; set; } = true;
        /// <summary>Long lines continue on the next screen rows</summary>
        public bool WordWrap { get; set; } = false;
        /// <summary>Spaces as a middle dot, tabs as an arrow, line ends as ↵ (also inside a selection)</summary>
        public bool ShowWhitespace { get; set; } = false;
        /// <summary>Typing ( [ { " ' adds the closing character; the matching bracket is marked</summary>
        public bool AutoPairs { get; set; } = true;
        /// <summary>A column ruler above the text</summary>
        public bool Ruler { get; set; } = false;
        /// <summary>A thin vertical line on every indent level of the leading blanks (blank lines take the smaller level of their neighbours)</summary>
        public bool IndentGuides { get; set; } = false;
        /// <summary>Column of the wrap guide, a vertical line where lines should end (0: none)</summary>
        public int WrapGuide { get; set; } = 0;
        /// <summary>Word wrap breaks at the wrap guide (when one is set) instead of the window edge</summary>
        public bool WrapAtGuide { get; set; } = true;
        /// <summary>Tab after a word part completes it from the language service (snippets, keywords, symbols, words)</summary>
        public bool TabComplete { get; set; } = true;

        /// <summary>
        /// The options a user sets, as key=value lines for a settings file: tab_size, indent_size, use_tabs, wrap_guide,
        /// line_numbers, word_wrap, whitespace, ruler, indent_guides, auto_indent, auto_pairs, tab_complete.
        /// </summary>
        public void ToSettings(List<string> into) {
            into.Add("tab_size=" + TabSize.ToString(CultureInfo.InvariantCulture));
            into.Add("indent_size=" + IndentSize.ToString(CultureInfo.InvariantCulture));
            into.Add("use_tabs=" + (UseTabs ? "true" : "false"));
            into.Add("wrap_guide=" + WrapGuide.ToString(CultureInfo.InvariantCulture));
            into.Add("line_numbers=" + (LineNumbers ? "true" : "false"));
            into.Add("word_wrap=" + (WordWrap ? "true" : "false"));
            into.Add("whitespace=" + (ShowWhitespace ? "true" : "false"));
            into.Add("ruler=" + (Ruler ? "true" : "false"));
            into.Add("indent_guides=" + (IndentGuides ? "true" : "false"));
            into.Add("auto_indent=" + (AutoIndent ? "true" : "false"));
            into.Add("auto_pairs=" + (AutoPairs ? "true" : "false"));
            into.Add("tab_complete=" + (TabComplete ? "true" : "false"));
        }

        /// <summary>Takes one setting written by ToSettings; false for an unknown key (a bad number is skipped).</summary>
        public bool SetSetting(string key, string value) {
            int n;
            bool num = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            bool on = value == "true";
            switch (key) {
                case "tab_size": if (num) { TabSize = Math.Max(1, Math.Min(16, n)); } return true;
                case "indent_size": if (num) { IndentSize = Math.Max(1, Math.Min(16, n)); } return true;
                case "use_tabs": UseTabs = on; return true;
                case "wrap_guide": if (num) { WrapGuide = Math.Max(0, n); } return true;
                case "line_numbers": LineNumbers = on; return true;
                case "word_wrap": WordWrap = on; return true;
                case "whitespace": ShowWhitespace = on; return true;
                case "ruler": Ruler = on; return true;
                case "indent_guides": IndentGuides = on; return true;
                case "auto_indent": AutoIndent = on; return true;
                case "auto_pairs": AutoPairs = on; return true;
                case "tab_complete": TabComplete = on; return true;
            }
            return false;
        }
    }

    /// <summary>Search settings (shared by Find, Replace and Search again).</summary>
    public sealed class SearchOptions {
        /// <summary>The text to find.</summary>
        public string Find { get; set; } = "";
        /// <summary>The new text (Replace).</summary>
        public string Replace { get; set; } = "";
        /// <summary>Upper and lower case must match.</summary>
        public bool CaseSensitive { get; set; }
        /// <summary>Only whole words match.</summary>
        public bool WholeWords { get; set; }
        /// <summary>Find is a regular expression.</summary>
        public bool Regex { get; set; }
        /// <summary>Search towards the start.</summary>
        public bool Backward { get; set; }
        /// <summary>Start at the cursor (else at the start or end of the text).</summary>
        public bool FromCursor { get; set; } = true;
        /// <summary>The search is a replace.</summary>
        public bool IsReplace { get; set; }
        /// <summary>Ask before each replacement.</summary>
        public bool PromptOnReplace { get; set; } = true;
        /// <summary>Replace every match, not only the next one.</summary>
        public bool ReplaceAll { get; set; }
    }

    /// <summary>The editor window: a shell around an EditorBox (frame, title, scroll bars, the save question, split views).</summary>
    public class EditorWindow : Window, ISplitView {
        readonly SplitBox _split;

        /// <summary>The box that holds the editor or, split, two views of the text, laid out to the window's size.</summary>
        public SplitBox Splitter {
            get {
                int ruler = InnerTop;
                Rect r = Inner;
                _split.App = App;
                _split.Bounds = new Rect(r.X, r.Y - ruler, r.W, r.H + ruler);
                _split.Arrange();
                return _split;
            }
        }

        /// <summary>The editor with the keys, laid out to the window's size.</summary>
        public EditorBox Box {
            get { return (EditorBox)Splitter.Current; }
        }

        /// <summary>The box of a window, for calls that take an EditorBox.</summary>
        public static implicit operator EditorBox(EditorWindow w) {
            return w == null ? null : w.Box;
        }

        /// <summary>Empty editor.</summary>
        public EditorWindow(UiApp app, EditorOptions options) {
            App = app;
            EditorBox first = new EditorBox(app, options);
            first.Host = this;
            first.Named += delegate() { Title = first.FileName; };
            _split = new SplitBox(first);
            _split.Host = this;
            Title = "untitled.txt";
            ColorRole = "edit";
            UseTheme(app.Theme);
            HelpContext = "window:edit";
            VBar = true;
            HBar = true;
        }

        /// <summary>The ruler row above the text.</summary>
        public override int InnerTop {
            get { return _split != null && ((EditorBox)_split.Current).Options.Ruler && Bounds.H > 6 ? 1 : 0; }
        }

        /// <summary>The open views of this text (this one and its split views, in window order).</summary>
        public List<EditorWindow> Views() {
            List<EditorWindow> l = new List<EditorWindow>();
            if (App != null) {
                for (int i = 0; i < App.Windows.Count; i++) {
                    EditorWindow v = App.Windows[i] as EditorWindow;
                    if (v != null && v.Lines == Lines) {
                        l.Add(v);
                    }
                }
            }
            if (!l.Contains(this)) {
                l.Add(this);
            }
            return l;
        }

        /// <summary>
        /// Makes another editor a second view of this text (split editor): the same lines, undo and save state, its
        /// own cursor and scroll position.
        /// </summary>
        public void ShareWith(EditorWindow other) {
            Box.ShareWith(other.Box);
            other.Title = Title;
            other.TabTitle = TabTitle;
        }

        /// <summary>Asks to save a modified file before closing (not while another view of it stays open).</summary>
        public override bool CanClose() {
            if (!Modified || ReadOnly || Views().Count > 1) {
                return true;
            }
            int r = App.MessageBox("Unsaved changes", "Save the changes to " + (FileName != null ? System.IO.Path.GetFileName(FileName) : Title) + "?", "~S~ave", "~D~on't save", "Cancel");
            if (r == 0) {
                if (FileName == null) {
                    string f = FileDialog.Ask(App, "Save File As", "", true);
                    if (f == null) {
                        return false;
                    }
                    FileName = f;
                    Title = f;
                }
                return Save();
            }
            return r == 1;
        }

        /// <inheritdoc/>
        public override void Resized() {
            Box.Laid();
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
        public override void DrawContent(Screen s) {
            Splitter.DrawState(s);
        }

        /// <summary>Line:column and the modified mark on the bottom frame.</summary>
        public override void DrawFrameExtras(Screen s) {
            byte fa = Active ? FrameAttr : FrameIdleAttr;
            string pos = " " + (CurL + 1) + ":" + (ColOf(Lines[CurL], CurC) + 1) + " ";
            int y = Bounds.Y + Bounds.H - 1;
            if (Modified) {
                s.Put(Bounds.X + 2, y, '*', fa);
            }
            s.Text(Bounds.X + 4, y, pos, fa);
            if (ReadOnly) {
                s.Text(Bounds.X + 6 + pos.Length, y, " read-only ", fa);
            }
        }

        /// <summary>The text lines (shared by all views of the text).</summary>
        public List<string> Lines {
            get { return Box.Lines; }
            set { Box.Lines = value; }
        }

        /// <summary>Null: unnamed</summary>
        public string FileName {
            get { return Box.FileName; }
            set { Box.FileName = value; }
        }

        /// <summary>Shared by all views of the text</summary>
        public FileFormat Format {
            get { return Box.Format; }
            set { Box.Format = value; }
        }

        /// <summary>The text cannot be changed.</summary>
        public bool ReadOnly {
            get { return Box.ReadOnly; }
            set { Box.ReadOnly = value; }
        }

        /// <summary>Shown in an empty editor (the application's first steps); null: nothing</summary>
        public static ref string[] EmptyHint {
            get { return ref EditorBox.EmptyHint; }
        }

        /// <summary>The language module: colours, breakpoint margin, folding (through its LanguageService)</summary>
        public SourceKind Kind {
            get { return Box.Kind; }
            set { Box.Kind = value; }
        }

        /// <summary>The kind of text; setting it picks the first module of that kind.</summary>
        public Lang Language {
            get { return Box.Language; }
            set { Box.Language = value; }
        }

        /// <summary>Cursor line (0-based).</summary>
        public int CurL {
            get { return Box.CurL; }
            set { Box.CurL = value; }
        }

        /// <summary>Cursor column (0-based, in characters).</summary>
        public int CurC {
            get { return Box.CurC; }
            set { Box.CurC = value; }
        }

        /// <summary>First visible line.</summary>
        public int TopL {
            get { return Box.TopL; }
            set { Box.TopL = value; }
        }

        /// <summary>With word wrap: first visible row of line TopL</summary>
        public int TopSub {
            get { return Box.TopSub; }
            set { Box.TopSub = value; }
        }

        /// <summary>First visible column (horizontal scroll).</summary>
        public int LeftCol {
            get { return Box.LeftCol; }
            set { Box.LeftCol = value; }
        }

        /// <summary>Selection anchor (-1: no selection)</summary>
        public int AnchorL {
            get { return Box.AnchorL; }
            set { Box.AnchorL = value; }
        }

        /// <summary>Selection anchor column.</summary>
        public int AnchorC {
            get { return Box.AnchorC; }
            set { Box.AnchorC = value; }
        }

        /// <summary>Overwrite mode instead of insert mode.</summary>
        public bool Overwrite {
            get { return Box.Overwrite; }
            set { Box.Overwrite = value; }
        }

        /// <summary>The editor settings (shared by all editor windows of the program).</summary>
        public EditorOptions Options {
            get { return Box.Options; }
            set { Box.Options = value; }
        }

        /// <summary>Line (0-based) has a breakpoint</summary>
        public Func<int, bool> IsBreakLine {
            get { return Box.IsBreakLine; }
            set { Box.IsBreakLine = value; }
        }

        /// <summary>Click into the breakpoint margin of a line (0-based); null: no margin</summary>
        public Action<int> BreakClick {
            get { return Box.BreakClick; }
            set { Box.BreakClick = value; }
        }

        /// <summary>Enter in a read-only text: the line (0-based), e.g. a dump jumping to the source</summary>
        public event Action<int> LineEnter {
            add { ((EditorBox)_split.First).LineEnter += value; }
            remove { ((EditorBox)_split.First).LineEnter -= value; }
        }

        /// <summary>Execution point</summary>
        public int ExecLine {
            get { return Box.ExecLine; }
            set { Box.ExecLine = value; }
        }

        /// <summary>Last compiler error</summary>
        public int ErrorLine {
            get { return Box.ErrorLine; }
            set { Box.ErrorLine = value; }
        }

        /// <summary>Its message, shown after the end of the line</summary>
        public string ErrorText {
            get { return Box.ErrorText; }
            set { Box.ErrorText = value; }
        }

        /// <summary>True when the text has changes that are not saved (all views of a text share it).</summary>
        public bool Modified {
            get { return Box.Modified; }
            set { Box.Modified = value; }
        }

        /// <summary>Colors and folds the text (in all its views) as another language; the folds of the old one open.</summary>
        public void SetLanguage(SourceKind k) {
            Box.SetLanguage(k);
        }

        /// <summary>Vertical scroll bar: lines of the file.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            Box.VScroll(out total, out top, out visible);
        }

        /// <summary>Scrolls by the vertical bar (the cursor stays where it is).</summary>
        public override void SetVTop(int top) {
            Box.SetVTop(top);
        }

        /// <summary>Horizontal scroll bar: the longest line (with word wrap everything is in view).</summary>
        public override void HScroll(out int total, out int left, out int visible) {
            Box.HScroll(out total, out left, out visible);
        }

        /// <summary>Scrolls by the horizontal bar.</summary>
        public override void SetHLeft(int left) {
            Box.SetHLeft(left);
        }

        /// <summary>Loads a file (a missing file gives an empty buffer with that name).</summary>
        public void Load(string path) {
            Box.Load(path);
        }

        /// <summary>Reads the file again with a chosen encoding (the bytes on the disk are not changed); false without a file.</summary>
        public bool ReloadAs(string enc) {
            return Box.ReloadAs(enc);
        }

        /// <summary>True when the file was changed on disk since it was loaded or saved.</summary>
        public bool ChangedOnDisk {
            get { return Box.ChangedOnDisk; }
        }

        /// <summary>Reads the file again, the cursor stays where it was as far as the new text allows.</summary>
        public void Reload() {
            Box.Reload();
        }

        /// <summary>The bytes Save writes: trailing blanks and the final line end as configured, line ends and encoding of the file.</summary>
        public byte[] FileBytes() {
            return Box.FileBytes();
        }

        /// <summary>Replaces the whole text (no undo: the old undo steps, which fit only the old text, are dropped).</summary>
        public void SetText(string text) {
            Box.SetText(text);
        }

        /// <summary>The whole text with LF line ends.</summary>
        public string GetText() {
            return Box.GetText();
        }

        /// <summary>Writes the file; false with a message on failure.</summary>
        public bool Save() {
            return Box.Save();
        }

        /// <summary>Screen column of a character index in a line (tabs expanded).</summary>
        public int ColOf(string s, int idx) {
            return Box.ColOf(s, idx);
        }

        /// <summary>Character index at a screen column.</summary>
        public int IdxOf(string s, int col) {
            return Box.IdxOf(s, col);
        }

        /// <summary>True when a selection exists.</summary>
        public bool HasSelection {
            get { return Box.HasSelection; }
        }

        /// <summary>Start and end of the selection, ordered.</summary>
        public void SelRange(out int l1, out int c1, out int l2, out int c2) {
            Box.SelRange(out l1, out c1, out l2, out c2);
        }

        /// <summary>
        /// Text position under a screen cell (line, column); margin: the cell is in the breakpoint margin. False when
        /// the cell is outside the text area.
        /// </summary>
        public bool PosAt(int x, int y, out int line, out int col, out bool margin) {
            return Box.PosAt(x, y, out line, out col, out margin);
        }

        /// <summary>True when a text position lies inside the selection.</summary>
        public bool InSelection(int line, int col) {
            return Box.InSelection(line, col);
        }

        /// <summary>Selected text ("" without selection).</summary>
        public string SelectedText() {
            return Box.SelectedText();
        }

        /// <summary>Word under the cursor (for Ctrl+F1 and Find).</summary>
        public string WordAtCursor() {
            return Box.WordAtCursor();
        }

        /// <summary>Inserts text with undo; the cursor moves behind it.</summary>
        public void Insert(string text, string kind) {
            Box.Insert(text, kind);
        }

        /// <summary>Deletes a range with undo; the cursor goes to its start.</summary>
        public void Delete(int l1, int c1, int l2, int c2, string kind) {
            Box.Delete(l1, c1, l2, c2, kind);
        }

        /// <summary>Reverses the last group of changes.</summary>
        public void Undo() {
            Box.Undo();
        }

        /// <summary>Repeats the last undone group.</summary>
        public void Redo() {
            Box.Redo();
        }

        /// <summary>Deletes the selection (if any); true when something was deleted.</summary>
        public bool DeleteSelection() {
            return Box.DeleteSelection();
        }

        /// <summary>Copies the selection.</summary>
        public void Copy() {
            Box.Copy();
        }

        /// <summary>Copies and deletes the selection.</summary>
        public void Cut() {
            Box.Cut();
        }

        /// <summary>Inserts the clipboard (replacing the selection).</summary>
        public void Paste(string text) {
            Box.Paste(text);
        }

        /// <summary>Selects the whole text (Ctrl+A).</summary>
        public void SelectAll() {
            Box.SelectAll();
        }

        /// <summary>Moves the cursor; with select the selection grows, otherwise it ends.</summary>
        public void MoveTo(int l, int c, bool select) {
            Box.MoveTo(l, c, select);
        }

        /// <summary>True when the editor shows a breakpoint margin (source languages with a click handler).</summary>
        public bool HasBreakMargin {
            get { return Box.HasBreakMargin; }
        }

        /// <summary>Columns of the gutter: breakpoint margin and line numbers (0 when both are off).</summary>
        public int GutterWidth {
            get { return Box.GutterWidth; }
        }

        /// <summary>
        /// Character indices where the screen rows of a line start: several with word wrap (breaking after blanks
        /// where possible), else only 0.
        /// </summary>
        public List<int> RowStarts(string s, int width) {
            return Box.RowStarts(s, width);
        }

        /// <summary>The part of the interior that shows text (right of the gutter).</summary>
        public Rect TextArea {
            get { return Box.TextArea; }
        }

        /// <summary>Keeps the cursor inside the window (not before the window has its size: Resized does it then).</summary>
        public void ScrollToCursor() {
            Box.ScrollToCursor();
        }

        /// <summary>Shows a line near the middle of the window (jumps from messages and the debugger).</summary>
        public void GotoLine(int l, int c) {
            Box.GotoLine(l, c);
        }

        /// <summary>A column selection is active.</summary>
        public bool ColSel {
            get { return Box.ColSel; }
            set { Box.ColSel = value; }
        }

        /// <summary>Marked lines (Alt+K), they move with the text</summary>
        public HashSet<int> Bookmarks {
            get { return Box.Bookmarks; }
        }

        /// <summary>Alt+K: sets or removes the bookmark of the cursor line.</summary>
        public void ToggleBookmark() {
            Box.ToggleBookmark();
        }

        /// <summary>Alt+. and Alt+,: the cursor goes to the next (or previous) bookmark, round the end.</summary>
        public void GotoBookmark(int dir) {
            Box.GotoBookmark(dir);
        }

        /// <summary>True while any fold exists.</summary>
        public bool HasFolds {
            get { return Box.HasFolds; }
        }

        /// <summary>True when a fold hides the line.</summary>
        public bool Hidden(int l) {
            return Box.Hidden(l);
        }

        /// <summary>
        /// The last line of the foldable block that line l opens; -1 when it opens none. The language service decides
        /// (LanguageService.BlockEnd).
        /// </summary>
        public int BlockEnd(int l) {
            return Box.BlockEnd(l);
        }

        /// <summary>The language service of the text's kind (LanguageServices.For).</summary>
        public LanguageService Service {
            get { return Box.Service; }
        }

        /// <summary>The fold at the cursor line or the nearest block around it: folds it, or opens it when it is folded.</summary>
        public void ToggleFold() {
            Box.ToggleFold();
        }

        /// <summary>Folds every block that is not inside another one.</summary>
        public void FoldAll() {
            Box.FoldAll();
        }

        /// <summary>Opens every fold.</summary>
        public void UnfoldAll() {
            Box.UnfoldAll();
        }

        /// <summary>
        /// Edit &gt; Select next occurrence (Alt+;): with no selection the word under the cursor is selected; with one the next
        /// place (wrapping around) where the same text stands is selected, so typing replaces it.
        /// </summary>
        public void SelectNextOccurrence() {
            Box.SelectNextOccurrence();
        }

        /// <summary>True for a character of a word (letters, digits, _ and $).</summary>
        public static bool IsWordChar(char c) {
            return EditorBox.IsWordChar(c);
        }

        /// <summary>
        /// Alt+/: completes the word before the cursor with a word that starts the same way in this text or in another open
        /// one (the nearest first); each further press takes the next candidate, then the typed word again.
        /// </summary>
        public void CompleteWord() {
            Box.CompleteWord();
        }

        /// <summary>
        /// Ctrl+Space: a list of what completes the word before the cursor (snippets, keywords, symbols and words, from the
        /// language service) below the cursor; the chosen one replaces the typed part, a snippet is expanded.
        /// </summary>
        public void CompleteList() {
            Box.CompleteList();
        }

        /// <summary>The word part left of the cursor and the column it starts at ("" when the cursor is not after a word character).</summary>
        public string PrefixAtCursor(out int start) {
            return Box.PrefixAtCursor(out start);
        }

        /// <summary>The identifier (letters, digits, _ and $) under or left of the cursor ("" when there is none), for Go to definition and Find references.</summary>
        public string NameAtCursor() {
            return Box.NameAtCursor();
        }

        /// <summary>Replaces the word part from column st to the cursor with an item (a snippet is expanded).</summary>
        public void TakeCompletion(CompletionItem item, int st) {
            Box.TakeCompletion(item, st);
        }

        /// <summary>
        /// The words that complete prefix (typed in the cursor line from column st): this text from the cursor line
        /// outwards, then the other open texts.
        /// </summary>
        public List<string> CompletionWords(string prefix, int st) {
            return Box.CompletionWords(prefix, st);
        }

        /// <summary>Replaces the text from column st to the cursor with a snippet body and puts the cursor on its first place.</summary>
        public void ExpandSnippet(int st, string body) {
            Box.ExpandSnippet(st, body);
        }

        /// <summary>
        /// Indents (dir 1) or unindents (-1) the selected lines (or the current line).
        /// Edit → Indent/Outdent lines: the cursor line or the selected lines one indentation step right or left.
        /// </summary>
        public void ShiftLines(int dir) {
            Box.ShiftLines(dir);
        }

        /// <summary>The line comment of the file's language ("" when it has none).</summary>
        public string LineComment() {
            return Box.LineComment();
        }

        /// <summary>
        /// Edit → Toggle line comment: when every non-empty line of the cursor line or the selection starts with the
        /// language's comment, the comments go; else every non-empty line gets one in front of its text.
        /// </summary>
        public void ToggleComment() {
            Box.ToggleComment();
        }

        /// <summary>Finds the next match from the cursor; selects it and returns true.</summary>
        public bool Find(SearchOptions o, bool fromStart) {
            return Box.Find(o, fromStart);
        }

        /// <summary>Regular expression for the search settings (null with a message when invalid).</summary>
        public Regex MakeRegex(SearchOptions o) {
            return Box.MakeRegex(o);
        }

        /// <summary>Replaces the selected match (which Find selected) with the replacement text.</summary>
        public void ReplaceSelection(SearchOptions o) {
            Box.ReplaceSelection(o);
        }

        /// <summary>Cursor position, changed mark and read-only mark for the status bar.</summary>
        public override string StatusInfo() {
            return Box.StatusInfo();
        }

        /// <summary>
        /// The status bar parts of an edit window, like other editors show them (rightmost first): position and
        /// selection, state, line ends, encoding, language, indentation and the size of the text; a click on a part
        /// changes it (go to line, line ends, encoding, language, editor options).
        /// </summary>
        public override void StatusSegments(List<StatusSegment> into, Theme t) {
            Box.StatusSegments(into, t);
        }

        /// <summary>The status bar name of an encoding.</summary>
        public static string EncodingLabel(string enc) {
            return EditorBox.EncodingLabel(enc);
        }

        /// <summary>Above this many lines the editor works in large-file mode</summary>
        public const int LargeLines = EditorBox.LargeLines;

        /// <summary>Large-file mode: lines above the view scanned for the highlight state</summary>
        public const int LargeScanWindow = EditorBox.LargeScanWindow;
    }
}
