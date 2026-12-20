// A fence for writes: while Root is set, the library writes, creates and deletes files only below it. The input
// fuzzer sets it to its working folder, so that random keys in a file dialog (which may climb to any folder and take
// any typed path) cannot change files of the user. Programs call FileGuard.Check before their own writes.
using System;
using System.IO;

namespace NjTui {

    /// <summary>Keeps writes below one folder while Root is set (the fuzzer sets it).</summary>
    public static class FileGuard {
        /// <summary>The folder writes must stay in; null: no fence.</summary>
        public static string Root;

        /// <summary>True when the path may be written (no fence, or the path lies below Root).</summary>
        public static bool Allowed(string path) {
            string root = Root;
            if (root == null) {
                return true;
            }
            try {
                string full = Path.GetFullPath(path);
                string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                StringComparison cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return full.StartsWith(r, cmp);
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>Throws an IOException when the path may not be written.</summary>
        public static void Check(string path) {
            if (!Allowed(path)) {
                throw new IOException(path + " lies outside " + Root + " (FileGuard)");
            }
        }
    }
}
