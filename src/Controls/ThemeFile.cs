// Color themes as text files (NAME.theme): key=value lines over a built-in base theme. "base" names the built-in
// theme the file starts from; rgb.0 .. rgb.15 set the 16 palette slots (#RRGGBB); every colour attribute of Theme
// is two hex digits, background then foreground slot (EditText=1E: yellow on blue); the RGB overrides are #RRGGBB
// or "none"; a surface is "SLOT #RRGGBB" or "none". Keys a file leaves out keep the base theme's values.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace NjTui {

    /// <summary>Reads and writes color themes as .theme text files.</summary>
    public static class ThemeFile {
        /// <summary>The extension of theme files.</summary>
        public const string Extension = ".theme";

        /// <summary>The names of the .theme files in a folder (without the extension, sorted; none when it does not exist).</summary>
        public static List<string> Names(string folder) {
            List<string> names = new List<string>();
            if (folder == null || !Directory.Exists(folder)) {
                return names;
            }
            try {
                string[] files = Directory.GetFiles(folder, "*" + Extension);
                for (int i = 0; i < files.Length; i++) {
                    names.Add(Path.GetFileNameWithoutExtension(files[i]));
                }
            } catch (Exception) {
                return names;
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        /// <summary>Reads a theme file; its name is the file name. Throws IOException when it cannot be read.</summary>
        public static Theme Load(string path) {
            return FromText(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));
        }

        /// <summary>A theme from the text of a theme file (unknown keys and bad values are skipped).</summary>
        public static Theme FromText(string text, string name) {
            string[] lines = text.Replace("\r", "").Split('\n');
            string baseName = "dark";
            for (int i = 0; i < lines.Length; i++) {
                string k;
                string v;
                if (Split(lines[i], out k, out v) && k == "base" && Array.IndexOf(Theme.Names(), v) >= 0) {
                    baseName = v;
                }
            }
            Theme t = Theme.ByName(baseName);
            t.Rgb = (int[])t.Rgb.Clone();
            for (int i = 0; i < lines.Length; i++) {
                string k;
                string v;
                if (Split(lines[i], out k, out v)) {
                    Apply(t, k, v);
                }
            }
            t.Name = name;
            return t;
        }

        /// <summary>The text of a theme file: base, the 16 slots, then every attribute and override of the theme.</summary>
        public static string ToText(Theme t, string baseName) {
            StringBuilder sb = new StringBuilder();
            sb.Append("# nj-tui color theme. Attributes: two hex digits, background then foreground palette slot.\n");
            sb.Append("base=").Append(baseName).Append('\n');
            for (int i = 0; i < t.Rgb.Length; i++) {
                sb.Append("rgb.").Append(i).Append('=').Append(RgbText(t.Rgb[i])).Append('\n');
            }
            PropertyInfo[] fields = typeof(Theme).GetProperties(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++) {
                PropertyInfo f = fields[i];
                object v = f.GetValue(t);
                if (f.PropertyType == typeof(byte)) {
                    sb.Append(f.Name).Append('=').Append(((byte)v).ToString("X2", CultureInfo.InvariantCulture)).Append('\n');
                } else if (f.PropertyType == typeof(int)) {
                    sb.Append(f.Name).Append('=').Append((int)v < 0 ? "none" : RgbText((int)v)).Append('\n');
                } else if (f.PropertyType == typeof(char)) {
                    sb.Append(f.Name).Append('=').Append((char)v).Append('\n');
                } else if (f.PropertyType == typeof(Surface)) {
                    Surface s = v as Surface;
                    sb.Append(f.Name).Append('=').Append(s == null ? "none" : s.Slot + " " + RgbText(s.Rgb)).Append('\n');
                }
            }
            return sb.ToString();
        }

        /// <summary>Writes a theme file (FileGuard first); the base names the built-in theme it starts from.</summary>
        public static void Save(Theme t, string path, string baseName) {
            FileGuard.Check(path);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(path, ToText(t, baseName));
        }

        /// <summary>One line split at '=' (false for an empty line, a comment or a line without '=').</summary>
        static bool Split(string line, out string key, out string value) {
            key = null;
            value = null;
            int eq = line.IndexOf('=');
            if (eq <= 0 || line.TrimStart().StartsWith("#", StringComparison.Ordinal)) {
                return false;
            }
            key = line.Substring(0, eq).Trim();
            value = line.Substring(eq + 1).Trim();
            return true;
        }

        /// <summary>Sets one key of a theme (a slot, an attribute, an override, the desktop character or a surface).</summary>
        static void Apply(Theme t, string key, string value) {
            int n;
            if (key.StartsWith("rgb.", StringComparison.Ordinal)) {
                int slot;
                if (int.TryParse(key.Substring(4), out slot) && slot >= 0 && slot < t.Rgb.Length && ParseRgb(value, out n)) {
                    t.Rgb[slot] = n;
                }
                return;
            }
            PropertyInfo f = typeof(Theme).GetProperty(key, BindingFlags.Public | BindingFlags.Instance);
            if (f == null) {
                return;
            }
            if (f.PropertyType == typeof(byte)) {
                if (value.Length == 2 && int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) {
                    f.SetValue(t, (byte)n);
                }
            } else if (f.PropertyType == typeof(int)) {
                if (value == "none") {
                    f.SetValue(t, -1);
                } else if (ParseRgb(value, out n)) {
                    f.SetValue(t, n);
                }
            } else if (f.PropertyType == typeof(char)) {
                if (value.Length > 0) {
                    f.SetValue(t, value[0]);
                }
            } else if (f.PropertyType == typeof(Surface)) {
                string[] parts = value.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int slot;
                if (value == "none") {
                    f.SetValue(t, null);
                } else if (parts.Length == 2 && int.TryParse(parts[0], out slot) && slot >= 0 && slot < 16 && ParseRgb(parts[1], out n)) {
                    f.SetValue(t, new Surface(slot, n));
                }
            }
        }

        /// <summary>#RRGGBB as a number (false when it is not one).</summary>
        static bool ParseRgb(string s, out int rgb) {
            rgb = 0;
            s = s.TrimStart('#');
            return s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb);
        }

        /// <summary>A number as #RRGGBB.</summary>
        static string RgbText(int rgb) {
            return "#" + (rgb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
        }
    }
}
