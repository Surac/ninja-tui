// The base of a window that holds a document of the program's own kind: a mark in its tab while it has changes, and
// Save / Don't Save / Cancel before it closes or the program ends (AppKit.Exit).
using System;

namespace NjTui {

    /// <summary>A docked document: set Modified on every change and implement Save; closing and AppKit's Exit ask first.</summary>
    public abstract class DocumentWindow : DockingPane, IBackedUp {
        string _name;
        bool _modified;
        long _revision;

        /// <summary>A document with the name its tab shows.</summary>
        protected DocumentWindow(UiApp app, string name) : base(app, name, 60, 16) {
            Site = DockSite.Editor;
            _name = name;
            Mark();
        }

        /// <summary>The name of the document (without the mark); Save sets it when the file name changes.</summary>
        public string DocumentName {
            get { return _name; }
            set {
                _name = value ?? "";
                Mark();
            }
        }

        /// <summary>The document has changes that are not saved: the tab shows a mark.</summary>
        public bool Modified {
            get { return _modified; }
            set {
                _modified = value;
                if (value) {
                    _revision++;
                } else {
                    App?.DropBackup(this);
                }
                Mark();
            }
        }

        /// <inheritdoc/>
        public long Revision {
            get { return _revision; }
        }

        /// <summary>The file the document was read from or is saved to (null: none yet); AppKit names it when it offers a backup.</summary>
        public virtual string DocumentPath {
            get { return null; }
        }

        /// <summary>The document as it is now, as Save would write it, for AppKit's backups (null: the document has none).</summary>
        public virtual byte[] BackupData() {
            return null;
        }

        /// <summary>Saves the document; false when the user cancelled or the write failed (the program has told them).</summary>
        public abstract bool Save();

        /// <summary>The tab's text: the name, with a mark in front while there are changes.</summary>
        void Mark() {
            Title = _name;
            TabTitle = _modified ? (App != null && App.Screen.Ascii ? "* " : "● ") + _name : _name;
        }

        /// <summary>Asks to save a changed document: Save, Don't Save or Cancel.</summary>
        public override bool CanClose() {
            if (!_modified) {
                return true;
            }
            int r = App.MessageBox("Unsaved Changes", "Save the changes to " + _name + "?", "~S~ave", "~D~on't Save", "Cancel");
            if (r == 0) {
                if (!Save()) {
                    return false;
                }
                Modified = false;
                return true;
            }
            return r == 1;
        }
    }
}
