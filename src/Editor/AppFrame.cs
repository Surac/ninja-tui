// The frame of a program that works on documents: settings and clipboard of a family of programs, the File and Edit
// commands, the command list, help, the command line, and the hand-over to another program of the family.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using NjTui.Testing;

namespace NjTui {

    /// <summary>A window with a document of the program's own kind: the frame's File and Edit commands go to the active
    /// one. A DocumentWindow implements it; an EditorWindow needs not (the frame knows it).</summary>
    public interface IAppDocument {
        /// <summary>The file of the document (null: none yet).</summary>
        string FileName { get; }
        /// <summary>The document has changes that are not saved.</summary>
        bool Modified { get; }
        /// <summary>Saves to the file, asking for a name when there is none; false: cancelled or failed.</summary>
        bool Save();
        /// <summary>Asks for a name and saves; false: cancelled or failed.</summary>
        bool SaveAs();
        /// <summary>Takes the last step back.</summary>
        void Undo();
        /// <summary>Does the step again.</summary>
        void Redo();
        /// <summary>Copies the selection and removes it.</summary>
        void Cut();
        /// <summary>Copies the selection.</summary>
        void Copy();
        /// <summary>Puts an exchange text in.</summary>
        void Paste(string text);
        /// <summary>Puts a text in as it is, without reading marks.</summary>
        void PastePlain(string text);
        /// <summary>Selects everything.</summary>
        void SelectAll();
        /// <summary>The selection as an exchange text (null: nothing is selected).</summary>
        string Selection();
    }

    /// <summary>The frame of a program. Make it after setting UiApp.AppName, set its delegates, add the program's own
    /// commands and menus, then call Run.</summary>
    public sealed class AppFrame {
        readonly UiApp _app;
        readonly HelpSystem _help = new HelpSystem();
        readonly List<string> _helpFolders = new List<string>();
        HelpWindow _helpWindow;

        /// <summary>Settings, theme, recent files, recovery, keys and About.</summary>
        public AppKit Kit { get; }

        /// <summary>The folder the programs of the family share: the clipboard file, and a folder of settings for each.</summary>
        public string ConfigFolder { get; }

        /// <summary>Makes a new document (null: no File &gt; New).</summary>
        public Action NewDocument { get; set; }

        /// <summary>Opens a file into a window; false when it could not (the program has told the user). Required.</summary>
        public Func<string, bool> OpenFile { get; set; }

        /// <summary>The file types of File &gt; Open, the first one chosen; "All Files" is added.</summary>
        public readonly List<FileType> FileTypes = new List<FileType>();

        /// <summary>The frame of a program of a family, as "ninja-office". Each program has its own settings file
        /// ~/.ninja/PROGRAM.conf (app.AppName; the variable PROGRAM_CONFIG, as NINJA_CALC_CONFIG, names another file). The
        /// family shares the folder ~/.ninja with the clipboard file; FAMILY_CONFIG (as NINJA_OFFICE_CONFIG) names another
        /// folder for both.</summary>
        public AppFrame(UiApp app, string family, string version, string about) {
            _app = app;
            string own = Environment.GetEnvironmentVariable(ConfigVariable(app.AppName));
            string folder = ConfigVariable(family) == ConfigVariable(app.AppName) ? null
                : Environment.GetEnvironmentVariable(ConfigVariable(family));
            ConfigFolder = !string.IsNullOrEmpty(folder) ? Path.GetFullPath(folder)
                : !string.IsNullOrEmpty(own) ? Path.GetDirectoryName(Path.GetFullPath(own))
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ninja");
            Kit = new AppKit(app);
            Kit.SettingsFile = !string.IsNullOrEmpty(own) ? Path.GetFullPath(own) : Path.Combine(ConfigFolder, app.AppName + ".conf");
            Kit.Version = version;
            Kit.AboutText = about;
            Kit.OpenRecent = delegate(string path) { Open(path); };
            Kit.CanQuit = MayCloseEditors;
            TextClipboard.FilePath = Path.Combine(ConfigFolder, "clipboard.md");

            app.Command("file.new", delegate() { NewDocument?.Invoke(); });
            app.Command("file.open", AskOpen);
            app.Command("file.save", delegate() { Save(false); });
            app.Command("file.saveas", delegate() { Save(true); });
            app.Command("file.saveall", SaveAll);
            app.Command("file.insert", InsertFile);
            app.Command("file.saveselection", SaveSelection);
            app.Command("file.exit", Kit.Exit);
            app.Command("edit.undo", delegate() { Document?.Undo(); EditorBox?.Undo(); });
            app.Command("edit.redo", delegate() { Document?.Redo(); EditorBox?.Redo(); });
            app.Command("edit.cut", delegate() { Document?.Cut(); EditorBox?.Cut(); });
            app.Command("edit.copy", delegate() { Document?.Copy(); EditorBox?.Copy(); });
            app.Command("edit.paste", delegate() { Document?.Paste(TextClipboard.Get()); EditorBox?.Paste(TextClipboard.Get()); });
            app.Command("edit.pasteplain", delegate() { Document?.PastePlain(TextClipboard.Get()); EditorBox?.Paste(TextClipboard.Get()); });
            app.Command("edit.selectall", delegate() { Document?.SelectAll(); EditorBox?.SelectAll(); });
            app.Command("window.closeall", CloseAll);
            app.Command("view.palette", Palette);
            app.Command("help.contents", delegate() { OpenHelp("contents"); });
            app.Command("help.context", delegate() { OpenHelp(_app.ActiveWindow != null ? _app.ActiveWindow.HelpContext : ""); });
            Kit.BindKeys();
            app.Bind("Ctrl+N", "file.new");
            app.Bind("Ctrl+O", "file.open");
            app.Bind("Ctrl+S", "file.save");
            app.Bind("Ctrl+P", "view.palette");
        }

