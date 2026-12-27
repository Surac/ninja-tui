// tui-demo --fuzz-model, a Markdown page that follows a text while it is edited: it keeps what did not change, so after
// every edit it has to look exactly like a page laid out anew.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Edits lines of Markdown under a live page and compares it with a fresh one.</summary>
    sealed class PageSubject : Subject {
        const int Wide = 62, High = 1500;

        readonly Random _make;
        readonly List<string> _lines = new List<string>();
        MarkdownView _live, _fresh;
        string _wrong, _last = "";

        /// <summary>Texts and edits come from the random source.</summary>
        public PageSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "page"; } }

        public override void Build(UiApp app, Dialog d) {
            int count = _make.Next(30);
            for (int i = 0; i < count; i++) {
                _lines.Add(Line(_make));
            }
            _live = new MarkdownView(1, 1, Wide, 10);
            _fresh = new MarkdownView(1, 12, Wide, 5);
            _live.ShowLive(new HelpSystem().AddText("live", "Live", ""), delegate() { return string.Join("\n", _lines); });
            d.Add(_live);
            d.Add(_fresh);
            d.FocusOn(_live);
        }

        /// <summary>A line of Markdown of some kind.</summary>
        static string Line(Random r) {
            string[] lines = { "", "", "plain words here", "a longer paragraph that will not fit into one line of the page and so it wraps at blanks once or twice", "# Head", "## Second head", "### third *slant*",
                "- item", "  - deeper [link](a.md)", "1. one", "- [ ] box", "- [x] done", "> quoted", "> [!NOTE]", "```", "```c", "int x = 1; // c", "/* open", "close */", "| a | b |", "|---|---|", "| 1 | [l](b.md) |", "---",
                "**bold** and `code` [to](#head)", "more of it", "```njart" };
            return lines[r.Next(r.Next(40) == 0 ? lines.Length : lines.Length - 1)];
        }

        /// <summary>The rows the view draws on a screen of its own.</summary>
        List<string> Picture(MarkdownView view) {
            Screen s = new Screen(Wide + 4, High + 20);
            Rect laid = view.Bounds;
            view.Bounds = new Rect(0, 0, Wide, High);
            view.Draw(s);
            List<string> rows = new List<string>();
            char[] row = new char[2 * Wide];
            for (int y = 0; y < High; y++) {
                for (int x = 0; x < Wide; x++) {
                    row[2 * x] = s.CharAt(x, y);
                    row[2 * x + 1] = (char)('0' + s.AttrAt(x, y));
                }
                rows.Add(new string(row));
            }
            view.Bounds = laid;
            return rows;
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(10), at = _lines.Count == 0 ? 0 : r.Next(_lines.Count);
            if (pick < 3 || _lines.Count == 0) {
                what = "insert at " + at;
                for (int i = r.Next(1, 4); i > 0; i--) {
                    _lines.Insert(at, Line(r));
                }
            } else if (pick < 5) {
                what = "delete at " + at;
                _lines.RemoveRange(at, Math.Min(_lines.Count - at, r.Next(1, 4)));
            } else if (pick < 8) {
                what = "change " + at;
                _lines[at] = Line(r);
            } else {
                what = "type at " + at;
                _lines[at] += "x";
            }
            _last = what;
            _wrong = null;
            if (_live.Bounds.W > 0) {
                List<string> mine = Picture(_live);
                _fresh.SetMarkdown(string.Join("\n", _lines));
                _fresh.Width = Wide - 1;
                Picture(_fresh);                        // another width: everything is laid out anew
                _fresh.Width = Wide;
                List<string> anew = Picture(_fresh);
                for (int y = 0; y < High && _wrong == null; y++) {
                    if (mine[y] != anew[y]) {
                        _wrong = "row " + y + " after " + what + ": live \"" + Plain(mine[y]) + "\", anew \"" + Plain(anew[y]) + "\"\n" + string.Join("\\n", _lines);
                    }
                }
                int total, top, visible, freshTotal;
                _live.VScroll(out total, out top, out visible);
                _fresh.VScroll(out freshTotal, out top, out visible);
                if (_wrong == null && total != freshTotal) {
                    _wrong = "lines: live " + total + ", anew " + freshTotal;
                }
            }
            return "\x1b[B";
        }

        /// <summary>The characters of a row without their colours.</summary>
        static string Plain(string row) {
            string text = "";
            for (int i = 0; i < row.Length; i += 2) {
                text += row[i];
            }
            return text.TrimEnd();
        }

        public override string Check() {
            return _wrong;
        }
    }
}
