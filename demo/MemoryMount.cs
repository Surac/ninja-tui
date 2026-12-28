// A file system of its own for the demo ("mount:DIR"): the file DIR/demo.box is shown as a folder whose files live in
// memory. It is the example of a mount for FileSystem.Register.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NjTui;

namespace TuiDemo {

    // The files inside DIR/demo.box; README.TXT is read only.
    public sealed class MemoryMount : FileSystem {
        readonly string _root;
        readonly Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        // A box file at a path with two files in it.
        public MemoryMount(string root) {
            _root = root;
            _files[Path.Combine(root, "HELLO.TXT")] = Encoding.UTF8.GetBytes("hello from the box\n");
            _files[Path.Combine(root, "README.TXT")] = Encoding.UTF8.GetBytes("read only\n");
        }

        // The box and everything below it.
        public override bool Owns(string path) {
            return string.Equals(path, _root, StringComparison.Ordinal) || path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        // The box itself is a file as well as a folder.
        public override bool Exists(string path) {
            return path == _root || _files.ContainsKey(path);
        }

        // Only the box is a folder.
        public override bool FolderExists(string path) {
            return path == _root;
        }

        // The files of the box.
        public override List<FileSystemEntry> List(string folder) {
            List<FileSystemEntry> entries = new List<FileSystemEntry>();
            foreach (KeyValuePair<string, byte[]> file in _files) {
                if (folder == _root) {
                    entries.Add(new FileSystemEntry(Path.GetFileName(file.Key), file.Value.Length, DateTime.UnixEpoch, false));
                }
            }
            return entries;
        }

        // A file's bytes as a stream.
        public override Stream OpenRead(string path) {
            byte[] data;
            if (!_files.TryGetValue(path, out data)) {
                throw new FileNotFoundException("Not in the box: " + path);
            }
            return new MemoryStream(data, false);
        }

        // Stores the bytes of a file.
        public override void WriteAll(string path, byte[] data) {
            _files[path] = (byte[])data.Clone();
        }

        // Removes a file.
        public override void Delete(string path) {
            _files.Remove(path);
        }

        // The box has no folders.
        public override void MakeFolder(string path) {
            throw new IOException("The box has no folders");
        }

        // Another name for a file.
        public override void Rename(string from, string to) {
            byte[] data;
            if (!_files.TryGetValue(from, out data)) {
                throw new FileNotFoundException("Not in the box: " + from);
            }
            _files.Remove(from);
            _files[to] = data;
        }

        // README.TXT cannot be written.
        public override bool IsReadOnly(string path) {
            return Path.GetFileName(path) == "README.TXT";
        }

        // The box keeps no times.
        public override DateTime LastWriteTime(string path) {
            return DateTime.UnixEpoch;
        }
    }
}
