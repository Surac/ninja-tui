// What a program needs around the files of a folder, as a kit like EditorKit and TermKit: a file tree pane
// (FileTree in any TreeView, FileTreeWindow as its pane: folders first, open folders kept, hidden names left out, watched for changes on disk) with file
// operations (new file, new folder, rename, delete, copy path), and FileKit with the commands, menus, keys, favorite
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
    public sealed class FileTree {
        readonly UiApp App;
        TreeView _tree;
        readonly HashSet<string> _open = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        FileSystemWatcher _watch;
        UiTimer _poll;                  // instead of the watcher where there is none that is safe
        Dictionary<string, long> _times;    // the last reading of Poll
        bool _dirty;                    // a change on disk waits for its refresh
        bool _stale;                    // the disk changed since the last build (or there is no watcher)
        readonly HashSet<string> _seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        readonly HashSet<TreeNode> _header = new HashSet<TreeNode>();
        readonly Dictionary<TreeNode, int> _rgb = new Dictionary<TreeNode, int>();
        readonly Dictionary<string, bool> _headerOpen = new Dictionary<string, bool>();  // header rows the user opened or closed

        /// <summary>The folder at the root of the tree.</summary>
        public string Root { get; private set; }
        /// <summary>Folder and file names left out of the tree (case ignored), e.g. .git, bin, obj.</summary>
        public readonly List<string> HiddenNames = new List<string>();
        /// <summary>Show names that start with a dot.</summary>
        public bool ShowDotFiles { get; set; } = true;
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
        /// <summary>Leaves out paths: called with the full path and true for a folder; false hides it (next to HiddenNames and ShowDotFiles).</summary>
        public Func<string, bool, bool> Filter { get; set; }
        /// <summary>Called once for every folder the tree sees for the first time: true opens it (a folder with a project file below it).</summary>
        public Func<string, bool> OpenByDefault { get; set; }
        /// <summary>SetRoot keeps which folders are open (and which ones OpenByDefault decided on) instead of closing all.</summary>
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
            tree.LineMenu = MenuOf;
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
            Root = Path.GetFullPath(dir);
            if (!KeepOpen) {
                _open.Clear();
                _seen.Clear();
            }
            _open.Add(Root);
            _seen.Add(Root);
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
            return Directory.Exists(p) ? p : Path.GetDirectoryName(p);
        }

        /// <summary>Opens the folders down to a path, selects its line and scrolls it into view; false when it is not below the root.</summary>
        public bool Reveal(string path) {
            string full = Path.GetFullPath(path);
            if (!Inside(full)) {
                return false;
            }
            string d = Path.GetDirectoryName(full);
            while (d != null && Inside(d)) {
                _open.Add(d);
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
            StringComparison c = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            string r = Root.TrimEnd(Path.DirectorySeparatorChar);
            return string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), r, c) || full.StartsWith(r + Path.DirectorySeparatorChar, c);
        }

        /// <summary>The root node; below every open folder its folders and files (folders first, by name).</summary>
        List<TreeNode> BuildTree() {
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
            if (_seen.Add(dir) && OpenByDefault != null && OpenByDefault(dir)) {
                _open.Add(dir);
            }
            node.Open = _open.Contains(dir);
            node.HasLazyChildren = true;
            if (!node.Open) {
                return;
            }
            string[] dirs;
            string[] files;
            try {
                dirs = Directory.GetDirectories(dir);
                files = Directory.GetFiles(dir);
            } catch (Exception) {
                return;
            }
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
            return Filter == null || Filter(path, Directory.Exists(path));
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
            bool folder = Directory.Exists(p);
            Menu m = new Menu("Files");
            if (!folder) {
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
            m.Add("New ~f~ile...", "", null, "A new empty file in this folder").Do(delegate() { NewFile(FolderOf(k)); })
                .Add("New fol~d~er...", "", null, "A new folder in this folder").Do(delegate() { NewFolder(FolderOf(k)); })
                .Add("Re~n~ame...", "", null, "Give the file or folder another name").Do(delegate() { Rename(p); })
                .Add("De~l~ete...", "Del", null, "Delete the file or folder (asks first)").Do(delegate() { Delete(p); })
                .Separator()
                .Add("Copy ~p~ath", "", null, "The full path to the clipboard").Do(delegate() {
                    TextClipboard.Set(p);
                    App.Message = "Copied: " + p;
                })
                .Add("~R~efresh", "", null, "Read the folders again").Do(Refresh);
            return m;
        }

        /// <summary>The menu of the empty area (and of header rows): MoreItems with a null path, then New file, New folder and Refresh for the root; null when there is nothing.</summary>
        Menu EmptyMenu(bool withFiles) {
            Menu m = new Menu("Files");
            if (MoreItems != null) {
                MoreItems(m, null, true);
            }
            if (withFiles) {
                if (m.Items.Count > 0) {
                    m.Separator();
                }
                m.Add("New ~f~ile...", "", null, "A new empty file in the root folder").Do(delegate() { NewFile(Root); })
                    .Add("New fol~d~er...", "", null, "A new folder in the root folder").Do(delegate() { NewFolder(Root); })
                    .Add("~R~efresh", "", null, "Read the folders again").Do(Refresh);
            }
            return m.Items.Count > 0 ? m : null;
        }

        /// <summary>Asks for a name; a new empty file in a folder, then it shows in the tree and opens.</summary>
        public void NewFile(string dir) {
            string name = App.InputBox("New File", "~N~ame", "");
            string p = Target(dir, name);
            if (p == null) {
                return;
            }
            if (File.Exists(p) || Directory.Exists(p)) {
                App.MessageBox("New File", "It exists already:\n" + p, "O~K~");
                return;
            }
            try {
                FileGuard.Check(p);
                File.WriteAllBytes(p, new byte[0]);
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
            string name = App.InputBox("New Folder", "~N~ame", "");
            string p = Target(dir, name);
            if (p == null) {
                return;
            }
            try {
                FileGuard.Check(p);
                Directory.CreateDirectory(p);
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
            string name = App.InputBox("Rename", "~N~ew name", Path.GetFileName(path));
            string p = Target(Path.GetDirectoryName(path), name);
            if (p == null || p == path) {
                return;
            }
            try {
                FileGuard.Check(path);
                FileGuard.Check(p);
                if (Directory.Exists(path)) {
                    Directory.Move(path, p);
                } else {
                    File.Move(path, p);
                }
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
            bool folder = Directory.Exists(path);
            string what = folder ? "the folder and everything in it" : "the file";
            if (!App.Confirm("Delete", "Delete " + what + "? This cannot be undone.\n" + path, "~D~elete")) {
                return;
            }
            try {
                FileGuard.Check(path);
                if (folder) {
                    Directory.Delete(path, true);
                } else {
                    File.Delete(path);
                }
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

        /// <summary>The folder at the root of the tree.</summary>
        public string Root {
            get { return Files.Root; }
        }

        /// <summary>Folder and file names left out of the tree (case ignored), e.g. .git, bin, obj.</summary>
        public List<string> HiddenNames {
            get { return Files.HiddenNames; }
        }

        /// <summary>Show names that start with a dot.</summary>
        public bool ShowDotFiles {
            get { return Files.ShowDotFiles; }
            set { Files.ShowDotFiles = value; }
        }

        /// <summary>Enter or a double click on a file.</summary>
        public Action<string> OpenFile {
            get { return Files.OpenFile; }
            set { Files.OpenFile = value; }
        }

        /// <summary>Adds entries of the program to a line's right-click menu (the menu, the path, true for a folder).</summary>
        public Action<Menu, string, bool> MoreItems {
            get { return Files.MoreItems; }
            set { Files.MoreItems = value; }
        }

        /// <summary>After a rename: the old and the new path (open texts can follow).</summary>
        public event Action<string, string> Renamed {
            add { Files.Renamed += value; }
            remove { Files.Renamed -= value; }
        }

        /// <summary>After a delete: the path.</summary>
        public event Action<string> Deleted {
            add { Files.Deleted += value; }
            remove { Files.Deleted -= value; }
        }

        /// <summary>A file changed on disk (when Watch is on; on the UI thread).</summary>
        public event Action<string> Changed {
            add { Files.Changed += value; }
            remove { Files.Changed -= value; }
        }

        /// <summary>An entry was created, deleted or renamed on disk (path, kind; when Watch is on; on the UI thread; the tree refreshes after the burst).</summary>
        public event Action<string, WatcherChangeTypes> EntryChanged {
            add { Files.EntryChanged += value; }
            remove { Files.EntryChanged -= value; }
        }

        /// <summary>
        /// Lines of the program above the root folder (a title, commands, a project view); null: none. Asked at every build.
        /// A row may have children (set Open for its first state; the user's opening and closing is kept by the texts on the
        /// way to it); a row whose Tag is a FileInfo (a file from anywhere) opens it. The rows have no path (PathOf gives null).
        /// </summary>
        public Func<List<TreeNode>> HeaderRows {
            get { return Files.HeaderRows; }
            set { Files.HeaderRows = value; }
        }

        /// <summary>The root folder and its files below the header rows; false: the header rows only (a project view). Call Refresh after a change.</summary>
        public bool ShowRoot {
            get { return Files.ShowRoot; }
            set { Files.ShowRoot = value; }
        }

        /// <summary>Enter or a double click on a header row.</summary>
        public event Action<TreeNode> HeaderActivated {
            add { Files.HeaderActivated += value; }
            remove { Files.HeaderActivated -= value; }
        }

        /// <summary>The right-click menu of a header row (null: the menu of the tree's empty space).</summary>
        public Func<TreeNode, Menu> HeaderMenu {
            get { return Files.HeaderMenu; }
            set { Files.HeaderMenu = value; }
        }

        /// <summary>Del on a header row.</summary>
        public Action<TreeNode> HeaderDelete {
            get { return Files.HeaderDelete; }
            set { Files.HeaderDelete = value; }
        }

        /// <summary>Colour, suffix and marker of a line: called with the full path and true for a folder (the root too); fill the FileLook.</summary>
        public Action<string, bool, FileLook> Decorate {
            get { return Files.Decorate; }
            set { Files.Decorate = value; }
        }

        /// <summary>Leaves out paths: called with the full path and true for a folder; false hides it (next to HiddenNames and ShowDotFiles).</summary>
        public Func<string, bool, bool> Filter {
            get { return Files.Filter; }
            set { Files.Filter = value; }
        }

        /// <summary>Called once for every folder the tree sees for the first time: true opens it (a folder with a project file below it).</summary>
        public Func<string, bool> OpenByDefault {
            get { return Files.OpenByDefault; }
            set { Files.OpenByDefault = value; }
        }

        /// <summary>SetRoot keeps which folders are open (and which ones OpenByDefault decided on) instead of closing all.</summary>
        public bool KeepOpen {
            get { return Files.KeepOpen; }
            set { Files.KeepOpen = value; }
        }

        /// <summary>Asked before a rename asks for the new name: false refuses (the program may tell why).</summary>
        public Func<string, bool> AllowRename {
            get { return Files.AllowRename; }
            set { Files.AllowRename = value; }
        }

        /// <summary>Asked before a delete asks for its confirmation: false refuses.</summary>
        public Func<string, bool> AllowDelete {
            get { return Files.AllowDelete; }
            set { Files.AllowDelete = value; }
        }

        /// <summary>Watch the root folder for changes on disk (default on).</summary>
        public bool Watch {
            get { return Files.Watch; }
            set { Files.Watch = value; }
        }

        /// <summary>Another root folder.</summary>
        public void SetRoot(string dir) {
            Files.SetRoot(dir);
        }

        /// <summary>Builds the tree again when the disk changed since the last build.</summary>
        public void RefreshNow() {
            Files.RefreshNow();
        }

        /// <summary>Builds the tree again.</summary>
        public override void Refresh() {
            Files.Rebuild();
        }

        /// <summary>The path of line k (null: none, also for a header row).</summary>
        public string PathOf(int k) {
            return Files.PathOf(k);
        }

        /// <summary>The folder of line k (the root when none).</summary>
        public string FolderOf(int k) {
            return Files.FolderOf(k);
        }

        /// <summary>Opens the folders down to a path and selects its line; false when it is not below the root.</summary>
        public bool Reveal(string path) {
            return Files.Reveal(path);
        }

        /// <summary>Asks for a name; a new empty file in a folder.</summary>
        public void NewFile(string dir) {
            Files.NewFile(dir);
        }

        /// <summary>Asks for a name; a new folder in a folder.</summary>
        public void NewFolder(string dir) {
            Files.NewFolder(dir);
        }

        /// <summary>Asks for a new name of a file or folder and renames it.</summary>
        public void Rename(string path) {
            Files.Rename(path);
        }

        /// <summary>Asks, then deletes a file or folder.</summary>
        public void Delete(string path) {
            Files.Delete(path);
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

        /// <summary>The kit for an application and a root folder; registers its commands (file.folder, view.tree, view.refresh, files.*).</summary>
        public FileKit(UiApp app, string root) {
            _app = app;
            Tree = new FileTreeWindow(app, root);
            app.Command("file.folder", AskFolder);
            app.Command("view.tree", Toggle);
            app.Command("view.refresh", delegate() { Tree.Refresh(); });
            app.Command("files.reveal", RevealActive);
            app.Command("files.newfile", delegate() { Tree.NewFile(Tree.FolderOf(Tree.Selected)); });
            app.Command("files.newfolder", delegate() { Tree.NewFolder(Tree.FolderOf(Tree.Selected)); });
            app.Command("files.rename", delegate() { Tree.Rename(Tree.PathOf(Tree.Selected)); });
            app.Command("files.delete", delegate() { Tree.Delete(Tree.PathOf(Tree.Selected)); });
            app.Command("files.favorites", AskFavorite);
            app.Command("files.addfavorite", delegate() { AddFavorite(Tree.Root); });
        }

        /// <summary>The root folder of the tree.</summary>
        public string Root {
            get { return Tree.Root; }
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
            if (dir == null || !Directory.Exists(dir)) {
                return;
            }
            Tree.SetRoot(dir);
            if (RootChanged != null) {
                RootChanged(Tree.Root);
            }
        }

        /// <summary>File &gt; Open folder: asks for a folder, the tree's new root.</summary>
        public void AskFolder() {
            SetRoot(FileDialog.AskFolder(_app, "Open Folder", Tree.Root));
        }

        /// <summary>File &gt; Show in tree: the active text's file selected in the tree (shown).</summary>
        public void RevealActive() {
            string f = ActiveFile != null ? ActiveFile() : null;
            if (f == null) {
                _app.Message = "No file to show";
                return;
            }
            Show();
            if (!Tree.Reveal(f)) {
                _app.Message = "Not below " + Tree.Root;
            }
        }

        /// <summary>Adds a folder to the favorites (once).</summary>
        public void AddFavorite(string dir) {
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
                    list.Items.Add(Directory.Exists(Favorites[i]) ? Favorites[i] : Favorites[i] + "  (missing)");
                }
                list.SelectedIndex = Favorites.Count == 0 ? -1 : Math.Max(0, Math.Min(keep, Favorites.Count - 1));
            };
            fill();
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(1); };
            d.Add(list);
            Button open = new Button(2, h - 3, "~O~pen", 1);
            open.Default = true;
            d.Add(open);
            Button add = new Button(13, h - 3, "~A~dd root", -1);
            add.Click += delegate(object sender, System.EventArgs args) {
                AddFavorite(Tree.Root);
                fill();
            };
            d.Add(add);
            Button remove = new Button(28, h - 3, "~R~emove", -1);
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
            if (d.Result == 1 && list.SelectedIndex >= 0 && list.SelectedIndex < Favorites.Count) {
                SetRoot(Favorites[list.SelectedIndex]);
            }
        }

        /// <summary>The kit's entries for a File menu: open folder, favorite folders.</summary>
        public void FileItems(Menu m) {
            m.Add("Open fol~d~er...", "", "file.folder", "Another folder for the file tree")
                .Add("Fa~v~orite folders...", "", "files.favorites", "Folders you go to often");
        }

        /// <summary>The kit's entries for a View menu: file tree, refresh, show the active file.</summary>
        public void ViewItems(Menu m) {
            m.Add("~F~ile tree", "Ctrl+B", "view.tree", "Show or hide the file tree").Check(delegate() { return !_app.LeftHidden && _app.Windows.Contains(Tree); })
                .Add("~R~efresh file tree", "F5", "view.refresh", "Read the folders again")
                .Add("Show file in tree", "", "files.reveal", "Select the active text's file in the tree");
        }

        /// <summary>The kit's keys: Ctrl+B file tree, F5 refresh.</summary>
        public void BindKeys() {
            _app.Bind("Ctrl+B", "view.tree");
            _app.Bind("F5", "view.refresh");
        }

        /// <summary>The settings of the kit as key=value lines: favorites, hidden names, dot files.</summary>
        public void ToSettings(List<string> into) {
            for (int i = 0; i < Favorites.Count; i++) {
                into.Add("favorite." + i + "=" + Favorites[i]);
            }
            into.Add("files.hidden=" + string.Join(";", Tree.HiddenNames));
            into.Add("files.dotfiles=" + (Tree.ShowDotFiles ? "on" : "off"));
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
                Tree.HiddenNames.Clear();
                string[] parts = value.Split(';');
                for (int i = 0; i < parts.Length; i++) {
                    if (parts[i].Trim().Length > 0) {
                        Tree.HiddenNames.Add(parts[i].Trim());
                    }
                }
                Tree.Refresh();
                return true;
            }
            if (key == "files.dotfiles") {
                Tree.ShowDotFiles = value == "on";
                Tree.Refresh();
                return true;
            }
            return false;
        }
    }
}
