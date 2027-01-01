// Window layouts under names: which pane stands where (site, group, front tab, floating place), the sizes and the hidden
// and collapsed bars, and the editor groups. Panes are told by their title; documents stay open where they are. Kept in
// UiApp.LayoutFile, a section "[name]" for each layout.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace NjTui {

    public partial class UiApp {
        /// <summary>The file of the named window layouts (null: AppName.layouts in AppKit.HomeFolder).</summary>
        public string LayoutFile { get; set; }

        /// <summary>The layout file in use.</summary>
        string LayoutPath {
            get { return LayoutFile ?? Path.Combine(AppKit.HomeFolder(), AppName + ".layouts"); }
        }

        /// <summary>The lines of the layout file (none when there is no readable file).</summary>
        string[] LayoutLines() {
            try {
                return SettingsStore.Current.ReadLines(LayoutPath) ?? new string[0];
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                return new string[0];
            }
        }

        /// <summary>The names of the saved layouts.</summary>
        public List<string> LayoutNames() {
            List<string> names = new List<string>();
            string[] lines = LayoutLines();
            for (int i = 0; i < lines.Length; i++) {
                if (lines[i].Length > 2 && lines[i][0] == '[' && lines[i][lines[i].Length - 1] == ']') {
                    names.Add(lines[i].Substring(1, lines[i].Length - 2));
                }
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        /// <summary>Writes the layout file with one name's section replaced (null body: removed).</summary>
        bool WriteLayout(string name, List<string> body) {
            string[] lines = LayoutLines();
            List<string> kept = new List<string>();
            bool skip = false;
            for (int i = 0; i < lines.Length; i++) {
                if (lines[i].StartsWith("[", StringComparison.Ordinal)) {
                    skip = string.Equals(lines[i], "[" + name + "]", StringComparison.OrdinalIgnoreCase);
                }
                if (!skip) {
                    kept.Add(lines[i]);
                }
            }
            if (body != null) {
                kept.Add("[" + name + "]");
                kept.AddRange(body);
            }
            try {
                SettingsStore.Current.WriteLines(LayoutPath, kept);
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                MessageBox("Layout", "Cannot write the layouts:\n" + e.Message, "O~K~");
                return false;
            }
            return true;
        }

        /// <summary>The numbers of a list with blanks between.</summary>
        static string Numbers(List<int> list) {
            return string.Join(" ", list);
        }

        /// <summary>Takes a list of numbers over from a line's rest.</summary>
        static void TakeNumbers(List<int> list, string text) {
            list.Clear();
            string[] parts = text.Split(' ');
            for (int i = 0; i < parts.Length; i++) {
                int v;
                if (int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) {
                    list.Add(v);
                }
            }
        }

        /// <summary>Saves the current window layout under a name (one of the same name is replaced).</summary>
        public bool SaveLayout(string name) {
            name = (name ?? "").Replace("[", "").Replace("]", "").Trim();
            if (name.Length == 0) {
                return false;
            }
            List<string> body = new List<string>();
            body.Add("size\t" + Numbers(new List<int> { LeftWidth, RightWidth, BottomHeight }));
            body.Add("bars\t" + Numbers(new List<int> { LeftHidden ? 1 : 0, RightHidden ? 1 : 0, BottomHidden ? 1 : 0,
                LeftCollapsed ? 1 : 0, RightCollapsed ? 1 : 0, BottomCollapsed ? 1 : 0 }));
            body.Add("groups\t" + Numbers(new List<int> { EditorGroups, LeftGroups, RightGroups }));
            body.Add("columns\t" + Numbers(_groupCol));
            body.Add("widths\t" + Numbers(_groupW));
            body.Add("heights\t" + Numbers(_groupH));
            body.Add("leftheights\t" + Numbers(_leftH));
            body.Add("rightheights\t" + Numbers(_rightH));
            for (int i = 0; i < _tabOrder.Count; i++) {
                Window w = _tabOrder[i];
                if (w.Dock == DockSite.Editor || !Windows.Contains(w)) {
                    continue;
                }
                bool front = w.Dock != DockSite.Float && FrontOf(w.Dock, GroupOf(w)) == w;
                body.Add("pane\t" + w.Title + "\t" + Numbers(new List<int> { (int)w.Dock, GroupOf(w), front ? 1 : 0,
                    w.Bounds.X, w.Bounds.Y, w.Bounds.W, w.Bounds.H }));
            }
            return WriteLayout(name, body);
        }

        /// <summary>Removes a saved layout.</summary>
        public void DeleteLayout(string name) {
            WriteLayout(name, null);
        }

        /// <summary>
        /// Arranges the windows as a saved layout says; panes it names that are not open are left out. False when there is
        /// no layout of that name.
        /// </summary>
        public bool LoadLayout(string name) {
            string[] lines = LayoutLines();
            int at = -1;
            for (int i = 0; i < lines.Length; i++) {
                if (string.Equals(lines[i], "[" + name + "]", StringComparison.OrdinalIgnoreCase)) {
                    at = i + 1;
                    break;
                }
            }
            if (at < 0) {
                return false;
            }
            Window active = ActiveWindow;
            List<Window> fronts = new List<Window>();
            List<int> bars = new List<int>();
            for (int i = at; i < lines.Length && !lines[i].StartsWith("[", StringComparison.Ordinal); i++) {
                string[] parts = lines[i].Split('\t');
                if (parts.Length < 2) {
                    continue;
                }
                List<int> v = new List<int>();
                TakeNumbers(v, parts[parts.Length - 1]);
                switch (parts[0]) {
                    case "size":
                        if (v.Count == 3) {
                            LeftWidth = v[0];
                            _leftDragged = true;
                            RightWidth = v[1];
                            BottomHeight = v[2];
                        }
                        break;
                    case "bars":
                        bars = v;
                        break;
                    case "groups":
                        if (v.Count == 3) {
                            EditorGroups = Math.Max(1, Math.Min(MaxEditorGroups, v[0]));
                            LeftGroups = Math.Max(1, v[1]);
                            RightGroups = Math.Max(1, v[2]);
                        }
                        break;
                    case "columns":
                        TakeNumbers(_groupCol, parts[1]);
                        break;
                    case "widths":
                        TakeNumbers(_groupW, parts[1]);
                        break;
                    case "heights":
                        TakeNumbers(_groupH, parts[1]);
                        break;
                    case "leftheights":
                        TakeNumbers(_leftH, parts[1]);
                        break;
                    case "rightheights":
                        TakeNumbers(_rightH, parts[1]);
                        break;
                    case "pane":
                        if (parts.Length != 3 || v.Count != 7 || !Enum.IsDefined(typeof(DockSite), v[0])) {
                            break;
                        }
                        Window w = null;
                        for (int k = 0; k < Windows.Count; k++) {
                            if (Windows[k].Title == parts[1]) {
                                w = Windows[k];
                                break;
                            }
                        }
                        if (w == null) {
                            break;
                        }
                        DockSite site = (DockSite)v[0];
                        DockWindow(w, site, v[1]);
                        if (site == DockSite.Float) {
                            w.Place(new Rect(v[3], v[4], v[5], v[6]));
                        } else if (v[2] == 1) {
                            fronts.Add(w);
                        }
                        break;
                }
            }
            for (int i = 0; i < fronts.Count; i++) {
                Activate(fronts[i]);
            }
            if (active != null && Windows.Contains(active)) {
                Activate(active);
            }
            if (bars.Count == 6) {              // last: bringing a window to the front shows its bar
                LeftHidden = bars[0] == 1;
                RightHidden = bars[1] == 1;
                BottomHidden = bars[2] == 1;
                LeftCollapsed = bars[3] == 1;
                RightCollapsed = bars[4] == 1;
                BottomCollapsed = bars[5] == 1;
            }
            return true;
        }

        /// <summary>Asks for a name and saves the window layout under it.</summary>
        public void AskSaveWindowLayout() {
            string name = InputBox("Save Layout", "~N~ame", "");
            if (name != null && SaveLayout(name)) {
                Message = "Layout saved: " + name.Trim();
            }
        }

        /// <summary>The list of the saved layouts: Load or Delete one.</summary>
        public void AskLoadWindowLayout() {
            List<string> names = LayoutNames();
            if (names.Count == 0) {
                MessageBox("Load Layout", "There is no saved layout yet.", "O~K~");
                return;
            }
            Dialog d = new Dialog("Load Layout", 0, 0);
            int rows = Math.Max(1, Math.Min(names.Count, Dialog.MaxHeight(Screen) - 7));
            int width = Math.Min(50, Screen.Width);
            d.Center(width, rows + 7, this);
            ListBox list = new ListBox(2, 2, width - 4, rows);
            d.Add(new Label(2, 1, "Saved Layouts", list));
            list.Items.AddRange(names);
            list.SelectedIndex = 0;
            d.Add(list);
            bool delete = false, load = false;
            list.ItemActivate += delegate(object sender, EventArgs args) {
                load = true;
                d.Close(DialogResult.Ok);
            };
            Button l = new Button(2, rows + 4, "~L~oad", 0);
            l.Default = true;
            l.Click += delegate(object sender, EventArgs args) {
                load = true;
                d.Close(DialogResult.Ok);
            };
            Button x = new Button(l.Left + l.Width + 1, rows + 4, "~D~elete", 0);
            x.Click += delegate(object sender, EventArgs args) {
                delete = true;
                d.Close(DialogResult.Ok);
            };
            Button c = new Button(x.Left + x.Width + 1, rows + 4, "Cancel", DialogResult.Cancelled);
            d.Add(l);
            d.Add(x);
            d.Add(c);
            Exec(d);
            if (list.SelectedIndex < 0 || list.SelectedIndex >= names.Count) {
                return;
            }
            string chosen = names[list.SelectedIndex];
            if (load) {
                LoadLayout(chosen);
            } else if (delete && Confirm("Delete", "Delete the layout " + chosen + "?", "~D~elete")) {
                DeleteLayout(chosen);
            }
        }
    }
}
