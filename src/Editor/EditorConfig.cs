// EditorConfig (editorconfig.org): per-folder settings that apply to the files below the .editorconfig file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>Reads the .editorconfig files above a file.</summary>
    public static class EditorConfig {

        /// <summary>The properties (lower-case keys and values) that apply to a file; nearer files and later sections win.</summary>
        public static Dictionary<string, string> For(string path) {
            Dictionary<string, string> props = new Dictionary<string, string>(StringComparer.Ordinal);
            List<string> files = new List<string>();
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            while (dir != null) {
                string cfg = Path.Combine(dir, ".editorconfig");
                if (FileSystem.Of(cfg).Exists(cfg)) {
                    files.Add(cfg);
                    if (IsRoot(cfg)) {
                        break;
                    }
                }
                dir = Path.GetDirectoryName(dir);
            }
            for (int i = files.Count - 1; i >= 0; i--) {
                Apply(files[i], Path.GetFullPath(path), props);
            }
            return props;
        }

        /// <summary>True when the file's preamble says root = true.</summary>
        static bool IsRoot(string cfg) {
            string[] lines;
            try {
                lines = TextStore.Current.ReadLines(cfg);
            } catch (IOException) {
                return false;
            }
            for (int i = 0; i < lines.Length; i++) {
                string l = lines[i].Trim();
                if (l.StartsWith("[")) {
                    return false;
                }
                if (l.Replace(" ", "").ToLowerInvariant() == "root=true") {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Adds the properties of the sections of a file that match the path.</summary>
        static void Apply(string cfg, string path, Dictionary<string, string> props) {
            string[] lines;
            try {
                lines = TextStore.Current.ReadLines(cfg);
            } catch (IOException) {
                return;
            }
            string baseDir = Path.GetDirectoryName(cfg);
            bool on = false;
            for (int i = 0; i < lines.Length; i++) {
                string l = lines[i].Trim();
                if (l.Length == 0 || l[0] == '#' || l[0] == ';') {
                    continue;
                }
                if (l[0] == '[' && l[l.Length - 1] == ']') {
                    on = Matches(l.Substring(1, l.Length - 2), baseDir, path);
                    continue;
                }
                int eq = l.IndexOf('=');
                if (on && eq > 0) {
                    props[l.Substring(0, eq).Trim().ToLowerInvariant()] = l.Substring(eq + 1).Trim().ToLowerInvariant();
                }
            }
        }

        /// <summary>True when a section glob matches the file (a glob without a slash matches the name at any depth).</summary>
        static bool Matches(string glob, string baseDir, string path) {
            string rel = path.Substring(baseDir.Length).TrimStart(Path.DirectorySeparatorChar, '/').Replace('\\', '/');
            string g = glob;
            if (g.IndexOf('/') < 0) {
                g = "**/" + g;
            } else if (g.StartsWith("/")) {
                g = g.Substring(1);
            }
            try {
                return Regex.IsMatch(rel, "^" + GlobToRegex(g) + "$", RegexOptions.CultureInvariant);
            } catch (ArgumentException) {
                return false;
            }
        }

        /// <summary>Converts an EditorConfig glob (*, **, ?, [seq], [!seq], {a,b}, {n..m}) to a regular expression.</summary>
        static string GlobToRegex(string g) {
            StringBuilder b = new StringBuilder();
            int braces = 0;
            for (int i = 0; i < g.Length; i++) {
                char c = g[i];
                if (c == '*') {
                    if (i + 1 < g.Length && g[i + 1] == '*') {
                        i++;
                        if (i + 1 < g.Length && g[i + 1] == '/') {
                            i++;
                            b.Append("(?:.*/)?");
                        } else {
                            b.Append(".*");
                        }
                    } else {
                        b.Append("[^/]*");
                    }
                } else if (c == '?') {
                    b.Append("[^/]");
                } else if (c == '[') {
                    int e = g.IndexOf(']', i + 1);
                    if (e < 0) {
                        b.Append("\\[");
                    } else {
                        string seq = g.Substring(i + 1, e - i - 1);
                        b.Append('[').Append(seq.StartsWith("!") ? "^" + seq.Substring(1) : seq).Append(']');
                        i = e;
                    }
                } else if (c == '{') {
                    int e = g.IndexOf('}', i + 1);
                    string inner = e > 0 ? g.Substring(i + 1, e - i - 1) : "";
                    Match range = Regex.Match(inner, "^(-?\\d+)\\.\\.(-?\\d+)$");
                    if (range.Success) {
                        int lo = int.Parse(range.Groups[1].Value);
                        int hi = int.Parse(range.Groups[2].Value);
                        b.Append("(?:");
                        for (int k = lo; k <= hi && k - lo < 1000; k++) {
                            b.Append(k > lo ? "|" : "").Append(k);
                        }
                        b.Append(')');
                        i = e;
                    } else {
                        braces++;
                        b.Append("(?:");
                    }
                } else if (c == '}' && braces > 0) {
                    braces--;
                    b.Append(')');
                } else if (c == ',' && braces > 0) {
                    b.Append('|');
                } else if (c == '\\' && i + 1 < g.Length) {
                    b.Append(Regex.Escape(g[i + 1].ToString()));
                    i++;
                } else {
                    b.Append(Regex.Escape(c.ToString()));
                }
            }
            return b.ToString();
        }
    }
}