        /// <summary>The environment variable that names the settings of a program or family: its name in capitals with
        /// underscores, and _CONFIG.</summary>
        static string ConfigVariable(string name) {
            return name.ToUpperInvariant().Replace('-', '_') + "_CONFIG";
        }

        // ---- the menus every program of a family has; a program adds its own entries and menus ----

        /// <summary>The File menu: new, open, save, the exchange of text and exit.</summary>
        public Menu FileMenu() {
            Menu m = new Menu("~F~ile");
            if (NewDocument != null) {
                m.Add("~N~ew", "", "file.new", "An empty document");
            }
            m.Add("~O~pen...", "", "file.open", "Open a file")
                .Add("~S~ave", "", "file.save", "Save the document")
                .Add("Save ~A~s...", "", "file.saveas", "Save the document under a new name")
                .Add("Save A~l~l", "", "file.saveall", "Save every changed document");
            m.Separator();
            m.Add("~I~nsert File...", "", "file.insert", "Put a file in at the cursor")
                .Add("Save Selectio~n~...", "", "file.saveselection", "Save the selected part as a file");
            m.Separator();
            m.Add("E~x~it", "", "file.exit", "Leave the program");
            return m;
        }

        /// <summary>The Edit menu: undo, redo and the clipboard.</summary>
        public Menu EditMenu() {
            Menu m = new Menu("~E~dit");
            m.Add("~U~ndo", "", "edit.undo", "Take back the last change")
                .Add("~R~edo", "", "edit.redo", "Do it again");
            m.Separator();
            m.Add("Cu~t~", "", "edit.cut", "Move the selection to the clipboard")
                .Add("~C~opy", "", "edit.copy", "Copy the selection to the clipboard")
                .Add("~P~aste", "", "edit.paste", "Put the clipboard in at the cursor")
                .Add("Paste Pl~a~in Text", "", "edit.pasteplain", "Put the clipboard in without its form");
            m.Separator();
            m.Add("Select A~l~l", "", "edit.selectall", "Select everything");
            return m;
        }

        /// <summary>The View menu: the command list, themes and settings.</summary>
        public Menu ViewMenu() {
            Menu m = new Menu("~V~iew");
            m.Add("Command ~P~alette...", "", "view.palette", "Find a command by a part of its name");
            m.Separator();
            Kit.SettingsItems(m);
            return m;
        }

        /// <summary>The Help menu: the manual, keys and About.</summary>
        public Menu HelpMenu() {
            Menu m = new Menu("~H~elp");
            m.Add("~C~ontents", "", "help.contents", "The manual")
                .Add("~K~eys", "", "help.keys", "Every key and what it does")
                .Add("~A~bout", "", "help.about", "What this program is");
            return m;
        }

