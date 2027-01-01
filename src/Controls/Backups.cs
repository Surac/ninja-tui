// What AppKit's backups need of a window: DocumentWindow and EditorWindow have it, a program's own windows implement it.
using System;
using System.IO;

namespace NjTui {

    /// <summary>A window whose unsaved changes AppKit copies into its backup folder (AppKit.BackupEvery).</summary>
    public interface IBackedUp {
        /// <summary>The name of the document, for the recovery question.</summary>
        string DocumentName { get; }
        /// <summary>The file the document was read from or is saved to (null: none yet).</summary>
        string DocumentPath { get; }
        /// <summary>The document has changes that are not saved.</summary>
        bool Modified { get; }
        /// <summary>Grows with every change, so that only a changed document is copied again.</summary>
        long Revision { get; }
        /// <summary>The document as it is now, as saving would write it (null: it has no backup).</summary>
        byte[] BackupData();
    }

    /// <summary>The copy written last for one window.</summary>
    sealed class BackupCopy {
        public string File;
        public long Revision;           // the revision the file holds

        /// <summary>Removes the file and its note.</summary>
        public void Delete() {
            try {
                FileGuard.Check(File);
                FileSystem.Of(File).Delete(File);
                if (FileSystem.Of(File + ".info").Exists(File + ".info")) {
                    FileSystem.Of(File + ".info").Delete(File + ".info");
                }
            } catch (Exception) {
                // a backup that stays is offered once more at the next start
            }
        }
    }
}
