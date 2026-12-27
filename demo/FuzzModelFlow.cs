// tui-demo --fuzz-model, the text of a random document set into random frames with parts left free (RichFlow, as a page
// layout uses it): the layout has to end, keep every character in order, and find each placed character again.
using System;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>Flows random documents into random frames.</summary>
    sealed class FlowSubject : Subject {
        readonly Random _make;
        UiApp _app;
        RichDocument _doc;
        RichFlow _flow;
        RichFrame[] _frames;
        string _wrong;

        /// <summary>Documents and frames come from the random source.</summary>
        public FlowSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "flow"; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            Label l = new Label(2, 2, "flow", null);
            d.Add(l);
            Lay(_make);
        }

        /// <summary>A line of Markdown of some kind.</summary>
        static string Line(Random r) {
            string[] starts = { "", "", "", "# ", "## ", "- ", "1. ", "> ", "[TOC]", "---", "| a | b |", "<!-- pagebreak -->", "{indent=30 right=20 first=-50}", "{tabs=\"5l 9c 20r 25d\"}", "![x](y.png){height=40}" };
            StringBuilder b = new StringBuilder(starts[r.Next(starts.Length)]);
            int words = r.Next(12);
            for (int i = 0; i < words; i++) {
                int length = r.Next(10) == 0 ? 20 + r.Next(90) : 1 + r.Next(8);
                b.Append(r.Next(10) == 0 ? "\t" : " ");
                b.Append(new string(r.Next(20) == 0 ? '中' : (char)('a' + r.Next(26)), length));
            }
            if (r.Next(12) == 0) {
                b.Append('\\');
            }
            return b.ToString();
        }

        /// <summary>A new document in new frames.</summary>
        void Lay(Random r) {
            _doc = new RichDocument();
            _doc.Features = RichFeatures.All | RichFeatures.Layout | RichFeatures.Indent | RichFeatures.Breaks | RichFeatures.TabStops | RichFeatures.Contents;
            StringBuilder md = new StringBuilder();
            int lines = 1 + r.Next(25);
            for (int i = 0; i < lines; i++) {
                md.Append(Line(r)).Append('\n');
                if (r.Next(3) == 0) {
                    md.Append('\n');
                }
            }
            _doc.SetMarkdown(md.ToString());
            if (r.Next(2) == 0) {
                _doc.SetParagraph(r.Next(_doc.ParagraphCount), 1 + r.Next(4), (RichAlign)r.Next(3), false);
            }
            _frames = new RichFrame[1 + r.Next(30)];
            for (int i = 0; i < _frames.Length; i++) {
                RichFrame f = new RichFrame(r.Next(8) == 0 ? r.Next(6) : 4 + r.Next(60), r.Next(8) == 0 ? r.Next(3) : 1 + r.Next(30));
                while (r.Next(3) == 0) {
                    f.Exclude.Add(new Rect(r.Next(60) - 5, r.Next(30) - 3, r.Next(40), r.Next(12)));
                }
                _frames[i] = f;
            }
            _flow = new RichFlow(_doc);
            _flow.Fill(delegate(int n) { return n < _frames.Length ? _frames[n] : null; });
            Judge(r);
        }

        /// <summary>Checks the layout through the flow's public face; what is wrong goes to _wrong.</summary>
        void Judge(Random r) {
            _wrong = null;
            int lastFrame = 0, lastRow = -1;
            for (int p = 0; p < _doc.ParagraphCount; p++) {
                string text = _doc.Runs(p).Count == 0 ? "" : null;
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < _doc.Runs(p).Count; i++) {
                    b.Append(_doc.Runs(p)[i].Text);
                }
                text = b.ToString();
                RichKind kind = _doc.KindOf(p);
                if (kind == RichKind.Contents || kind == RichKind.Page) {
                    continue;
                }
                for (int c = 0; c < text.Length; c++) {
                    int frame, column, row;
                    bool found = _flow.CellOf(p, c, out frame, out column, out row);
                    if (!found) {
                        if (!_flow.Overflow) {
                            _wrong = "character " + c + " of paragraph " + p + " (" + kind + ") was not placed, and the flow says it all fits";
                            return;
                        }
                        continue;
                    }
                    if (frame < lastFrame || frame == lastFrame && row < lastRow) {
                        _wrong = "paragraph " + p + " character " + c + " stands before the one in front of it";
                        return;
                    }
                    lastFrame = frame;
                    lastRow = row;
                }
            }
            for (int i = 0; i <= _flow.FrameCount; i++) {
                int paragraph, column;
                if (_flow.StartOf(i, out paragraph, out column) && paragraph >= _doc.ParagraphCount) {
                    _wrong = "frame " + i + " starts in a paragraph the document does not have";
                    return;
                }
                _flow.RowsUsed(i);
                int heading, character;
                _flow.PositionAt(i, r.Next(70) - 3, r.Next(35) - 3, out paragraph, out character);
                _flow.ContentsAt(i, r.Next(70) - 3, r.Next(35) - 3, out heading);
                _flow.Draw(_app.Screen, _app.Theme, i, r.Next(40) - 10, r.Next(20) - 5, r.Next(10) - 2, r.Next(40));
            }
        }

        public override string Step(Random r, out string what) {
            what = "new document";
            try {
                Lay(r);
            } catch (Exception ex) {
                _wrong = ex.GetType().Name + ": " + ex.Message;
            }
            return "\x1b[C";
        }

        public override string Check() {
            return _wrong;
        }
    }
}
