// What every program on nj-tui needs around its own work, as a kit like EditorKit and TermKit: a settings file
// (key=value lines that other kits fill and read), the colour theme (built-in themes and NAME.theme files beside the
// settings, in a list with a live preview; next theme; a copy of a theme saved as a file to edit), the
// list of keys (from the program's own bindings and menus), an About box, recently opened files and Exit with an
// optional question and a check for unsaved work.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>The parts every program needs: settings file, theme, keys, About, recent files, Exit.</summary>
    public sealed class AppKit {
        readonly UiApp _app;
        readonly List<string> _order = new List<string>();
        readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The settings file (default: the user's application data folder, PROGRAM/settings.ini).</summary>
        public string SettingsFile;
        /// <summary>Called for every key=value of the settings file when Load reads it (other kits take theirs here).</summary>
        public Action<string, string> OnSetting;
        /// <summary>Called by Save before it writes: add key=value lines of other kits (EditorKit.ToSettings).</summary>
        public Action<List<string>> WriteSettings;
        /// <summary>The program's version, shown in About.</summary>
        public string Version = "";
        /// <summary>The text of About under the name and version.</summary>
        public string AboutText = "";
        /// <summary>Lines of Help &gt; Keys that no binding shows (mouse use, keys of a window).</summary>
        public readonly List<string> KeyNotes = new List<string>();
        /// <summary>The recently opened files, newest first.</summary>
        public readonly List<string> Recent = new List<string>();
        /// <summary>How many recent files are kept.</summary>
        public int MaxRecent = 10;
        /// <summary>Opens a recent file (null: no File &gt; Open recent).</summary>
        public Action<string> OpenRecent;
        /// <summary>Asked before Exit (false: stay), e.g. for unsaved texts.</summary>
        public Func<bool> CanQuit;
        /// <summary>Exit asks "Leave PROGRAM?" first.</summary>
        public bool ConfirmExit;
        /// <summary>Exit saves the settings.</summary>
        public bool SaveOnExit = true;
        /// <summary>The folder of the user's .theme files (null: the settings file's folder).</summary>
        public string ThemeFolder;

        /// <summary>The kit for an application; registers its commands (exit, view.theme, view.themes, help.keys, help.about, file.recent).</summary>
        public AppKit(UiApp app) {
            _app = app;
            string name = app.AppName.Length > 0 ? app.AppName : "nj-tui";
            SettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name, "settings.ini");
            app.Command("exit", Exit);
            app.Command("view.theme", NextTheme);
            app.Command("view.themes", AskTheme);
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

        /// <summary>Reads the settings file (missing: nothing); applies the theme and the recent files, then OnSetting gets every key.</summary>
        public void Load() {
            string[] lines;
            try {
                if (!File.Exists(SettingsFile)) {
                    return;
                }
                lines = File.ReadAllLines(SettingsFile);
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
            string theme = Get("theme", null);
            Theme th = theme != null ? ThemeOf(theme) : null;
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
                FileGuard.Check(SettingsFile);
                string dir = Path.GetDirectoryName(SettingsFile);
                if (!string.IsNullOrEmpty(dir)) {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(SettingsFile, sb.ToString());
                return true;
            } catch (Exception ex) {
                _app.Message = "Cannot save the settings: " + ex.Message;
                return false;
            }
        }

        // ---- theme ----

        /// <summary>The folder of the .theme files: ThemeFolder, else the settings file's folder.</summary>
        public string ThemesAt() {
            return ThemeFolder != null ? ThemeFolder : Path.GetDirectoryName(SettingsFile);
        }

        /// <summary>The themes to choose from: the built-in ones, then the .theme files (by name).</summary>
        public List<string> ThemeNames() {
            List<string> names = new List<string>(Theme.Names());
            List<string> files = ThemeFile.Names(ThemesAt());
            for (int i = 0; i < files.Count; i++) {
                if (names.IndexOf(files[i]) < 0) {
                    names.Add(files[i]);
                }
            }
            return names;
        }

        /// <summary>A theme by name: built-in, else the .theme file (null when there is none or it cannot be read).</summary>
        public Theme ThemeOf(string name) {
            if (Array.IndexOf(Theme.Names(), name) >= 0) {
                return Theme.ByName(name);
            }
            string path = Path.Combine(ThemesAt(), name + ThemeFile.Extension);
            try {
                return File.Exists(path) ? ThemeFile.Load(path) : null;
            } catch (Exception) {
                return null;
            }
        }

        /// <summary>The name of a theme as lists show it (a file theme with "(file)").</summary>
        static string TitleOf(string name) {
            return Array.IndexOf(Theme.Names(), name) >= 0 ? Theme.TitleOf(name) : name + "  (file)";
        }

        /// <summary>Switches to the next theme, the files' ones included (F4).</summary>
        public void NextTheme() {
            List<string> names = ThemeNames();
            int i = names.IndexOf(_app.Theme.Name);
            for (int k = 1; k <= names.Count; k++) {
                string n = names[(i + k) % names.Count];
                Theme th = ThemeOf(n);
                if (th != null) {
                    _app.SetTheme(th);
                    _app.Message = "Theme: " + TitleOf(n);
                    return;
                }
            }
        }

        /// <summary>The theme dialog: built-in and file themes in a list, the screen and a sample change at once; Save copy writes the shown one as a .theme file; Cancel goes back.</summary>
        public void AskTheme() {
            List<string> names = ThemeNames();
            Theme before = _app.Theme;
            Dialog d = new Dialog("Color Theme", 0, 0);
            int w = Math.Min(70, Dialog.MaxWidth(_app.Screen));
            int h = Math.Min(18, Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            d.GrowWide = false;
            int lw = Math.Min(24, w / 3);
            ListBox list = new ListBox(2, 2, lw, h - 6);
            for (int i = 0; i < names.Count; i++) {
                list.Items.Add(TitleOf(names[i]));
            }
            list.Selected = Math.Max(0, names.IndexOf(before.Name));
            list.Changed = delegate(int i) {
                Theme th = i >= 0 && i < names.Count ? ThemeOf(names[i]) : null;
                if (th != null) {
                    _app.SetTheme(th);
                }
            };
            d.Add(list);
            ThemePreview preview = new ThemePreview(Math.Max(10, w - lw - 7), h - 6);
            preview.RX = lw + 4;
            preview.RY = 2;
            d.Add(preview);
            Button ok = new Button(w - 39, h - 3, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            Button copy = new Button(w - 30, h - 3, "~S~ave copy...", -1);
            copy.Action = delegate() {
                string name = SaveThemeCopy();
                if (name != null && names.IndexOf(name) < 0) {
                    names.Add(name);
                    list.Items.Add(TitleOf(name));
                }
            };
            d.Add(copy);
            d.Add(new Button(w - 12, h - 3, "Cancel", 0));
            d.FocusOn(list);
            _app.Exec(d);
            if (d.Result != 1) {
                _app.SetTheme(before);
                return;
            }
            Set("theme", _app.Theme.Name);
        }

        /// <summary>Asks for a name and writes the theme in use as NAME.theme beside the settings (to edit); returns the name or null.</summary>
        public string SaveThemeCopy() {
            Theme t = _app.Theme;
            string suggest = Array.IndexOf(Theme.Names(), t.Name) >= 0 ? "my-" + t.Name : t.Name;
            string name = _app.InputBox("Save Theme Copy", "~N~ame", suggest);
            if (name == null || name.Trim().Length == 0) {
                return null;
            }
            name = name.Trim();
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Array.IndexOf(Theme.Names(), name) >= 0) {
                _app.MessageBox("Save Theme Copy", "Not a name for a theme file: " + name, "O~K~");
                return null;
            }
            string path = Path.Combine(ThemesAt(), name + ThemeFile.Extension);
            try {
                ThemeFile.Save(t, path, Array.IndexOf(Theme.Names(), t.Name) >= 0 ? t.Name : "dark");
            } catch (Exception ex) {
                _app.MessageBox("Save Theme Copy", "Cannot write the theme:\n" + ex.Message, "O~K~");
                return null;
            }
            _app.Message = "Theme written to " + path;
            return name;
        }

        /// <summary>Menu entries for the theme: the dialog and the next theme.</summary>
        public void ThemeItems(Menu m) {
            m.Add("Color ~t~heme...", "", "view.themes", "Choose a color scheme with a preview")
                .Add("Next theme", "", "view.theme", "Switch to the next color scheme");
        }

        // ---- keys and about ----

        /// <summary>Help &gt; Keys: every key binding with what its command does (from the menus), filtered as you type, then KeyNotes.</summary>
        public void ShowKeys() {
            List<string> all = new List<string>();
            List<KeyBinding> keys = _app.Bindings();
            for (int i = 0; i < keys.Count; i++) {
                if (keys[i].Text == null || !_app.HasCommand(keys[i].Command)) {
                    continue;
                }
                all.Add(keys[i].Text.PadRight(16) + Describe(keys[i].Command));
            }
            all.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < KeyNotes.Count; i++) {
                all.Add(KeyNotes[i]);
            }
            Dialog d = new Dialog("Keys", 0, 0);
            int w = Math.Min(76, Dialog.MaxWidth(_app.Screen));
            int h = Math.Min(Math.Max(10, all.Count + 7), Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            InputLine filter = new InputLine(10, 2, w - 13, "");
            filter.Placeholder = "a key or a word";
            d.Add(new Label(2, 2, "~F~ilter", filter));
            d.Add(filter);
            ListBox list = new ListBox(2, 4, w - 4, h - 7);
            d.Add(list);
            Action fill = delegate() {
                string f = filter.Text.Trim();
                list.Items.Clear();
                for (int i = 0; i < all.Count; i++) {
                    if (f.Length == 0 || all[i].IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) {
                        list.Items.Add(all[i]);
                    }
                }
                list.Selected = list.Items.Count > 0 ? 0 : -1;
            };
            filter.Changed = fill;
            fill();
            Button ok = new Button(w / 2 - 4, h - 2, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            d.FocusOn(filter);
            _app.Exec(d);
        }

        /// <summary>What a command does: its menu text and hint (the texts of the commands an alias runs), else its name in words.</summary>
        string Describe(string command) {
            string alias;
            if (_app.CommandAlias.TryGetValue(command, out alias)) {
                string[] parts = alias.Split('|');
                string all = "";
                for (int i = 0; i < parts.Length; i++) {
                    MenuItem m = _app.MainItem(parts[i]);
                    string one = m != null ? m.Text.Replace("~", "").TrimEnd('.') : Words(parts[i]);
                    all += (i == 0 ? "" : i == 1 ? " (else: " : ", ") + one;
                }
                return parts.Length > 1 ? all + ")" : all;
            }
            MenuItem it = _app.MainItem(command);
            if (it == null) {
                return Words(command);
            }
            string text = it.Text.Replace("~", "").TrimEnd('.');
            return it.Hint != null && it.Hint.Length > 0 ? text + ": " + it.Hint : text;
        }

        /// <summary>A command's name in words ("window.close": "Window close").</summary>
        static string Words(string command) {
            string w = command.Replace('.', ' ').Replace('-', ' ');
            return w.Length > 0 ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w;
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
            int w = Math.Min(76, Dialog.MaxWidth(_app.Screen));
            int h = Math.Min(Recent.Count + 6, Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            ListBox list = new ListBox(2, 2, w - 4, h - 6);
            for (int i = 0; i < Recent.Count; i++) {
                list.Items.Add(File.Exists(Recent[i]) ? Recent[i] : Recent[i] + "  (missing)");
            }
            list.Selected = 0;
            list.Activate = delegate(int i) { d.Close(1); };
            d.Add(list);
            Button open = new Button(w / 2 - 12, h - 3, "~O~pen", 1);
            open.Default = true;
            d.Add(open);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(list);
            _app.Exec(d);
            if (d.Result == 1 && list.Selected >= 0 && list.Selected < Recent.Count) {
                string p = Recent[list.Selected];
                AddRecent(p);
                OpenRecent(p);
            }
        }

        /// <summary>Exit: CanQuit, then the question when ConfirmExit, then the settings when SaveOnExit; then the program ends.</summary>
        public void Exit() {
            if (CanQuit != null && !CanQuit()) {
                return;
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
            _app.Quit = true;
        }

        /// <summary>The kit's keys: F1 keys, F4 next theme, Alt+X exit.</summary>
        public void BindKeys() {
            _app.Bind("F1", "help.keys");
            _app.Bind("F4", "view.theme");
            _app.Bind("Alt+X", "exit");
        }
    }
}
