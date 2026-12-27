// tui-demo --fuzz-model, emoji in the text fields: a character of two chars is one step for the caret and one for
// Backspace and Del, in the input line, the memo and the rich text control.
using System;
using System.Collections.Generic;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>One line of text with emoji in one of three controls.</summary>
    sealed class EmojiSubject : Subject {
        InputLine _input;
        Memo _memo;
        RichMemo _rich;
        readonly int _kind;
        readonly List<string> _units = new List<string>();      // the characters as a reader counts them
        int _caret;
        bool _fresh = true;                                    // the input line replaces all on the first key

        /// <summary>The control comes from the random source.</summary>
        public EmojiSubject(Random r) {
            _kind = r.Next(3);
        }

        public override string Name { get { return "emoji " + (_kind == 0 ? "input line" : _kind == 1 ? "memo" : "rich text"); } }

        public override void Build(UiApp app, Dialog d) {
            Control c;
            if (_kind == 0) {
                c = _input = new InputLine(2, 2, 60, "");
            } else if (_kind == 1) {
                c = _memo = new Memo(2, 2, 60, 8, "");
            } else {
                _rich = new RichMemo(2, 2, 70, 12);
                _rich.Bar = RichBar.None;
                c = _rich;
            }
            d.Add(c);
            d.FocusOn(c);
        }

        /// <summary>The model's text.</summary>
        string Text() {
            return string.Concat(_units);
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            if (pick < 35 && _units.Count < 25) {
                bool emoji = r.Next(2) == 0;
                string s = emoji ? (r.Next(2) == 0 ? "\U0001F600" : "\U0001F431") : ((char)('a' + r.Next(26))).ToString();
                what = "type " + s;
                _units.Insert(_caret, s);
                _caret++;
                _fresh = false;
                return s;
            }
            if (pick < 45) {
                what = "Backspace";
                if (_caret > 0) {
                    _units.RemoveAt(--_caret);
                }
                _fresh = false;
                return "\x7f";
            }
            if (pick < 55) {
                what = "Del";
                if (_caret < _units.Count) {
                    _units.RemoveAt(_caret);
                }
                _fresh = false;
                return "\x1b[3~";
            }
            int key = r.Next(4);
            string[] names = { "Left", "Right", "Home", "End" };
            what = names[key];
            _caret = key == 0 ? Math.Max(0, _caret - 1) : key == 1 ? Math.Min(_units.Count, _caret + 1) : key == 2 ? 0 : _units.Count;
            _fresh = false;
            return "\x1b[" + "DCHF"[key];
        }

        public override string Check() {
            string have;
            int caret;
            if (_kind == 0) {
                have = _input.Text;
                caret = _input.Pos;
            } else if (_kind == 1) {
                have = _memo.Lines[0];
                caret = _memo.Col;
            } else {
                have = _rich.Document.ParagraphCount > 0 ? Plain() : "";
                caret = _rich.CaretColumn;
            }
            if (have != Text()) {
                return "text: expected " + Quote(Text()) + ", holds " + Quote(have);
            }
            int want = 0;
            for (int i = 0; i < _caret; i++) {
                want += _units[i].Length;
            }
            return caret == want ? null : "caret: expected " + want + ", is " + caret;
        }

        /// <summary>The first paragraph of the rich text.</summary>
        string Plain() {
            StringBuilder b = new StringBuilder();
            List<RichRun> runs = _rich.Document.Runs(0);
            for (int i = 0; i < runs.Count; i++) {
                b.Append(runs[i].Text);
            }
            return b.ToString();
        }
    }
}