        /// <summary>The active window's document of the program's own kind (null: another window is active).</summary>
        IAppDocument Document {
            get { return _app.ActiveWindow as IAppDocument; }
        }

        /// <summary>The text of the active editor window (null: another window is active).</summary>
        EditorBox EditorBox {
            get {
                EditorWindow e = _app.ActiveWindow as EditorWindow;
                return e != null ? e.Current : null;
            }
        }

        // ---- files ----

        /// <summary>Opens a file through OpenFile and remembers it.</summary>
        public void Open(string path) {
            if (OpenFile != null && OpenFile(Path.GetFullPath(path))) {
                Kit.AddRecent(path);
            }
        }

        /// <summary>File &gt; Open.</summary>
        void AskOpen() {
            FileDialogOptions options = new FileDialogOptions();
            for (int i = 0; i < FileTypes.Count; i++) {
                options.Types.Add(FileTypes[i]);
            }
            options.Types.Add(new FileType("All Files", "*"));
            string path = FileDialog.Ask(_app, "Open", options);
            if (path != null) {
                Open(path);
            }
        }

        /// <summary>Saves the active document, with a new name when ask.</summary>
        void Save(bool ask) {
            IAppDocument d = Document;
            EditorWindow e = _app.ActiveWindow as EditorWindow;
            if (d != null) {
                bool saved = ask ? d.SaveAs() : d.Save();
                if (saved && d.FileName != null) {
                    Kit.AddRecent(d.FileName);
                }
            } else if (e != null) {
                SaveEditor(e, ask);
            }
        }

        /// <summary>Saves the text of an editor window, asking for a name when it has none or ask.</summary>
        void SaveEditor(EditorWindow e, bool ask) {
            string before = e.Current.FileName;
            if (ask || before == null) {
                string path = FileDialog.Ask(_app, "Save As", new FileDialogOptions { Save = true, Preset = before ?? e.Title });
                if (path == null) {
                    return;
                }
                e.Current.FileName = Path.GetFullPath(path);
            }
            if (e.Current.Save()) {
                e.Title = Path.GetFileName(e.Current.FileName);
                Kit.AddRecent(e.Current.FileName);
                _app.Message = "Saved " + e.Title + ".";
            } else {
                e.Current.FileName = before;
            }
        }

        /// <summary>Saves every changed document.</summary>
        void SaveAll() {
            List<Window> open = new List<Window>(_app.Windows);
            for (int i = 0; i < open.Count; i++) {
                if (open[i] is IAppDocument d && d.Modified) {
                    _app.Activate(open[i]);
                    d.Save();
                } else if (open[i] is EditorWindow e && e.Modified) {
                    _app.Activate(e);
                    SaveEditor(e, false);
                }
            }
        }

        /// <summary>File &gt; Insert File: reads an exchange text and pastes it.</summary>
        void InsertFile() {
            IAppDocument d = Document;
            EditorBox box = EditorBox;
            if (d == null && box == null) {
                return;
            }
            FileDialogOptions options = new FileDialogOptions();
            options.Types.Add(new FileType("Exchange Files", "*.md;*.txt;*.vcf;*.ics;*.csv"));
            options.Types.Add(new FileType("All Files", "*"));
            string path = FileDialog.Ask(_app, "Insert File", options);
            if (path == null) {
                return;
            }
            try {
                string text = File.ReadAllText(path);
                d?.Paste(text);
                box?.Paste(text);
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                _app.MessageBox("Insert File", e.Message, "O~K~");
            }
        }

        /// <summary>File &gt; Save Selection: writes the selection as an exchange text.</summary>
        void SaveSelection() {
            IAppDocument d = Document;
            EditorBox box = EditorBox;
            string text = d != null ? d.Selection() : box != null && box.HasSelection ? box.SelectedText() : null;
            if (text == null) {
                _app.Message = "Nothing is selected.";
                return;
            }
            string path = FileDialog.Ask(_app, "Save Selection", new FileDialogOptions { Save = true, Preset = "selection.md", Mask = "*.md" });
            if (path == null) {
                return;
            }
            try {
                FileGuard.Check(path);
                File.WriteAllText(path, text);
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                _app.MessageBox("Save Selection", e.Message, "O~K~");
            }
        }

