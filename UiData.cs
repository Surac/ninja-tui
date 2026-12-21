// The data files of the library (syntax, fonts, icons): where the data folder lies and how its files are read, each on
// first use.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>The data files of the library (data/syntax, data/fonts, data/icons), each read on first use.</summary>
    public static class UiData {
        static string _root;

        /// <summary>The data folder. A program may set it before the library reads a file; unset, it is the data folder beside the program or in a folder above it.</summary>
        public static string Root {
            get {
                if (_root == null) {
                    _root = Path.Combine(AppContext.BaseDirectory, "data");
                    for (string dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir)) {
                        if (File.Exists(Path.Combine(dir, "data", "syntax", "languages.json"))) {
                            _root = Path.Combine(dir, "data");
                            break;
                        }
                    }
                }
                return _root;
            }
            set { _root = value; }
        }

        /// <summary>The full path of a file named below the data folder ("syntax/languages.json").</summary>
        public static string PathOf(string file) {
            return Path.Combine(Root, file.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>The text of a data file, null when it is missing.</summary>
        public static string Text(string file) {
            string path = PathOf(file);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        /// <summary>The words of a word list: the blank separated words of every line not starting with "# "; empty when the file is missing.</summary>
        public static string[] Words(string file) {
            List<string> res = new List<string>();
            string path = PathOf(file);
            if (File.Exists(path)) {
                foreach (string line in File.ReadLines(path)) {
                    if (!line.StartsWith("# ", StringComparison.Ordinal)) {
                        res.AddRange(line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                    }
                }
            }
            return res.ToArray();
        }
    }
}
