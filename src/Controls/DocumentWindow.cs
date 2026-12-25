// The base of a window that holds a document of the program's own kind: a mark in its tab while it has changes, and
// Save / Discard / Cancel before it closes or the program ends (AppKit.Exit).
using System;

namespace NjTui {

    /// <summary>A docked document: set Modified on every change and implement Save; closing and AppKit's Exit ask first.</summary>
    public abstract class DocumentWindow : DockingPane {
        string _name;
        bool _modified;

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
                Mark();
            }
        }

        /// <summary>Saves the document; false when the user cancelled or the write failed (the program has told them).</summary>
        public abstract bool Save();

        /// <summary>The tab's text: the name, with a mark in front while there are changes.</summary>
        void Mark() {
            Title = _name;
            TabTitle = _modified ? (App != null && App.Screen.Ascii ? "* " : "● ") + _name : _name;
        }

        /// <summary>Asks to save a changed document: Save, Discard or Cancel.</summary>
        public override bool CanClose() {
            if (!_modified) {
                return true;
            }
            int r = App.MessageBox("Close", _name + " has changes that are not saved.", "~S~ave", "~D~iscard", "Cancel");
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