        /// <summary>Asks every changed editor before the program ends (DocumentWindows are asked by AppKit).</summary>
        bool MayCloseEditors() {
            List<Window> open = new List<Window>(_app.Windows);
            for (int i = 0; i < open.Count; i++) {
                if (open[i] is EditorWindow e && e.Modified) {
                    _app.Activate(e);
                    if (!e.CanClose()) {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Closes every document window that may be closed.</summary>
        void CloseAll() {
            List<Window> open = new List<Window>(_app.Windows);
            for (int i = 0; i < open.Count; i++) {
                if (open[i] is IAppDocument || open[i] is EditorWindow) {
                    _app.Activate(open[i]);
                    if (!open[i].CanClose()) {
                        return;
                    }
                    _app.CloseWindow(open[i]);
                }
            }
        }

        // ---- command list and help ----

        /// <summary>True when all characters of the pattern appear in the text in this order (case ignored).</summary>
        static bool Scattered(string text, string pattern) {
            int p = 0;
            for (int i = 0; i < text.Length && p < pattern.Length; i++) {
                if (char.ToLowerInvariant(text[i]) == char.ToLowerInvariant(pattern[p])) {
                    p++;
                }
            }
            return p == pattern.Length;
        }

        /// <summary>View &gt; Command List: every offered menu command by a part of its menu and name.</summary>
        void Palette() {
            List<string> names = new List<string>();
            List<string> commands = new List<string>();
            for (int m = 0; m < _app.Menus.Count; m++) {
                Menu menu = _app.Menus[m];
                if (menu.Visible != null && !menu.Visible()) {
                    continue;
                }
                for (int k = 0; k < menu.All.Count; k++) {
                    MenuItem item = menu.All[k];
                    if (string.IsNullOrEmpty(item.Command) || item.Command.StartsWith("menu.", StringComparison.Ordinal) || commands.Contains(item.Command)
                        || item.Visible != null && !item.Visible() && !item.PaletteOnly) {
                        continue;
                    }
                    string name = Hot.Plain(menu.Title) + " › " + Hot.Plain(item.Text);
                    string key = !string.IsNullOrEmpty(item.KeyText) ? item.KeyText : _app.KeyOf(item.Command);
                    names.Add(key.Length > 0 ? name.PadRight(48) + " " + key : name);
                    commands.Add(item.Command);
                }
            }
            int w = Math.Min(70, _app.Screen.Width - 4);
            int h = Math.Min(18, _app.Screen.Height - 4);
            Dialog d = new Dialog("Commands", 0, 0);
            d.Center(w, h, _app);
            InputLine input = new InputLine(2, 1, w - 5, "");
            input.Placeholder = "Part of a Command";
            ListBox list = new ListBox(2, 3, w - 5, h - 5);
            List<string> targets = new List<string>();
            Action refill = delegate() {
                list.Items.Clear();
                targets.Clear();
                string q = input.Text.Trim();
                for (int pass = 0; pass < 2; pass++) {          // names with this part, then scattered ones
                    for (int i = 0; i < names.Count; i++) {
                        int rank = names[i].Contains(q, StringComparison.OrdinalIgnoreCase) ? 0 : Scattered(names[i], q) ? 1 : 2;
                        if (rank == pass) {
                            list.Items.Add(names[i]);
                            targets.Add(commands[i]);
                        }
                    }
                }
                list.SelectedIndex = 0;
                list.TopIndex = 0;
            };
            input.TextChanged += delegate(object sender, System.EventArgs args) { refill(); };
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(DialogResult.Ok); };
            input.Steers = list;
            d.KeyHook = delegate(KeyEvent e) {
                if (e.Code == KeyCode.Enter) {
                    d.Close(DialogResult.Ok);
                    return true;
                }
                return false;
            };
            d.Add(input);
            d.Add(list);
            d.FocusOn(input);
            refill();
            _app.Exec(d);
            if (d.Result == DialogResult.Ok && list.SelectedIndex >= 0 && list.SelectedIndex < targets.Count) {
                _app.Execute(targets[list.SelectedIndex]);
            }
        }

        /// <summary>Adds a folder of manual pages (one topic folder of a program's data/doc); before the help is first shown.</summary>
        public void AddHelp(string folder) {
            _helpFolders.Add(folder);
        }

        /// <summary>Shows a help topic, or the contents when there is none of that name.</summary>
        public void OpenHelp(string topic) {
            if (_help.Topics.Count == 0) {
                _help.LoadManuals(_helpFolders);
                StringBuilder contents = new StringBuilder("# " + _app.AppName + "\n\n");
                for (int i = 0; i < _help.Manuals.Count; i++) {
                    HelpTopic t = _help.Topics[_help.Manuals[i]];
                    contents.Append("- [").Append(t.Title).Append("](").Append(t.Id).Append(")\n");
                }
                _help.AddText("contents", "Contents", contents.ToString());
                _help.SortIndex();
            }
            if (_helpWindow == null || !_app.Windows.Contains(_helpWindow)) {
                if (_helpWindow != null) {          // torn off or docked by hand: stays so
                    Kit.Set("help.dock", _helpWindow.Dock == DockSite.Float ? "float" : "right");
                }
                _helpWindow = new HelpWindow(_app, _help);
                Rect desk = _app.DesktopArea;
                _helpWindow.Bounds = new Rect(desk.X + Math.Max(0, desk.W / 2 - 38), desk.Y + 1, Math.Min(desk.W, 76), Math.Max(8, desk.H - 4));
                _helpWindow.View.External = delegate(string url) { _app.Message = url; };
                _app.AddWindow(_helpWindow);
                _helpWindow.DockChanged += delegate(bool docked) {
                    Kit.Set("help.dock", docked ? "right" : "float");
                };
                if (Kit.Get("help.dock", "right") == "right") {
                    _app.DockWindow(_helpWindow, DockSite.Right, 0);
                    _app.Activate(_helpWindow);
                }
            } else {
                _app.Activate(_helpWindow);
            }
            _helpWindow.Show(topic != null && _help.Topics.ContainsKey(topic) ? topic : "contents");
        }

        // ---- the command line and the hand-over ----

        /// <summary>Runs the program: --help, --version, --edit FILE (opens the file that another program handed over, of
        /// any kind OpenFile takes; a missing one is made) and files to open; attach (null: none) gets the UI before it
        /// starts. Returns the exit code.</summary>
        public int Run(string[] args, ITerminal terminal, Action<UiApp> attach) {
            List<string> files = new List<string>();
            bool edit = false;
            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "--version") {
                    Stdio.Out.WriteLine(_app.AppName + " " + Kit.Version);
                    return 0;
                }
                if (args[i] == "-h" || args[i] == "--help") {
                    Stdio.Out.WriteLine("usage: " + _app.AppName + " [--edit] [FILE...]");
                    return 0;
                }
                if (args[i] == "--edit") {          // the file of --edit is opened like any other
                    edit = true;
                } else {
                    files.Add(args[i]);
                }
            }
            _app.CrashLog = Path.Combine(Path.GetTempPath(), _app.AppName + "-crash.log");
            Kit.Load();
            if (edit && files.Count > 0 && !File.Exists(files[0])) {
                try {
                    FileGuard.Check(files[0]);
                    File.WriteAllText(files[0], "");
                } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                    Stdio.Error.WriteLine(_app.AppName + ": " + e.Message);
                    return 1;
                }
            }
            attach?.Invoke(_app);
            _app.Open(terminal);
            try {
                for (int i = 0; i < files.Count; i++) {
                    Open(files[i]);
                }
                Kit.OfferRecovery();
                _app.Run();
                Kit.Save();
            } finally {
                _app.Close();
            }
            return 0;
        }

