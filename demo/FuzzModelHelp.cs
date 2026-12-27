// tui-demo --fuzz-model, the Markdown viewer's links: the model knows the page shown, how far it is scrolled, the
// selected link and the pages Back returns to.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Pages of numbered lines that link to each other: Tab, Enter, clicks, scrolling and Back.</summary>
    sealed class HelpSubject : Subject {
        const int Pages = 6, Rows = 12, Head = 6;
        readonly HelpSystem _help = new HelpSystem();
        readonly List<string[]> _lines = new List<string[]>();     // per page: the target of each line's link, or null
        readonly List<int[]> _back = new List<int[]>();            // page, top, link
        MarkdownView _view;
        int _page, _top, _link = -1;

        /// <summary>The pages come from the random source.</summary>
        public HelpSubject(Random make) {
            for (int p = 0; p < Pages; p++) {
                string[] lines = new string[1 + make.Next(40) + Head + 1];     // the big title above, a blank line below
                string markdown = "";
                for (int i = Head; i < lines.Length - 1; i++) {
                    if (make.Next(5) == 0) {
                        lines[i] = "t" + make.Next(Pages);
                        markdown += "- [line " + i + " of page " + p + "](" + lines[i] + ")\n";
                    } else {
                        markdown += "- line " + i + " of page " + p + "\n";
                    }
                }
                _lines.Add(lines);
                _help.AddText("t" + p, "Page " + p, markdown);
            }
        }

        public override string Name { get { return "help"; } }

        public override void Build(UiApp app, Dialog d) {
            _view = new MarkdownView(1, 1, 70, Rows);
            _view.Help = _help;
            d.Add(_view);
            d.FocusOn(_view);
            _view.Show("t0");
        }

        /// <summary>The lines of the shown page that carry a link.</summary>
        List<int> Links() {
            List<int> at = new List<int>();
            for (int i = 0; i < _lines[_page].Length; i++) {
                if (_lines[_page][i] != null) {
                    at.Add(i);
                }
            }
            return at;
        }

        /// <summary>The page scrolls to a line.</summary>
        void ScrollTo(int top) {
            _top = Math.Max(0, Math.Min(Math.Max(0, _lines[_page].Length - Rows), top));
        }

        /// <summary>A link is followed to another page (the same page stays as it is read anew).</summary>
        void Follow(string target) {
            int next = int.Parse(target.Substring(1));
            if (next != _page) {
                _back.Add(new int[] { _page, _top, _link });
            }
            _page = next;
            _top = 0;
            _link = -1;
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            List<int> links = Links();
            if (pick < 30) {
                bool shift = r.Next(3) == 0;
                what = shift ? "Shift+Tab" : "Tab";
                if (links.Count == 0) {
                    what = "nothing";               // the dialog's next control, and there is none
                    return "";
                }
                if (_link < 0) {
                    _link = shift ? links.Count - 1 : 0;
                    for (int i = 0; i < links.Count && !shift; i++) {
                        if (links[i] >= _top) {
                            _link = i;
                            break;
                        }
                    }
                } else {
                    _link = (_link + (shift ? links.Count - 1 : 1)) % links.Count;
                }
                if (links[_link] < _top) {
                    _top = links[_link];
                }
                if (links[_link] >= _top + Rows) {
                    _top = links[_link] - Rows + 1;
                }
                return shift ? "\x1b[Z" : "\t";
            }
            if (pick < 45) {
                what = "Enter";
                if (_link < 0 || _link >= links.Count) {
                    what = "nothing";
                    return "";
                }
                Follow(_lines[_page][links[_link]]);
                return "\r";
            }
            if (pick < 60) {
                what = "Backspace";
                if (_back.Count > 0) {
                    int[] v = _back[_back.Count - 1];
                    _back.RemoveAt(_back.Count - 1);
                    _page = v[0];
                    _top = v[1];
                    _link = v[2];
                }
                return "\x7f";
            }
            if (pick < 70) {
                int row = r.Next(Rows), line = _top + row;
                what = "click row " + row;
                if (line >= _lines[_page].Length || _lines[_page][line] == null) {
                    return Click(_view.Bounds.X + 50, _view.Bounds.Y + row);
                }
                _link = links.IndexOf(line);
                Follow(_lines[_page][line]);
                return Click(_view.Bounds.X + 6, _view.Bounds.Y + row);
            }
            int key = r.Next(8);
            string[] names = { "Up", "Down", "PgUp", "PgDn", "Home", "End", "wheel up", "wheel down" };
            string[] codes = { "\x1b[A", "\x1b[B", "\x1b[5~", "\x1b[6~", "\x1b[H", "\x1b[F", "", "" };
            what = names[key];
            ScrollTo(key == 0 ? _top - 1 : key == 1 ? _top + 1 : key == 2 ? _top - Rows : key == 3 ? _top + Rows : key == 4 ? 0 : key == 5 ? int.MaxValue / 2 : key == 6 ? _top - 3 : _top + 3);
            if (key >= 6) {
                return "\x1b[<" + (key == 6 ? 64 : 65) + ";" + (_view.Bounds.X + 3) + ";" + (_view.Bounds.Y + 3) + "M";
            }
            return codes[key];
        }

        public override string Check() {
            int total, top, visible;
            _view.VScroll(out total, out top, out visible);
            if (total != _lines[_page].Length) {
                return "page: expected " + _page + " of " + _lines[_page].Length + " lines, shows " + total;
            }
            if (top != _top) {
                return "top: expected " + _top + ", is " + top;
            }
            string text = _view.RenderedText();
            if (text.IndexOf("of page " + _page, StringComparison.Ordinal) < 0) {
                return "page: expected " + _page;
            }
            return null;
        }
    }
}
