// tui-demo --fuzz-model, the file dialog: the model knows the folder, the typed name, the selected file and the
// keyboard place, and so which name the dialog gives back.
using System;
using System.Collections.Generic;
using System.IO;
using NjTui;

namespace TuiDemo {

    /// <summary>Open and save dialogs over a small folder tree, driven by keys.</summary>
    sealed class FileSubject : Subject {
        const int AtName = 0, AtList = 1, AtTree = 2, AtOk = 3, AtUp = 4, AtCancel = 5;

        /// <summary>The folder all fuzzed dialogs live in.</summary>
        public static readonly string Base = Path.Combine(Path.GetTempPath(), "tui-fuzz-files-" + Environment.ProcessId);

        readonly bool _save;
        UiApp _app;
        string _dir = Base, _name = "";
        List<string> _files;
        int _selected, _focus;
        bool _box;                          // a message box lies on the dialog
        bool _fresh = true;                 // the name line was not edited: a key replaces all of it
        readonly List<string> _expected = new List<string>(), _results = new List<string>();

        /// <summary>Open or save comes from the random source; the folder tree is made once.</summary>
        public FileSubject(Random r) {
            _save = r.Next(2) == 0;
            if (!Directory.Exists(Base)) {
                Directory.CreateDirectory(Path.Combine(Base, "a", "ab"));
                Directory.CreateDirectory(Path.Combine(Base, "cx"));
                string[] files = { "ab.x", "Abc", "b.a", "bb", "x", "a/a", "a/c.x", "a/ab/abab" };
                for (int i = 0; i < files.Length; i++) {
                    File.WriteAllText(Path.Combine(Base, files[i]), "x");
                }
            }
            Fill();
        }

        public override string Name { get { return _save ? "save dialog" : "open dialog"; } }

