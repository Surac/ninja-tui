// The key schemes: which keys run the commands every program has. VS Code is the scheme at first; a program or a later
// scheme (Vim, Emacs) registers its own table.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A key scheme: the keys of the commands every program has.</summary>
    public sealed class KeyScheme {
        /// <summary>The scheme's name, as the settings keep it.</summary>
        public string Name { get; private set; }
        readonly Dictionary<string, string[]> _keys = new Dictionary<string, string[]>(StringComparer.Ordinal);

        /// <summary>A scheme of pairs: a command, then its keys separated by spaces (the first one stands in the menus).</summary>
        public KeyScheme(string name, params string[] pairs) {
            Name = name;
            for (int i = 0; i + 1 < pairs.Length; i += 2) {
                _keys[pairs[i]] = pairs[i + 1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            }
        }

        /// <summary>The keys of a command (empty: the scheme gives it none).</summary>
        public string[] KeysOf(string command) {
            string[] keys;
            return _keys.TryGetValue(command, out keys) ? keys : Array.Empty<string>();
        }

        /// <summary>The keys of VS Code (https://code.visualstudio.com/docs/reference/default-keybindings). A terminal
        /// without the kitty keyboard protocol sends Ctrl+Shift+letter as Ctrl+letter and Ctrl+H as Backspace, so a
        /// command has a second key where one is free.</summary>
        public static readonly KeyScheme VsCode = new KeyScheme("VS Code",
            "file.new", "Ctrl+N",
            "file.open", "Ctrl+O",
            "file.save", "Ctrl+S",
            "file.saveas", "Ctrl+Shift+S",
            "window.close", "Ctrl+W Ctrl+F4 Alt+F3",
            "window.next", "Ctrl+Tab F6",
            "window.prev", "Ctrl+Shift+Tab Shift+F6",
            "view.quickopen", "Ctrl+P",
            "view.palette", "Ctrl+Shift+P",
            "view.sidebar", "Ctrl+B",
            "view.tree", "Ctrl+B",
            "view.explorer", "Ctrl+Shift+E",
            "view.split", "Ctrl+\\",
            "view.splitdown", "Ctrl+]",
            "view.wordwrap", "Alt+Z",
            "view.outline", "Ctrl+Shift+O",
            "search.find", "Ctrl+F",
            "search.next", "F3",
            "search.prev", "Shift+F3",
            "search.replace", "Ctrl+H Ctrl+R",
            "search.goto", "Ctrl+G",
            "search.findfiles", "Ctrl+Shift+F",
            "search.definition", "F12",
            "search.references", "Shift+F12",
            "edit.redo", "Ctrl+Y",
            "edit.comment", "Ctrl+/",
            "edit.deleteline", "Ctrl+Shift+K",
            "edit.linesup", "Alt+Up",
            "edit.linesdown", "Alt+Down");

        /// <summary>The schemes to choose from.</summary>
        public static readonly List<KeyScheme> All = new List<KeyScheme> { VsCode };
    }

    public partial class UiApp {
        KeyScheme _scheme = KeyScheme.VsCode;
        readonly List<string> _schemeCommands = new List<string>();      // bound from the scheme, in the order they were

        /// <summary>The scheme BindScheme takes its keys from; another one rebinds those commands, keys the user changed
        /// stay.</summary>
        public KeyScheme KeyScheme {
            get { return _scheme; }
            set {
                if (value == null || value == _scheme) {
                    return;
                }
                for (int i = 0; i < _schemeCommands.Count; i++) {
                    string[] old = _scheme.KeysOf(_schemeCommands[i]);
                    for (int k = 0; k < old.Length; k++) {
                        if (!_userKeys.Contains(old[k])) {
                            Unbind(old[k]);
                        }
                    }
                }
                _scheme = value;
                for (int i = 0; i < _schemeCommands.Count; i++) {
                    BindKeysOf(_schemeCommands[i]);
                }
            }
        }

        /// <summary>Binds the scheme's keys of the commands; a program calls Bind only for commands of its own.</summary>
        public void BindScheme(params string[] commands) {
            for (int i = 0; i < commands.Length; i++) {
                _schemeCommands.Remove(commands[i]);
                _schemeCommands.Add(commands[i]);
                BindKeysOf(commands[i]);
            }
        }

        /// <summary>Binds one command's keys of the scheme, but not over a key the user changed.</summary>
        void BindKeysOf(string command) {
            string[] keys = _scheme.KeysOf(command);
            for (int k = 0; k < keys.Length; k++) {
                if (!_userKeys.Contains(keys[k])) {
                    Bind(keys[k], command);
                }
            }
        }
    }
}
