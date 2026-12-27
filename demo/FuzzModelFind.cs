// tui-demo --fuzz-model, Replace All through the Replace dialog: the model replaces with .NET's Regex line by line and
// the editor has to hold the same text, and the old one again after Undo.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NjTui;

namespace TuiDemo {

    /// <summary>Random texts, searches and replacements, each one typed into the Replace dialog.</summary>
    sealed class FindSubject : Subject {
        UiApp _app;
        EditorKit _kit;
        EditorWindow _window;
        string _doc = "", _find = "", _replace = "", _expected = "", _case = "";
        bool _whole, _regex, _sensitive, _backward;
        int _open;                                          // 0 nothing, 1 the dialog, 2 the question
        volatile bool _go;
        volatile int _done;
        int _asked;
        bool _prompt;                                       // asked before each replacement, else Replace All
        readonly List<int[]> _matches = new List<int[]>();  // line and column of each match still to be asked about
        string[] _lines;
        int _shift, _line = -1;

        public override string Name { get { return "replace"; } }

        public override bool Modal { get { return false; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            _kit = new EditorKit(app, new EditorOptions());
            _window = new EditorWindow(app, _kit.Options);
            app.AddWindow(_window);
            app.Command("fuzz.replace", delegate() {
                _window.Current.SetText(_doc);
                _window.Current.CurL = 0;
                _window.Current.CurC = 0;
                _window.Current.AnchorL = -1;
                _kit.Search.CaseSensitive = _sensitive;
                _kit.Search.WholeWords = _whole;
                _kit.Search.Regex = _regex;
                _kit.Search.Backward = _backward;
                _kit.Search.FromCursor = false;
                _kit.Search.PromptOnReplace = _prompt;
                _kit.Find(true);
                _done++;
            });
            app.Bind("F5", "fuzz.replace");
        }

        /// <summary>The words of a random document.</summary>
        static string Document(Random r) {
            string[] words = { "a", "b", "ab", "ba", "aab", "A", "Ab", "x1", "_a", "a_", "(a)", "a.b", "12", " ", " ", "", ".", "-" };
            string s = "";
            for (int line = r.Next(1, 6); line > 0; line--) {
                for (int i = r.Next(7); i > 0; i--) {
                    s += words[r.Next(words.Length)];
                }
                s += line > 1 ? "\n" : "";
            }
            return s;
        }

        /// <summary>Picks the next search and works out what Replace All has to leave.</summary>
        void Pick(Random r) {
            _doc = Document(r);
            _regex = r.Next(2) == 0;
            _sensitive = r.Next(2) == 0;
            _whole = r.Next(4) == 0;
            _backward = r.Next(5) == 0;
            string pattern;
            if (_regex) {
                string[] finds = { "a", "b+", "a.", "\\d+", "(a)(b)", "^", "$", "a(?=b)", "(?<=a)b", "\\ba", "a|b", "^a", "b$", "[ab]{2}", "(?<n>a)" };
                _find = finds[r.Next(finds.Length)];
                string[] news = { "X", "", "<$0>", "$1$1", "a", "ab", "${n}-", "$$" };
                _replace = news[r.Next(news.Length)];
                if (_whole && (_find == "^" || _find == "$")) {
                    _whole = false;
                }
                pattern = _whole ? "\\b(?:" + _find + ")\\b" : _find;
            } else {
                string[] finds = { "a", "b", "ab", "A", " ", ".", "(", "a_", "12", "a.b" };
                _find = finds[r.Next(finds.Length)];
                string[] news = { "X", "", "a", "ab", "$0", "\\n" };
                _replace = news[r.Next(news.Length)];
                pattern = Regex.Escape(_find);
                if (_whole) {
                    pattern = (Word(_find[0]) ? "(?<!\\w)" : "") + pattern + (Word(_find[_find.Length - 1]) ? "(?!\\w)" : "");
                }
            }
            _prompt = !_regex && !_whole && !_backward && r.Next(2) == 0;
            Regex re = new Regex(pattern, _sensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
            string[] lines = _doc.Split('\n');
            for (int i = 0; i < lines.Length; i++) {
                lines[i] = _regex ? re.Replace(lines[i], _replace) : re.Replace(lines[i], delegate(Match m) { return _replace; });
            }
            _expected = string.Join("\n", lines);
            if (_prompt) {                                  // the answers decide what is replaced
                _lines = _doc.Split('\n');
                _matches.Clear();
                _line = -1;
                for (int i = 0; i < _lines.Length; i++) {
                    foreach (Match m in re.Matches(_lines[i])) {
                        _matches.Add(new int[] { i, m.Index, m.Length });
                    }
                }
                _expected = _doc;
            }
            _case = "find " + Quote(_find) + " new " + Quote(_replace) + (_regex ? " regex" : "") + (_whole ? " whole" : "")
                + (_sensitive ? " case" : "") + (_backward ? " backward" : "") + (_prompt ? " prompted" : "") + " in " + Quote(_doc);
        }

        /// <summary>The next match is replaced or left.</summary>
        void Answer(bool replace) {
            int[] m = _matches[0];
            _matches.RemoveAt(0);
            if (m[0] != _line) {
                _line = m[0];
                _shift = 0;
            }
            if (replace) {
                _lines[m[0]] = _lines[m[0]].Remove(m[1] + _shift, m[2]).Insert(m[1] + _shift, _replace);
                _shift += _replace.Length - m[2];
                _expected = string.Join("\n", _lines);
            }
        }

        /// <summary>A letter, digit or underscore.</summary>
        static bool Word(char c) {
            return char.IsLetterOrDigit(c) || c == '_';
        }

        public override string Step(Random r, out string what) {
            if (_open == 0) {
                Pick(r);
                what = "F5 " + _case;
                _open = 1;
                _asked++;
                return "\x1b[15~";
            }
            if (_open == 2) {                               // the question before a replacement
                int pick = r.Next(10);
                if (pick < 4) {
                    what = "Yes";
                    Answer(true);
                    _open = _matches.Count > 0 ? 2 : 0;
                    return "y";
                }
                if (pick < 7) {
                    what = "No";
                    Answer(false);
                    _open = _matches.Count > 0 ? 2 : 0;
                    return "n";
                }
                _open = 0;
                if (pick < 9) {
                    what = "All";
                    while (_matches.Count > 0) {
                        Answer(true);
                    }
                    return "a";
                }
                what = "Esc";
                _matches.Clear();
                return "\x1b";
            }
            what = "type " + _case;
            // the field's text is selected: Del clears it, then the new text; Alt+A is Replace All, Enter is Replace
            _open = _prompt && _matches.Count > 0 ? 2 : 0;
            return "\x1b[3~" + _find + "\t" + "\x1b[3~" + _replace + (_prompt ? "\r" : "\x1b" + "a");
        }

        public override string Check() {
            if (_open != 0) {
                return _app.Modal.Count == 1 ? null : "dialog: Replace or its question did not open";
            }
            if (_done != _asked || _app.Modal.Count > 0) {
                return "dialog: still open at the end";
            }
            string is_ = string.Join("\n", _window.Current.Lines.ToArray());
            if (is_ != _expected) {
                return "text: " + _case + " expected " + Quote(_expected) + ", holds " + Quote(is_);
            }
            if (_expected != _doc && !_prompt) {
                _window.Current.Undo();
                string back = string.Join("\n", _window.Current.Lines.ToArray());
                if (back != _doc) {
                    return "undo: one Undo after " + _case + " holds " + Quote(back);
                }
            }
            return null;
        }
    }
}
