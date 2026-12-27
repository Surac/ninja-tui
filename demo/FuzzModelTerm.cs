// tui-demo --fuzz-model, the terminal: text is selected with the mouse, more output arrives (with a short scrollback),
// and the selection has to stay on the text it was made on, losing only what has left the scrollback.
using System;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>Selects in a terminal while output scrolls it.</summary>
    sealed class TermSubject : Subject {
        readonly Random _make;
        TermBox _box;
        string _selected = "";          // what the selection held when it was made ("" none)
        bool _fresh;                    // a selection was just made: take its text
        int _line;

        /// <summary>The terminal's size and scrollback come from the random source.</summary>
        public TermSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "terminal"; } }

        public override void Build(UiApp app, Dialog d) {
            _box = new TermBox(1, 1, 30 + _make.Next(30), 4 + _make.Next(10));
            _box.Emu.MaxScrollback = _make.Next(30);
            d.Add(_box);
            d.FocusOn(_box);
        }

        /// <summary>A line of output that names itself.</summary>
        string Line(Random r) {
            _line++;
            return "line " + _line + " " + new string((char)('a' + _line % 26), r.Next(12)) + "\r\n";
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(10);
            if (pick < 4) {
                int count = pick == 0 ? 1 + r.Next(30) : 1 + r.Next(3);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < count; i++) {
                    sb.Append(Line(r));
                }
                _box.Feed(sb.ToString());
                what = "output of " + count + " lines";
                return "\x1b[A";                        // a key, so that the screen is drawn
            }
            Rect b = _box.Bounds;
            if (pick < 7) {
                int x0 = r.Next(_box.Width - 1), y0 = r.Next(_box.Height), x1 = r.Next(_box.Width - 1), y1 = r.Next(_box.Height);
                what = "drag " + x0 + "," + y0 + " to " + x1 + "," + y1;
                _fresh = true;
                return "\x1b[<0;" + (b.X + x0 + 1) + ";" + (b.Y + y0 + 1) + "M\x1b[<32;" + (b.X + x1 + 1) + ";" + (b.Y + y1 + 1) + "M\x1b[<0;" + (b.X + x1 + 1) + ";" + (b.Y + y1 + 1) + "m";
            }
            if (pick < 8) {
                what = "wheel";
                return "\x1b[<" + (64 + r.Next(2)) + ";" + (b.X + 2) + ";" + (b.Y + 2) + "M";
            }
            what = "Shift+PgUp/PgDn";
            return r.Next(2) == 0 ? "\x1b[5;2~" : "\x1b[6;2~";
        }

        public override string Check() {
            System.Threading.Thread.Sleep(5);           // output is drawn with the next turn
            _box.App.Post(delegate() { });
            string now = _box.SelectedText();
            if (_fresh) {
                _fresh = false;
                _selected = now;
                return null;
            }
            // rows below the output were empty when selected and may fill since; the others stay, or leave from the top
            string rest = _selected.TrimEnd('\n');
            bool kept = now.Length == 0 || rest.Length == 0 || _selected.EndsWith("\n", StringComparison.Ordinal);
            while (!kept && rest != null) {
                kept = now.StartsWith(rest, StringComparison.Ordinal);
                int at = rest.IndexOf('\n');
                rest = at < 0 ? null : rest.Substring(at + 1);
            }
            if (!kept) {
                return "selection: was \"" + _selected.Replace("\n", "|") + "\", is \"" + now.Replace("\n", "|") + "\"";
            }
            return null;
        }
    }
}
