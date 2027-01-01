// What every program on nj-tui needs around its own work, as a kit like EditorKit and TermKit: a settings file
// (key=value lines that other kits fill and read), the colour theme (in a list with a live preview; next theme), the
// list of keys (from the program's own bindings and menus), an About box, recently opened files and Exit with an
// optional question and a check for unsaved work.
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A tab a program adds to the settings dialog (AppKit.SettingsPages).</summary>
    public sealed class SettingsPage {
        /// <summary>The tab's title ("~" marks the hot letter).</summary>
        public string Title { get; set; }
        /// <summary>Adds the tab's controls to the list, from column x and row y in a width, at most 13 rows, and returns
        /// what OK does (null: nothing). What is to be kept goes through the kit's Set or WriteSettings.</summary>
        public Func<int, int, int, List<Control>, Action> Build { get; set; }
    }

    /// <summary>The parts every program needs: settings file, theme, keys, About, recent files, Exit.</summary>
    public sealed class AppKit {
        readonly UiApp _app;
        readonly List<string> _order = new List<string>();
        readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The settings file (default: ~/.ninja/PROGRAM.conf; the variable PROGRAM_CONFIG names another file).</summary>
        public string SettingsFile {
            get { return _settingsFile; }
            set {
                _settingsFile = value;
                if (value != null) {                    // file trees keep their state beside the settings
                    _app.TreeStateFile = Path.ChangeExtension(value, ".trees");
                }
            }
        }
        string _settingsFile;
        /// <summary>Called for every key=value of the settings file when Load reads it (other kits take theirs here).</summary>
        public Action<string, string> OnSetting { get; set; }
        /// <summary>Called by Save before it writes: add key=value lines of other kits (EditorKit.ToSettings).</summary>
        public Action<List<string>> WriteSettings { get; set; }
        /// <summary>The program's version, shown in About.</summary>
        public string Version { get; set; } = "";
        /// <summary>The text of About under the name and version.</summary>
        public string AboutText { get; set; } = "";
        /// <summary>Lines of Help &gt; Keys that no binding shows (mouse use, keys of a window).</summary>
        public readonly List<string> KeyNotes = new List<string>();
        /// <summary>The recently opened files, newest first.</summary>
        public readonly List<string> Recent = new List<string>();
        /// <summary>How many recent files are kept.</summary>
        public int MaxRecent { get; set; } = 10;
        /// <summary>Opens a recent file (null: no File &gt; Open recent).</summary>
        public Action<string> OpenRecent { get; set; }
        /// <summary>Asked before Exit (false: stay), e.g. for unsaved texts.</summary>
        public Func<bool> CanQuit { get; set; }
        /// <summary>Exit asks "Leave PROGRAM?" first.</summary>
        public bool ConfirmExit { get; set; }
        /// <summary>Exit saves the settings.</summary>
        public bool SaveOnExit { get; set; } = true;

        UiTimer _backupTimer;
        TimeSpan _backupEvery;
        static int _backups;                // numbers the backup files of this run

        /// <summary>How often changed windows (IBackedUp: DocumentWindow, EditorWindow) are copied into BackupFolder, never over the user's own files
        /// (zero, the default: no backups). Saving or discarding a document removes its copy.</summary>
        public TimeSpan BackupEvery {
            get { return _backupEvery; }
            set {
                _backupEvery = value;
                if (_backupTimer != null) {
                    _backupTimer.Stop();
                    _backupTimer = null;
                }
                if (value > TimeSpan.Zero) {
                    _backupTimer = _app.Every((int)Math.Min(int.MaxValue, value.TotalMilliseconds), BackUp);
                }
            }
        }

        /// <summary>The folder of the backups (default: "backup" beside the settings file).</summary>
        public string BackupFolder { get; set; }

        /// <summary>Opens a backup that OfferRecovery offers: the document's name, the file it belongs to (null: none) and
        /// the bytes BackupData gave. The program shows it as a changed document; true when it did.</summary>
        public Func<string, string, byte[], bool> Recover { get; set; }

        /// <summary>The folder the backups are written to.</summary>
        string BackupsAt() {
            return BackupFolder != null ? BackupFolder : Path.Combine(Path.GetDirectoryName(SettingsFile), "backup");
        }

        /// <summary>Writes the backup of every document that changed since its last one.</summary>
        public void BackUp() {
            for (int i = 0; i < _app.Windows.Count; i++) {
                IBackedUp d = _app.Windows[i] as IBackedUp;
                if (d == null) {
                    continue;
                }
                if (!d.Modified) {
                    _app.DropBackup(d);
                    continue;
                }
                BackupCopy copy;
                bool written = _app.Backups.TryGetValue(d, out copy);
                if (written && copy.Revision == d.Revision || SecondView(i)) {
                    continue;
                }
                try {
                    byte[] data = d.BackupData();
                    if (data == null) {
                        continue;
                    }
                    string folder = BackupsAt();
                    string file = written ? copy.File : Path.Combine(folder, Environment.ProcessId + "-" + (++_backups) + "-" + DateTime.UtcNow.Ticks + ".bak");
                    FileGuard.Check(file);
                    FileSystem.Of(folder).MakeFolder(folder);
                    // WriteAll replaces: a crash leaves the old copy or the new one
                    FileSystem.Of(file).WriteAll(file, data);
                    TextStore.Current.WriteLines(file + ".info", new string[] { Environment.ProcessId.ToString(), d.DocumentName, d.DocumentPath ?? "" });
                    BackupCopy done = new BackupCopy();
                    done.File = file;
                    done.Revision = d.Revision;
                    _app.Backups[d] = done;
                } catch (Exception ex) {
                    _app.Message = "Cannot write the backup: " + ex.Message;
                }
            }
        }

        /// <summary>True when the window at this place is a further view of a text that an editor before it shows: one
        /// backup is enough.</summary>
        bool SecondView(int place) {
            EditorWindow editor = _app.Windows[place] as EditorWindow;
            for (int i = 0; editor != null && i < place; i++) {
                EditorWindow other = _app.Windows[i] as EditorWindow;
                if (other != null && other.Current.Lines == editor.Current.Lines) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Offers the backups that a program which ended without saving left behind, one after the other: Open hands it to
        /// Recover, Discard removes it, Later keeps it for the next start. Call it once the program's windows are there.
        /// </summary>
        public void OfferRecovery() {
            string folder = BackupsAt();
            if (Recover == null || !FileSystem.Of(folder).FolderExists(folder)) {
                return;
            }
            string[] infos = FileSystem.Of(folder).Files(folder, "*.bak.info").ToArray();
            Array.Sort(infos, StringComparer.Ordinal);
            for (int i = 0; i < infos.Length; i++) {
                string file = infos[i].Substring(0, infos[i].Length - ".info".Length);
                try {
                    string[] info = TextStore.Current.ReadLines(infos[i]);
                    int owner;
                    if (info.Length < 3 || !FileSystem.Of(file).Exists(file) || int.TryParse(info[0], out owner) && owner != Environment.ProcessId && Running(owner) || Holds(file)) {
                        continue;               // another run of the program or an open window still holds it
                    }
                    string path = info[2].Length > 0 ? info[2] : null;
                    int r = _app.MessageBox("Recover", "Changes of " + (path ?? info[1]) + " were not saved.\nOpen the backup of " + FileSystem.Of(file).LastWriteTime(file).ToLocalTime().ToString("g") + "?", "~O~pen", "~D~iscard", "~L~ater");
                    if (r == 0 && !Recover(info[1], path, FileSystem.Of(file).ReadAll(file)) || r != 0 && r != 1) {
                        continue;
                    }
                    if (r == 0) {
                        BackUp();               // the recovered document has its new copy before the old one goes
                    }
                    FileGuard.Check(file);
                    FileSystem.Of(file).Delete(file);
                    FileSystem.Of(infos[i]).Delete(infos[i]);
                } catch (Exception ex) {
                    _app.Message = "Cannot recover " + Path.GetFileName(file) + ": " + ex.Message;
                }
            }
        }

        /// <summary>True when an open window writes this backup.</summary>
        bool Holds(string file) {
            foreach (BackupCopy copy in _app.Backups.Values) {
                if (copy.File == file) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True when a run of this program with this process number is alive.</summary>
        static bool Running(int id) {
            try {
                using (Process p = Process.GetProcessById(id))
                using (Process own = Process.GetCurrentProcess()) {
                    return !p.HasExited && p.ProcessName == own.ProcessName;
                }
            } catch (ArgumentException) {
                return false;
            }
        }

        /// <summary>The folder the programs of the family share (settings, clipboard and their own files), or the subfolder sub of it:
        /// NINJA_HOME if set, else the folder "ninja" beside the program if it is there and can be written, else ~/.ninja.
        /// Nothing is created.</summary>
        public static string HomeFolder(string sub = "") {
            string home = Environment.GetEnvironmentVariable("NINJA_HOME");
            if (!string.IsNullOrEmpty(home)) {
                home = Path.GetFullPath(home);
            } else {
                home = Path.Combine(AppContext.BaseDirectory, "ninja");
                bool writable = false;
                if (Directory.Exists(home)) {
                    try {
                        string probe = Path.Combine(home, ".probe" + Environment.ProcessId);
                        FileGuard.Check(probe);
                        using (File.Create(probe, 1, FileOptions.DeleteOnClose)) {
                            writable = true;
                        }
                    } catch (Exception) {
                        writable = false;               // read only, or outside the folder the guard allows
                    }
                }
                if (!writable) {
                    home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ninja");
                }
            }
            // the user's own files lie in the group "user" once the data folder has its groups
            string user = Path.Combine(home, "user");
            if (Directory.Exists(user)) {
                home = user;
            }
            return string.IsNullOrEmpty(sub) ? home : Path.Combine(home, sub);
        }

        /// <summary>The kit for an application; registers its commands (exit, view.theme, view.themes, help.keys, help.about, file.recent).</summary>
        public AppKit(UiApp app) {
            _app = app;
            string name = app.AppName.Length > 0 ? app.AppName : "nj-tui";
            string own = Environment.GetEnvironmentVariable(name.ToUpperInvariant().Replace('-', '_') + "_CONFIG");
            SettingsFile = !string.IsNullOrEmpty(own) ? Path.GetFullPath(own)
                : Path.Combine(HomeFolder(), name + ".conf");
            app.Command("exit", Exit);
            app.Command("view.theme", NextTheme);
            app.Command("view.themes", AskTheme);
            app.Command("view.settings", AskSettings);
            app.Command("help.keys", ShowKeys);
            app.Command("help.about", About);
            app.Command("file.recent", AskRecent);
        }

        // ---- settings ----

        /// <summary>A setting (def when it is not set).</summary>
        public string Get(string key, string def) {
            string v;
            return _values.TryGetValue(key, out v) ? v : def;
        }

        /// <summary>A number setting (def when it is not set or not a number).</summary>
        public int GetInt(string key, int def) {
            int n;
            return int.TryParse(Get(key, ""), out n) ? n : def;
        }

        /// <summary>An on/off setting (on, true, 1, yes are on; def when it is not set).</summary>
        public bool GetBool(string key, bool def) {
            string v = Get(key, null);
            if (v == null) {
                return def;
            }
            v = v.ToLowerInvariant();
            return v == "on" || v == "true" || v == "1" || v == "yes";
        }

        /// <summary>Sets a setting (kept in its place; a new key goes to the end).</summary>
        public void Set(string key, string value) {
            if (!_values.ContainsKey(key)) {
                _order.Add(key);
            }
            _values[key] = (value ?? "").Replace('\r', ' ').Replace('\n', ' ');
        }

        string _widthDefaults = new TextWidths().ToString();    // the text widths a settings file need not name

        /// <summary>Reads the settings file (missing: nothing); applies the theme and the recent files, then OnSetting gets every key.</summary>
        public void Load() {
            string[] lines;
            try {
                lines = SettingsStore.Current.ReadLines(SettingsFile);
                if (lines == null) {
                    return;
                }
            } catch (Exception) {
                return;
            }
            for (int i = 0; i < lines.Length; i++) {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0 || lines[i].TrimStart().StartsWith("#", StringComparison.Ordinal)) {
                    continue;
                }
                Set(lines[i].Substring(0, eq).Trim(), lines[i].Substring(eq + 1).Trim());
            }
            _widthDefaults = _app.TextWidths.ToString();    // what the program set before loading
            _app.TextWidths.Read(Get("text.widths", null));
            _app.SmoothHeadings = Get("grey", null) == "on" || (_app.SmoothHeadings && Get("grey", null) == null);
            PixelRaster kind;
            string chosenRaster = Get("raster", null);
            if (chosenRaster != null) {
                _app.Raster = Enum.TryParse(chosenRaster, true, out kind) && Enum.IsDefined(kind) ? kind : null;
            }
            _app.ShapedRows2 = Get("size2", null) == "formed" || (_app.ShapedRows2 && Get("size2", null) == null);
            _app.StyleSeals = Get("seals", null) == "off" ? false : Get("seals", null) == "on" || _app.StyleSeals;
            _app.ShapedHalf3 = Get("half3", null) == "formed" || (_app.ShapedHalf3 && Get("half3", null) == null);
            string spaced = Get("spaced", null);
            if (spaced != null) {
                _app.SpacedRows = 0;
                for (int n = 3; n <= 5; n++) {
                    if (spaced.IndexOf((char)('0' + n)) >= 0) {
                        _app.SpacedRows |= 1 << n;
                    }
                }
            }
            _app.ItalicSeal = Get("italic", null) == "seal" || (_app.ItalicSeal && Get("italic", null) == null);
            string looks = Get("looks", null);
            if (looks != null) {
                string[] words = looks.Split(',');
                for (int n = 2; n <= 5 && n - 2 < words.Length; n++) {
                    StyleLook look;
                    _app.SetStyleLook(n, Enum.TryParse(words[n - 2], true, out look) && Enum.IsDefined(look) ? look : StyleLook.Default);
                }
            }
            string theme = Get("theme", null);
            Theme th = theme != null ? ThemeOf(Theme.Normalize(theme)) : null;
            if (th != null) {
                _app.SetTheme(th);
            }
            Recent.Clear();
            for (int i = 0; i < MaxRecent; i++) {
                string r = Get("recent." + i, null);
                if (r != null && r.Length > 0) {
                    Recent.Add(r);
                }
            }
            if (OnSetting != null) {
                for (int i = 0; i < _order.Count; i++) {
                    OnSetting(_order[i], _values[_order[i]]);
                }
            }
        }

        /// <summary>Writes the settings file (theme, recent files, WriteSettings' lines, the other keys); false with a message when it fails.</summary>
        public bool Save() {
            Set("theme", _app.Theme.Name);
            if (_app.ShapedRows2 || _values.ContainsKey("size2")) {
                Set("size2", _app.ShapedRows2 ? "formed" : "spaced");
            }
            if (!_app.ShapedHalf3 || _values.ContainsKey("half3")) {
                Set("half3", _app.ShapedHalf3 ? "formed" : "spaced");
            }
            if (!_app.SmoothHeadings || _values.ContainsKey("grey")) {
                Set("grey", _app.SmoothHeadings ? "on" : "off");
            }
            if (_app.SpacedRows != 0 || _values.ContainsKey("spaced")) {
                string sizes = "";
                for (int n = 3; n <= 5; n++) {
                    sizes += (_app.SpacedRows & 1 << n) != 0 ? n.ToString() : "";
                }
                Set("spaced", sizes);
            }
            if (!_app.StyleSeals || _values.ContainsKey("seals")) {
                Set("seals", _app.StyleSeals ? "on" : "off");
            }
            if (_app.ItalicSeal || _values.ContainsKey("italic")) {
                Set("italic", _app.ItalicSeal ? "seal" : "form");
            }
            string chosen = (_app.StyleLookOf(2) + "," + _app.StyleLookOf(3) + "," + _app.StyleLookOf(4) + "," + _app.StyleLookOf(5)).ToLowerInvariant();
            if (chosen != "default,default,default,default" || _values.ContainsKey("looks")) {
                Set("looks", chosen);
            }
            if (_app.Raster != null || _values.ContainsKey("raster")) {
                Set("raster", _app.Raster == null ? "auto" : _app.Raster.ToString().ToLowerInvariant());
            }
            if (_values.ContainsKey("text.widths") || _app.TextWidths.ToString() != _widthDefaults) {
                Set("text.widths", _app.TextWidths.ToString());
            }
            for (int i = 0; i < MaxRecent; i++) {
                if (i < Recent.Count) {
                    Set("recent." + i, Recent[i]);
                } else if (_values.ContainsKey("recent." + i)) {
                    _values.Remove("recent." + i);
                    _order.Remove("recent." + i);
                }
            }
            if (WriteSettings != null) {
                List<string> more = new List<string>();
                WriteSettings(more);
                for (int i = 0; i < more.Count; i++) {
                    int eq = more[i].IndexOf('=');
                    if (eq > 0) {
                        Set(more[i].Substring(0, eq).Trim(), more[i].Substring(eq + 1).Trim());
                    }
                }
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _order.Count; i++) {
                sb.Append(_order[i]).Append('=').Append(_values[_order[i]]).Append('\n');
            }
            try {
                SettingsStore.Current.WriteLines(SettingsFile, sb.ToString().TrimEnd('\r', '\n').ReplaceLineEndings("\n").Split('\n'));
                return true;
            } catch (Exception ex) {
                _app.Message = "Cannot save the settings: " + ex.Message;
                return false;
            }
        }

        // ---- theme ----

        /// <summary>The themes to choose from.</summary>
        public List<string> ThemeNames() {
            return new List<string>(Theme.Names());
        }

        /// <summary>A theme by name (null when unknown).</summary>
        public Theme ThemeOf(string name) {
            return Theme.ByName(name);
        }

        /// <summary>Switches to the next theme (F4).</summary>
        public void NextTheme() {
            List<string> names = ThemeNames();
            string name = names[(names.IndexOf(_app.Theme.Name) + 1) % names.Count];
            _app.SetTheme(ThemeOf(name));
            _app.Message = "Theme: " + Theme.TitleOf(name);
        }

        /// <summary>The theme dialog: the themes in a list, the screen and a sample change at once; Cancel goes back.</summary>
        public void AskTheme() {
            List<string> names = ThemeNames();
            Theme before = _app.Theme;
            Dialog d = new Dialog("Color Theme", 0, 0);
            int w = 70;                         // the design width, whatever the screen: Dialog.Fit scales it to a narrow screen and back (a width taken from the screen at open stays small when the terminal grows)
            int h = Math.Min(18, Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            d.GrowWide = false;
            int lw = Math.Max(23, Math.Min(26, w / 3));      // room for the longest theme name
            ListBox list = new ListBox(2, 2, lw, h - 6);
            for (int i = 0; i < names.Count; i++) {
                list.Items.Add(Theme.TitleOf(names[i]));
            }
            list.SelectedIndex = Math.Max(0, names.IndexOf(before.Name));
            list.SelectedIndexChanged += delegate(object sender, System.EventArgs args) {
                int i = ((NjTui.ListBox)sender).SelectedIndex;
                if (i >= 0 && i < names.Count) {
                    _app.SetTheme(ThemeOf(names[i]));
                }
            };
            d.Add(list);
            ThemePreview preview = new ThemePreview(Math.Max(10, w - lw - 7), h - 6);
            preview.Left = lw + 4;
            preview.Top = 2;
            d.Add(preview);
            Button ok = new Button(w - 25, h - 3, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w - 12, h - 3, "Cancel", 0));
            d.FocusOn(list);
            _app.Exec(d);
            if (d.Result != DialogResult.Ok) {
                _app.SetTheme(before);
                return;
            }
            Set("theme", _app.Theme.Name);
        }

        /// <summary>Menu entries for the theme: the dialog and the next theme.</summary>
        public void ThemeItems(Menu m) {
            m.Add("Color ~T~heme...", "", "view.themes", "Choose a color scheme with a preview")
                .Add("Next Theme", "", "view.theme", "Switch to the next color scheme");
        }

        /// <summary>Menu entries for the themes and the general settings.</summary>
        public void SettingsItems(Menu m) {
            ThemeItems(m);
            m.Add("~S~ettings...", "", "view.settings", "Theme, graphics, big text and the settings of this program");
        }

        /// <summary>The tabs of the settings dialog that the program adds in front of the common ones.</summary>
        public readonly List<SettingsPage> SettingsPages = new List<SettingsPage>();

        /// <summary>The settings dialog of every program: the program's own tabs, then General and Big Text. OK applies and
        /// saves them.</summary>
        public void AskSettings() {
            int width = Math.Min(70, _app.Screen.Width - 6);
            Dialog d = new Dialog("Settings", 0, 0);
            d.Center(width + 4, 20, _app);
            TabControl tabs = new TabControl(1, 1, width, 15);
            List<Action> apply = new List<Action>();
            for (int i = 0; i < SettingsPages.Count; i++) {
                List<Control> own = new List<Control>();
                apply.Add(SettingsPages[i].Build(3, 3, width - 4, own));
                tabs.AddPage(SettingsPages[i].Title, own.ToArray());
            }

            // General: theme and block graphics (only what this terminal shows)
            List<string> names = ThemeNames();
            ComboBox theme = new ComboBox(20, 3, 26);
            for (int i = 0; i < names.Count; i++) {
                theme.Items.Add(Theme.TitleOf(names[i]));
            }
            theme.SelectedIndex = Math.Max(0, names.IndexOf(_app.Theme.Name));
            List<PixelRaster?> rasters = new List<PixelRaster?> { null, PixelRaster.Half, PixelRaster.Quadrant };
            if (_app.HasSextants) {
                rasters.Add(PixelRaster.Sextant);
            }
            if (_app.HasSixel) {
                rasters.Add(PixelRaster.Sixel);
            }
            ComboBox raster = new ComboBox(20, 5, 26);
            for (int i = 0; i < rasters.Count; i++) {
                raster.Items.Add(rasters[i] == null ? "Automatic" : rasters[i] == PixelRaster.Half ? "Half Blocks"
                    : rasters[i] == PixelRaster.Quadrant ? "Quadrants" : rasters[i] == PixelRaster.Sextant ? "Sextants" : "Sixel");
            }
            raster.SelectedIndex = Math.Max(0, rasters.IndexOf(_app.Raster));
            tabs.AddPage("~G~eneral", new Label(3, 3, "Color ~T~heme", theme), theme,
                new Label(3, 5, "~B~lock Graphics", raster), raster);

            // Big Text: how the letters of big headings and cells look
            CheckGroup g = new CheckGroup(3, 2, width - 4, new string[] {
                "Gre~y~ Steps (else black and white)", "~F~ormed Letters in Text of Two Rows",
                "~S~eals for Bold and Italic", "Spaced Letters in Text of ~3~ Rows", "Spaced Letters in Text of ~4~ Rows",
                "Spaced Letters in Text of ~5~ Rows", "Formed Letters in ~H~alf Blocks of Three Rows",
                "Thi~n~ Italic as Upright Letters with a Seal" }, false);
            g.Checked[0] = _app.SmoothHeadings;
            g.Checked[1] = _app.ShapedRows2;
            g.Checked[2] = _app.StyleSeals;
            for (int rows = 3; rows <= 5; rows++) {
                g.Checked[rows] = (_app.SpacedRows & 1 << rows) != 0;
            }
            g.Checked[6] = _app.ShapedHalf3;
            g.Checked[7] = _app.ItalicSeal;
            List<Control> big = new List<Control> { g };
            // per size: the bold and italic letters, a seal, or both
            string[] sizes = new string[] { "Bold and Italic of T~w~o Rows", "Bold and Italic of Th~r~ee Rows",
                "Bold and Italic of Fo~u~r Rows", "Bold and Italic of F~i~ve Rows" };
            string[] choices = new string[] { "Default", "Letters", "Seal", "Letters and Seal" };
            ComboBox[] looks = new ComboBox[4];
            for (int i = 0; i < looks.Length; i++) {
                looks[i] = new ComboBox(36, 11 + i, 20);
                for (int k = 0; k < choices.Length; k++) {
                    looks[i].Items.Add(choices[k]);
                }
                looks[i].SelectedIndex = (int)_app.StyleLookOf(i + 2);
                big.Add(new Label(3, 11 + i, sizes[i], looks[i]));
                big.Add(looks[i]);
            }
            tabs.AddPage("Bi~g~ Text", big.ToArray());

            tabs.AddTo(d);
            Button ok = new Button(width - 22, 17, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(width - 12, 17, "Cancel", DialogResult.Cancelled));
            d.FocusOn(tabs);
            _app.Exec(d);
            if (d.Result != DialogResult.Ok) {
                return;
            }
            for (int i = 0; i < apply.Count; i++) {
                apply[i]?.Invoke();
            }
            if (theme.SelectedIndex >= 0 && names[theme.SelectedIndex] != _app.Theme.Name) {
                _app.SetTheme(ThemeOf(names[theme.SelectedIndex]));
            }
            _app.Raster = rasters[raster.SelectedIndex];
            _app.SmoothHeadings = g.Checked[0];
            _app.ShapedRows2 = g.Checked[1];
            _app.StyleSeals = g.Checked[2];
            _app.SpacedRows = (g.Checked[3] ? 1 << 3 : 0) | (g.Checked[4] ? 1 << 4 : 0) | (g.Checked[5] ? 1 << 5 : 0);
            _app.ShapedHalf3 = g.Checked[6];
            _app.ItalicSeal = g.Checked[7];
            for (int i = 0; i < looks.Length; i++) {
                _app.SetStyleLook(i + 2, (StyleLook)looks[i].SelectedIndex);
            }
            Save();
        }

        // ---- keys and about ----

        /// <summary>Applies the key changes of the settings (key.KEY=command, empty: removed); call it after the program bound its keys. The bindings before it are the defaults.</summary>
        public void ApplyKeys() {
            _defaults = _app.Bindings();
            for (int i = 0; i < _order.Count; i++) {
                if (!_order[i].StartsWith("key.", StringComparison.Ordinal)) {
                    continue;
                }
                string key = _order[i].Substring(4);
                string cmd = _values[_order[i]];
                _app.UserKey(key);
                if (cmd.Length == 0) {
                    _app.Unbind(key);
                } else {
                    _app.Bind(key, cmd);
                }
            }
        }
        List<KeyBinding> _defaults;     // the bindings before ApplyKeys (Keys &gt; Defaults goes back to them)

        /// <summary>Help &gt; Keys: every key binding with what its command does (from the menus), filtered as you type, then KeyNotes; Change, Remove and Defaults edit the bindings (kept in the settings).</summary>
        public void ShowKeys() {
            List<string> all = new List<string>();
            List<KeyBinding> keyOf = new List<KeyBinding>();       // the binding of each entry of all (null: a note)
            List<int> shown = new List<int>();                      // the entry of all on each line of the list
            bool changed = false;
            Dialog d = new Dialog("Keys: " + _app.KeyScheme.Name, 0, 0);
            int w = 76;
            int h = Math.Min(Math.Max(12, _app.Bindings().Count + KeyNotes.Count + 7), Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            InputLine filter = new InputLine(10, 2, w - 13, "");
            filter.Placeholder = "a key or a word";
            d.Add(new Label(2, 2, "~F~ilter", filter));
            d.Add(filter);
            ListBox list = new ListBox(2, 4, w - 4, h - 7);
            d.Add(list);
            Action collect = delegate() {
                all.Clear();
                keyOf.Clear();
                List<KeyBinding> keys = _app.Bindings();
                List<KeyValuePair<string, KeyBinding>> rows = new List<KeyValuePair<string, KeyBinding>>();
                for (int i = 0; i < keys.Count; i++) {
                    if (keys[i].Text != null && _app.HasCommand(keys[i].Command)) {
                        rows.Add(new KeyValuePair<string, KeyBinding>(keys[i].Text.PadRight(16) + Describe(keys[i].Command), keys[i]));
                    }
                }
                rows.Sort(delegate(KeyValuePair<string, KeyBinding> a, KeyValuePair<string, KeyBinding> b) { return StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key); });
                for (int i = 0; i < rows.Count; i++) {
                    all.Add(rows[i].Key);
                    keyOf.Add(rows[i].Value);
                }
                for (int i = 0; i < KeyNotes.Count; i++) {
                    all.Add(KeyNotes[i]);
                    keyOf.Add(null);
                }
            };
            Action fill = delegate() {
                string f = filter.Text.Trim();
                int keep = list.SelectedIndex;
                list.Items.Clear();
                shown.Clear();
                for (int i = 0; i < all.Count; i++) {
                    if (f.Length == 0 || all[i].IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) {
                        list.Items.Add(all[i]);
                        shown.Add(i);
                    }
                }
                list.SelectedIndex = list.Items.Count == 0 ? -1 : Math.Max(0, Math.Min(keep, list.Items.Count - 1));
            };
            Func<KeyBinding> current = delegate() {
                int k = list.SelectedIndex;
                return k >= 0 && k < shown.Count ? keyOf[shown[k]] : null;
            };
            filter.TextChanged += delegate(object sender, System.EventArgs args) {
                list.SelectedIndex = 0;
                fill();
            };
            collect();
            fill();
            int by = h - 2;
            Button ok = new Button(2, by, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            Button change = new Button(10, by, "~C~hange...", DialogResult.Cancelled);
            change.Click += delegate(object sender, System.EventArgs args) {
                KeyBinding b = current();
                if (b != null && ChangeKey(b.Text, b.Command)) {
                    changed = true;
                    collect();
                    fill();
                }
            };
            d.Add(change);
            Button remove = new Button(25, by, "~R~emove", DialogResult.Cancelled);
            remove.Click += delegate(object sender, System.EventArgs args) {
                KeyBinding b = current();
                if (b != null) {
                    _app.UserKey(b.Text);
                    _app.Unbind(b.Text);
                    Set("key." + b.Text, "");
                    changed = true;
                    collect();
                    fill();
                }
            };
            d.Add(remove);
            Button defaults = new Button(37, by, "~D~efaults", DialogResult.Cancelled);
            defaults.Click += delegate(object sender, System.EventArgs args) {
                ResetKeys();
                changed = true;
                collect();
                fill();
            };
            d.Add(defaults);
            d.FocusOn(filter);
            _app.Exec(d);
            if (changed) {
                Save();                 // changed keys are kept at once
            }
        }

        /// <summary>Asks for a new key for a binding (the key pressed is taken; a key of another command only after a question); true when it changed.</summary>
        public bool ChangeKey(string oldKey, string command) {
            Dialog d = new Dialog("Change Key", 0, 0);
            string what = Describe(command);
            int w = Math.Min(Math.Max(44, what.Length + 8), Dialog.MaxWidth(_app.Screen));
            d.Center(w, 9, _app);
            d.Add(new Label(2, 2, Cut("Press the new key for: " + what, w - 4), null));
            d.Add(new Label(2, 3, "Now: " + oldKey + "   (Esc: cancel)", null));
            KeyCatcher catcher = new KeyCatcher(d);
            catcher.Left = 2;
            catcher.Top = 5;
            d.Add(catcher);
            d.FocusOn(catcher);
            _app.Exec(d);
            string key = catcher.Key;
            if (d.Result != DialogResult.Ok || key == null || key == oldKey) {
                return false;
            }
            string other = _app.CommandOfKey(key);
            if (other != null && other != command && _app.HasCommand(other)) {
                if (_app.MessageBox("Change Key", key + " runs \"" + Describe(other) + "\" now.\nGive it to \"" + what + "\"?", "~G~ive It", "Cancel") != 0) {
                    return false;
                }
            }
            _app.UserKey(oldKey);
            _app.UserKey(key);
            _app.Unbind(oldKey);
            Set("key." + oldKey, "");
            _app.Bind(key, command);
            Set("key." + key, command);
            _app.Message = key + ": " + what;
            return true;
        }

        /// <summary>Back to the bindings before ApplyKeys; the key settings go.</summary>
        public void ResetKeys() {
            if (_defaults == null) {
                return;
            }
            List<KeyBinding> now = _app.Bindings();
            for (int i = 0; i < now.Count; i++) {
                if (now[i].Text != null) {
                    _app.Unbind(now[i].Text);
                }
            }
            for (int i = 0; i < _defaults.Count; i++) {
                if (_defaults[i].Text != null) {
                    _app.Bind(_defaults[i].Text, _defaults[i].Command);
                }
            }
            for (int i = _order.Count - 1; i >= 0; i--) {
                if (_order[i].StartsWith("key.", StringComparison.Ordinal)) {
                    _values.Remove(_order[i]);
                    _order.RemoveAt(i);
                }
            }
            _app.Message = "Keys: the defaults";
        }

        /// <summary>A text cut with "..." to a width.</summary>
        static string Cut(string s, int w) {
            return s.Length <= w ? s : s.Substring(0, Math.Max(0, w - 3)) + "...";
        }

        /// <summary>What a command does: its menu text and hint (the texts of the commands an alias runs), else its name in words.</summary>
        string Describe(string command) {
            string alias;
            if (_app.CommandAlias.TryGetValue(command, out alias)) {
                string[] parts = alias.Split('|');
                string all = "";
                for (int i = 0; i < parts.Length; i++) {
                    MenuItem m = _app.AnyItem(parts[i]);
                    string one = m != null ? m.Text.Replace("~", "").TrimEnd('.') : Named(parts[i]);
                    all += (i == 0 ? "" : i == 1 ? " (else: " : ", ") + one;
                }
                return parts.Length > 1 ? all + ")" : all;
            }
            MenuItem it = _app.AnyItem(command);
            if (it == null) {
                return Named(command);
            }
            string text = it.Text.Replace("~", "").TrimEnd('.');
            return it.Hint != null && it.Hint.Length > 0 ? text + ": " + it.Hint : text;
        }

        /// <summary>The title of a command without a menu entry: the program's (CommandTitles), else its name in words ("window.close": "Window Close").</summary>
        string Named(string command) {
            string title;
            if (_app.CommandTitles.TryGetValue(command, out title)) {
                return title;
            }
            char[] w = command.Replace('.', ' ').Replace('-', ' ').ToCharArray();
            for (int i = 0; i < w.Length; i++) {
                if (i == 0 || w[i - 1] == ' ') {
                    w[i] = char.ToUpperInvariant(w[i]);
                }
            }
            return new string(w);
        }

        /// <summary>Help &gt; About: name, version and AboutText.</summary>
        public void About() {
            string name = _app.AppName.Length > 0 ? _app.AppName : "nj-tui";
            string head = Version.Length > 0 ? name + " " + Version : name;
            _app.MessageBox("About", AboutText.Length > 0 ? head + "\n\n" + AboutText : head, "O~K~");
        }

        /// <summary>The Help menu: Keys (F1) and About.</summary>
        public Menu HelpMenu() {
            return new Menu("~H~elp")
                .Add("~K~eys", "", "help.keys", "Every key and what it does")
                .Add("~A~bout", "", "help.about", "What this program is");
        }

        // ---- recent files and exit ----

        /// <summary>Puts a file at the top of the recent files.</summary>
        public void AddRecent(string path) {
            string full;
            try {
                full = Path.GetFullPath(path);
            } catch (Exception) {
                return;
            }
            for (int i = Recent.Count - 1; i >= 0; i--) {
                if (string.Equals(Recent[i], full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) {
                    Recent.RemoveAt(i);
                }
            }
            Recent.Insert(0, full);
            while (Recent.Count > Math.Max(1, MaxRecent)) {
                Recent.RemoveAt(Recent.Count - 1);
            }
        }

        /// <summary>File &gt; Open recent: the recent files in a list (missing ones marked); Enter opens one through OpenRecent.</summary>
        public void AskRecent() {
            if (OpenRecent == null) {
                return;
            }
            if (Recent.Count == 0) {
                _app.Message = "No recent files yet";
                return;
            }
            Dialog d = new Dialog("Open Recent", 0, 0);
            int w = 76;
            int h = Math.Min(Recent.Count + 6, Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            ListBox list = new ListBox(2, 2, w - 4, h - 6);
            for (int i = 0; i < Recent.Count; i++) {
                list.Items.Add(FileSystem.Of(Recent[i]).Exists(Recent[i]) ? Recent[i] : Recent[i] + "  (missing)");
            }
            list.SelectedIndex = 0;
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(DialogResult.Ok); };
            d.Add(list);
            Button open = new Button(w / 2 - 12, h - 3, "~O~pen", DialogResult.Ok);
            open.Default = true;
            d.Add(open);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(list);
            _app.Exec(d);
            if (d.Result == DialogResult.Ok && list.SelectedIndex >= 0 && list.SelectedIndex < Recent.Count) {
                string p = Recent[list.SelectedIndex];
                AddRecent(p);
                OpenRecent(p);
            }
        }

        /// <summary>Exit: CanQuit, then every changed DocumentWindow asks to be saved, then the question when ConfirmExit, then the settings when SaveOnExit; the backups go and the program ends.</summary>
        public void Exit() {
            if (CanQuit != null && !CanQuit()) {
                return;
            }
            List<Window> open = new List<Window>(_app.Windows);
            for (int i = 0; i < open.Count; i++) {
                DocumentWindow d = open[i] as DocumentWindow;
                if (d != null && d.Modified) {
                    _app.Activate(d);
                    if (!d.CanClose()) {
                        return;
                    }
                }
            }
            if (ConfirmExit) {
                string name = _app.AppName.Length > 0 ? _app.AppName : "the program";
                if (_app.MessageBox("Exit", "Leave " + name + "?", "~Y~es", "~N~o") != 0) {
                    return;
                }
            }
            if (SaveOnExit) {
                Save();
            }
            // every document was saved or given up: no backup stays
            BackupEvery = TimeSpan.Zero;
            for (int i = 0; i < open.Count; i++) {
                if (open[i] is IBackedUp backed) {
                    _app.DropBackup(backed);
                }
            }
            _app.Quit = true;
        }

        /// <summary>The kit's keys: F1 keys, F4 next theme, Alt+X exit.</summary>
        public void BindKeys() {
            _app.Bind("F1", "help.keys");
            _app.Bind("Alt+X", "exit");
        }
    }

    /// <summary>A control that takes the next key with a name (UiApp.KeyName) and closes its dialog; Esc cancels.</summary>
    sealed class KeyCatcher : Control {
        readonly Dialog _dialog;
        /// <summary>The key pressed (null: none yet).</summary>
        public string Key;

        /// <summary>Catcher for a dialog.</summary>
        public KeyCatcher(Dialog d) {
            _dialog = d;
            Width = 1;
            Height = 1;
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Esc && !e.Ctrl && !e.Alt) {
                _dialog.Close(DialogResult.Cancelled);
                return true;
            }
            string n = UiApp.KeyName(e);
            if (n != null) {
                Key = n;
                _dialog.Close(DialogResult.Ok);
            }
            return true;
        }
    }
}
