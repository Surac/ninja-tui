// The parts a text editor program needs around EditorWindow, ready to use: commands, keys and menus for folding,
// bookmarks, the outline, word wrap, guides, line ends, encodings and languages, find and replace, split views; the
// language picker and the settings dialog; outline and bookmarks as side panels at the right (as tabs or stacked);
// the hex view with its inspector and the Markdown preview (EditorKitViews.cs).
// A program makes one EditorKit, adds its commands and the menus it wants, and keeps its own file handling.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NjTui {

    /// <summary>
    /// Editor features for a UiApp: AddCommands registers them, BindKeys the usual keys, EditMenu/SearchMenu/FormatMenu
    /// and ViewItems give the menus. The commands act on the active editor (UiApp.ActiveEditor).
    /// </summary>
    public sealed partial class EditorKit {
        /// <summary>The application the kit works in.</summary>
        public readonly UiApp App;
        /// <summary>The options shared by the editors (the view switches and the Settings dialog change them).</summary>
        public readonly EditorOptions Options;
        /// <summary>The last search (Find, Replace, F3).</summary>
        public readonly SearchOptions Search = new SearchOptions();
        /// <summary>Earlier search texts for the find dialog.</summary>
        public readonly List<string> SearchHistory = new List<string>();
        /// <summary>The outline pane (made on first use; null before).</summary>
        public OutlineWindow Outline { get; set; }
        /// <summary>The bookmark pane (made on first use; null before).</summary>
        public BookmarkWindow Marks { get; set; }
        /// <summary>Outline and bookmarks one above the other in the right side bar, else tabs of one group.</summary>
        public bool Stacked { get; set; }
        /// <summary>Called when the Settings dialog is left with Save (the program writes its settings file).</summary>
        public Action SaveSettings { get; set; }
        readonly HashSet<EditorWindow> _chosen = new HashSet<EditorWindow>();     // texts whose language the user picked: no more guessing

        /// <summary>A kit for an application and the options its editors share.</summary>
        public EditorKit(UiApp app, EditorOptions options) {
            App = app;
            Options = options;
        }

        /// <summary>True while an editor is open (menu entries and tool buttons need one).</summary>
        public bool HasEditor() {
            return App.ActiveEditor() != null;
        }

        /// <summary>Runs an action on the active editor, if there is one.</summary>
        void With(Action<EditorWindow> a) {
            EditorWindow e = App.ActiveEditor();
            if (e != null) {
                a(e);
            }
        }

        /// <summary>
        /// Registers the commands: edit.* (undo, clipboard, fold, indent, comment), search.* (find, replace, go to line,
        /// bookmarks), view.* (outline, bookmarks, stacked, indent guides, wrap guides, hex view, hex inspector, Markdown
        /// preview; split, line numbers, word wrap, whitespace and ruler are standard commands of UiApp), hex.* (unit,
        /// byte order),
        /// format.* (line ends, encodings, language), options.editor and the status line fields edit.lineend,
        /// edit.encoding, edit.language.
        /// </summary>
        public void AddCommands() {
            App.Command("edit.undo", delegate() { With(delegate(EditorWindow e) { e.Current.Undo(); }); });
            App.Command("edit.redo", delegate() { With(delegate(EditorWindow e) { e.Current.Redo(); }); });
            App.Command("edit.cut", delegate() { With(delegate(EditorWindow e) { e.Current.Cut(); }); });
            App.Command("edit.copy", delegate() { With(delegate(EditorWindow e) { e.Current.Copy(); }); });
            App.Command("edit.paste", delegate() { With(delegate(EditorWindow e) { e.Current.Paste(TextClipboard.Get()); }); });
            App.Command("edit.selectall", delegate() { With(delegate(EditorWindow e) { e.Current.SelectAll(); }); });
            App.Command("edit.insertchar", delegate() {
                With(delegate(EditorWindow e) {
                    string s = CharMapDialog.Ask(App, e.Current.Format.Encoding);
                    if (s != null) {
                        e.Current.Paste(s);
                    }
                });
            });
            App.Command("edit.comment", delegate() { With(delegate(EditorWindow e) { e.Current.ToggleComment(); }); });
            App.Command("edit.fold", delegate() { With(delegate(EditorWindow e) { e.Current.ToggleFold(); }); });
            App.Command("edit.foldall", delegate() { With(delegate(EditorWindow e) { e.Current.FoldAll(); }); });
            App.Command("edit.unfoldall", delegate() { With(delegate(EditorWindow e) { e.Current.UnfoldAll(); }); });
            App.Command("edit.indent", delegate() { With(delegate(EditorWindow e) { e.Current.ShiftLines(1); }); });
            App.Command("edit.outdent", delegate() { With(delegate(EditorWindow e) { e.Current.ShiftLines(-1); }); });
            AddLanguageCommands();
            Matches.OpenPath = delegate(string path) { return OpenPath != null ? OpenPath(path) : null; };
            Matches.Register();
            App.Command("search.find", delegate() { Find(false); });
            App.Command("search.replace", delegate() { Find(true); });
            App.Command("search.next", delegate() { FindAgain(false); });
            App.Command("search.prev", delegate() { FindAgain(true); });
            App.Command("search.goto", GotoLine);
            App.Command("search.bookmark", delegate() { With(delegate(EditorWindow e) { e.Current.ToggleBookmark(); }); });
            App.Command("search.nextmark", delegate() { With(delegate(EditorWindow e) { e.Current.GotoBookmark(1); }); });
            App.Command("search.prevmark", delegate() { With(delegate(EditorWindow e) { e.Current.GotoBookmark(-1); }); });
            App.Command("search.clearmarks", delegate() { With(delegate(EditorWindow e) { e.Current.Bookmarks.Clear(); }); });
            App.Command("view.outline", ToggleOutline);
            App.Command("view.bookmarks", ToggleBookmarks);
            App.Command("view.stacked", delegate() {
                Stacked = !Stacked;
                App.ArrangeSidePanels(Outline, Marks, Stacked);
                App.Message = Stacked ? "Side panels: stacked" : "Side panels: tabs";
            });
            App.Command("view.indentguides", delegate() { Options.IndentGuides = !Options.IndentGuides; });
            App.Command("view.guide0", delegate() { Options.WrapGuide = 0; });
            App.Command("view.guide80", delegate() { Options.WrapGuide = 80; });
            App.Command("view.guide132", delegate() { Options.WrapGuide = 132; });
            App.Command("options.editor", Settings);
            App.Command("format.language", ChooseLanguage);
            App.Command("format.guess", GuessLanguage);
            App.Command("edit.language", ChooseLanguage);
            string[] ends = { "\n", "\r\n", "\r" };
            for (int i = 0; i < ends.Length; i++) {
                string end = ends[i];
                App.Command("format.eol." + i, delegate() {
                    With(delegate(EditorWindow e) {
                        if (e.Current.Format.LineEnd != end) {
                            e.Current.Format.LineEnd = end;
                            e.Current.Modified = true;
                        }
                    });
                });
            }
            for (int i = 0; i < TextEncoding.Names.Length; i++) {
                string enc = TextEncoding.Names[i];
                App.Command("format.enc." + enc, delegate() {
                    With(delegate(EditorWindow e) {
                        if (e.Current.Format.Encoding != enc) {
                            e.Current.Format.Encoding = enc;
                            e.Current.Modified = true;
                        }
                    });
                });
                App.Command("format.reopen." + enc, delegate() { Reopen(enc); });
            }
            App.Command("format.encoding", ChooseEncoding);
            App.Command("format.reload", delegate() {
                EditorWindow e = App.ActiveEditor();
                if (e != null && HasFile()) {
                    string enc = EncodingDialog.Ask(App, "Reopen with Encoding", e.Current.Format.Encoding);
                    if (enc != null) {
                        Reopen(enc);
                    }
                }
            });
            App.Command("edit.lineend", OpenFormatMenu);
            App.Command("edit.encoding", OpenFormatMenu);
            AddViewCommands();
            Func<Window, List<TitleButton>> buttons = App.WindowButtons;
            App.WindowButtons = delegate(Window w) {
                List<TitleButton> l = buttons != null ? buttons(w) : new List<TitleButton>();
                l.AddRange(ViewButtons(w));
                return l;
            };
            Action prev = App.Idle;
            App.Idle = delegate() {
                if (prev != null) {
                    prev();
                }
                Idle();
            };
        }

        /// <summary>
        /// Binds the usual keys: Ctrl+Y redo, Ctrl+F find, Ctrl+R replace, F3 / Shift+F3, Ctrl+G, F7 / Shift+F7 /
        /// Ctrl+F7 folding, F8 outline, Ctrl+F8 bookmarks, Ctrl+F2 / F2 / Shift+F2 bookmarks, Ctrl+\ and Ctrl+] split.
        /// Programs that use some of these keys otherwise bind their choice with UiApp.Bind instead.
        /// </summary>
        public void BindKeys() {
            App.Bind("Ctrl+Y", "edit.redo");
            App.Bind("Ctrl+F", "search.find");
            App.Bind("Ctrl+R", "search.replace");
            App.Bind("F3", "search.next");
            App.Bind("Shift+F3", "search.prev");
            App.Bind("Ctrl+G", "search.goto");
            App.Bind("Alt+/", "edit.complete");
            App.Bind("Ctrl+Space", "edit.completelist");
            App.Bind("F12", "search.definition");
            App.Bind("Shift+F12", "search.references");
            App.Bind("F7", "edit.fold");
            App.Bind("Shift+F7", "edit.foldall");
            App.Bind("Ctrl+F7", "edit.unfoldall");
            App.Bind("F8", "view.outline");
            App.Bind("Ctrl+F8", "view.bookmarks");
            App.Bind("Ctrl+F2", "search.bookmark");
            App.Bind("F2", "search.nextmark");
            App.Bind("Shift+F2", "search.prevmark");
            App.Bind("Ctrl+\\", "view.split");
            App.Bind("Ctrl+]", "view.splitdown");
        }

        /// <summary>The Edit menu: undo, redo, clipboard, select all, folding, indent, comment.</summary>
        public Menu EditMenu() {
            return new Menu("~E~dit")
                .Add("~U~ndo", "Ctrl+Z", "edit.undo", "Take back the last change").When(HasEditor, "No file is open")
                .Add("~R~edo", "Ctrl+Y", "edit.redo", "Do the change again").When(HasEditor, "No file is open")
                .Separator()
                .Add("Cu~t~", "Ctrl+X", "edit.cut", "Move the selection to the clipboard").When(HasEditor, "No file is open")
                .Add("~C~opy", "Ctrl+C", "edit.copy", "Copy the selection to the clipboard").When(HasEditor, "No file is open")
                .Add("~P~aste", "Ctrl+V", "edit.paste", "Insert the clipboard").When(HasEditor, "No file is open")
                .Add("Select ~A~ll", "Ctrl+A", "edit.selectall", "Select the whole text").When(HasEditor, "No file is open")
                .Separator()
                .Add("~F~old or Unfold", "F7", "edit.fold", "Fold the block at the cursor, or open it").When(HasEditor, "No file is open")
                .Add("Fold A~l~l", "Shift+F7", "edit.foldall", "Fold every outer block").When(HasEditor, "No file is open")
                .Add("U~n~fold All", "Ctrl+F7", "edit.unfoldall", "Open every fold").When(HasEditor, "No file is open")
                .Separator()
                .Add("~I~ndent Lines", "Tab", "edit.indent", "Move the selected lines one indent step right").When(HasEditor, "No file is open")
                .Add("~O~utdent Lines", "Shift+Tab", "edit.outdent", "Move the selected lines one indent step left").When(HasEditor, "No file is open")
                .Add("Toggle Co~m~ment", "", "edit.comment", "Comment or uncomment the selected lines").When(HasEditor, "No file is open")
                .Add("Mo~v~e and Sort Lines...", "", "edit.lines", "Duplicate, move, sort or remove lines; case and blanks").When(HasEditor, "No file is open")
                .Separator()
                .Add("Complete ~W~ord", "Alt+/", "edit.complete", "Complete the word before the cursor with a word of the open texts; again for the next one").When(HasEditor, "No file is open")
                .Add("Completion Li~s~t", "Ctrl+Space", "edit.completelist", "Snippets, keywords, symbols and words that complete the word before the cursor").When(HasEditor, "No file is open")
                .Add("Insert C~h~aracter...", "", "edit.insertchar", "Pick special characters from the Unicode blocks and insert them").When(HasEditor, "No file is open")
                .Add("Insert Snipp~e~t...", "", "edit.snippets", "The snippets of the text's language; Tab after a prefix expands one too").When(HasEditor, "No file is open");
        }

        SearchCommands _matches;

        /// <summary>Counting, marking, incremental search, search in files and the line commands.</summary>
        public SearchCommands Matches {
            get {
                if (_matches == null) {
                    _matches = new SearchCommands(App, Search, SearchHistory);
                }
                return _matches;
            }
        }

        /// <summary>The Search menu: find, find next and previous, replace, go to line, bookmarks.</summary>
        public Menu SearchMenu() {
            return new Menu("~S~earch")
                .Add("~F~ind...", "Ctrl+F", "search.find", "Find a text").When(HasEditor, "No file is open")
                .Add("Find ~N~ext", "F3", "search.next", "Find the next match").When(HasEditor, "No file is open")
                .Add("Find ~P~revious", "Shift+F3", "search.prev", "Find the previous match").When(HasEditor, "No file is open")
                .Add("~R~eplace...", "Ctrl+R", "search.replace", "Replace a text").When(HasEditor, "No file is open")
                .Add("~I~ncremental Search...", "", "search.incremental", "Search while you type").When(HasEditor, "No file is open")
                .Add("Coun~t~ Matches", "", "search.count", "How often the last search text stands in the text").When(HasEditor, "No file is open")
                .Add("~M~ark All Matches", "", "search.markall", "Highlight every match until the text changes").When(HasEditor, "No file is open")
                .Add("~U~nmark All", "", "search.unmark", "Remove the highlights").When(HasEditor, "No file is open")
                .Add("Find in ~O~pen Files...", "", "search.findopen", "Search every open text").When(HasEditor, "No file is open")
                .Add("Find in Fi~l~es...", "", "search.findfiles", "Search the files of a folder")
                .Separator()
                .Add("~G~o to Line...", "Ctrl+G", "search.goto", "Jump to a line number").When(HasEditor, "No file is open")
                .Add("Go to ~D~efinition", "F12", "search.definition", "Jump to the definition of the name at the cursor in the open texts").When(HasEditor, "No file is open")
                .Add("Find Re~f~erences", "Shift+F12", "search.references", "List every use of the name at the cursor in the open texts").When(HasEditor, "No file is open")
                .Separator()
                .Add("Toggle ~B~ookmark", "Ctrl+F2", "search.bookmark", "Set or remove a bookmark on the cursor line").When(HasEditor, "No file is open")
                .Add("Next Bookmar~k~", "F2", "search.nextmark", "Go to the next bookmark of the text").When(HasEditor, "No file is open")
                .Add("Previous Bookm~a~rk", "Shift+F2", "search.prevmark", "Go to the previous bookmark of the text").When(HasEditor, "No file is open")
                .Add("~C~lear Bookmarks", "", "search.clearmarks", "Remove all bookmarks of the text").When(HasEditor, "No file is open");
        }

        /// <summary>Adds the view entries to a menu: outline, bookmarks, stacked, split, hex view and inspector, Markdown preview, the view switches, wrap guides, Settings.</summary>
        public void ViewItems(Menu m) {
            m.Add("Outli~n~e", "F8", "view.outline", "The structure of the text as a tree at the right").Check(delegate() { return App.PanelShown(Outline); })
                .Add("~B~ookmarks", "Ctrl+F8", "view.bookmarks", "The bookmarks of all open files at the right").Check(delegate() { return App.PanelShown(Marks); })
                .Add("Side Panels ~S~tacked", "", "view.stacked", "Outline and bookmarks one above the other, else as tabs").Check(delegate() { return Stacked; })
                .Separator()
                .Add("~S~plit Side by Side", "Ctrl+\\", "view.split", "A second view of the text in a new group to the right").When(HasEditor, "No file is open")
                .Add("Split Top and Botto~m~", "Ctrl+]", "view.splitdown", "A second view of the text in a new group below").When(HasEditor, "No file is open")
                .Separator();
            ViewModeItems(m);
            m.Separator()
                .Add("~L~ine Numbers", "", "view.linenumbers", "Show or hide the line numbers").Check(delegate() { return Options.LineNumbers; })
                .Add("~W~ord Wrap", "", "view.wordwrap", "Continue long lines on the next rows").Check(delegate() { return Options.WordWrap; })
                .Add("White~s~pace", "", "view.whitespace", "Show spaces and tabs").Check(delegate() { return Options.ShowWhitespace; })
                .Add("R~u~ler", "", "view.ruler", "A column ruler above the text").Check(delegate() { return Options.Ruler; })
                .Add("Source ~O~verview", "", "view.overview", "The whole text reduced, in place of the scroll bar").Check(delegate() { return Options.Overview; })
                .Add("Indent ~G~uides", "", "view.indentguides", "A thin line on every indent level").Check(delegate() { return Options.IndentGuides; })
                .Separator()
                .Add("Wrap Guide ~O~ff", "", "view.guide0", "No line where lines should end").Check(delegate() { return Options.WrapGuide == 0; })
                .Add("Wrap Guide at ~8~0", "", "view.guide80", "A line after column 80; word wrap breaks there").Check(delegate() { return Options.WrapGuide == 80; })
                .Add("Wrap Guide at ~1~32", "", "view.guide132", "A line after column 132; word wrap breaks there").Check(delegate() { return Options.WrapGuide == 132; })
                .Separator()
                .Add("S~e~ttings...", "", "options.editor", "Tab size, indent size, tabs or spaces, view switches");
        }

        /// <summary>The Format menu: line ends and encoding (for saving, or to read the file again) and the language.</summary>
        public Menu FormatMenu() {
            Menu m = new Menu("F~o~rmat");
            string[] ends = { "\n", "\r\n", "\r" };
            string[] endNames = { "LF (Unix)", "CRLF (Windows)", "CR (Old Mac)" };
            for (int i = 0; i < ends.Length; i++) {
                string end = ends[i];
                m.Add("Line Ends " + endNames[i], "", "format.eol." + i, "Save the text with these line ends")
                    .When(HasEditor, "No file is open")
                    .Check(delegate() { EditorWindow e = App.ActiveEditor(); return e != null && e.Current.Format.LineEnd == end; });
            }
            m.Separator();
            m.Add("~E~ncoding...", "", "format.encoding", "Save the text in another encoding (the list has a filter)")
                .When(HasEditor, "No file is open");
            m.Add("~R~eopen with Encoding...", "", "format.reload", "Read the file again from the disk in another encoding")
                .When(HasFile, "The text has no file on the disk");
            m.Separator();
            m.Add("~L~anguage...", "", "format.language", "Color and fold the text as another language").When(HasEditor, "No file is open");
            m.Add("~G~uess Language", "", "format.guess", "Pick the language from the file name and the first lines again").When(HasEditor, "No file is open");
            return m;
        }

        /// <summary>The status line's line end and encoding fields: opens the Format menu (when the program has one).</summary>
        void OpenFormatMenu() {
            for (int i = 0; i < App.Menus.Count; i++) {
                if (App.Menus[i].Title == "F~o~rmat") {
                    App.OpenMenu(i);
                    return;
                }
            }
        }

        /// <summary>True while the active editor has a file on the disk.</summary>
        bool HasFile() {
            EditorWindow e = App.ActiveEditor();
            return e != null && e.Current.FileName != null && FileSystem.Of(e.Current.FileName).Exists(e.Current.FileName);
        }

        /// <summary>Format &gt; Encoding: the picker; the active text is saved in the chosen encoding from now on.</summary>
        public void ChooseEncoding() {
            EditorWindow e = App.ActiveEditor();
            if (e == null) {
                return;
            }
            string enc = EncodingDialog.Ask(App, "Encoding", e.Current.Format.Encoding);
            if (enc != null) {
                App.Execute("format.enc." + enc);
            }
        }

        /// <summary>Format &gt; Reopen with encoding: reads the bytes on the disk again as the chosen encoding.</summary>
        void Reopen(string enc) {
            EditorWindow e = App.ActiveEditor();
            if (e == null || !HasFile()) {
                return;
            }
            if (e.Current.Modified && App.MessageBox("Unsaved Changes", "Reading the file again drops the changes. Go on?", "Reopen", "Cancel") != 0) {
                return;
            }
            e.Current.ReloadAs(enc);
            App.Message = "Read " + System.IO.Path.GetFileName(e.Current.FileName) + " as " + TextEncoding.DisplayName(enc);
        }

        /// <summary>Format &gt; Language: the picker; the chosen language stays (no more guessing for that text).</summary>
        public void ChooseLanguage() {
            EditorWindow e = App.ActiveEditor();
            if (e == null) {
                return;
            }
            SourceKind k = LanguageDialog.Ask(App, e.Current.Kind);
            if (k != null) {
                _chosen.Add(e);
                e.Current.SetLanguage(k);
                App.Message = "Language: " + SourceKinds.DisplayName(k);
            }
        }

        /// <summary>Format &gt; Guess language: picks the language from the file name and the text again.</summary>
        public void GuessLanguage() {
            EditorWindow e = App.ActiveEditor();
            if (e != null) {
                _chosen.Remove(e);
                e.Current.SetLanguage(Languages.Guess(e.Current.FileName, e.Current.Lines));
                App.Message = "Language: " + SourceKinds.DisplayName(e.Current.Kind);
            }
        }

        /// <summary>After a text got a (new) file name: guesses its language again unless the user picked one.</summary>
        public void Renamed(EditorWindow e) {
            if (e != null && !_chosen.Contains(e)) {
                e.Current.SetLanguage(Languages.Guess(e.Current.FileName, e.Current.Lines));
            }
        }

        /// <summary>View &gt; Settings: the settings dialog for Options; Save also calls SaveSettings.</summary>
        public void Settings() {
            DialogResult r = EditorSettingsDialog.Ask(App, Options);
            if (r == DialogResult.Extra && SaveSettings != null) {
                SaveSettings();
            }
        }

        /// <summary>The settings of the kit as key=value lines: the options (EditorOptions.ToSettings) and side_panels_stacked.</summary>
        public void ToSettings(List<string> into) {
            Options.ToSettings(into);
            into.Add("side_panels_stacked=" + (Stacked ? "true" : "false"));
        }

        /// <summary>Takes one key=value setting (see ToSettings); false for a key the kit does not know.</summary>
        public bool SetSetting(string key, string value) {
            if (key == "side_panels_stacked") {
                Stacked = value == "true";
                return true;
            }
            return Options.SetSetting(key, value);
        }

        /// <summary>View &gt; Outline: shows the outline at the right (made on first use), brings its tab to the front, or closes it.</summary>
        public void ToggleOutline() {
            if (Outline == null) {
                Outline = new OutlineWindow(App);
            }
            if (App.ToggleSidePanel(Outline, Marks, Stacked)) {
                Outline.Follow(true);
            }
        }

        /// <summary>View &gt; Bookmarks: shows the bookmark list at the right (made on first use), brings its tab to the front, or closes it.</summary>
        public void ToggleBookmarks() {
            if (Marks == null) {
                Marks = new BookmarkWindow(App);
            }
            if (App.ToggleSidePanel(Marks, Outline, Stacked)) {
                Marks.Follow();
            }
        }

        /// <summary>Idle time: guesses the language of a new text while it has none, keeps outline and bookmark list current.</summary>
        void Idle() {
            EditorWindow e = App.ActiveEditor();
            if (e != null && e.Current.FileName == null && e.Current.Kind == SourceKinds.Plain && !_chosen.Contains(e)) {
                SourceKind k = Languages.Guess(null, e.Current.Lines);
                if (k != SourceKinds.Plain) {
                    e.Current.SetLanguage(k);
                }
            }
            if (App.PanelShown(Outline)) {
                Outline.Follow(false);
            }
            if (App.PanelShown(Marks)) {
                Marks.Follow();
            }
        }

        /// <summary>Search &gt; Find or Replace: the dialog, then the first match (Replace: replaces as the options say).</summary>
        public void Find(bool replace) {
            EditorWindow e = App.ActiveEditor();
            if (e == null) {
                return;
            }
            string word = e.Current.HasSelection && e.Current.SelectedText().IndexOf('\n') < 0 ? e.Current.SelectedText() : e.Current.WordAtCursor();
            DialogResult r = FindDialog.Ask(App, Search, replace, word, SearchHistory, true, null);
            if (r == DialogResult.Cancelled) {
                return;
            }
            if (!replace) {
                if (!e.Current.Find(Search, !Search.FromCursor)) {
                    App.Message = "\"" + Search.Find + "\" not found";
                }
                return;
            }
            Replace(e, r == DialogResult.Extra);
        }

        /// <summary>Replaces matches: all of them, or one after the other with a question when PromptOnReplace is set.</summary>
        void Replace(EditorWindow e, bool all) {
            int count = 0;
            bool fromStart = !Search.FromCursor;
            if (Search.InSelection && e.Current.HasSelection) {
                all = true;                         // the selection is the scope: finding would move it
            }
            while (!all && e.Current.Find(Search, fromStart)) {
                fromStart = false;
                if (Search.PromptOnReplace) {
                    int a = App.MessageBox("Replace", "Replace this match?", "~Y~es", "~N~o", "~A~ll", "Cancel");
                    if (a == 3 || a < 0) {
                        break;
                    }
                    if (a == 1) {
                        continue;
                    }
                    if (a == 2) {
                        all = true;                 // this one and the rest, in one step
                        break;
                    }
                }
                int l1, c1, l2, c2;
                e.Current.SelRange(out l1, out c1, out l2, out c2);
                e.Current.ReplaceSelection(Search);
                if (Search.Backward) {
                    e.Current.CurL = l1;                // backward: go on before the replacement, or it is found again
                    e.Current.CurC = c1;
                    e.Current.AnchorL = -1;
                }
                count++;
                if (!Search.PromptOnReplace) {
                    break;
                }
                if (count > 1000000) {
                    break;
                }
            }
            if (all) {
                count += e.Current.ReplaceAll(Search, fromStart);
            }
            App.Message = count + " replaced";
        }

        /// <summary>Search &gt; Find next or previous with the last search.</summary>
        public void FindAgain(bool backward) {
            EditorWindow e = App.ActiveEditor();
            if (e == null) {
                return;
            }
            if (Search.Find.Length == 0) {
                Find(false);
                return;
            }
            bool old = Search.Backward;
            Search.Backward = backward;
            if (!e.Current.Find(Search, false)) {
                App.Message = "\"" + Search.Find + "\" not found";
            }
            Search.Backward = old;
        }

        /// <summary>Search &gt; Go to line: asks for a line number.</summary>
        public void GotoLine() {
            EditorWindow e = App.ActiveEditor();
            if (e == null) {
                return;
            }
            string s = App.InputBox("Go to Line", "~L~ine (1-" + e.Current.Lines.Count + ")", (e.Current.CurL + 1).ToString(CultureInfo.InvariantCulture));
            int n;
            if (s == null || !int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                return;
            }
            n = Math.Max(1, Math.Min(n, e.Current.Lines.Count));
            e.Current.GotoLine(n - 1, 0);
        }
    }

    /// <summary>The language picker: a filter line and the list of all languages (plain text first).</summary>
    public static class LanguageDialog {

        /// <summary>Asks for a language; current is selected first. Null when cancelled.</summary>
        public static SourceKind Ask(UiApp app, SourceKind current) {
            List<SourceKind> kinds = new List<SourceKind>();
            kinds.Add(SourceKinds.Plain);
            List<SourceKind> all = SourceKinds.All;
            for (int i = 0; i < all.Count; i++) {
                // one entry per title: the later registration of a name wins, as in the guess
                bool dup = false;
                for (int k = i + 1; k < all.Count; k++) {
                    if (SourceKinds.DisplayName(all[k]) == SourceKinds.DisplayName(all[i])) {
                        dup = true;
                    }
                }
                if (!dup && all[i] != SourceKinds.Plain) {
                    kinds.Add(all[i]);
                }
            }
            kinds.Sort(delegate(SourceKind a, SourceKind b) {
                if (a == SourceKinds.Plain || b == SourceKinds.Plain) {
                    return a == b ? 0 : a == SourceKinds.Plain ? -1 : 1;
                }
                return string.Compare(SourceKinds.DisplayName(a), SourceKinds.DisplayName(b), StringComparison.OrdinalIgnoreCase);
            });
            Dialog d = new Dialog("Language", 0, 0);
            int h = Math.Min(22, Math.Max(12, app.Screen.Height - 4));
            d.Center(46, h, app);
            InputLine filter = new InputLine(3, 3, 38, "");
            d.Add(new Label(2, 2, "~F~ilter", filter));
            d.Add(filter);
            ListBox list = new ListBox(3, 5, 38, h - 10);
            List<SourceKind> shown = new List<SourceKind>();
            Action fill = delegate() {
                string f = filter.Text.Trim();
                list.Items.Clear();
                shown.Clear();
                int sel = 0;
                for (int i = 0; i < kinds.Count; i++) {
                    string n = SourceKinds.DisplayName(kinds[i]);
                    if (f.Length == 0 || n.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 || kinds[i].Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) {
                        if (kinds[i] == current) {
                            sel = shown.Count;
                        }
                        shown.Add(kinds[i]);
                        list.Items.Add(n);
                    }
                }
                list.SelectedIndex = shown.Count > 0 ? sel : -1;
            };
            fill();
            filter.TextChanged += delegate(object sender, System.EventArgs args) { fill(); };
            filter.Steers = list;
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(DialogResult.Ok); };
            d.Add(list);
            Button ok = new Button(10, h - 3, "OK", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(24, h - 3, "Cancel", 0));
            d.FocusOn(filter);
            app.Exec(d);
            if (d.Result == DialogResult.Ok && list.SelectedIndex >= 0 && list.SelectedIndex < shown.Count) {
                return shown[list.SelectedIndex];
            }
            return null;
        }
    }

    /// <summary>The encoding picker: a filter line and the list of TextEncoding.Names (Unicode first, then the code pages).</summary>
    public static class EncodingDialog {

        /// <summary>Asks for an encoding with a title; current is selected first. Null when cancelled.</summary>
        public static string Ask(UiApp app, string title, string current) {
            Dialog d = new Dialog(title, 0, 0);
            int h = Math.Min(22, Math.Max(12, app.Screen.Height - 4));
            d.Center(50, h, app);
            InputLine filter = new InputLine(3, 3, 42, "");
            d.Add(new Label(2, 2, "~F~ilter", filter));
            d.Add(filter);
            ListBox list = new ListBox(3, 5, 42, h - 10);
            List<string> shown = new List<string>();
            Action fill = delegate() {
                string f = filter.Text.Trim();
                list.Items.Clear();
                shown.Clear();
                int sel = 0;
                for (int i = 0; i < TextEncoding.Names.Length; i++) {
                    string n = TextEncoding.Names[i];
                    string disp = TextEncoding.DisplayName(n);
                    if (f.Length == 0 || disp.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) {
                        if (n == current) {
                            sel = shown.Count;
                        }
                        shown.Add(n);
                        list.Items.Add(disp);
                    }
                }
                list.SelectedIndex = shown.Count > 0 ? sel : -1;
            };
            fill();
            filter.TextChanged += delegate(object sender, System.EventArgs args) { fill(); };
            filter.Steers = list;
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(DialogResult.Ok); };
            d.Add(list);
            Button ok = new Button(12, h - 3, "OK", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(26, h - 3, "Cancel", 0));
            d.FocusOn(filter);
            app.Exec(d);
            if (d.Result == DialogResult.Ok && list.SelectedIndex >= 0 && list.SelectedIndex < shown.Count) {
                return shown[list.SelectedIndex];
            }
            return null;
        }
    }

    /// <summary>The editor settings dialog: tab size, indent size, tabs or spaces, wrap guide and the view switches.</summary>
    public static class EditorSettingsDialog {

        /// <summary>Shows the settings on tabs: General with the editor options o; Rich Text, Markdown and Help with the text widths; OK and Save (Extra) apply the values, Cancel leaves them as they were.</summary>
        public static DialogResult Ask(UiApp app, EditorOptions o) {
            Dialog d = new Dialog("Settings", 0, 0);
            int h = 20;
            d.Center(60, h, app);
            TabControl tabs = new TabControl(1, 1, 58, h - 4);
            tabs.Flat = true;
            List<Control> page = new List<Control>();
            InputLine tab = new InputLine(18, 4, 6, o.TabSize.ToString(CultureInfo.InvariantCulture));
            page.Add(new Label(2, 4, "~T~ab Size", tab));
            page.Add(tab);
            InputLine ind = new InputLine(18, 6, 6, o.IndentSize.ToString(CultureInfo.InvariantCulture));
            page.Add(new Label(2, 6, "~I~ndent Size", ind));
            page.Add(ind);
            CheckGroup with = new CheckGroup(3, 9, 22, new string[] { "~S~paces", "Ta~b~s" }, true);
            with.Value = o.UseTabs ? 1 : 0;
            page.Add(new GroupBox("Indent With", with));
            page.Add(with);
            // a guide at another column (View > Wrap Guide) is a choice of its own, else OK would turn it off
            bool own = o.WrapGuide > 0 && o.WrapGuide != 80 && o.WrapGuide != 132;
            string[] columns = own ? new string[] { "~O~ff", "At ~8~0", "At ~1~32", "~K~eep At " + o.WrapGuide } : new string[] { "~O~ff", "At ~8~0", "At ~1~32" };
            CheckGroup guide = new CheckGroup(3, 14, 22, columns, true);
            guide.Value = own ? 3 : o.WrapGuide == 132 ? 2 : o.WrapGuide == 80 ? 1 : 0;
            page.Add(new GroupBox("Wrap Guide", guide));
            page.Add(guide);
            CheckGroup view = new CheckGroup(33, 5, 22, new string[] { "~L~ine Numbers", "~W~ord Wrap", "W~h~itespace", "~R~uler", "Indent ~G~uides", "~A~uto Indent", "Auto ~P~airs", "Tab ~C~ompletes", "Sourc~e~ Overview" }, false);
            view.Checked[0] = o.LineNumbers;
            view.Checked[1] = o.WordWrap;
            view.Checked[2] = o.ShowWhitespace;
            view.Checked[3] = o.Ruler;
            view.Checked[4] = o.IndentGuides;
            view.Checked[5] = o.AutoIndent;
            view.Checked[6] = o.AutoPairs;
            view.Checked[7] = o.TabComplete;
            view.Checked[8] = o.Overview;
            page.Add(new GroupBox("View", view));
            page.Add(view);
            tabs.AddPage("Ge~n~eral", page.ToArray());
            Action widths = app.TextWidths.AddPages(tabs);
            tabs.AddTo(d);
            Button ok = new Button(10, h - 3, "OK", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(22, h - 3, "Sa~v~e", DialogResult.Extra));
            d.Add(new Button(36, h - 3, "Cancel", DialogResult.Cancelled));
            d.FocusOn(tab);
            app.Exec(d);
            if (d.Result == DialogResult.Cancelled) {
                return DialogResult.Cancelled;
            }
            int n;
            if (int.TryParse(tab.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                o.TabSize = Math.Max(1, Math.Min(16, n));
            }
            if (int.TryParse(ind.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                o.IndentSize = Math.Max(1, Math.Min(16, n));
            }
            o.UseTabs = with.Value == 1;
            o.WrapGuide = guide.Value == 3 ? o.WrapGuide : guide.Value == 2 ? 132 : guide.Value == 1 ? 80 : 0;
            o.LineNumbers = view.Checked[0];
            o.WordWrap = view.Checked[1];
            o.ShowWhitespace = view.Checked[2];
            o.Ruler = view.Checked[3];
            o.IndentGuides = view.Checked[4];
            o.AutoIndent = view.Checked[5];
            o.AutoPairs = view.Checked[6];
            o.TabComplete = view.Checked[7];
            o.Overview = view.Checked[8];
            widths();
            return d.Result;
        }
    }
}
