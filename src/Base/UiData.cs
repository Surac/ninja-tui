// The data of the library: the syntax files in the data folder (where it lies and how its files are read, each on first
// use), the pixel fonts and text icons built into the assembly.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace NjTui {

    /// <summary>The data of the library: files of data/syntax, each read on first use, and the pixel fonts and text icons built into the assembly.</summary>
    public static class UiData {
        static string _root;

        /// <summary>The data folder. A program may set it before the library reads a file; unset, it is the data folder beside the program or in a folder above it.</summary>
        public static string Root {
            get {
                if (_root == null) {
                    // the product's folder is ninja/, the repository's data/; the syntax files lie in the group "assets",
                    // in older trees in the data folder itself
                    string[] places = new string[] { "ninja/assets", "data/assets", "data" };
                    _root = Path.Combine(AppContext.BaseDirectory, "data");
                    bool found = false;
                    for (string dir = AppContext.BaseDirectory; dir != null && !found; dir = Path.GetDirectoryName(dir)) {
                        for (int i = 0; i < places.Length; i++) {
                            string place = Path.Combine(dir, places[i].Replace('/', Path.DirectorySeparatorChar));
                            if (FileSystem.Of(dir).Exists(Path.Combine(place, "syntax", "languages.json"))) {
                                _root = place;
                                found = true;
                                break;
                            }
                        }
                    }
                }
                return _root;
            }
            set { _root = value; }
        }

        /// <summary>A resource built into the assembly (src/NjTui/Base/Resources: "pixel-fonts.bin", "text-icons.txt", "icon-names.txt").</summary>
        public static Stream Resource(string name) {
            return typeof(UiData).Assembly.GetManifestResourceStream("NjTui." + name);
        }

        /// <summary>The full path of a file named below the data folder ("syntax/languages.json").</summary>
        public static string PathOf(string file) {
            return Path.Combine(Root, file.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>The text of a data file, null when it is missing. A file that is not there may be packed in a ZIP named
        /// like its folder: "syntax/grammars/c.tmLanguage.json" in syntax/grammars.zip.</summary>
        public static string Text(string file) {
            string path = PathOf(file);
            if (FileSystem.Of(path).Exists(path)) {
                return TextStore.Current.ReadText(path);
            }
            string zip = Path.GetDirectoryName(path) + ".zip";
            if (!FileSystem.Of(zip).Exists(zip)) {
                return null;
            }
            using (ZipArchive archive = new ZipArchive(FileSystem.Of(zip).OpenRead(zip), ZipArchiveMode.Read)) {
                ZipArchiveEntry entry = archive.GetEntry(Path.GetFileName(path));
                if (entry == null) {
                    return null;
                }
                using (StreamReader reader = new StreamReader(entry.Open())) {
                    return reader.ReadToEnd();
                }
            }
        }

        /// <summary>The words of a word list: the blank separated words of every line not starting with "# "; empty when the file is missing.</summary>
        public static string[] Words(string file) {
            List<string> res = new List<string>();
            string path = PathOf(file);
            if (FileSystem.Of(path).Exists(path)) {
                foreach (string line in TextStore.Current.ReadLines(path)) {
                    if (!line.StartsWith("# ", StringComparison.Ordinal)) {
                        res.AddRange(line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                    }
                }
            }
            return res.ToArray();
        }
    }
}
