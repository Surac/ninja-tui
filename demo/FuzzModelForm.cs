// tui-demo --fuzz-model, the typed property form: the model knows the value of every field while random keys and clicks
// fill one form after the other, and what each OK or Cancel has to leave in the fields.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Forms of text, whole number, fixed point, switch and slider fields, one after the other.</summary>
    sealed class FormDialogSubject : Subject {
        const int Forms = 300;
        UiApp _app;
        readonly List<List<FormField>> _forms = new List<List<FormField>>();
        readonly List<Dictionary<string, string>> _mirrors = new List<Dictionary<string, string>>();   // what live has told
        readonly List<string> _expected = new List<string>(), _results = new List<string>();
        int _form;                  // the form that is open
        int _focus;                 // a field, then OK, then Cancel
        string[] _start;            // the values of the open form when it opened
        string[] _value;            // the values as they stand
        string[] _typed;            // digits being typed into a number field (null: none)
        string[] _line;             // the text of a text or fixed field
        int[] _caret;
        bool[] _fresh;              // the line still has all of it selected

        /// <summary>The forms come from the random source.</summary>
        public FormDialogSubject(Random make) {
            for (int i = 0; i < Forms; i++) {
                List<FormField> fields = new List<FormField>();
                int n = 1 + make.Next(6);
                for (int k = 0; k < n; k++) {
                    string name = "f" + k, label = "Field " + k;
                    switch (make.Next(5)) {
                        case 0:
                            fields.Add(FormField.TextLine(name, label, make.Next(2) == 0 ? "" : "old"));
                            break;
                        case 1: {
                            int min = make.Next(3) == 0 ? -500 : make.Next(2) == 0 ? 0 : 10;
                            int max = make.Next(2) == 0 ? 100 : 100000;
                            fields.Add(FormField.Number(name, label, min + make.Next(max - min + 1), min, max, 1 + make.Next(5)));
                            break;
                        }
                        case 2: {
                            int decimals = 1 + make.Next(3);
                            fields.Add(FormField.Decimal(name, label, make.Next(2000) - 1000, decimals, -100000, 100000, 1));
                            break;
                        }
                        case 3:
                            fields.Add(FormField.Switch(name, label, make.Next(2) == 0));
                            break;
                        default: {
                            int min = make.Next(2) == 0 ? 0 : 20;
                            fields.Add(FormField.Bar(name, label, min + make.Next(180), min, 200));
                            break;
                        }
                    }
                }
                _forms.Add(fields);
            }
            Open();
        }

        public override string Name { get { return "formdialog"; } }

        public override bool Modal { get { return false; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
        }

        /// <summary>Shows one form after the other and keeps what each one leaves behind.</summary>
        public override void Run(UiApp app) {
            for (int i = 0; i < _forms.Count && !app.Quit; i++) {
                Dictionary<string, string> mirror = new Dictionary<string, string>();
                _mirrors.Add(mirror);
                for (int k = 0; k < _forms[i].Count; k++) {
                    mirror[_forms[i][k].Name] = Show(_forms[i][k]);
                }
                bool ok = FormDialog.Ask(app, "Fuzz Form", _forms[i], delegate(FormField f) { mirror[f.Name] = Show(f); });
                if (!app.Quit) {
                    _results.Add((ok ? "ok " : "cancel ") + Values(_forms[i]) + " live " + Mirror(_forms[i], mirror));
                }
            }
        }

        /// <summary>The value of a field as one word.</summary>
        static string Show(FormField f) {
            return f.Kind == FormKind.Text ? "'" + f.Text + "'" : f.Value.ToString();
        }

        /// <summary>The values of a form's fields.</summary>
        static string Values(List<FormField> fields) {
            string s = "";
            for (int i = 0; i < fields.Count; i++) {
                s += (i > 0 ? "," : "") + Show(fields[i]);
            }
            return s;
        }

        /// <summary>The values as live told them.</summary>
        static string Mirror(List<FormField> fields, Dictionary<string, string> mirror) {
            string s = "";
            for (int i = 0; i < fields.Count; i++) {
                s += (i > 0 ? "," : "") + mirror[fields[i].Name];
            }
            return s;
        }

        /// <summary>The model of the next form as it opens.</summary>
        void Open() {
            List<FormField> fields = _forms[_form];
            int n = fields.Count;
            _start = new string[n];
            _value = new string[n];
            _typed = new string[n];
            _line = new string[n];
            _caret = new int[n];
            _fresh = new bool[n];
            for (int i = 0; i < n; i++) {
                _start[i] = Show(fields[i]);
                _value[i] = _start[i];
                _line[i] = fields[i].Kind == FormKind.Fixed ? fields[i].Shown() : fields[i].Text;
                _caret[i] = _line[i].Length;
                _fresh[i] = true;
            }
            _focus = 0;
        }

        /// <summary>A number field takes the typed digits.</summary>
        void Commit(int i) {
            if (_typed[i] != null) {
                FormField f = _forms[_form][i];
                int v;
                if (int.TryParse(_typed[i], out v)) {
                    _value[i] = Math.Max(f.Min, Math.Min(f.Max, v)).ToString();
                }
                _typed[i] = null;
            }
        }

        /// <summary>The form ends; the next one opens.</summary>
        void Finish(bool ok) {
            string values = "";
            for (int i = 0; i < _value.Length; i++) {
                if (ok) {
                    Commit(i);
                }
                values += (i > 0 ? "," : "") + (ok ? _value[i] : _start[i]);
            }
            _expected.Add((ok ? "ok " : "cancel ") + values + " live " + values);
            _form++;
            Open();
        }

        /// <summary>The focus leaves its field for another place.</summary>
        void MoveTo(int place) {
            if (_focus < _value.Length && place != _focus) {
                Commit(_focus);
            }
            if (place != _focus && place < _value.Length) {
                _fresh[place] = true;       // coming back to a line selects its text again
            }
            _focus = place;
        }

        /// <summary>The control of a field in the open dialog: Tab order counts the labels and the fields.</summary>
        Control At(Dialog d, int place) {
            int k = -1;
            for (int i = 0; i < d.Controls.Count; i++) {
                if (d.Controls[i] is Label) {
                    continue;
                }
                k++;
                if (k == place) {
                    return d.Controls[i];
                }
            }
            return null;
        }

        /// <summary>The text of a line field has changed: a fixed point field takes it when it is a number.</summary>
        void LineChanged(int i, string before) {
            FormField f = _forms[_form][i];
            if (_line[i] == before) {
                return;
            }
            if (f.Kind == FormKind.Text) {
                _value[i] = "'" + _line[i] + "'";
            } else {
                int v;
                if (f.TryParse(_line[i], out v)) {
                    _value[i] = Math.Max(f.Min, Math.Min(f.Max, v)).ToString();
                }
            }
        }

        public override string Step(Random r, out string what) {
            List<FormField> fields = _forms[_form];
            int n = fields.Count;
            int pick = r.Next(100);
            if (pick < 14) {
                bool back = r.Next(3) == 0;
                what = back ? "Shift+Tab" : "Tab";
                MoveTo((_focus + (back ? n + 1 : 1)) % (n + 2));
                return back ? "\x1b[Z" : "\t";
            }
            if (pick < 17) {
                what = "Esc";
                Finish(false);
                return "\x1b";
            }
            if (pick < 21) {
                what = "Enter on place " + _focus;
                Finish(_focus != n + 1);
                return "\r";
            }
            if (pick < 25) {
                what = "Alt+k";
                Finish(true);
                return "\x1bk";
            }
            if (pick < 34) {
                Dialog d = _app.Modal.Count > 0 ? _app.Modal[_app.Modal.Count - 1] as Dialog : null;
                int place = r.Next(n + 2);
                Control c = d == null ? null : At(d, place);
                if (c == null || c is InputLine) {
                    what = "nothing";
                    return "";
                }
                if (place >= n) {
                    what = "click " + (place == n ? "OK" : "Cancel");
                    Finish(place == n);
                    return Click(c.Bounds.X + r.Next(c.Bounds.W), c.Bounds.Y);
                }
                FormField g = fields[place];
                MoveTo(place);
                if (g.Kind == FormKind.Check) {
                    _value[place] = _value[place] == "0" ? "1" : "0";
                    what = "click switch " + place;
                    return Click(c.Bounds.X + 1, c.Bounds.Y);
                }
                if (g.Kind == FormKind.Int) {
                    bool up = r.Next(2) == 0;
                    Commit(place);
                    int v = int.Parse(_value[place]);
                    _value[place] = Math.Max(g.Min, Math.Min(g.Max, v + (up ? g.Step : -g.Step))).ToString();
                    what = "click " + (up ? "up " : "down ") + place;
                    return Click(c.Bounds.X + c.Bounds.W - (up ? 2 : 1), c.Bounds.Y);
                }
                int col = r.Next(c.Bounds.W);
                _value[place] = (g.Min + (int)Math.Round((double)(g.Max - g.Min) * col / Math.Max(1, c.Bounds.W - 1))).ToString();
                what = "click slider " + place + " at " + col;
                return Click(c.Bounds.X + col, c.Bounds.Y);
            }
            if (_focus >= n) {
                bool space = r.Next(3) == 0;
                what = space ? "Space on button" : "type k";
                if (space) {
                    Finish(_focus == n);
                    return " ";
                }
                Finish(true);
                return "k";
            }
            FormField field = fields[_focus];
            if (field.Kind == FormKind.Text || field.Kind == FormKind.Fixed) {
                return LineStep(r, out what);
            }
            if (field.Kind == FormKind.Check) {
                what = "Space on switch";
                if (pick < 40) {
                    what = "type k on switch";
                    Finish(true);
                    return "k";
                }
                _value[_focus] = _value[_focus] == "0" ? "1" : "0";
                return " ";
            }
            int key = r.Next(6);
            string[] names = { "Up", "Down", "Home", "End", "PgUp", "PgDn" };
            string[] codes = { "\x1b[A", "\x1b[B", "\x1b[H", "\x1b[F", "\x1b[5~", "\x1b[6~" };
            if (field.Kind == FormKind.Int && pick < 75) {
                int kind = r.Next(12);
                if (kind == 0) {
                    what = "Backspace in number";
                    string t = _typed[_focus] ?? _value[_focus];
                    _typed[_focus] = t.Length > 0 ? t.Substring(0, t.Length - 1) : t;
                    return "\x7f";
                }
                char c = (kind == 1) ? '-' : (char)('0' + r.Next(10));
                what = "type " + c + " in number";
                if (c == '-' && (field.Min >= 0 || (_typed[_focus] != null && _typed[_focus].Length > 0))) {
                    what = "nothing";
                    return "";
                }
                if (_typed[_focus] == null || _typed[_focus].Length < 9) {
                    _typed[_focus] = (_typed[_focus] ?? "") + c;
                    return c.ToString();
                }
                what = "nothing";
                return "";
            }
            what = names[key] + " on number";
            if (field.Kind == FormKind.Int) {
                Commit(_focus);
            }
            int now = int.Parse(_value[_focus]);
            int page = field.Kind == FormKind.Fixed ? 0 : 10;
            now = key == 0 ? now + field.Step : key == 1 ? now - field.Step : key == 2 ? field.Min : key == 3 ? field.Max : key == 4 ? now + page : now - page;
            _value[_focus] = Math.Max(field.Min, Math.Min(field.Max, now)).ToString();
            return codes[key];
        }

        /// <summary>A key in a text or fixed point line.</summary>
        string LineStep(Random r, out string what) {
            int i = _focus;
            string before = _line[i];
            bool number = _forms[_form][i].Kind == FormKind.Fixed;
            int pick = r.Next(100);
            if (pick < 55 && _line[i].Length < 30) {
                char c = number && r.Next(8) != 0 ? "0123456789.,-"[r.Next(13)] : Letter(r);
                if (_fresh[i]) {
                    _line[i] = "";
                    _caret[i] = 0;
                }
                _line[i] = _line[i].Insert(_caret[i]++, c.ToString());
                _fresh[i] = false;
                what = "type " + c + " in line";
                LineChanged(i, before);
                return c.ToString();
            }
            if (pick < 75) {
                bool del = r.Next(2) == 0;
                what = (del ? "Del" : "Backspace") + " in line";
                if (_fresh[i]) {
                    _line[i] = "";
                    _caret[i] = 0;
                } else if (del && _caret[i] < _line[i].Length) {
                    _line[i] = _line[i].Remove(_caret[i], 1);
                } else if (!del && _caret[i] > 0) {
                    _line[i] = _line[i].Remove(--_caret[i], 1);
                }
                _fresh[i] = false;
                LineChanged(i, before);
                return del ? "\x1b[3~" : "\x7f";
            }
            int key = r.Next(4);
            string[] names = { "Left", "Right", "Home", "End" };
            what = names[key] + " in line";
            _fresh[i] = false;
            _caret[i] = key == 0 ? Math.Max(0, _caret[i] - 1) : key == 1 ? Math.Min(_line[i].Length, _caret[i] + 1) : key == 2 ? 0 : _line[i].Length;
            return "\x1b[" + "DCHF"[key];
        }

        public override string Check() {
            if (string.Join("|", _results) != string.Join("|", _expected)) {
                int k = 0;
                while (k < _results.Count && k < _expected.Count && _results[k] == _expected[k]) {
                    k++;
                }
                return "answers: form " + k + " expected " + (k < _expected.Count ? _expected[k] : "-") + ", got " + (k < _results.Count ? _results[k] : "-");
            }
            Dialog d = _app.Modal.Count > 0 ? _app.Modal[_app.Modal.Count - 1] as Dialog : null;
            if (d == null) {
                return "dialog: none is open";
            }
            if (d.Focus != At(d, _focus)) {
                return "focus: expected place " + _focus;
            }
            List<FormField> fields = _forms[_form];
            for (int i = 0; i < fields.Count; i++) {
                if (_typed[i] == null && Show(fields[i]) != _value[i]) {
                    return "field " + i + " (" + fields[i].Kind + "): expected " + _value[i] + ", holds " + Show(fields[i]);
                }
                Control c = At(d, i);
                InputLine line = c as InputLine;
                if (line != null && line.Text != _line[i]) {
                    return "line " + i + ": expected " + Quote(_line[i]) + ", holds " + Quote(line.Text);
                }
            }
            return null;
        }
    }
}
