// Moving and copying in a FileTree: cut, copy, paste, duplicate and drag and drop (Ctrl copies). Files are only touched
// through FileSystem, which checks FileGuard.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    public sealed partial class FileTree {
        string _clipPath;               // what was cut or copied (null: nothing)
        bool _clipCut;

        /// <summary>True when a file or folder was cut or copied.</summary>
        public bool HasClipboard {
            get { return _clipPath != null; }
        }

        /// <summary>Remembers a file or folder to be moved by Paste.</summary>
        public void CutToClipboard(string path) {
            SetClipboard(path, true);
        }

        /// <summary>Remembers a file or folder to be copied by Paste.</summary>
        public void CopyToClipboard(string path) {
            SetClipboard(path, false);
        }

        /// <summary>Takes a path (not the root) as what Paste works on.</summary>
        void SetClipboard(string path, bool cut) {
            if (path == null || path == Root) {
                return;
            }
            _clipPath = path;
            _clipCut = cut;
            App.Message = (cut ? "Cut: " : "Copied: ") + Path.GetFileName(path);
        }

        /// <summary>Moves or copies what was cut or copied into a folder.</summary>
        public void Paste(string folder) {
            if (_clipPath == null) {
                return;
            }
            if (Transfer(_clipPath, folder, !_clipCut) && _clipCut) {
                _clipPath = null;
            }
        }

        /// <summary>A copy of a file or folder beside it, under a free name.</summary>
        public void Duplicate(string path) {
            if (path != null && path != Root) {
                Transfer(path, Path.GetDirectoryName(path), true);
            }
        }

        /// <summary>Ctrl+X, C or V on line k; false for other keys.</summary>
        public bool ClipboardKey(char key, int k) {
            switch (key) {
                case 'X':
                    CutToClipboard(FileOf(k));
                    return true;
                case 'C':
                    CopyToClipboard(FileOf(k));
                    return true;
                case 'V':
                    string file = FileOf(k);
                    Paste(PathOf(k) == null && file != null ? Path.GetDirectoryName(file) : FolderOf(k));
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The path of line k, also of a header row that carries a FileInfo (a search hit).</summary>
        string FileOf(int k) {
            TreeNode n = Node(k);
            FileInfo f = n != null ? n.Tag as FileInfo : null;
            return f != null ? f.FullName : PathOf(k);
        }

        /// <summary>Lets the lines of a tree view be dragged onto folders.</summary>
        void BindDrag(TreeView tree) {
            tree.DragPayload = delegate(int k) {
                string p = PathOf(k);
                return p == null || p == Root ? null : p;
            };
            tree.DragOver = delegate(object payload, int k, bool ctrl) {
                string folder = DropFolder(k);
                string source = (string)payload;
                if (folder == null || IsBelow(folder, source) || !ctrl && SamePath(folder, Path.GetDirectoryName(source))) {
                    App.Message = "Cannot drop " + Path.GetFileName(source) + " here";
                    return -1;
                }
                App.Message = (ctrl ? "Copy " : "Move ") + Path.GetFileName(source) + " to " + Path.GetFileName(folder) + "   (Ctrl copies, Esc cancels)";
                for (int i = 0; i < _tree.Rows.Count; i++) {
                    if (PathOf(i) != null && SamePath(PathOf(i), folder)) {
                        return i;
                    }
                }
                return -1;
            };
            tree.Drop = delegate(object payload, int k, bool ctrl) {
                string folder = DropFolder(k);
                if (folder != null) {
                    Transfer((string)payload, folder, ctrl);
                }
            };
        }

        /// <summary>The folder a drop on line k goes into (-1: below the lines, the root; -2: outside the tree, none).</summary>
        string DropFolder(int k) {
            if (k == -2 || !ShowRoot) {
                return null;
            }
            if (k >= 0 && PathOf(k) == null) {
                return null;                        // a header row
            }
            return k < 0 ? Root : FolderOf(k);
        }

        /// <summary>The same file or folder (case as the system sees it).</summary>
        static bool SamePath(string a, string b) {
            return string.Equals(a, b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        /// <summary>True when a path is a folder or lies below it.</summary>
        static bool IsBelow(string path, string folder) {
            StringComparison c = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(path, folder, c) || path.StartsWith(folder + Path.DirectorySeparatorChar, c);
        }

        /// <summary>True for a real folder; an archive or image that only opens like one is a file.</summary>
        static bool IsFolder(string path) {
            return FileSystem.Of(path).FolderExists(path) && !FileSystem.Of(path).Exists(path);
        }

        /// <summary>True when there is a file or folder of that path.</summary>
        static bool Taken(string path) {
            return FileSystem.Of(path).Exists(path) || FileSystem.Of(path).FolderExists(path);
        }

        /// <summary>The first free name "name copy.ext", "name copy 2.ext" ... in a folder.</summary>
        static string FreeName(string folder, string name, bool isFolder) {
            string ext = isFolder ? "" : Path.GetExtension(name);
            string stem = name.Substring(0, name.Length - ext.Length);
            if (stem.Length == 0) {                 // a dot file
                stem = name;
                ext = "";
            }
            string p = Path.Combine(folder, stem + " copy" + ext);
            for (int i = 2; Taken(p); i++) {
                p = Path.Combine(folder, stem + " copy " + i + ext);
            }
            return p;
        }

        /// <summary>
        /// Moves or copies a file or folder into a folder. A name that is taken asks: Replace (files only), Keep Both or
        /// Cancel; a copy into its own folder keeps both. True when it was done.
        /// </summary>
        public bool Transfer(string source, string folder, bool copy) {
            if (source == null || folder == null || source == Root) {
                return false;
            }
            string title = copy ? "Copy" : "Move";
            if (!Taken(source)) {
                App.MessageBox(title, "It is not there any more:\n" + source, "O~K~");
                return false;
            }
            bool isFolder = IsFolder(source);
            if (isFolder && IsBelow(folder, source)) {
                App.MessageBox(title, "A folder cannot go into itself.", "O~K~");
                return false;
            }
            string name = Path.GetFileName(source);
            string target = Path.Combine(folder, name);
            bool here = SamePath(target, source);
            if (here && !copy || !copy && AllowRename != null && !AllowRename(source)) {
                return false;
            }
            bool replace = false;
            if (here) {
                target = FreeName(folder, name, isFolder);
            } else if (Taken(target)) {
                int choice;
                if (!isFolder && !IsFolder(target)) {
                    choice = App.MessageBox(title, "There is already a file of that name:\n" + target, "~K~eep Both", "~R~eplace", "Cancel");
                    replace = choice == 1;
                } else {
                    choice = App.MessageBox(title, "The name is taken already:\n" + target, "~K~eep Both", "Cancel");
                    choice = choice == 1 ? 2 : choice;
                }
                if (choice != 0 && choice != 1) {
                    return false;
                }
                if (!replace) {
                    target = FreeName(folder, name, isFolder);
                }
            }
            try {
                // the old file stays until the new one is complete
                string made = replace ? FreeName(folder, name, false) : target;
                bool moved = false;
                if (!copy && FileSystem.Of(source) == FileSystem.Of(made)) {
                    try {
                        FileSystem.Of(source).Rename(source, made);
                        moved = true;
                    } catch (IOException) {
                        // another drive: copy and delete below
                    }
                }
                if (!moved) {
                    CopyTree(source, made, isFolder);
                    if (!copy) {
                        FileSystem.Of(source).Delete(source);
                    }
                }
                if (replace) {
                    FileSystem.Of(target).Delete(target);
                    FileSystem.Of(made).Rename(made, target);
                }
            } catch (Exception ex) {
                App.MessageBox(title, "Cannot " + title.ToLowerInvariant() + ":\n" + ex.Message, "O~K~");
                Refresh();
                return false;
            }
            if (!copy && Renamed != null) {
                Renamed(source, target);
            }
            Reveal(target);
            return true;
        }

        /// <summary>Copies a file, or a folder with all it holds; links to folders are refused (they can loop).</summary>
        static void CopyTree(string from, string to, bool isFolder) {
            FileSystem a = FileSystem.Of(from), b = FileSystem.Of(to);
            if (!isFolder) {
                if (a == b) {
                    a.Copy(from, to);
                } else {
                    b.WriteAll(to, a.ReadAll(from));
                }
                return;
            }
            if (Directory.Exists(from) && (File.GetAttributes(from) & FileAttributes.ReparsePoint) != 0) {
                throw new IOException("A link to a folder is not copied: " + from);
            }
            b.MakeFolder(to);
            List<FileSystemEntry> entries = a.List(from);
            for (int i = 0; i < entries.Count; i++) {
                string child = Path.Combine(from, entries[i].Name);
                CopyTree(child, Path.Combine(to, entries[i].Name), IsFolder(child));
            }
        }
    }
}