        public override bool Modal { get { return false; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
        }

        /// <summary>Opens the dialog again and again and keeps what it gives back.</summary>
        public override void Run(UiApp app) {
            while (!app.Quit) {
                FileDialogOptions o = new FileDialogOptions();
                o.Save = _save;
                o.Start = Base;
                string result = FileDialog.Ask(app, "Fuzz File", o);
                if (app.Quit) {
                    break;
                }
                _results.Add(result ?? "-");
            }
        }

        /// <summary>The files of the folder, sorted as the dialog shows them.</summary>
        void Fill() {
            _files = new List<string>();
            string[] all = Directory.GetFiles(_dir);
            for (int i = 0; i < all.Length; i++) {
                _files.Add(Path.GetFileName(all[i]));
            }
            _files.Sort(StringComparer.OrdinalIgnoreCase);
            _selected = 0;
        }

        /// <summary>The dialog ends with this answer; a new one opens.</summary>
        void Finish(string result) {
            _expected.Add(result);
            _dir = Base;
            _name = "";
            _focus = AtName;
            _box = false;
            _fresh = true;
            Fill();
        }

        /// <summary>One folder up.</summary>
        void Up() {
            _dir = Path.GetDirectoryName(_dir);
            Fill();
        }

        /// <summary>The dialog takes an entry: a folder opens, a file is the answer, else a message box asks.</summary>
        void Accept(string entry) {
            if (entry == "..") {
                Up();
                return;
            }
            if (entry.Length == 0) {
                return;
            }
            string full = Path.Combine(_dir, entry);
            if (Directory.Exists(full)) {
                _dir = Path.GetFullPath(full);
                _name = "";
                Fill();
                return;
            }
            if (!_save && !File.Exists(full)) {
                string only = null;
                int count = 0;
                for (int i = 0; i < _files.Count; i++) {
                    if (_files[i].StartsWith(entry, StringComparison.OrdinalIgnoreCase)) {
                        only = _files[i];
                        count++;
                    }
                }
                if (count == 1) {
                    Finish(Path.Combine(_dir, only));
                } else {
                    _box = true;
                }
                return;
            }
            if (_save && File.Exists(full)) {
                _box = true;
                return;
            }
            Finish(full);
        }

        /// <summary>The name changed: the first file that starts with it is selected.</summary>
        void Follow() {
            if (_name.Length == 0 || _selected < _files.Count && _files[_selected] == _name) {
                return;
            }
            for (int i = 0; i < _files.Count; i++) {
                if (_files[i].StartsWith(_name, StringComparison.OrdinalIgnoreCase)) {
                    _selected = i;
                    return;
                }
            }
        }

        public override string Step(Random r, out string what) {
            if (_box) {
                bool esc = r.Next(3) == 0;
                what = esc ? "Esc closes the box" : "Enter closes the box";
                _box = false;           // the box preselects the harmless button
                return esc ? "\x1b" : "\r";
            }
            int pick = r.Next(100);
            if (pick < 20) {
                bool back = r.Next(3) == 0;
                what = back ? "Shift+Tab" : "Tab";
                _focus = (_focus + (back ? 5 : 1)) % 6;
                _fresh = _fresh || _focus == AtName;     // coming back to the name selects it
                return back ? "\x1b[Z" : "\t";
            }
            if (pick < 22) {
                what = "Esc";
                Finish("-");
                return "\x1b";
            }
            if (pick < 52) {
                what = "Enter";
                bool leaves = _dir == Base && (_focus == AtUp || (_focus == AtName || _focus == AtOk) && _name.Trim() == "..");
                if (leaves) {
                    what = "nothing";
                    return "";
                }
                if (_focus == AtTree) {
                    Fill();                     // the selected line is the shown folder
                } else if (_focus == AtUp) {
                    Up();
                } else if (_focus == AtCancel) {
                    Finish("-");
                } else if (_focus == AtList && _files.Count > 0) {
                    Accept(_files[_selected]);
                } else {
                    Accept(_name.Trim());
                }
                return "\r";
            }
            if (_focus == AtName) {
                what = "nothing";
                if (pick < 85) {
                    const string keys = "abcxABX.";
                    char c = keys[r.Next(keys.Length)];
                    if (_name.Length >= 6) {
                        return "";
                    }
                    what = "type " + c;
                    string typed = _fresh ? c.ToString() : _name + c;
                    _fresh = false;
                    if (typed != _name) {       // the same name typed over a selected one changes nothing
                        _name = typed;
                        Follow();
                    }
                    return c.ToString();
                }
                what = "Backspace";
                if (_name.Length > 0) {
                    _name = _fresh ? "" : _name.Substring(0, _name.Length - 1);
                    Follow();
                }
                _fresh = false;
                return "\x7f";
            }
            if (_focus == AtList) {
                if (pick < 90) {
                    int key = r.Next(4);
                    string[] names = { "Up", "Down", "Home", "End" };
                    what = names[key];
                    int to = key == 0 ? _selected - 1 : key == 1 ? _selected + 1 : key == 2 ? 0 : _files.Count - 1;
                    to = Math.Max(0, Math.Min(_files.Count - 1, to));
                    if (_files.Count > 0 && to != _selected) {
                        _selected = to;
                        _name = _files[_selected];
                    }
                    return "\x1b[" + "ABHF"[key];
                }
            }
            if ((_focus == AtList || _focus == AtTree) && _dir != Base) {
                what = "Backspace goes up";
                Up();
                return "\x7f";
            }
            what = "nothing";
            return "";
        }

        public override string Check() {
            if (string.Join("|", _results) != string.Join("|", _expected)) {
                return "answers: expected " + string.Join("|", _expected) + ", got " + string.Join("|", _results);
            }
            Dialog d = _app.Modal.Count > 0 ? _app.Modal[_app.Modal.Count - 1] as Dialog : null;
            if (d == null) {
                return "dialog: none is open";
            }
            InputLine name = null;
            ListBox list = null;
            int lists = 0;
            for (int i = 0; i < d.Controls.Count; i++) {
                if (name == null) {
                    name = d.Controls[i] as InputLine;
                }
                if (d.Controls[i] is ListBox && lists++ == 0) {
                    list = (ListBox)d.Controls[i];
                }
            }
            if (_box) {
                return list == null ? null : "message box: expected one, none is open";
            }
            if (name == null || list == null) {
                return "dialog: the file dialog is not on top, it is " + d.Title;
            }
            if (name.Text != _name) {
                return "name: expected " + Quote(_name) + ", holds " + Quote(name.Text);
            }
            if (string.Join("|", list.Items) != string.Join("|", _files)) {
                return "files: expected " + string.Join("|", _files) + ", shows " + string.Join("|", list.Items);
            }
            if (_files.Count > 0 && list.SelectedIndex != _selected) {
                return "selection: expected " + _selected + ", is " + list.SelectedIndex;
            }
            bool focus = _focus == AtName ? d.Focus == name : _focus == AtList ? d.Focus == list : d.Focus != name && d.Focus != list;
            return focus ? null : "focus: expected place " + _focus;
        }
    }
}
