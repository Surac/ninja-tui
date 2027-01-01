// The one way the library reaches the files a user opens: the plain disk, or a mount a program registers (a disk image,
// an archive, a server) so that editor, hex view, file dialog and file tree work inside it as on the disk.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace NjTui {

    /// <summary>One name in a folder listing.</summary>
    public sealed class FileSystemEntry {
        /// <summary>The name without its folder.</summary>
        public string Name { get; set; }
        /// <summary>The size in bytes (0 for a folder).</summary>
        public long Size { get; set; }
        /// <summary>When it was last written (UTC); DateTime.MinValue when unknown.</summary>
        public DateTime Time { get; set; }
        /// <summary>True for a folder.</summary>
        public bool Folder { get; set; }

        /// <summary>An entry with its values.</summary>
        public FileSystemEntry(string name, long size, DateTime time, bool folder) {
            Name = name;
            Size = size;
            Time = time;
            Folder = folder;
        }
    }

    /// <summary>
    /// Files and folders behind paths. A program derives from it and registers it for the paths of its mounts, such as
    /// C:\x\games.zip/disk1.d64/HELLO; every other path is the disk. A container (a file that can be walked into) answers
    /// true to both Exists and FolderExists. Paths arrive as Path.GetFullPath gives them, so on Windows with '\'.
    /// Failures are IOException or UnauthorizedAccessException. A mount that writes a real file does so through
    /// FileSave.Replace or calls FileGuard.Check first.
    /// </summary>
    public abstract class FileSystem {
        static readonly List<FileSystem> _mounts = new List<FileSystem>();

        /// <summary>The plain disk.</summary>
        public static readonly FileSystem Disk = new DiskFileSystem();

        /// <summary>What answers for a path that no mount owns: the plain disk until a program puts its own in its place.</summary>
        public static FileSystem Default { get; set; } = Disk;

        /// <summary>Adds a mount; the one registered last is asked first.</summary>
        public static void Register(FileSystem mount) {
            _mounts.Insert(0, mount);
        }

        /// <summary>Removes a mount.</summary>
        public static void Unregister(FileSystem mount) {
            _mounts.Remove(mount);
        }

        /// <summary>The mount that owns a path, else Default.</summary>
        public static FileSystem Of(string path) {
            for (int i = 0; path != null && i < _mounts.Count; i++) {
                if (_mounts[i].Owns(path)) {
                    return _mounts[i];
                }
            }
            return Default;
        }

        /// <summary>True for a container itself and every path inside it.</summary>
        public abstract bool Owns(string path);

        /// <summary>True when the path is a file.</summary>
        public abstract bool Exists(string path);

        /// <summary>True when the path can be listed: a folder or a container.</summary>
        public abstract bool FolderExists(string path);

        /// <summary>The names in a folder, in any order.</summary>
        public abstract List<FileSystemEntry> List(string folder);

        /// <summary>A stream that reads a file from its start.</summary>
        public abstract Stream OpenRead(string path);

        /// <summary>Writes a whole file, new or in place of the old one.</summary>
        public abstract void WriteAll(string path, byte[] data);

        /// <summary>Deletes a file, or a folder with all it holds.</summary>
        public abstract void Delete(string path);

        /// <summary>Makes a folder.</summary>
        public abstract void MakeFolder(string path);

        /// <summary>Gives a file or folder another path of the same mount.</summary>
        public abstract void Rename(string from, string to);

        /// <summary>True when a file cannot be written.</summary>
        public abstract bool IsReadOnly(string path);

        /// <summary>When a file was last written (UTC); DateTime.MinValue when unknown or missing.</summary>
        public abstract DateTime LastWriteTime(string path);

        /// <summary>The bytes of a file.</summary>
        public virtual byte[] ReadAll(string path) {
            using (Stream s = OpenRead(path)) {
                MemoryStream all = new MemoryStream();
                s.CopyTo(all);
                return all.ToArray();
            }
        }

        /// <summary>A stream that writes a file: append adds to what is there, else the file is new and none may be
        /// there yet.</summary>
        public virtual Stream OpenWrite(string path, bool append) {
            throw new IOException("A file cannot be written piece by piece here: " + path);
        }

        /// <summary>Copies one file of this file system; an existing file is never overwritten.</summary>
        public virtual void Copy(string from, string to) {
            if (Exists(to)) {
                throw new IOException("There is already a file " + to);
            }
            WriteAll(to, ReadAll(from));
        }

        /// <summary>The size of a file in bytes, -1 when there is none.</summary>
        public virtual long Length(string path) {
            if (!Exists(path)) {
                return -1;
            }
            using (Stream s = OpenRead(path)) {
                return s.Length;
            }
        }

        /// <summary>The full paths of the files of a folder whose name matches a mask such as *.md.</summary>
        public List<string> Files(string folder, string mask) {
            List<string> found = new List<string>();
            string expression = System.IO.Enumeration.FileSystemName.TranslateWin32Expression(mask);
            List<FileSystemEntry> all = List(folder);
            for (int i = 0; i < all.Count; i++) {
                if (!all[i].Folder && System.IO.Enumeration.FileSystemName.MatchesWin32Expression(expression, all[i].Name, OperatingSystem.IsWindows())) {
                    found.Add(Path.Combine(folder, all[i].Name));
                }
            }
            return found;
        }

        /// <summary>The disk.</summary>
        sealed class DiskFileSystem : FileSystem {
            /// <inheritdoc/>
            public override bool Owns(string path) {
                return true;
            }

            /// <inheritdoc/>
            public override bool Exists(string path) {
                return File.Exists(path);
            }

            /// <inheritdoc/>
            public override bool FolderExists(string path) {
                return Directory.Exists(path);
            }

            /// <inheritdoc/>
            public override List<FileSystemEntry> List(string folder) {
                List<FileSystemEntry> list = new List<FileSystemEntry>();
                foreach (FileSystemInfo e in new DirectoryInfo(folder).EnumerateFileSystemInfos()) {
                    FileInfo file = e as FileInfo;
                    long size = 0;
                    if (file != null) {
                        try {
                            size = file.Length;
                        } catch (IOException) {             // a link that points nowhere
                        }
                    }
                    if (file != null && size == 0 && Special(e.FullName)) {
                        continue;                           // a pipe or device: opening it would block
                    }
                    list.Add(new FileSystemEntry(e.Name, size, e.LastWriteTimeUtc, file == null));
                }
                return list;
            }

            /// <summary>statx(2); the result is 256 bytes with the mode at byte 28.</summary>
            [DllImport("libc", EntryPoint = "statx")]
            static extern int Statx(int folder, byte[] path, int flags, uint mask, byte[] result);

            /// <summary>True on Linux for a pipe, socket or device (also behind a link).</summary>
            static bool Special(string path) {
                if (!OperatingSystem.IsLinux()) {
                    return false;
                }
                byte[] result = new byte[256];
                try {
                    if (Statx(-100, System.Text.Encoding.UTF8.GetBytes(path + "\0"), 0, 1, result) != 0) {
                        return false;                       // a link that points nowhere
                    }
                } catch (EntryPointNotFoundException) {     // a C library without statx
                    return false;
                }
                int kind = BitConverter.ToUInt16(result, 28) & 0xF000;
                return kind != 0x8000 && kind != 0x4000;    // neither a regular file nor a folder
            }

            /// <inheritdoc/>
            public override Stream OpenRead(string path) {
                return File.OpenRead(path);
            }

            /// <inheritdoc/>
            public override Stream OpenWrite(string path, bool append) {
                FileGuard.Check(path);
                return new FileStream(path, append ? FileMode.Append : FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            }

            /// <inheritdoc/>
            public override void Copy(string from, string to) {
                FileGuard.Check(to);
                File.Copy(from, to);
            }

            /// <inheritdoc/>
            public override long Length(string path) {
                FileInfo file = new FileInfo(path);
                return file.Exists ? file.Length : -1;
            }

            /// <inheritdoc/>
            public override byte[] ReadAll(string path) {
                return File.ReadAllBytes(path);
            }

            /// <inheritdoc/>
            public override void WriteAll(string path, byte[] data) {
                FileGuard.Check(path);
                FileSave.ReplaceOnDisk(Path.GetFullPath(path), data);
            }

            /// <inheritdoc/>
            public override void Delete(string path) {
                FileGuard.Check(path);
                if (Directory.Exists(path)) {
                    Directory.Delete(path, true);
                } else {
                    File.Delete(path);
                }
            }

            /// <inheritdoc/>
            public override void MakeFolder(string path) {
                FileGuard.Check(path);
                Directory.CreateDirectory(path);
            }

            /// <inheritdoc/>
            public override void Rename(string from, string to) {
                FileGuard.Check(from);
                FileGuard.Check(to);
                if (Directory.Exists(from)) {
                    Directory.Move(from, to);
                } else {
                    File.Move(from, to);
                }
            }

            /// <inheritdoc/>
            public override bool IsReadOnly(string path) {
                return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;
            }

            /// <inheritdoc/>
            public override DateTime LastWriteTime(string path) {
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
        }
    }
}
