// Where the library keeps settings lines (PROGRAM.conf, PROGRAM.trees, favorites): a program may put its own store in
// place of the built-in one.

namespace NjTui {

    /// <summary>Files of settings lines, UTF-8. Failures are IOException or UnauthorizedAccessException.</summary>
    public abstract class SettingsStore {

        /// <summary>The store the library uses; a program may replace it.</summary>
        public static SettingsStore Current { get; set; } = new DiskSettingsStore();

        /// <summary>The lines of a settings file, null when there is none.</summary>
        public abstract string[] ReadLines(string path);

        /// <summary>Writes a settings file anew and makes its folder.</summary>
        public abstract void WriteLines(string path, System.Collections.Generic.IReadOnlyList<string> lines);

        /// <summary>The built-in store.</summary>
        sealed class DiskSettingsStore : SettingsStore {
            /// <inheritdoc/>
            public override string[] ReadLines(string path) {
                return FileSystem.Of(path).Exists(path) ? TextStore.Current.ReadLines(path) : null;
            }

            /// <inheritdoc/>
            public override void WriteLines(string path, System.Collections.Generic.IReadOnlyList<string> lines) {
                string folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
                FileSystem.Of(folder).MakeFolder(folder);
                TextStore.Current.WriteLines(path, lines);
            }
        }
    }
}
