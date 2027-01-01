// A safe file write: the new content goes beside the file and takes its place only when it is complete, so a full
// disk or a crash keeps the old file.
using System;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>Writes files so that the old content survives a failed write.</summary>
    public static class FileSave {
        /// <summary>
        /// Writes data to path: into a new file beside it, then in its place. A link keeps pointing to its target, the
        /// target keeps its rights. Where no file can be made beside it, the file is written directly. Throws
        /// IOException or UnauthorizedAccessException like File.WriteAllBytes.
        /// </summary>
        public static void Replace(string path, byte[] data) {
            FileGuard.Check(path);
            string full = Path.GetFullPath(path);
            FileSystem mount = FileSystem.Of(full);
            if (mount != FileSystem.Disk) {
                if (mount.IsReadOnly(full)) {
                    throw new UnauthorizedAccessException("Access to the path '" + full + "' is denied (read only).");
                }
                mount.WriteAll(full, data);
                return;
            }
            ReplaceOnDisk(full, data);
        }

        /// <summary>Replace on the plain disk, whatever answers for the path otherwise.</summary>
        internal static void ReplaceOnDisk(string full, byte[] data) {
            bool exists = File.Exists(full);
            if (exists) {
                FileSystemInfo target = new FileInfo(full).ResolveLinkTarget(true);
                if (target != null) {
                    full = target.FullName;
                    FileGuard.Check(full);
                }
                if ((File.GetAttributes(full) & FileAttributes.ReadOnly) != 0) {
                    throw new UnauthorizedAccessException("Access to the path '" + full + "' is denied (read only).");
                }
            }
            string beside = full + "." + Path.GetRandomFileName() + ".new";
            FileStream f;
            try {
                f = new FileStream(beside, FileMode.CreateNew, FileAccess.Write);
            } catch (UnauthorizedAccessException) {
                File.WriteAllBytes(full, data);         // a folder that takes no new files, but the file may be written
                return;
            }
            try {
                using (f) {
                    f.Write(data, 0, data.Length);
                    f.Flush(true);                      // on the disk before the old content goes
                }
                if (exists && !OperatingSystem.IsWindows()) {
                    File.SetUnixFileMode(beside, File.GetUnixFileMode(full));
                }
                Move(beside, full, exists);
            } finally {
                if (File.Exists(beside)) {
                    File.Delete(beside);                // only after a failure
                }
            }
        }

        /// <summary>Writes a text (UTF-8 without a byte order mark) as Replace does.</summary>
        public static void ReplaceText(string path, string text) {
            Replace(path, new UTF8Encoding(false).GetBytes(text));
        }

        /// <summary>Puts the new file in the old one's place; on Windows the old file's rights and attributes stay.</summary>
        static void Move(string from, string to, bool exists) {
            if (exists && OperatingSystem.IsWindows()) {
                try {
                    File.Replace(from, to, null, true);
                    return;
                } catch (IOException) {                 // a file system without it (some network drives)
                } catch (PlatformNotSupportedException) {
                }
            }
            File.Move(from, to, true);
        }
    }
}
