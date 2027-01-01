// Searching beyond the next match (all matches, marks, typing to find, open files and folders) and the commands on
// whole lines, for any program with editor windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace NjTui {

    /// <summary>A match found in an open text or in a file.</summary>
    public sealed class FoundLine {
        /// <summary>The open editor that holds the text; null for a file that was not open.</summary>
        public EditorWindow Window { get; internal set; }
        /// <summary>The file, null for a text without one.</summary>
        public string Path { get; internal set; }
        /// <summary>The match.</summary>
        public SearchHit Hit { get; internal set; }
        /// <summary>The whole line the match starts on.</summary>
        public string Text { get; internal set; }
    }

    /// <summary>The search commands of the editor: count, mark, incremental search, search in open files and folders, line commands.</summary>
    public sealed class SearchCommands {
        /// <summary>Larger files are left out of a search in a folder.</summary>
        public static long MaxSearchFileBytes = 20 * 1000 * 1000;
        const int MaxFound = 10000;             // matches listed by one search in files

        readonly UiApp App;
        readonly SearchOptions Search;
        readonly List<string> SearchHistory;

        /// <summary>Opens the file of a match that is not open yet; the editor window, or null.</summary>
        public Func<string, EditorWindow> OpenPath { get; set; }

        /// <summary>The commands for an app, with the search settings and history it keeps.</summary>
        public SearchCommands(UiApp app, SearchOptions search, List<string> history) {
            App = app;
            Search = search;
            SearchHistory = history;
        }

        /// <summary>True when an editor window is active.</summary>
        bool HasEditor() {
            return App.ActiveEditor() != null;
        }

        /// <summary>Runs on the active editor, when there is one.</summary>
        void With(Action<EditorWindow> run) {
            EditorWindow e = App.ActiveEditor();
            if (e != null) {
                run(e);
            }
        }

        /// <summary>Registers the commands search.count, search.markall, search.unmark, search.incremental,
        /// search.findopen, search.findfiles, edit.lines and one per entry of LinesMenu.</summary>
        public void Register() {
            App.Command("search.count", delegate() { AllMatches(false); });
            App.Command("search.markall", delegate() { AllMatches(true); });
            App.Command("search.unmark", delegate() { With(delegate(EditorWindow e) { e.Current.ClearMarks(); }); });
            App.Command("search.incremental", delegate() { With(FindAsTyped); });
            App.Command("search.findopen", delegate() { FindInFiles(false); });
            App.Command("search.findfiles", delegate() { FindInFiles(true); });
            App.Command("edit.lines", delegate() { App.OpenPopup(LinesMenu(), Math.Max(0, App.Screen.CursorX - 2), App.Screen.CursorY, true); });
            Line("edit.duplines", delegate(EditorBox b) { b.DuplicateLines(); });
            Line("edit.linesup", delegate(EditorBox b) { b.MoveLines(-1); });
            Line("edit.linesdown", delegate(EditorBox b) { b.MoveLines(1); });
            Line("edit.dellines", delegate(EditorBox b) { b.DeleteLines(); });
            Line("edit.sortlines", delegate(EditorBox b) { b.SortLines(false); });
            Line("edit.sortlinesdesc", delegate(EditorBox b) { b.SortLines(true); });
            Line("edit.removeempty", delegate(EditorBox b) { b.RemoveEmptyLines(); });
            Line("edit.removeduplicates", delegate(EditorBox b) { b.RemoveDuplicateLines(); });
            Line("edit.trimends", delegate(EditorBox b) { b.TrimLineEnds(); });
            Line("edit.uppercase", delegate(EditorBox b) { b.ChangeCase(true); });
            Line("edit.lowercase", delegate(EditorBox b) { b.ChangeCase(false); });
            Line("edit.tabstospaces", delegate(EditorBox b) { b.TabsToSpaces(); });
            Line("edit.spacestotabs", delegate(EditorBox b) { b.SpacesToTabs(); });
        }

        /// <summary>A command on the text of the active editor.</summary>
        void Line(string command, Action<EditorBox> run) {
            App.Command(command, delegate() { With(delegate(EditorWindow e) { run(e.Current); }); });
        }

        /// <summary>The commands on whole lines: duplicate, move, remove, sort, case and blanks.</summary>
        public Menu LinesMenu() {
            return new Menu("~L~ines")
                .Add("~D~uplicate", "", "edit.duplines", "Put a copy of the line or the selected lines below").When(HasEditor, "No file is open")
                .Add("Move ~U~p", "Alt+Up", "edit.linesup", "Move the line or the selected lines one line up").When(HasEditor, "No file is open")
                .Add("Move Do~w~n", "Alt+Down", "edit.linesdown", "Move the line or the selected lines one line down").When(HasEditor, "No file is open")
                .Add("~R~emove", "", "edit.dellines", "Remove the line or the selected lines").When(HasEditor, "No file is open")
                .Separator()
                .Add("~S~ort", "", "edit.sortlines", "Sort the selected lines, else all").When(HasEditor, "No file is open")
                .Add("Sort D~e~scending", "", "edit.sortlinesdesc", "Sort the selected lines, else all, from the end").When(HasEditor, "No file is open")
                .Add("Remove E~m~pty Lines", "", "edit.removeempty", "Remove empty and blank lines").When(HasEditor, "No file is open")
                .Add("Remove Du~p~licates", "", "edit.removeduplicates", "Remove lines that stand above already").When(HasEditor, "No file is open")
                .Separator()
                .Add("~T~rim Line Ends", "", "edit.trimends", "Remove blanks and tabs at the line ends").When(HasEditor, "No file is open")
                .Add("Upper C~a~se", "", "edit.uppercase", "The selection or the word in upper case").When(HasEditor, "No file is open")
                .Add("~L~ower Case", "", "edit.lowercase", "The selection or the word in lower case").When(HasEditor, "No file is open")
                .Add("Ta~b~s to Spaces", "", "edit.tabstospaces", "Turn tabs into blanks").When(HasEditor, "No file is open")
                .Add("Spaces t~o~ Tabs", "", "edit.spacestotabs", "Turn leading blanks into tabs").When(HasEditor, "No file is open");
        }

        /// <summary>Counts or marks every match of the last search; asks for one when there is none.</summary>
        void AllMatches(bool mark) {
            EditorWindow e = App.ActiveEditor();
            if (e == null) {
                return;
            }
            if (Search.Find.Length == 0 && FindDialog.Ask(App, Search, false, e.Current.WordAtCursor(), SearchHistory, true, null) == DialogResult.Cancelled) {
                return;
            }
            int n = mark ? e.Current.MarkAll(Search) : e.Current.CountMatches(Search);
            App.Message = n + (n == 1 ? " match" : " matches") + " of \"" + Search.Find + "\"" + (mark ? " marked" : "");
        }

        /// <summary>A small dialog at the foot of the screen: the text is searched while the search text is typed; Enter
        /// keeps the place, Next goes to the next match, Esc returns to where the cursor was.</summary>
        void FindAsTyped(EditorWindow e) {
            EditorBox b = e.Current;
            int line = b.CurL, column = b.CurC;
            Dialog d = new Dialog("Incremental Search", 0, 0);
            int width = Math.Min(60, App.Screen.Width - 2);
            d.Center(width, 7, App);             // the controls take App and theme from the dialog; then it moves down
            d.Bounds = new Rect(App.Screen.Width - width - 1, Math.Max(1, App.Screen.Height - 9), width, 7);
            d.HelpContext = "menu:Find";
            InputLine find = new InputLine(3, 2, width - 6, "");
            d.Add(find);
            d.FocusOn(find);
            SearchOptions o = new SearchOptions();
            o.CaseSensitive = Search.CaseSensitive;
            o.Extended = Search.Extended;
            o.Wrap = true;
            Button next = new Button(3, 4, "~N~ext", 0);
            next.Click += delegate(object sender, EventArgs args) { b.Find(o, false); };
            d.Add(next);
            Button ok = new Button(13, 4, "OK", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(21, 4, "Cancel", 0));
            find.TextChanged += delegate(object sender, EventArgs args) {
                o.Find = find.Text;
                b.CurL = line;
                b.CurC = column;
                b.AnchorL = -1;
                if (o.Find.Length > 0 && !b.Find(o, false)) {
                    App.Message = "\"" + o.Find + "\" not found";
                }
            };
            App.Exec(d);
            if (d.Result == DialogResult.Cancelled) {
                b.CurL = line;
                b.CurC = column;
                b.AnchorL = -1;
                b.ScrollToCursor();
            } else if (o.Find.Length > 0) {
                Search.Find = o.Find;
            }
        }

        /// <summary>Every match of a search in the open editors.</summary>
        public List<FoundLine> FindInOpen(SearchOptions o) {
            List<FoundLine> found = new List<FoundLine>();
            HashSet<List<string>> seen = new HashSet<List<string>>();
            for (int i = 0; i < App.Windows.Count; i++) {
                EditorWindow w = App.Windows[i] as EditorWindow;
                if (w != null && seen.Add(w.Current.Lines)) {      // two views of one text are searched once
                    Collect(found, w, w.Current.FileName, w.Current, o);
                }
            }
            return found;
        }

        /// <summary>Every match of a search in the files of a folder and below that fit a mask ("*.c;*.h"; empty: all);
        /// hidden folders, large files and files with zero bytes are left out.</summary>
        public List<FoundLine> FindInFolder(string folder, string mask, SearchOptions o) {
            List<FoundLine> found = new List<FoundLine>();
            string[] masks = mask.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (masks.Length == 0) {
                masks = new string[] { "*" };
            }
            Stack<string> folders = new Stack<string>();
            folders.Push(folder);
            EditorBox box = new EditorBox(App, new EditorOptions());
            while (folders.Count > 0 && found.Count < MaxFound) {
                string at = folders.Pop();
                try {
                    FileSystem system = FileSystem.Of(at);
                    List<string> below = new List<string>();
                    List<FileSystemEntry> entries = system.List(at);
                    for (int i = 0; i < entries.Count; i++) {
                        if (entries[i].Folder) {
                            below.Add(Path.Combine(at, entries[i].Name));
                        }
                    }
                    below.Sort(StringComparer.Ordinal);
                    for (int i = below.Count - 1; i >= 0; i--) {
                        if (!Path.GetFileName(below[i]).StartsWith(".", StringComparison.Ordinal)) {
                            folders.Push(below[i]);
                        }
                    }
                    SortedSet<string> files = new SortedSet<string>(StringComparer.Ordinal);
                    for (int m = 0; m < masks.Length; m++) {
                        files.UnionWith(system.Files(at, masks[m]));
                    }
                    foreach (string f in files) {
                        if (found.Count >= MaxFound) {
                            break;
                        }
                        if (system.Length(f) > MaxSearchFileBytes || HasZeros(f)) {
                            continue;
                        }
                        box.Load(f);
                        Collect(found, null, f, box, o);
                    }
                } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) {
                    App.Message = ex.Message;
                }
            }
            return found;
        }

        /// <summary>True when the first bytes of a file hold a zero: not a text.</summary>
        static bool HasZeros(string file) {
            byte[] head = new byte[4096];
            using (Stream s = FileSystem.Of(file).OpenRead(file)) {
                int n = s.ReadAtLeast(head, head.Length, false);
                if (n >= 2 && (head[0] == 0xFF && head[1] == 0xFE || head[0] == 0xFE && head[1] == 0xFF)) {
                    return false;                       // UTF-16 with a mark
                }
                return Array.IndexOf(head, (byte)0, 0, n) >= 0;
            }
        }

        /// <summary>Adds the matches of one text.</summary>
        static void Collect(List<FoundLine> found, EditorWindow w, string path, EditorBox box, SearchOptions o) {
            List<SearchHit> hits = box.FindAll(o);
            for (int i = 0; hits != null && i < hits.Count && found.Count < MaxFound; i++) {
                FoundLine f = new FoundLine();
                f.Window = w;
                f.Path = path;
                f.Hit = hits[i];
                f.Text = box.Lines[hits[i].Line];
                found.Add(f);
            }
        }

        /// <summary>Search &gt; Find in open files or in a folder: asks, searches and lists the matches.</summary>
        void FindInFiles(bool folder) {
            EditorWindow e = App.ActiveEditor();
            string word = e == null ? "" : e.Current.WordAtCursor();
            if (FindDialog.Ask(App, Search, false, word, SearchHistory, true, null) == DialogResult.Cancelled || Search.Find.Length == 0) {
                return;
            }
            bool selection = Search.InSelection;
            Search.InSelection = false;                 // a search in files looks at whole files
            List<FoundLine> found = null;
            if (!folder) {
                found = FindInOpen(Search);
            } else {
                string file = e == null ? null : e.Current.FileName;
                string start = file != null ? Path.GetDirectoryName(Path.GetFullPath(file)) : Directory.GetCurrentDirectory();
                string where = App.InputBox("Find in Files", "~F~older", start);
                string mask = where == null ? null : App.InputBox("Find in Files", "~M~asks (such as *.c;*.h)", file != null && Path.HasExtension(file) ? "*" + Path.GetExtension(file) : "*");
                if (mask != null && !FileSystem.Of(where).FolderExists(where)) {
                    App.Message = "No folder " + where;
                } else if (mask != null) {
                    found = FindInFolder(where, mask, Search);
                }
            }
            Search.InSelection = selection;
            if (found != null) {
                ShowFound(found);
            }
        }

        /// <summary>A dialog with the matches; Enter goes to one.</summary>
        void ShowFound(List<FoundLine> found) {
            if (found.Count == 0) {
                App.Message = "\"" + Search.Find + "\" not found";
                return;
            }
            Dialog d = new Dialog("Search Results", 0, 0);
            int w = Math.Min(100, App.Screen.Width - 4);
            int h = Math.Min(30, App.Screen.Height - 4);
            d.Center(w, h, App);
            d.HelpContext = "menu:Find";
            ListBox list = new ListBox(2, 2, w - 4, h - 6);
            for (int i = 0; i < found.Count; i++) {
                FoundLine f = found[i];
                string where = f.Path != null ? Path.GetFileName(f.Path) : f.Window.TabTitle ?? f.Window.Title;
                list.Items.Add(where + ":" + (f.Hit.Line + 1).ToString(CultureInfo.InvariantCulture) + "  " + f.Text.Trim());
            }
            list.SelectedIndex = 0;
            list.ItemActivate += delegate(object sender, EventArgs args) { d.Close(DialogResult.Ok); };
            d.Add(list);
            Button go = new Button(3, h - 3, "~G~o to Match", DialogResult.Ok);
            go.Default = true;
            d.Add(go);
            d.Add(new Button(20, h - 3, "Close", 0));
            d.FocusOn(list);
            App.Message = found.Count + (found.Count >= MaxFound ? " matches, not all listed" : found.Count == 1 ? " match" : " matches");
            App.Exec(d);
            int at = list.SelectedIndex;
            if (d.Result != DialogResult.Ok || at < 0 || at >= found.Count) {
                return;
            }
            FoundLine to = found[at];
            EditorWindow view = to.Window;
            if (view == null && OpenPath != null) {
                view = OpenPath(to.Path);
            }
            if (view == null || !App.Windows.Contains(view)) {
                return;
            }
            App.Activate(view);
            EditorBox b = view.Current;
            b.GotoLine(to.Hit.Line, to.Hit.Column);
            b.AnchorL = to.Hit.Line;
            b.AnchorC = to.Hit.Column;
            b.CurL = Math.Min(to.Hit.EndLine, b.Lines.Count - 1);
            b.CurC = Math.Min(to.Hit.EndColumn, b.Lines[b.CurL].Length);
        }
    }
}
