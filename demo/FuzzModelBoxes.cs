// tui-demo --fuzz-model, message boxes and the input box: the model knows the focused button and the typed text, and
// so which answer every box gives.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Message boxes with one to six buttons and input boxes, one after the other.</summary>
    sealed class BoxSubject : Subject {
        readonly Random _make;
        UiApp _app;
        readonly List<string> _expected = new List<string>(), _results = new List<string>();
        readonly object _lock = new object();
        readonly List<string[]> _boxes = new List<string[]>();     // the buttons of each box to come (null: an input box)
        readonly List<string> _values = new List<string>();        // the preset text of each input box
        int _box;                   // the box that is open
        int _focus;                 // message box: button; input box: 0 line, 1 OK, 2 Cancel
        string _text;
        bool _fresh = true;

        /// <summary>The boxes come from the random source.</summary>
        public BoxSubject(Random make) {
            _make = make;
            for (int i = 0; i < 400; i++) {
                if (_make.Next(3) == 0) {
                    _boxes.Add(null);
                    _values.Add(_make.Next(2) == 0 ? "" : "old");
                    continue;
                }
                string letters = "abcdefghij";
                string[] buttons = new string[1 + _make.Next(6)];
                for (int k = 0; k < buttons.Length; k++) {
                    char c = letters[_make.Next(letters.Length)];
                    letters = letters.Replace(c.ToString(), "");
                    buttons[k] = "~" + c + "~" + new string('x', _make.Next(4) == 0 ? 25 : _make.Next(8));
                }
                _boxes.Add(buttons);
                _values.Add("");
            }
            _text = _values[0];
        }

        public override string Name { get { return "boxes"; } }

        public override bool Modal { get { return false; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
        }

        /// <summary>Shows one box after the other and keeps the answers.</summary>
        public override void Run(UiApp app) {
            for (int i = 0; i < _boxes.Count && !app.Quit; i++) {
                string answer;
                if (_boxes[i] == null) {
                    answer = app.InputBox("Fuzz Input", "~N~ame", _values[i]) ?? "-";
                } else {
                    answer = app.MessageBox("Fuzz", "Choose one.", _boxes[i]).ToString();
                }
                if (!app.Quit) {
                    _results.Add(answer);
                }
            }
        }

        /// <summary>The box ends with this answer and the next one opens.</summary>
        void Finish(string answer) {
            _expected.Add(answer);
            _box++;
            _focus = 0;
            _text = _values[_box];
            _fresh = true;
        }

        /// <summary>A button of the input box is pressed.</summary>
        void InputButton(int button) {
            Finish(button == 2 ? "-" : _text);
        }

        /// <summary>The buttons of the open dialog, in their order.</summary>
        List<Control> Buttons() {
            List<Control> list = new List<Control>();
            Dialog d = (Dialog)_app.Modal[_app.Modal.Count - 1];
            for (int i = 0; i < d.Controls.Count; i++) {
                if (d.Controls[i] is Button) {
                    list.Add(d.Controls[i]);
                }
            }
            return list;
        }

        public override string Step(Random r, out string what) {
            string[] buttons = _boxes[_box];
            int count = buttons == null ? 3 : buttons.Length;
            int pick = r.Next(100);
            if (pick < 25) {
                bool back = r.Next(3) == 0;
                what = back ? "Shift+Tab" : "Tab";
                _focus = (_focus + (back ? count - 1 : 1)) % count;
                _fresh = _fresh || buttons == null && _focus == 0;   // coming back to the line selects its text
                return back ? "\x1b[Z" : "\t";
            }
            if (pick < 29) {
                what = "Esc";
                Finish(buttons == null ? "-" : "-1");
                return "\x1b";
            }
            if (pick < 40) {
                what = "Enter";
                if (buttons == null) {
                    InputButton(_focus == 2 ? 2 : 1);
                } else {
                    Finish(_focus.ToString());
                }
                return "\r";
            }
            if (pick < 41) {                        // a new terminal size keeps the box as it was
                int w = r.Next(2) == 0 ? 80 : 101, h = r.Next(2) == 0 ? 24 : 48;
                what = "resize to " + w + "x" + h;
                Term.Resize(w, h);
                return null;
            }
            if (pick < 48) {
                List<Control> shown = Buttons();
                int k = r.Next(shown.Count);
                Control b = shown[k];
                if (b.Bounds.X + b.Bounds.W > _app.Screen.Width || b.Bounds.Y >= _app.Screen.Height) {
                    what = "nothing";
                    return "";
                }
                what = "click button " + k;
                if (buttons == null) {
                    InputButton(k + 1);
                } else {
                    Finish(k.ToString());
                }
                return Click(b.Bounds.X + r.Next(b.Bounds.W), b.Bounds.Y);
            }
            bool alt = r.Next(3) == 0;
            char c = (alt || r.Next(2) == 0) ? "abcdefghijk"[r.Next(11)] : Letter(r);
            if (buttons == null) {
                if (alt) {
                    what = "Alt+" + c;
                    if (c == 'k') {
                        InputButton(1);
                    } else if (c == 'n') {
                        _focus = 0;
                    }
                    return "\x1b" + c;
                }
                if (_focus == 0) {
                    if (pick < 55) {
                        what = "Backspace";
                        if (_text.Length > 0) {
                            _text = _fresh ? "" : _text.Substring(0, _text.Length - 1);
                        }
                        _fresh = false;
                        return "\x7f";
                    }
                    what = "type " + c;
                    if (_text.Length >= 20) {
                        return "";
                    }
                    _text = _fresh ? c.ToString() : _text + c;
                    _fresh = false;
                    return c.ToString();
                }
                what = "type " + c;
                if (c == ' ') {
                    InputButton(_focus);
                } else if (char.ToUpperInvariant(c) == 'K') {
                    InputButton(1);
                } else if (char.ToUpperInvariant(c) == 'N') {
                    _focus = 0;
                }
                return c.ToString();
            }
            what = (alt ? "Alt+" : "type ") + c;
            if (c == ' ' && !alt) {
                Finish(_focus.ToString());
            } else {
                for (int i = 0; i < buttons.Length; i++) {
                    if (char.ToUpperInvariant(buttons[i][1]) == char.ToUpperInvariant(c)) {
                        Finish(i.ToString());
                        break;
                    }
                }
            }
            return (alt ? "\x1b" : "") + c;
        }

        public override string Check() {
            if (string.Join("|", _results) != string.Join("|", _expected)) {
                return "answers: expected " + string.Join("|", _expected) + ", got " + string.Join("|", _results);
            }
            Dialog d = _app.Modal.Count > 0 ? _app.Modal[_app.Modal.Count - 1] as Dialog : null;
            if (d == null) {
                return "dialog: none is open";
            }
            List<Control> shown = Buttons();
            for (int i = 0; i < shown.Count; i++) {
                Rect b = shown[i].Bounds;
                if (b.X <= d.Bounds.X || b.X + b.W >= d.Bounds.X + d.Bounds.W || b.Y <= d.Bounds.Y || b.Y >= d.Bounds.Y + d.Bounds.H - 1 || b.X + b.W > _app.Screen.Width) {
                    return "layout: button " + i + " at " + b.X + "," + b.Y + " width " + b.W + " leaves the box " + d.Bounds.X + "," + d.Bounds.Y + " " + d.Bounds.W + "x" + d.Bounds.H + " on " + _app.Screen.Width + "x" + _app.Screen.Height;
                }
            }
            if (_boxes[_box] != null) {
                if (shown.Count != _boxes[_box].Length) {
                    return "buttons: expected " + _boxes[_box].Length + ", shows " + shown.Count;
                }
                return d.Focus == shown[_focus] ? null : "focus: expected button " + _focus;
            }
            InputLine line = null;
            for (int i = 0; i < d.Controls.Count; i++) {
                if (d.Controls[i] is InputLine) {
                    line = (InputLine)d.Controls[i];
                }
            }
            if (line == null) {
                return "input box: no input line";
            }
            if (line.Text != _text) {
                return "text: expected " + Quote(_text) + ", holds " + Quote(line.Text);
            }
            return d.Focus == (_focus == 0 ? (Control)line : shown[_focus - 1]) ? null : "focus: expected place " + _focus;
        }
    }
}
