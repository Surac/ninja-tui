// "Insert Clipart...": the shared dialog of the programs over the folder cliparts of the shared folder (a folder per
// category, NAME.njart files): tree, search, preview; the answer is the picture as a Markdown ```njart block.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>Asks for a clipart of the library the clipart program keeps.</summary>
    public static class ClipartDialog {
        const string Z85Chars = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.-:+=^!/*?&<>()[]{}@%$#";

        /// <summary>Shows the dialog and returns the chosen clipart as Markdown (a ```njart block ending with a line break);
        /// null when cancelled or when there are no cliparts. folder: another library folder than the shared one.</summary>
        public static string Ask(UiApp app, string folder = null) {
            string name;
            return Ask(app, out name, folder);
        }

        /// <summary>As Ask, and name is the chosen clipart's file name without .njart (null with no choice).</summary>
        public static string Ask(UiApp app, out string name, string folder = null) {
            name = null;
            folder = folder ?? AppKit.HomeFolder("cliparts");
            List<KeyValuePair<string, string>> all = new List<KeyValuePair<string, string>>();    // "category/name" and path
            Scan(folder, "", all);
            if (all.Count == 0) {
                app.MessageBox("Insert Clipart", "There are no cliparts in " + folder + ". The program ninja-cliparts puts its collection there.", "O~K~");
                return null;
            }
            int w = Math.Min(Dialog.MaxWidth(app.Screen), 90), h = Math.Min(Dialog.MaxHeight(app.Screen), 30);
            int left = Math.Max(20, (w - 5) * 2 / 5);
            Dialog d = new Dialog("Insert Clipart", w, h);
            InputLine filter = new InputLine(2, 1, w - 4, "");
            filter.Placeholder = "Search by name";
            TreeView tree = new TreeView(2, 3, left, h - 7);
            PictureBox preview = new PictureBox(left + 3, 3, Math.Max(1, w - left - 5), h - 7);
            preview.Checkerboard = true;
            filter.Steers = tree;
            d.Add(filter);
            d.Add(tree);
            d.Add(preview);
            Button ok = new Button(w / 2 - 12, h - 3, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, h - 3, "~C~ancel", DialogResult.Cancelled));
            Fill(tree, all, "");
            string shown = null;
            tree.AfterSelect += delegate(object sender, EventArgs e) {
                string path = tree.SelectedNode != null ? tree.SelectedNode.Tag as string : null;
                if (path != shown) {
                    shown = path;
                    ImageData image = path != null ? Load(path) : null;
                    if (image != null) {
                        preview.SetImage(image);
                    } else {
                        preview.SetPicture(null, 0, 0, 1.0);
                    }
                }
            };
            tree.ItemActivate += delegate(object sender, EventArgs e) {
                if (tree.SelectedNode != null && tree.SelectedNode.Tag is string) {
                    d.Finish(DialogResult.Ok);
                }
            };
            filter.TextChanged += delegate { Fill(tree, all, filter.Text.Trim()); };
            d.Center(w, h, app);
            d.FocusOn(filter);
            app.Exec(d);
            string chosen = d.Result == DialogResult.Ok && tree.SelectedNode != null ? tree.SelectedNode.Tag as string : null;
            name = chosen == null ? null : Path.GetFileNameWithoutExtension(chosen);
            return chosen == null ? null : Markdown(chosen);
        }

        /// <summary>Adds the cliparts of a folder and of the folders in it, sorted by name.</summary>
        static void Scan(string folder, string category, List<KeyValuePair<string, string>> all) {
            if (!FileSystem.Default.FolderExists(folder)) {
                return;
            }
            List<FileSystemEntry> entries = FileSystem.Default.List(folder);
            entries.Sort(delegate(FileSystemEntry a, FileSystemEntry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            for (int i = 0; i < entries.Count; i++) {
                string path = Path.Combine(folder, entries[i].Name);
                if (entries[i].Folder) {
                    Scan(path, category.Length > 0 ? category + "/" + entries[i].Name : entries[i].Name, all);
                } else if (entries[i].Name.EndsWith(".njart", StringComparison.OrdinalIgnoreCase)) {
                    string name = Path.GetFileNameWithoutExtension(entries[i].Name);
                    all.Add(new KeyValuePair<string, string>(category + "/" + name, path));
                }
            }
        }

        /// <summary>The tree: the categories with their cliparts, or while searching the matches alone.</summary>
        static void Fill(TreeView tree, List<KeyValuePair<string, string>> all, string search) {
            List<TreeNode> roots = new List<TreeNode>();
            TreeNode category = null;
            string at = null;
            for (int i = 0; i < all.Count; i++) {
                int slash = all[i].Key.LastIndexOf('/');
                string folder = all[i].Key.Substring(0, Math.Max(0, slash));
                string name = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(all[i].Key.Substring(slash + 1).Replace('-', ' '));
                TreeNode node = new TreeNode(name);
                node.Tag = all[i].Value;
                if (search.Length > 0) {
                    if (name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 || all[i].Key.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) {
                        roots.Add(node);
                    }
                } else if (folder.Length == 0) {
                    roots.Add(node);
                } else {
                    if (folder != at) {
                        at = folder;
                        category = new TreeNode(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(folder));
                        if (folder == "ninja") {
                            roots.Insert(0, category);          // our own drawings come first
                        } else {
                            roots.Add(category);
                        }
                    }
                    category.Add(node);
                }
            }
            tree.Roots = roots;
            tree.Refresh();
        }

        /// <summary>The picture of the first ```njart block of a text, as the dialog's preview shows it (for a PictureBox);
        /// null when the text has none that can be read.</summary>
        public static ImageData Image(string markdown) {
            if (markdown == null) {
                return null;
            }
            string[] lines = markdown.Replace("\r", "").Split('\n');
            int at = 0;
            while (at < lines.Length && !(lines[at].StartsWith("```", StringComparison.Ordinal) && lines[at].Substring(3).Trim() == "njart")) {
                at++;
            }
            StringBuilder data = new StringBuilder();
            int i = at + 1;
            while (i < lines.Length && !lines[i].StartsWith("```", StringComparison.Ordinal)) {
                data.Append(lines[i]).Append('\n');
                i++;
            }
            return i < lines.Length ? ToImage(NjArtPicture.Decode(data.ToString())) : null;
        }

        /// <summary>The picture of a clipart file; null when it cannot be read.</summary>
        static ImageData Load(string path) {
            try {
                return ToImage(NjArtPicture.Read(FileSystem.Default.ReadAll(path)));
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is IndexOutOfRangeException) {
                return null;
            }
        }

        /// <summary>The picture in true color (null: none).</summary>
        static ImageData ToImage(NjArtPicture p) {
            if (p == null) {
                return null;
            }
            ImageData image = new ImageData(p.W, p.H);
            for (int i = 0; i < image.Argb.Length; i++) {
                image.Argb[i] = (p.Cover[i] << 24) | ColorModels.Xterm(p.Index[i]);
            }
            return image;
        }

        /// <summary>The file as a Markdown ```njart block: its bytes as Z85 lines of 75 characters.</summary>
        static string Markdown(string path) {
            byte[] file = FileSystem.Default.ReadAll(path);
            StringBuilder text = new StringBuilder("```njart\n");
            int column = 0;
            for (int i = 0; i < file.Length; i += 4) {
                ulong v = 0;
                for (int k = 0; k < 4; k++) {
                    v = v * 256 + (i + k < file.Length ? file[i + k] : (byte)0);
                }
                char[] five = new char[5];
                for (int k = 4; k >= 0; k--) {
                    five[k] = Z85Chars[(int)(v % 85)];
                    v /= 85;
                }
                text.Append(five);
                column += 5;
                if (column >= 75) {
                    text.Append('\n');
                    column = 0;
                }
            }
            if (column > 0) {
                text.Append('\n');
            }
            return text.Append("```\n").ToString();
        }
    }
}