        /// <summary>Lets another program of the family edit an exchange text: it is written to a file in ConfigFolder, the
        /// program from this program's folder runs on this terminal with "--edit FILE", and what it saved comes back. Null:
        /// it could not be run (Message says why).</summary>
        public string EditOutside(string program, string text) {
            string self = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? program + ".exe" : program);
            if (!File.Exists(self)) {
                _app.Message = program + " is not installed beside this program (" + self + ").";
                return null;
            }
            string file = Path.Combine(ConfigFolder, _app.AppName, "edit-" + Environment.ProcessId + ".md");
            try {
                FileGuard.Check(file);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, text);
                ProcessStartInfo start = new ProcessStartInfo(self);
                start.ArgumentList.Add("--edit");
                start.ArgumentList.Add(file);
                int code = _app.RunOutside(start);
                string result = code == 0 ? File.ReadAllText(file) : null;
                File.Delete(file);
                if (code != 0) {
                    _app.Message = code < 0 ? program + " could not be started." : program + " ended with error " + code + ".";
                }
                return result;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                _app.Message = e.Message;
                return null;
            }
        }

        // ---- the command word --fuzz-ui ----

        /// <summary>A program as a fuzz target: each session in a fresh folder with copies of the files.</summary>
        sealed class Target : IFuzzTarget {
            public string Work, ConfigVariable;
            public List<string> Files = new List<string>();
            public Func<string[], ITerminal, Action<UiApp>, int> Program;
            int _sessions;

            /// <inheritdoc/>
            public void Run(VirtualTerminal term, string[] args, Action<UiApp> attach) {
                string dir = Path.Combine(Work, "s" + _sessions++);
                FileGuard.Check(dir);
                if (Directory.Exists(dir)) {
                    Directory.Delete(dir, true);
                }
                Directory.CreateDirectory(dir);
                for (int i = 0; i < Files.Count; i++) {
                    File.Copy(Files[i], Path.Combine(dir, Path.GetFileName(Files[i])));
                }
                Directory.SetCurrentDirectory(dir);
                Environment.SetEnvironmentVariable("HOME", dir);
                Environment.SetEnvironmentVariable(ConfigVariable, Path.Combine(dir, "config"));
                Program(args, term, delegate(UiApp app) {
                    app.CrashLog = Path.Combine(dir, app.AppName + "-crash.log");
                    attach(app);
                });
            }
        }

        /// <summary>The command word --fuzz-ui of a program: random input on a virtual terminal, writes kept in the output
        /// folder, no other programs started. args begin with "--fuzz-ui"; program makes a new program and runs it (args,
        /// terminal, attach, as Run takes them); menuLetters are the Alt letters of its menus. 0 without findings, 1 with,
        /// 2 for a wrong call.</summary>
        public static int Fuzz(string[] args, string family, string menuLetters, Func<string[], ITerminal, Action<UiApp>, int> program) {
            FuzzOptions o = new FuzzOptions();
            Target t = new Target { Program = program, ConfigVariable = family.ToUpperInvariant().Replace('-', '_') + "_CONFIG" };
            for (int i = 1; i < args.Length; i++) {
                string a = args[i];
                bool value = i + 1 < args.Length;
                if (a == "--seconds" && value) {
                    o.Seconds = double.Parse(args[++i], CultureInfo.InvariantCulture);
                } else if (a == "--seed" && value) {
                    o.Seed = int.Parse(args[++i], CultureInfo.InvariantCulture);
                } else if (a == "--out" && value) {
                    o.OutDir = args[++i];
                } else if (a == "--size" && value) {
                    string[] wh = args[++i].Split('x');
                    o.Width = int.Parse(wh[0], CultureInfo.InvariantCulture);
                    o.Height = int.Parse(wh[1], CultureInfo.InvariantCulture);
                } else if (a == "--events" && value) {
                    o.SessionEvents = int.Parse(args[++i], CultureInfo.InvariantCulture);
                } else if (a == "--replay" && value) {
                    o.Replay = Path.GetFullPath(args[++i]);
                } else if (a.StartsWith("-", StringComparison.Ordinal)) {
                    Stdio.Error.WriteLine("--fuzz-ui: unknown option " + a);
                    return 2;
                } else {
                    t.Files.Add(Path.GetFullPath(a));
                }
            }
            o.OutDir = Path.GetFullPath(o.OutDir);
            t.Work = Path.Combine(o.OutDir, "work");
            List<string> names = new List<string>();
            for (int i = 0; i < t.Files.Count; i++) {
                names.Add(Path.GetFileName(t.Files[i]));
            }
            o.Args = names.ToArray();
            o.MenuLetters = menuLetters;
            CommandWindow.NoProcesses = true;
            Environment.SetEnvironmentVariable("NJTUI_CLIPBOARD", "off");
            FileGuard.Root = o.OutDir;
            FuzzResult r = new UiFuzzer(t, o).Run();
            Stdio.Out.WriteLine("events " + r.Events + ", sessions " + r.Sessions + ", quits " + r.Quits + ", findings " + r.Findings + (r.Hang ? " (stopped at a hang)" : ""));
            return r.Findings > 0 ? 1 : 0;
        }
    }
}
