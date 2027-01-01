// What a program needs around the files of a folder, as a kit like EditorKit and TermKit: a file tree pane
// (FileTree in any TreeView, FileTreeWindow as its pane: folders first, open folders kept, hidden names left out, watched for changes on disk) with file
// operations (new file, new folder, rename, delete, copy path; cut, copy, paste, duplicate and drag and drop in
// FileTransfer.cs; type signs in FileIcons.cs), and FileKit with the commands, menus, keys, favorite
// folders and settings around it. Every write goes through FileGuard.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>How a program wants one line of a FileTreeWindow to look (set by FileTreeWindow.Decorate).</summary>
    public sealed class FileLook {
        /// <summary>Text colour 0xRRGGBB, -1 for the pane's.</summary>
        public int Rgb { get; set; } = -1;
        /// <summary>Text after the name (shown after two spaces), e.g. "★ startup"; null: none.</summary>
        public string Suffix { get; set; }
        /// <summary>A character before the name ('\0': the folder or file icon of the tree).</summary>
        public char Marker { get; set; }
        /// <summary>The program's own value for the line (TreeNode.Data).</summary>
        public object Data { get; set; }
    }

    /// <summary>The files of a folder in a tree view (a window's or a dialog's): folders first, open folders kept, hidden names out, watched for changes on disk, with file operations and menus. Set Watch = false when it is not used any more.</summary>
    public sealed partial class FileTree {
        readonly UiApp App;
        TreeView _tree;
        readonly HashSet<string> _open = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        FileSystemWatcher _watch;
        UiTimer _poll;                  // instead of the watcher where there is none that is safe
        Dictionary<string, long> _times;    // the last reading of Poll
        bool _dirty;                    // a change on disk waits for its refresh
        bool _stale;                    // the disk changed since the last build (or there is no watcher)
        string _stateRead;              // the state file that was read (null: none yet)
        readonly HashSet<TreeNode> _header = new HashSet<TreeNode>();
        readonly Dictionary<TreeNode, int> _rgb = new Dictionary<TreeNode, int>();
        readonly Dictionary<string, bool> _headerOpen = new Dictionary<string, bool>();  // header rows the user opened or closed

        /// <summary>The folder at the root of the tree.</summary>
        public string Root { get; private set; }
        /// <summary>Folder and file names left out of the tree (case ignored), e.g. .git, bin, obj.</summary>
        public readonly List<string> HiddenNames = new List<string>();
        /// <summary>Show names that start with a dot.</summary>
        public bool ShowDotFiles { get; set; } = true;
        /// <summary>The "Open Folder" row of a tree without a folder (null: no such row).</summary>
        public Action AskOpenFolder { get; set; }
        /// <summary>Enter or a double click on a file.</summary>
        public Action<string> OpenFile { get; set; }
        /// <summary>Adds entries of the program to a line's right-click menu (the menu, the path, true for a folder).</summary>
        public Action<Menu, string, bool> MoreItems { get; set; }
        /// <summary>After a rename: the old and the new path (open texts can follow).</summary>
        public event Action<string, string> Renamed;
        /// <summary>After a delete: the path.</summary>
        public event Action<string> Deleted;
        /// <summary>A file changed on disk (when Watch is on; on the UI thread).</summary>
        public event Action<string> Changed;
        /// <summary>An entry was created, deleted or renamed on disk (path, kind; when Watch is on; on the UI thread; the tree refreshes after the burst).</summary>
        public event Action<string, WatcherChangeTypes> EntryChanged;
        /// <summary>
        /// Lines of the program above the root folder (a title, commands, a project view); null: none. Asked at every build.
        /// A row may have children (set Open for its first state; the user's opening and closing is kept by the texts on the
        /// way to it); a row whose Tag is a FileInfo (a file from anywhere) opens it. The rows have no path (PathOf gives null).
        /// </summary>
        public Func<List<TreeNode>> HeaderRows { get; set; }
        /// <summary>The root folder and its files below the header rows; false: the header rows only (a project view). Call Refresh after a change.</summary>
        public bool ShowRoot { get; set; } = true;
        /// <summary>Enter or a double click on a header row.</summary>
        public event Action<TreeNode> HeaderActivated;
        /// <summary>The right-click menu of a header row (null: the menu of the tree's empty space).</summary>
        public Func<TreeNode, Menu> HeaderMenu { get; set; }
        /// <summary>Del on a header row.</summary>
        public Action<TreeNode> HeaderDelete { get; set; }
        /// <summary>Colour, suffix and marker of a line: called with the full path and true for a folder (the root too); fill the FileLook.</summary>
        public Action<string, bool, FileLook> Decorate { get; set; }
        /// <summary>Put a character for the file's type before every name (default true); Decorate's Marker wins.</summary>
        public bool TypeIcons { get; set; } = true;
        /// <summary>Leaves out paths: called with the full path and true for a folder; false hides it (next to HiddenNames and ShowDotFiles).</summary>
        public Func<string, bool, bool> Filter { get; set; }
        /// <summary>Not used: a folder without a remembered state is closed.</summary>
        public Func<string, bool> OpenByDefault { get; set; }
        /// <summary>SetRoot keeps the folders opened so far beside the remembered ones.</summary>
        public bool KeepOpen { get; set; }
        /// <summary>Asked before a rename asks for the new name: false refuses (the program may tell why).</summary>
        public Func<string, bool> AllowRename { get; set; }
        /// <summary>Asked before a delete asks for its confirmation: false refuses.</summary>
        public Func<string, bool> AllowDelete { get; set; }

        /// <summary>Set by a host that wraps the build (a window's Refresh); it has to call Rebuild.</summary>
        public Action Refresher { get; set; }
        /// <summary>Set by a host to scroll a line into view (a window lays itself out first).</summary>
        public Action<int> ShowRow { get; set; }

        /// <summary>A file tree for an app; Bind gives a tree view its rows, SetRoot its folder.</summary>
        public FileTree(UiApp app) {
            App = app;
        }

        /// <summary>Gives a tree view the files: rows, open folders, colors, Enter, Del and the right-click menus.</summary>
        public void Bind(TreeView tree) {
            _tree = tree;
            tree.Build = BuildTree;
            tree.Fold = delegate(TreeNode n, bool open) {
                if (_header.Contains(n)) {
                    _headerOpen[HeaderKey(n)] = open;
                    Remember(HeaderLine(HeaderKey(n)), open ? "1" : "0");
                    n.Open = open;
                } else {
                    string dir = n.Tag as string;
                    if (dir == null) {
                        return;
                    }
                    if (open) {
                        _open.Add(dir);
                    } else {
                        _open.Remove(dir);
                    }
                    if (dir != Root) {                      // the root starts open in any case
                        Remember("D\t" + dir, open ? "" : null);
                    }
                }
                int k = tree.Nav.Selected;
                Refresh();
                tree.Nav.Selected = Math.Min(k, Math.Max(0, tree.Rows.Count - 1));
            };
            tree.RowRgb = delegate(int k) {
                int c;
                TreeNode n = Node(k);
                return n != null && _rgb.TryGetValue(n, out c) ? c : -1;
            };
            tree.Activate = delegate(int k) {
                TreeNode n = Node(k);
                if (n == null) {
                    return;
                }
                if (n.Tag is Action run) {
                    run();
                    return;
                }
                FileInfo f = n.Tag as FileInfo;
                if (f != null) {
                    if (OpenFile != null) {
                        OpenFile(f.FullName);
                    }
                } else if (!_header.Contains(n) || n.Branch) {
                    _tree.SetOpen(n, !(n.Open && n.Branch));
                } else if (HeaderActivated != null) {
                    HeaderActivated(n);
                }
            };
            tree.Nav.Activate = delegate(int k) {
                if (tree.Activate != null) {
                    tree.Activate(k);
                }
            };
            tree.ClickActivates = delegate(int k) { return Node(k)?.Tag is Action; };
            tree.LineMenu = MenuOf;
            BindDrag(tree);
            tree.AreaMenu = delegate() { return EmptyMenu(true); };
            tree.Nav.Delete = delegate(int k) {
                TreeNode n = Node(k);
                if (n != null && _header.Contains(n)) {
                    if (HeaderDelete != null) {
                        HeaderDelete(n);
                    }
                } else {
                    Delete(PathOf(k));
                }
            };
        }

        /// <summary>The node of line k (null: none).</summary>
        TreeNode Node(int k) {
            return k >= 0 && k < _tree.Rows.Count ? _tree.Rows[k] : null;
        }

        /// <summary>Another root folder: the tree shows it with only the root open.</summary>
        public void SetRoot(string dir) {
            Root = dir == null ? null : Path.GetFullPath(dir);     // null: no folder is open
            if (!KeepOpen) {
                _open.Clear();
                _stateRead = null;                      // the remembered folders come back with the next build
            }
            if (Root != null) {
                _open.Add(Root);
            }
            _stale = true;
            _tree.Nav.Selected = 0;
            Watch = Watch;
            Refresh();
        }

        /// <summary>Watch the root folder and refresh the tree when something changes on disk (default on).</summary>
        public bool Watch {
            get { return _watching; }
            set {
                _watching = value;
                if (_watch != null) {
                    _watch.Dispose();
                    _watch = null;
                }
                if (_poll != null) {
                    _poll.Stop();
                    _poll = null;
                }
                if (!value || Root == null || !Directory.Exists(Root)) {
                    return;
                }
                // Windows only: the recursive watcher of .NET on Linux (inotify) can run into a stack overflow while it adds
                // the folders, which nothing can catch; there the folders are read again every two seconds
                if (!OperatingSystem.IsWindows()) {
                    _times = Snapshot();
                    _poll = App.Every(2000, Poll);
                    return;
                }
                try {
                    _watch = new FileSystemWatcher(Root);
                    _watch.IncludeSubdirectories = true;
                    _watch.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                    FileSystemEventHandler h = delegate(object s, FileSystemEventArgs e) { OnDisk(e.FullPath, e.ChangeType == WatcherChangeTypes.Changed); };
                    _watch.Created += h;
                    _watch.Deleted += h;
                    _watch.Changed += h;
                    _watch.Renamed += delegate(object s, RenamedEventArgs e) { OnDisk(e.FullPath, false); };
                    _watch.EnableRaisingEvents = true;
                } catch (Exception) {
                    _watch = null;              // no watcher (too many on Linux, a network drive): F5 still refreshes
                }
            }
        }
        bool _watching = true;

        const int PollMost = 5000;      // more entries than this: only the open folders are read

        /// <summary>The entries the tree can show with their write times (ticks; a folder: 0).</summary>
        Dictionary<string, long> Snapshot() {
            Dictionary<string, long> r = new Dictionary<string, long>(StringComparer.Ordinal);
            List<string> todo = new List<string>();
            todo.Add(Root);
            for (int i = 0; i < todo.Count; i++) {
                try {
                    foreach (FileSystemInfo e in new DirectoryInfo(todo[i]).EnumerateFileSystemInfos()) {
                        if (!Shown(e.FullName)) {
                            continue;
                        }
                        bool folder = (e.Attributes & FileAttributes.Directory) != 0;
                        r[e.FullName] = folder ? 0 : e.LastWriteTimeUtc.Ticks;
                        // links are not followed (a loop); in a large tree only open folders are walked
                        if (folder && (e.Attributes & FileAttributes.ReparsePoint) == 0 && (r.Count < PollMost || _open.Contains(e.FullName))) {
                            todo.Add(e.FullName);
                        }
                    }
                } catch (Exception) {
                    // a folder that went away or cannot be read has no entries
                }
            }
            return r;
        }

        /// <summary>Compares the folders with the last reading and reports what changed, as the watcher does on Windows.</summary>
        void Poll() {
            Dictionary<string, long> now = Snapshot(), before = _times;
            _times = now;
            foreach (KeyValuePair<string, long> e in now) {
                long old;
                if (!before.TryGetValue(e.Key, out old)) {
                    OnDisk(e.Key, false);
                } else if (old != e.Value) {
                    OnDisk(e.Key, true);
                }
            }
            foreach (string path in before.Keys) {
                if (!now.ContainsKey(path)) {
                    OnDisk(path, false);
                }
            }
        }

        /// <summary>A watcher event (any thread): one refresh for a burst of changes, Changed for a changed file.</summary>
        void OnDisk(string path, bool content) {
            _stale = true;
            App.Post(delegate() {
                if (!content && EntryChanged != null) {
                    EntryChanged(path, File.Exists(path) || Directory.Exists(path) ? WatcherChangeTypes.Created : WatcherChangeTypes.Deleted);
                }
                if (content && Changed != null && File.Exists(path)) {
                    Changed(path);
                }
                if (_dirty) {
                    return;
                }
                _dirty = true;
                App.Animate(delegate() {        // the next tick: the burst is over
                    _dirty = false;
                    Refresh();
                    return false;
                });
            });
        }

        /// <summary>Builds the tree again when the disk changed since the last build (always without a watcher); cheap otherwise.</summary>
        public void RefreshNow() {
            if (_stale || _watch == null && _poll == null) {
                Refresh();
            }
        }

        /// <summary>Builds the tree again (through Refresher when the host set one).</summary>
        public void Refresh() {
            if (Refresher != null) {
                Refresher();
            } else {
                Rebuild();
            }
        }

        /// <summary>Reads the folders into the bound tree view.</summary>
        public void Rebuild() {
            _stale = false;
            _tree.Refresh();
        }

        /// <summary>The path of line k (a folder or a file; null: none, also for a header row).</summary>
        public string PathOf(int k) {
            TreeNode n = Node(k);
            if (n == null || _header.Contains(n)) {
                return null;
            }
            FileInfo f = n.Tag as FileInfo;
            return f != null ? f.FullName : n.Tag as string;
        }

        /// <summary>The folder of line k: the line itself when it is a folder, else its file's folder (the root when none).</summary>
        public string FolderOf(int k) {
            string p = PathOf(k);
            if (p == null) {
                return Root;
            }
            return FileSystem.Of(p).FolderExists(p) ? p : Path.GetDirectoryName(p);
        }

        /// <summary>Opens the folders down to a path, selects its line and scrolls it into view; false when it is not below the root.</summary>
        public bool Reveal(string path) {
            string full = Path.GetFullPath(path);
            if (!Inside(full)) {
                return false;
            }
            string d = Path.GetDirectoryName(full);
            while (d != null && Inside(d)) {
                if (_open.Add(d)) {
                    Remember("D\t" + d, "");
                }
                d = Path.GetDirectoryName(d);
            }
            Refresh();
            List<TreeNode> rows = _tree.Rows;
            for (int k = 0; k < rows.Count; k++) {
                if (string.Equals(PathOf(k), full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) {
                    if (ShowRow != null) {
                        ShowRow(k);
                    } else {
                        _tree.Nav.Count = rows.Count;
                        _tree.Nav.Selected = k;
                        _tree.Nav.Fit(true);
                    }
                    return true;
                }
            }
            return false;
        }

        /// <summary>True when a full path is the root or below it.</summary>
        bool Inside(string full) {
            if (Root == null) {
                return false;
            }
            StringComparison c = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            string r = Root.TrimEnd(Path.DirectorySeparatorChar);
            return string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), r, c) || full.StartsWith(r + Path.DirectorySeparatorChar, c);
        }

        /// <summary>The root node; below every open folder its folders and files (folders first, by name).</summary>
        List<TreeNode> BuildTree() {
            Recall();
            List<TreeNode> roots = new List<TreeNode>();
            _header.Clear();
            _rgb.Clear();
            if (HeaderRows != null) {
                List<TreeNode> h = HeaderRows();
                for (int i = 0; h != null && i < h.Count; i++) {
                    AddHeader(h[i]);
                    roots.Add(h[i]);
                }
            }
            if (!ShowRoot) {
                return roots;
            }
            if (Root == null) {
                TreeNode none = new TreeNode("No folder is open.");
                AddHeader(none);
                roots.Add(none);
                if (AskOpenFolder != null) {
                    TreeNode open = new TreeNode("[ Open Folder... ]");
                    open.Tag = AskOpenFolder;
                    AddHeader(open);
                    roots.Add(open);
                }
                return roots;
            }
            TreeNode root = new TreeNode(Path.GetFileName(Root.TrimEnd(Path.DirectorySeparatorChar)));
            if (root.Text.Length == 0) {
                root.Text = Root;
            }
            root.Tag = Root;
            Look(root, Root, true);
            FillFolder(root, Root);
            roots.Add(root);
            return roots;
        }

        // ---- what is open, kept over runs: UiApp.TreeStateFile has a line "D tab folder" for every open folder and
        // "H tab root tab rows tab 0|1" for a header row the user opened or closed ----

        /// <summary>The state file of the program.</summary>
        string StateFile {
            get { return App.TreeStateFile ?? Path.Combine(AppKit.HomeFolder(), App.AppName + ".trees"); }
        }

        /// <summary>The start of the state line of a header row.</summary>
        string HeaderLine(string key) {
            return "H\t" + Root + "\t" + key.Replace('\n', '\u001f');
        }

        /// <summary>The lines of the state file (none when there is no readable file).</summary>
        string[] StateLines() {
            try {
                string file = StateFile;
                return SettingsStore.Current.ReadLines(file) ?? new string[0];
            } catch (IOException) {
                return new string[0];
            } catch (UnauthorizedAccessException) {
                return new string[0];
            }
        }

        /// <summary>Takes over what the state file says, once for each file.</summary>
        void Recall() {
            string file = StateFile;
            if (_stateRead == file) {
                return;
            }
            _stateRead = file;
            string[] lines = StateLines();
            string header = "H\t" + Root + "\t";
            for (int i = 0; i < lines.Length; i++) {
                if (lines[i].StartsWith("D\t", StringComparison.Ordinal)) {
                    _open.Add(lines[i].Substring(2));
                } else if (lines[i].StartsWith(header, StringComparison.Ordinal) && lines[i].Length > header.Length + 2) {
                    string key = lines[i].Substring(header.Length, lines[i].Length - header.Length - 2);
                    _headerOpen[key.Replace('\u001f', '\n')] = lines[i][lines[i].Length - 1] == '1';
                }
            }
        }

        /// <summary>Writes one entry of the state file: its start and value ("": the start alone; null: the entry goes).
        /// The file is read again first, so that other programs' entries stay.</summary>
        void Remember(string start, string value) {
            string[] lines = StateLines();
            List<string> kept = new List<string>(lines.Length + 1);
            for (int i = 0; i < lines.Length; i++) {
                if (lines[i] != start && !lines[i].StartsWith(start + "\t", StringComparison.Ordinal)) {
                    kept.Add(lines[i]);
                }
            }
            if (value != null) {
                kept.Add(value.Length > 0 ? start + "\t" + value : start);
            }
            try {
                string file = StateFile;
                SettingsStore.Current.WriteLines(file, kept);
            } catch (IOException) {                     // the state is a convenience: the tree works without it
            } catch (UnauthorizedAccessException) {
            }
        }

        /// <summary>Notes a header row and the rows below it, with the open state the user chose before.</summary>
        void AddHeader(TreeNode n) {
            _header.Add(n);
            bool open;
            if (n.Children.Count > 0 && _headerOpen.TryGetValue(HeaderKey(n), out open)) {
                n.Open = open;
            }
            for (int i = 0; i < n.Children.Count; i++) {
                AddHeader(n.Children[i]);
            }
        }

        /// <summary>The texts from the top header row down to this one.</summary>
        static string HeaderKey(TreeNode n) {
            return n.Parent == null ? n.Text : HeaderKey(n.Parent) + "\n" + n.Text;
        }

        /// <summary>A folder node's open state and, when open, its children (an unreadable folder stays empty).</summary>
        void FillFolder(TreeNode node, string dir) {
            node.Open = _open.Contains(dir);
            node.HasLazyChildren = true;
            if (!node.Open) {
                return;
            }
            List<string> dirList = new List<string>();
            List<string> fileList = new List<string>();
            try {
                List<FileSystemEntry> entries = FileSystem.Of(dir).List(dir);
                for (int i = 0; i < entries.Count; i++) {
                    string path = Path.Combine(dir, entries[i].Name);
                    // a container (a disk image, an archive) opens like a folder
                    (entries[i].Folder || FileSystem.Of(path).FolderExists(path) ? dirList : fileList).Add(path);
                }
            } catch (Exception) {
                return;
            }
            string[] dirs = dirList.ToArray();
            string[] files = fileList.ToArray();
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dirs.Length; i++) {
                if (Shown(dirs[i])) {
                    TreeNode d = node.Add(Path.GetFileName(dirs[i]));
                    d.Tag = dirs[i];
                    Look(d, dirs[i], true);
                    FillFolder(d, dirs[i]);
                }
            }
            for (int i = 0; i < files.Length; i++) {
                if (Shown(files[i])) {
                    TreeNode f = node.Add(Path.GetFileName(files[i]));
                    f.Tag = new FileInfo(files[i]);
                    Look(f, files[i], false);
                }
            }
        }

        /// <summary>Asks Decorate how the line of a path looks and applies it to the node.</summary>
        void Look(TreeNode n, string path, bool folder) {
            if (TypeIcons) {
                // an archive or disk image that opens like a folder keeps its own sign
                if (!folder) {
                    n.Icon = FileIcons.Of(path);
                } else if (path != Root && FileSystem.Of(path).Exists(path)) {
                    n.Icon = FileIcons.Container;
                }
            }
            if (Decorate == null) {
                return;
            }
            FileLook look = new FileLook();
            Decorate(path, folder, look);
            if (look.Suffix != null) {
                n.Text += "  " + look.Suffix;
            }
            if (look.Marker != '\0') {
                n.Icon = look.Marker;
            }
            if (look.Rgb >= 0) {
                _rgb[n] = look.Rgb;
            }
            n.Data = look.Data;
        }

        /// <summary>False for names in HiddenNames and, without ShowDotFiles, names that start with a dot.</summary>
        bool Shown(string path) {
            string name = Path.GetFileName(path);
            if (!ShowDotFiles && name.StartsWith(".", StringComparison.Ordinal)) {
                return false;
            }
            for (int i = 0; i < HiddenNames.Count; i++) {
                if (string.Equals(HiddenNames[i], name, StringComparison.OrdinalIgnoreCase)) {
                    return false;
                }
            }
            return Filter == null || Filter(path, FileSystem.Of(path).FolderExists(path));
        }

        /// <summary>Right-click menu of line k: open, new file, new folder, rename, delete, copy path, refresh, then MoreItems.</summary>
        Menu MenuOf(int k) {
            string p = PathOf(k);
            if (HeaderMenu != null && Node(k) != null && _header.Contains(Node(k))) {
                Menu own = HeaderMenu(Node(k));
                if (own != null) {
                    return own;
                }
            }
            if (p == null) {
                return Node(k) != null ? EmptyMenu(false) : null;
            }
            bool folder = FileSystem.Of(p).FolderExists(p);
            Menu m = new Menu("Files");
            if (!folder || FileSystem.Of(p).Exists(p)) {
                m.Add("~O~pen", "Enter", null, "Open the file").Do(delegate() {
                    if (OpenFile != null) {
                        OpenFile(p);
                    }
                });
            }
            if (MoreItems != null) {
                MoreItems(m, p, folder);
            }
            if (m.Items.Count > 0) {
                m.Separator();
            }
            m.Add("Cu~t~", "Ctrl+X", null, "Move the file or folder with the next Paste").Do(delegate() { CutToClipboard(p); })
                .Add("~C~opy", "Ctrl+C", null, "Copy the file or folder with the next Paste").Do(delegate() { CopyToClipboard(p); })
                .Add("~P~aste", "Ctrl+V", null, "Put the cut or copied file into this folder").When(delegate() { return HasClipboard; }, "Nothing was cut or copied").Do(delegate() { Paste(FolderOf(k)); })
                .Add("D~u~plicate", "", null, "A copy beside it").Do(delegate() { Duplicate(p); })
                .Separator();
            m.Add("New ~F~ile...", "", null, "A new empty file in this folder").Do(delegate() { NewFile(FolderOf(k)); })
                .Add("New Fol~d~er...", "", null, "A new folder in this folder").Do(delegate() { NewFolder(FolderOf(k)); })
                .Separator()
                .Add("Re~n~ame...", "", null, "Give the file or folder another name").Do(delegate() { Rename(p); })
                .Add("De~l~ete...", "Del", null, "Delete the file or folder (asks first)").Do(delegate() { Delete(p); })
                .Separator()
                .Add("Copy Pat~h~", "", null, "The full path to the clipboard").Do(delegate() {
                    TextClipboard.Set(p);
                    App.Message = "Copied: " + p;
                })
                .Separator()
                .Add("~R~efresh", "", null, "Read the folders again").Do(Refresh);
            return m;
        }

        /// <summary>The menu of the empty area (and of header rows): MoreItems with a null path, then New file, New folder and Refresh for the root; null when there is nothing.</summary>
        Menu EmptyMenu(bool withFiles) {
            Menu m = new Menu("Files");
            if (MoreItems != null) {
                MoreItems(m, null, true);
            }
            if (withFiles && Root != null) {
                if (m.Items.Count > 0) {
                    m.Separator();
                }
                m.Add("~P~aste", "Ctrl+V", null, "Put the cut or copied file into the root folder").When(delegate() { return HasClipboard; }, "Nothing was cut or copied").Do(delegate() { Paste(Root); });
                m.Add("New ~F~ile...", "", null, "A new empty file in the root folder").Do(delegate() { NewFile(Root); })
                    .Add("New Fol~d~er...", "", null, "A new folder in the root folder").Do(delegate() { NewFolder(Root); })
                    .Separator()
                    .Add("~R~efresh", "", null, "Read the folders again").Do(Refresh);
            }
            return m.Items.Count > 0 ? m : null;
        }

        /// <summary>Asks for a name; a new empty file in a folder, then it shows in the tree and opens.</summary>
        public void NewFile(string dir) {
            if (dir == null) {
                return;
            }
            string name = App.InputBox("New File", "~N~ame", "");
            string p = Target(dir, name);
            if (p == null) {
                return;
            }
            if (FileSystem.Of(p).Exists(p) || FileSystem.Of(p).FolderExists(p)) {
                App.MessageBox("New File", "It exists already:\n" + p, "O~K~");
                return;
            }
            try {
                FileSystem.Of(p).WriteAll(p, new byte[0]);
            } catch (Exception ex) {
                App.MessageBox("New File", "Cannot make the file:\n" + ex.Message, "O~K~");
                return;
            }
            Reveal(p);
            if (OpenFile != null) {
                OpenFile(p);
            }
        }

        /// <summary>Asks for a name; a new folder in a folder, shown in the tree.</summary>
        public void NewFolder(string dir) {
            if (dir == null) {
                return;
            }
            string name = App.InputBox("New Folder", "~N~ame", "");
            string p = Target(dir, name);
            if (p == null) {
                return;
            }
            try {
                FileSystem.Of(p).MakeFolder(p);
            } catch (Exception ex) {
                App.MessageBox("New Folder", "Cannot make the folder:\n" + ex.Message, "O~K~");
                return;
            }
            Reveal(p);
        }

        /// <summary>Asks for a new name of a file or folder (not the root) and renames it; Renamed tells the program.</summary>
        public void Rename(string path) {
            if (path == null || string.Equals(path, Root, StringComparison.OrdinalIgnoreCase) || AllowRename != null && !AllowRename(path)) {
                return;
            }
            string name = App.InputBox("Rename", "~N~ew Name", Path.GetFileName(path));
            string p = Target(Path.GetDirectoryName(path), name);
            if (p == null || p == path) {
                return;
            }
            try {
                FileSystem.Of(path).Rename(path, p);
            } catch (Exception ex) {
                App.MessageBox("Rename", "Cannot rename:\n" + ex.Message, "O~K~");
                return;
            }
            if (Renamed != null) {
                Renamed(path, p);
            }
            Reveal(p);
        }

        /// <summary>Asks, then deletes a file or a folder with all it holds (not the root); Deleted tells the program.</summary>
        public void Delete(string path) {
            if (path == null || string.Equals(path, Root, StringComparison.OrdinalIgnoreCase) || AllowDelete != null && !AllowDelete(path)) {
                return;
            }
            // a container that is a file is deleted by the folder that holds it
            string holder = Path.GetDirectoryName(path);
            bool folder = FileSystem.Of(path).FolderExists(path) && !FileSystem.Of(path).Exists(path);
            string what = folder ? "the folder and everything in it" : "the file";
            if (!App.Confirm("Delete", "Delete " + what + "? This cannot be undone.\n" + path, "~D~elete")) {
                return;
            }
            try {
                FileSystem.Of(holder ?? path).Delete(path);
            } catch (Exception ex) {
                App.MessageBox("Delete", "Cannot delete:\n" + ex.Message, "O~K~");
                return;
            }
            if (Deleted != null) {
                Deleted(path);
            }
            Refresh();
        }

        /// <summary>The path of a new name in a folder; null (with a message) for no name or a name with a folder in it.</summary>
        string Target(string dir, string name) {
            if (name == null) {
                return null;
            }
            name = name.Trim();
            if (name.Length == 0) {
                return null;
            }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..") {
                App.MessageBox("Name", "Not a file name: " + name, "O~K~");
                return null;
            }
            return Path.Combine(dir, name);
        }
    }

    /// <summary>A file tree in a pane: a shell around a FileTree (see there for every member).</summary>
    public class FileTreeWindow : TreeWindow {
        /// <summary>The file tree the pane shows.</summary>
        public readonly FileTree Files;

        /// <summary>The tree of a folder; the root is open.</summary>
        public FileTreeWindow(UiApp app, string root) : base(app, "Files", null) {
            Files = new FileTree(app);
            Files.Refresher = Refresh;
            Files.ShowRow = ShowLine;
            Files.Bind(Tree);
            Closable = false;
            Files.SetRoot(root);
        }

        /// <summary>Builds the tree again.</summary>
        public override void Refresh() {
            Files.Rebuild();
        }

        /// <summary>Ctrl+X, Ctrl+C and Ctrl+V work on the selected file, before the program's text commands.</summary>
        public override bool OnKeyFirst(KeyEvent e) {
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && !e.Shift && Files.ClipboardKey(char.ToUpperInvariant(e.Ch), Tree.Nav.Selected)) {
                return true;
            }
            return base.OnKeyFirst(e);
        }
    }

    /// <summary>The file tree, its commands and menus, favorite folders and their settings for a program.</summary>
    public sealed class FileKit {
        readonly UiApp _app;

        /// <summary>The tree (made by the constructor; Show puts it in the side bar).</summary>
        public readonly FileTreeWindow Tree;
        /// <summary>Favorite folders (Go to favorite: the tree's root).</summary>
        public readonly List<string> Favorites = new List<string>();
        /// <summary>The file of the active text (File &gt; Show in tree; null: none).</summary>
        public Func<string> ActiveFile { get; set; }
        /// <summary>Called after the root changed (e.g. a terminal starts there).</summary>
        public event Action<string> RootChanged;

        /// <summary>The kit for an application: the tree is empty, or shows the folder that was open at the last exit and then
        /// comes up by itself. The folder dialog starts at the folder given. Registers its commands (file.folder, view.tree, view.refresh, files.*).</summary>
        public FileKit(UiApp app, string root) {
            _app = app;
            _startFolder = root;
            Tree = new FileTreeWindow(app, null);
            Tree.Files.AskOpenFolder = AskFolder;
            Tree.Refresh();                         // the row that opens a folder
            string last = LastFolder();
            if (last != null) {
                Tree.Files.SetRoot(last);
                app.Post(Show);
            }
            app.Command("file.closefolder", CloseFolder);
            app.Command("file.folder", AskFolder);
            app.Command("view.tree", Toggle);
            app.Command("view.explorer", delegate() { Show(); app.Activate(Tree); });
            app.Files = this;
            app.Command("view.refresh", delegate() { Tree.Refresh(); });
            app.Command("files.reveal", RevealActive);
            app.Command("files.newfile", delegate() { Tree.Files.NewFile(Tree.Files.FolderOf(Tree.Tree.Nav.Selected)); });
            app.Command("files.newfolder", delegate() { Tree.Files.NewFolder(Tree.Files.FolderOf(Tree.Tree.Nav.Selected)); });
            app.Command("files.rename", delegate() { Tree.Files.Rename(Tree.Files.PathOf(Tree.Tree.Nav.Selected)); });
            app.Command("files.delete", delegate() { Tree.Files.Delete(Tree.Files.PathOf(Tree.Tree.Nav.Selected)); });
            app.Command("files.favorites", AskFavorite);
            app.Command("files.addfavorite", delegate() { AddFavorite(Tree.Files.Root); });
        }

        readonly string _startFolder;

        /// <summary>The file that keeps the open folder between runs.</summary>
        string FolderFile {
            get { return Path.Combine(AppKit.HomeFolder(), _app.AppName + ".folder"); }
        }

        /// <summary>The folder open at the last exit (null: none, or it is gone).</summary>
        string LastFolder() {
            try {
                string[] lines = SettingsStore.Current.ReadLines(FolderFile);
                return lines != null && lines.Length > 0 && lines[0].Length > 0 && FileSystem.Of(lines[0]).FolderExists(lines[0]) ? lines[0] : null;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                return null;
            }
        }

        /// <summary>Notes the open folder ("": none).</summary>
        void KeepFolder(string dir) {
            try {
                SettingsStore.Current.WriteLines(FolderFile, new List<string> { dir });
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                // the folder is a convenience: the tree works without it
            }
        }

        /// <summary>File &gt; Close Folder: the tree is empty again.</summary>
        public void CloseFolder() {
            if (Tree.Files.Root == null) {
                return;
            }
            Tree.Files.SetRoot(null);
            KeepFolder("");
        }

        /// <summary>The root folder of the tree.</summary>
        public string Root {
            get { return Tree.Files.Root; }
        }

        /// <summary>Puts the tree into the left side bar and shows it.</summary>
        public void Show() {
            if (!_app.Windows.Contains(Tree)) {
                _app.AddWindow(Tree);
            }
            _app.DockWindow(Tree, DockSite.Left, 0);
            _app.LeftHidden = false;
        }

        /// <summary>View &gt; File tree: hides or shows the side bar with the tree.</summary>
        public void Toggle() {
            if (_app.LeftHidden || !_app.Windows.Contains(Tree)) {
                Show();
            } else {
                _app.LeftHidden = true;
            }
        }

        /// <summary>Another root: the tree shows it; RootChanged tells the program.</summary>
        public void SetRoot(string dir) {
            if (dir == null || !FileSystem.Of(dir).FolderExists(dir)) {
                return;
            }
            Tree.Files.SetRoot(dir);
            KeepFolder(Tree.Files.Root);
            Show();
            if (RootChanged != null) {
                RootChanged(Tree.Files.Root);
            }
        }

        /// <summary>File &gt; Open folder: asks for a folder, the tree's new root.</summary>
        public void AskFolder() {
            SetRoot(FileDialog.AskFolder(_app, "Open Folder", Tree.Files.Root));
        }

        /// <summary>File &gt; Show in tree: the active text's file selected in the tree (shown).</summary>
        public void RevealActive() {
            string f = ActiveFile != null ? ActiveFile() : null;
            if (f == null) {
                _app.Message = "No file to show";
                return;
            }
            Show();
            if (!Tree.Files.Reveal(f)) {
                _app.Message = "Not below " + Tree.Files.Root;
            }
        }

        /// <summary>Adds a folder to the favorites (once).</summary>
        public void AddFavorite(string dir) {
            if (dir == null) {
                return;
            }
            string full = Path.GetFullPath(dir);
            for (int i = 0; i < Favorites.Count; i++) {
                if (string.Equals(Favorites[i], full, StringComparison.OrdinalIgnoreCase)) {
                    return;
                }
            }
            Favorites.Add(full);
            _app.Message = "Favorite: " + full;
        }

        /// <summary>File &gt; Favorite folders: the list; Open makes one the root, Remove takes it out, Add adds the root.</summary>
        public void AskFavorite() {
            Dialog d = new Dialog("Favorite Folders", 0, 0);
            int w = 76;
            int h = Math.Min(Math.Max(10, Favorites.Count + 7), Dialog.MaxHeight(_app.Screen));
            d.Center(w, h, _app);
            ListBox list = new ListBox(2, 2, w - 4, h - 6);
            Action fill = delegate() {
                int keep = list.SelectedIndex;
                list.Items.Clear();
                for (int i = 0; i < Favorites.Count; i++) {
                    list.Items.Add(FileSystem.Of(Favorites[i]).FolderExists(Favorites[i]) ? Favorites[i] : Favorites[i] + "  (missing)");
                }
                list.SelectedIndex = Favorites.Count == 0 ? -1 : Math.Max(0, Math.Min(keep, Favorites.Count - 1));
            };
            fill();
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(DialogResult.Ok); };
            d.Add(list);
            Button open = new Button(2, h - 3, "~O~pen", DialogResult.Ok);
            open.Default = true;
            d.Add(open);
            Button add = new Button(13, h - 3, "~A~dd Root", DialogResult.Cancelled);
            add.Click += delegate(object sender, System.EventArgs args) {
                AddFavorite(Tree.Files.Root);
                fill();
            };
            d.Add(add);
            Button remove = new Button(28, h - 3, "~R~emove", DialogResult.Cancelled);
            remove.Click += delegate(object sender, System.EventArgs args) {
                if (list.SelectedIndex >= 0 && list.SelectedIndex < Favorites.Count) {
                    Favorites.RemoveAt(list.SelectedIndex);
                    fill();
                }
            };
            d.Add(remove);
            d.Add(new Button(w - 14, h - 3, "Cancel", 0));
            d.FocusOn(list);
            _app.Exec(d);
            if (d.Result == DialogResult.Ok && list.SelectedIndex >= 0 && list.SelectedIndex < Favorites.Count) {
                SetRoot(Favorites[list.SelectedIndex]);
            }
        }

        /// <summary>The kit's entries for a File menu: open folder, favorite folders.</summary>
        public void FileItems(Menu m) {
            m.Add("Open Fol~d~er...", "", "file.folder", "A folder for the file tree")
                .Add("Close Fold~e~r", "", "file.closefolder", "Empty the file tree")
                .When(delegate() { return Tree.Files.Root != null; }, "No folder is open")
                .Add("~F~avorite Folders...", "", "files.favorites", "Folders you go to often");
        }

        /// <summary>The kit's entries for a View menu: file tree, refresh, show the active file.</summary>
        public void ViewItems(Menu m) {
            m.Add("~F~ile Tree", "Ctrl+B", "view.tree", "Show or hide the file tree").Check(delegate() { return !_app.LeftHidden && _app.Windows.Contains(Tree); })
                .Add("~R~efresh File Tree", "F5", "view.refresh", "Read the folders again")
                .Add("Show File in Tree", "", "files.reveal", "Select the active text's file in the tree");
        }

        /// <summary>The kit's keys: Ctrl+B file tree, F5 refresh.</summary>
        public void BindKeys() {
            _app.BindScheme("view.tree", "view.explorer");
            _app.Bind("F5", "view.refresh");
        }

        /// <summary>The settings of the kit as key=value lines: favorites, hidden names, dot files.</summary>
        public void ToSettings(List<string> into) {
            for (int i = 0; i < Favorites.Count; i++) {
                into.Add("favorite." + i + "=" + Favorites[i]);
            }
            into.Add("files.hidden=" + string.Join(";", Tree.Files.HiddenNames));
            into.Add("files.dotfiles=" + (Tree.Files.ShowDotFiles ? "on" : "off"));
        }

        /// <summary>Takes one setting of the kit; false when the key is not the kit's.</summary>
        public bool SetSetting(string key, string value) {
            if (key.StartsWith("favorite.", StringComparison.Ordinal)) {
                if (value.Length > 0) {
                    AddFavorite(value);
                }
                return true;
            }
            if (key == "files.hidden") {
                Tree.Files.HiddenNames.Clear();
                string[] parts = value.Split(';');
                for (int i = 0; i < parts.Length; i++) {
                    if (parts[i].Trim().Length > 0) {
                        Tree.Files.HiddenNames.Add(parts[i].Trim());
                    }
                }
                Tree.Refresh();
                return true;
            }
            if (key == "files.dotfiles") {
                Tree.Files.ShowDotFiles = value == "on";
                Tree.Refresh();
                return true;
            }
            return false;
        }
    }
}
