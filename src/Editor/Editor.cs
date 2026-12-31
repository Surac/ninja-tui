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
        /// <summary>Semantic colours over the syntax colours, where a program provides them.</summary>
        public bool Semantic { get; set; } = true;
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
        /// <summary>A reduced view of the whole text at the right, in place of the vertical scroll bar</summary>
        public bool Overview { get; set; } = false;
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
        /// line_numbers, word_wrap, whitespace, overview, ruler, indent_guides, auto_indent, auto_pairs, tab_complete.
        /// </summary>
        public void ToSettings(List<string> into) {
            into.Add("tab_size=" + TabSize.ToString(CultureInfo.InvariantCulture));
            into.Add("indent_size=" + IndentSize.ToString(CultureInfo.InvariantCulture));
            into.Add("use_tabs=" + (UseTabs ? "true" : "false"));
            into.Add("wrap_guide=" + WrapGuide.ToString(CultureInfo.InvariantCulture));
            into.Add("line_numbers=" + (LineNumbers ? "true" : "false"));
            into.Add("word_wrap=" + (WordWrap ? "true" : "false"));
            into.Add("whitespace=" + (ShowWhitespace ? "true" : "false"));
            into.Add("overview=" + (Overview ? "true" : "false"));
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
                case "overview": Overview = on; return true;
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
        /// <summary>\n, \t, \r and \\ in the text to find and in the new text stand for the character (without
        /// Regex; an expression knows them by itself).</summary>
        public bool Extended { get; set; }
        /// <summary>Replace all, count and mark only look inside the selection.</summary>
        public bool InSelection { get; set; }
        /// <summary>A search that reaches the end of the text goes on at the start (backward: at the end).</summary>
        public bool Wrap { get; set; }

        /// <summary>True when a match can cross a line end: the text to find holds one.</summary>
        public bool SpansLines {
            get { return Find.IndexOf('\n') >= 0 || (Regex || Extended) && Find.IndexOf("\\n", System.StringComparison.Ordinal) >= 0; }
        }

        /// <summary>A text with \n, \t, \r and \\ turned into the characters; other backslashes stay.</summary>
        public static string Unescape(string text) {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length) {
                    char n = text[i + 1];
                    if (n == 'n' || n == 't' || n == 'r' || n == '\\') {
                        sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n == 'r' ? '\r' : '\\');
                        i++;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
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
    public class EditorWindow : Window, ISplitView, IBackedUp {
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
        /// <summary>The first view, laid into the window: where the program sets up what it shows and listens.</summary>
        public EditorBox Box {
            get { return (EditorBox)Splitter.First; }
        }

        /// <summary>The view with the keys, laid into the window: what the commands act on.</summary>
        public EditorBox Current {
            get { return (EditorBox)Splitter.Current; }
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

        /// <summary>The file's name (the title while it has none).</summary>
        public string DocumentName {
            get { return Current.FileName != null ? System.IO.Path.GetFileName(Current.FileName) : Title; }
        }

        /// <inheritdoc/>
        public string DocumentPath {
            get { return Current.FileName; }
        }

        /// <summary>The text has changes that are not saved (never when it is read-only).</summary>
        public bool Modified {
            get { return Current.Modified && !Current.ReadOnly; }
        }

        /// <inheritdoc/>
        public long Revision {
            get { return Current.Revision; }
        }

        /// <summary>The bytes saving would write.</summary>
        public virtual byte[] BackupData() {
            return Current.FileBytes();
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
                    if (v != null && v.Current.Lines == Current.Lines) {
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
            Current.ShareWith(other.Current);
            other.Title = Title;
            other.TabTitle = TabTitle;
        }

        /// <summary>Asks to save a modified file before closing (not while another view of it stays open).</summary>
        public override bool CanClose() {
            if (!Current.Modified || Current.ReadOnly || Views().Count > 1) {
                return true;
            }
            int r = App.MessageBox("Unsaved Changes", "Save the changes to " + (Current.FileName != null ? System.IO.Path.GetFileName(Current.FileName) : Title) + "?", "~S~ave", "~D~on't Save", "Cancel");
            if (r == 0) {
                if (Current.FileName == null) {
                    string f = FileDialog.Ask(App, "Save File As", "", true);
                    if (f == null) {
                        return false;
                    }
                    Current.FileName = f;
                    Title = f;
                }
                return Current.Save();
            }
            return r == 1;
        }

        /// <inheritdoc/>
        public override void Resized() {
            Current.Laid();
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
            string pos = " " + (Current.CurL + 1) + ":" + (Current.ColOf(Current.Lines[Current.CurL], Current.CurC) + 1) + " ";
            int y = Bounds.Y + Bounds.H - 1;
            if (Current.Modified) {
                s.Put(Bounds.X + 2, y, '*', fa);
            }
            s.Text(Bounds.X + 4, y, pos, fa);
            if (Current.ReadOnly) {
                s.Text(Bounds.X + 6 + pos.Length, y, " read-only ", fa);
            }
        }

        /// <summary>Vertical scroll bar: lines of the file.</summary>
        public override void VScroll(out int total, out int top, out int visible) {
            Current.VScroll(out total, out top, out visible);
        }

        /// <summary>Scrolls by the vertical bar (the cursor stays where it is).</summary>
        public override void SetVTop(int top) {
            Current.SetVTop(top);
        }

        /// <summary>Horizontal scroll bar: the longest line (with word wrap everything is in view).</summary>
        public override void HScroll(out int total, out int left, out int visible) {
            Current.HScroll(out total, out left, out visible);
        }

        /// <summary>Scrolls by the horizontal bar.</summary>
        public override void SetHLeft(int left) {
            Current.SetHLeft(left);
        }

        /// <summary>Cursor position, changed mark and read-only mark for the status bar.</summary>
        public override string StatusInfo() {
            return Current.StatusInfo();
        }

        /// <summary>
        /// The status bar parts of an edit window, like other editors show them (rightmost first): position and
        /// selection, state, line ends, encoding, language, indentation and the size of the text; a click on a part
        /// changes it (go to line, line ends, encoding, language, editor options).
        /// </summary>
        public override void StatusSegments(List<StatusSegment> into, Theme t) {
            Current.StatusSegments(into, t);
        }
    }
}
