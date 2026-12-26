// The folder and file model shared by the file dialogs (FileDialog, and a program's own pickers): a folder tree on the left (the drives, the path from the drive down to the current folder, then
// its subfolders) and the files of the current folder that fit the masks on the right. Choosing a folder higher up
// in the tree goes up the path.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>One line of the folder tree.</summary>
    public sealed class FolderLine {
        /// <summary>full path of the folder</summary>
        public string Path { get; set; }
        /// <summary>shown name</summary>
        public string Name { get; set; }
        /// <summary>indentation level</summary>
        public int Depth { get; set; }
        /// <summary>the folder whose files are shown</summary>
        public bool Current { get; set; }
        /// <summary>a folder above the current one (or the current one)</summary>
        public bool OnPath { get; set; }
    }

    /// <summary>Folders and files of a current folder.</summary>
    public sealed class FileBrowser {
        /// <summary>the current folder</summary>
        public string Dir { get; set; }
        /// <summary>file masks such as "*.txt" (empty: every file)</summary>
        public string[] Masks { get; set; }
        /// <summary>The folders shown above the files.</summary>
        public readonly List<FolderLine> Folders = new List<FolderLine>();
        /// <summary>names in Dir</summary>
        public readonly List<string> Files = new List<string>();
        /// <summary>a folder that could not be read</summary>
        public string Error { get; set; }

        /// <summary>A browser for the masks, starting in dir (the current folder when null or missing).</summary>
        public FileBrowser(string dir, string[] masks) {
            Masks = masks ?? new string[0];
            if (dir == null || !Directory.Exists(dir)) {
                dir = Directory.GetCurrentDirectory();
            }
            Load(Path.GetFullPath(dir));
        }

        /// <summary>Masks from a list such as "*.txt;*.md".</summary>
        public static string[] SplitMasks(string list) {
            List<string> r = new List<string>();
            string[] parts = (list ?? "").Split(';');
            for (int i = 0; i < parts.Length; i++) {
                string m = parts[i].Trim();
                if (m.Length > 0 && m != "*" && m != "*.*") {
                    r.Add(m);
                }
            }
            return r.ToArray();
        }

        /// <summary>Masks from file extensions such as ".tap".</summary>
        public static string[] ExtensionMasks(string[] extensions) {
            List<string> r = new List<string>();
            for (int i = 0; extensions != null && i < extensions.Length; i++) {
                r.Add("*" + extensions[i]);
            }
            return r.ToArray();
        }

        /// <summary>Shows a folder: the tree around it and its files; false (Error set) when it cannot be read.</summary>
        public bool Load(string dir) {
            List<string> subs = new List<string>();
            List<string> files = new List<string>();
            try {
                string[] ds = Directory.GetDirectories(dir);
                for (int i = 0; i < ds.Length; i++) {
                    string n = System.IO.Path.GetFileName(ds[i]);
                    if (!n.StartsWith(".", StringComparison.Ordinal)) {
                        subs.Add(ds[i]);
                    }
                }
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                if (Masks.Length == 0) {
                    string[] fs = Directory.GetFiles(dir);
                    for (int i = 0; i < fs.Length; i++) {
                        files.Add(System.IO.Path.GetFileName(fs[i]));
                    }
                } else {
                    for (int k = 0; k < Masks.Length; k++) {
                        string[] fs = Directory.GetFiles(dir, Masks[k]);
                        for (int i = 0; i < fs.Length; i++) {
                            if (seen.Add(fs[i])) {
                                files.Add(System.IO.Path.GetFileName(fs[i]));
                            }
                        }
                    }
                }
            } catch (IOException e) {
                Error = e.Message;
                return false;
            } catch (UnauthorizedAccessException e) {
                Error = e.Message;
                return false;
            } catch (ArgumentException e) {
                Error = e.Message;      // a name with characters no path may hold (NUL, on Windows also <>|...)
                return false;
            }
            Error = null;
            Dir = dir;
            subs.Sort(StringComparer.OrdinalIgnoreCase);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            Files.Clear();
            Files.AddRange(files);
            BuildTree(subs);
            return true;
        }

        /// <summary>The tree: other drives, the chain from the root down to Dir, then Dir's subfolders one level deeper.</summary>
        void BuildTree(List<string> subs) {
            Folders.Clear();
            List<string> chain = new List<string>();
            for (DirectoryInfo d = new DirectoryInfo(Dir); d != null; d = d.Parent) {
                chain.Insert(0, d.FullName);
            }
            string root = chain[0];
            List<string> roots = new List<string>();
            if (OperatingSystem.IsWindows()) {
                try {
                    DriveInfo[] drives = DriveInfo.GetDrives();
                    for (int i = 0; i < drives.Length; i++) {
                        if (drives[i].IsReady) {
                            roots.Add(drives[i].RootDirectory.FullName);
                        }
                    }
                } catch (IOException) {
                } catch (UnauthorizedAccessException) {
                }
            }
            if (!roots.Contains(root)) {
                roots.Add(root);
            }
            roots.Sort(StringComparer.OrdinalIgnoreCase);
            for (int r = 0; r < roots.Count; r++) {
                bool mine = string.Equals(roots[r], root, StringComparison.OrdinalIgnoreCase);
                if (!mine) {
                    Folders.Add(Line(roots[r], roots[r], 0, false, false));
                    continue;
                }
                for (int i = 0; i < chain.Count; i++) {
                    string name = i == 0 ? chain[i] : System.IO.Path.GetFileName(chain[i]);
                    Folders.Add(Line(chain[i], name, i, i == chain.Count - 1, true));
                }
                for (int i = 0; i < subs.Count; i++) {
                    Folders.Add(Line(subs[i], System.IO.Path.GetFileName(subs[i]), chain.Count, false, false));
                }
            }
        }

        /// <summary>A tree line.</summary>
        static FolderLine Line(string path, string name, int depth, bool current, bool onPath) {
            FolderLine l = new FolderLine();
            l.Path = path;
            l.Name = name;
            l.Depth = depth;
            l.Current = current;
            l.OnPath = onPath;
            return l;
        }

        /// <summary>The index of the current folder's line.</summary>
        public int CurrentIndex {
            get {
                for (int i = 0; i < Folders.Count; i++) {
                    if (Folders[i].Current) {
                        return i;
                    }
                }
                return 0;
            }
        }

        /// <summary>
        /// The text of a tree line: indentation, an open (▾) or closed (▸) mark and the name. When the current folder or one
        /// of its subfolders would not fit into width columns, the whole tree moves left, so that deep folders stay readable.
        /// </summary>
        public string FolderText(int i, int width) {
            int depth = 0;
            int need = 0;
            for (int k = 0; k < Folders.Count; k++) {
                if (Folders[k].Current) {
                    depth = Folders[k].Depth;
                }
            }
            for (int k = 0; k < Folders.Count; k++) {
                if (Folders[k].Current || !Folders[k].OnPath && Folders[k].Depth > depth) {
                    need = Math.Max(need, Folders[k].Depth * 2 + 2 + Folders[k].Name.Length);
                }
            }
            int shift = Math.Max(0, Math.Min(depth * 2, need - width));
            FolderLine l = Folders[i];
            return new string(' ', Math.Max(0, l.Depth * 2 - shift)) + (l.OnPath ? "▾ " : "▸ ") + l.Name;
        }

        /// <summary>Goes to the parent folder; false at the root.</summary>
        public bool Up() {
            if (string.Equals(System.IO.Path.GetPathRoot(Dir), Dir, StringComparison.OrdinalIgnoreCase)) {
                return false;
            }
            DirectoryInfo p = Directory.GetParent(Dir.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
            if (p == null) {
                return false;
            }
            return Load(p.FullName);
        }
    }
}
