// Typed property forms: a row per field (label and control) for text, whole numbers, fixed point numbers, xterm
// colours, enum choices, switches, sliders, file paths and texts of several lines. FormDialog.Ask shows them modal with live apply (a callback on every
// change, Cancel restores what was there); PropertyPane is the same form in a docked window that follows the selection
// (Photoshop's and draw.io's format panel): the program calls SetFields when the selection changes.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The kind of a form field.</summary>
    public enum FormKind {
        /// <summary>A line of text (Text)</summary>
        Text,
        /// <summary>A whole number between Min and Max (Value), in steps of Step</summary>
        Int,
        /// <summary>A fixed point number with Decimals digits after the point: Value holds it times 10 to the power Decimals</summary>
        Fixed,
        /// <summary>An entry of the xterm 256 colour table (Value), chosen in a colour dialog</summary>
        Color,
        /// <summary>One of Items (Value is its index)</summary>
        Combo,
        /// <summary>A switch (Value 0 or 1)</summary>
        Check,
        /// <summary>A whole number on a slider between Min and Max (Value)</summary>
        Slider,
        /// <summary>A file path (Text) with a button that opens the file dialog</summary>
        File,
        /// <summary>A text of several lines (Text) on Rows screen rows</summary>
        Lines
    }

    /// <summary>One field of a form: what it is called, its kind and its value.</summary>
    public sealed class FormField {
        /// <summary>The name the program knows the field by.</summary>
        public string Name { get; set; }
        /// <summary>The label at the left ("~" marks a hot letter).</summary>
        public string Label { get; set; }
        /// <summary>The kind of the field.</summary>
        public FormKind Kind { get; set; }
        /// <summary>The text of a Text field.</summary>
        public string Text { get; set; } = "";
        /// <summary>The value of every other kind.</summary>
        public int Value { get; set; }
        /// <summary>The smallest value of an Int, Fixed or Slider field.</summary>
        public int Min { get; set; }
        /// <summary>The largest value of an Int, Fixed or Slider field.</summary>
        public int Max { get; set; } = 100;
        /// <summary>The step of the arrows and keys of an Int, Fixed or Slider field.</summary>
        public int Step { get; set; } = 1;
        /// <summary>The digits after the point of a Fixed field.</summary>
        public int Decimals { get; set; }
        /// <summary>The choices of a Combo field.</summary>
        public List<string> Items { get; } = new List<string>();
        /// <summary>A Color field may also be empty (Value -1, shown as "none").</summary>
        public bool AllowNone { get; set; }
        /// <summary>The file mask of a File field.</summary>
        public string Mask { get; set; } = "*";
        /// <summary>A File field names a file to write.</summary>
        public bool Save { get; set; }
        /// <summary>The screen rows of a Lines field.</summary>
        public int Rows { get; set; } = 4;
        /// <summary>Of a Text, File or Lines field: the reason why its text is not valid, or null; FormDialog shows the reason and keeps OK from closing.</summary>
        public Func<string, string> Check { get; set; }
        /// <summary>Whether the field takes part now (null: always), asked again after every change: a field that does not is grey.</summary>
        public Func<bool> Active { get; set; }
        internal readonly List<Control> Parts = new List<Control>();     // the label, the control and its buttons

        /// <summary>A field of a kind with a name, label and start value.</summary>
        public FormField(FormKind kind, string name, string label, int value) {
            Kind = kind;
            Name = name;
            Label = label;
            Value = value;
        }

        /// <summary>A text field.</summary>
        public static FormField TextLine(string name, string label, string text) {
            FormField f = new FormField(FormKind.Text, name, label, 0);
            f.Text = text ?? "";
            return f;
        }

        /// <summary>A whole number field.</summary>
        public static FormField Number(string name, string label, int value, int min, int max, int step) {
            FormField f = new FormField(FormKind.Int, name, label, value);
            f.Min = min;
            f.Max = max;
            f.Step = Math.Max(1, step);
            return f;
        }

        /// <summary>A fixed point field; the value is the number times 10 to the power decimals.</summary>
        public static FormField Decimal(string name, string label, int value, int decimals, int min, int max, int step) {
            FormField f = Number(name, label, value, min, max, step);
            f.Kind = FormKind.Fixed;
            f.Decimals = Math.Max(0, Math.Min(6, decimals));
            return f;
        }

        /// <summary>A colour field (xterm index).</summary>
        public static FormField ColorIndex(string name, string label, int index) {
            return new FormField(FormKind.Color, name, label, index);
        }

        /// <summary>A colour field that may be "none" (Value -1).</summary>
        public static FormField ColorOrNone(string name, string label, int index) {
            FormField f = new FormField(FormKind.Color, name, label, index);
            f.AllowNone = true;
            return f;
        }

        /// <summary>A file path with a browse button; save: a file to write.</summary>
        public static FormField FilePath(string name, string label, string path, string mask, bool save) {
            FormField f = TextLine(name, label, path);
            f.Kind = FormKind.File;
            f.Mask = mask ?? "*";
            f.Save = save;
            return f;
        }

        /// <summary>A text of several lines.</summary>
        public static FormField TextBlock(string name, string label, string text, int rows) {
            FormField f = TextLine(name, label, text);
            f.Kind = FormKind.Lines;
            f.Rows = Math.Max(2, Math.Min(20, rows));
            return f;
        }

        /// <summary>A choice field.</summary>
        public static FormField Choice(string name, string label, int selected, params string[] items) {
            FormField f = new FormField(FormKind.Combo, name, label, selected);
            f.Items.AddRange(items);
            return f;
        }

        /// <summary>A switch.</summary>
        public static FormField Switch(string name, string label, bool on) {
            return new FormField(FormKind.Check, name, label, on ? 1 : 0);
        }

        /// <summary>A slider.</summary>
        public static FormField Bar(string name, string label, int value, int min, int max) {
            FormField f = new FormField(FormKind.Slider, name, label, value);
            f.Min = min;
            f.Max = max;
            f.Step = 1;
            return f;
        }

        /// <summary>The value of a Fixed field as text with its decimals.</summary>
        public string Shown() {
            if (Decimals == 0) {
                return Value.ToString();
            }
            int scale = 1;
            for (int i = 0; i < Decimals; i++) {
                scale *= 10;
            }
            int a = Math.Abs(Value);
            return (Value < 0 ? "-" : "") + (a / scale) + "." + (a % scale).ToString().PadLeft(Decimals, '0');
        }

        /// <summary>Reads a Fixed field's text ("12.5"); false when it is not a number.</summary>
        public bool TryParse(string s, out int value) {
            value = 0;
            s = s.Trim().Replace(',', '.');
            bool neg = s.StartsWith("-", StringComparison.Ordinal);
            if (neg) {
                s = s.Substring(1);
            }
            int dot = s.IndexOf('.');
            string whole = dot < 0 ? s : s.Substring(0, dot);
            string frac = dot < 0 ? "" : s.Substring(dot + 1);
            if (whole.Length == 0 && frac.Length == 0) {
                return false;
            }
            long v = 0;
            foreach (char c in whole) {
                if (c < '0' || c > '9') {
                    return false;
                }
                v = v * 10 + (c - '0');
                if (v > 1000000000) {
                    return false;
                }
            }
            for (int i = 0; i < Decimals; i++) {
                char c = i < frac.Length ? frac[i] : '0';
                if (c < '0' || c > '9') {
                    return false;
                }
                v = v * 10 + (c - '0');
            }
            for (int i = Decimals; i < frac.Length; i++) {
                if (frac[i] < '0' || frac[i] > '9') {
                    return false;
                }
            }
            if (v > int.MaxValue) {
                return false;
            }
            value = (int)(neg ? -v : v);
            return true;
        }

        /// <summary>A copy of the field's value (for Cancel).</summary>
        internal FormField Copy() {
            FormField f = (FormField)MemberwiseClone();
            return f;
        }
    }

    /// <summary>Builds the rows of a form on a control surface (a dialog or a pane).</summary>
    static class FormRows {

        /// <summary>Adds a row per field from row y0 on; width is the inner width. Returns the next free row.</summary>
        public static int Build(ControlSurface surface, UiApp app, List<FormField> fields, int width, int y0, Action<FormField> live) {
            int labelW = 6;
            for (int i = 0; i < fields.Count; i++) {
                labelW = Math.Max(labelW, Hot.Length(fields[i].Label) + 1);
            }
            labelW = Math.Min(labelW, Math.Max(6, width / 2 - 2));
            int cx = 2 + labelW;
            int cw = Math.Max(8, width - cx - 1);
            int y = y0;
            for (int i = 0; i < fields.Count; i++) {
                FormField f = fields[i];
                int first = surface.Controls.Count;
                Control c = Make(surface, app, f, cx, y, cw, delegate(FormField changed) {
                    State(fields);
                    if (live != null) {
                        live(changed);
                    }
                });
                if (f.Kind != FormKind.Check) {
                    Control hot = c;            // the label's hot letter goes to the value, not to a button beside it
                    if (f.Kind == FormKind.File || (f.Kind == FormKind.Color && f.AllowNone)) {
                        hot = surface.Controls[surface.Controls.Count - 1];
                    }
                    string label = Hot.Length(f.Label) > labelW ? Hot.Shorten(f.Label, Math.Max(3, labelW - 1)) : f.Label;
                    surface.Add(new Label(2, y, label, hot));
                }
                surface.Add(c);
                f.Parts.Clear();
                for (int k = first; k < surface.Controls.Count; k++) {
                    f.Parts.Add(surface.Controls[k]);
                }
                y += f.Kind == FormKind.Lines ? f.Rows : 1;
            }
            State(fields);
            return y;
        }

        /// <summary>Turns each field's label and controls on or off as its Active says.</summary>
        static void State(List<FormField> fields) {
            for (int i = 0; i < fields.Count; i++) {
                if (fields[i].Active == null) {
                    continue;
                }
                bool on = fields[i].Active();
                for (int k = 0; k < fields[i].Parts.Count; k++) {
                    fields[i].Parts[k].Enabled = on;
                }
            }
        }

        /// <summary>The control of a field.</summary>
        static Control Make(ControlSurface surface, UiApp app, FormField f, int x, int y, int w, Action<FormField> live) {
            Action<FormField> tell = live;
            switch (f.Kind) {
                case FormKind.Int: {
                    SpinBox sb = new SpinBox(x, y, Math.Min(w, 14), f.Value);
                    sb.Minimum = f.Min;
                    sb.Maximum = f.Max;
                    sb.SmallChange = f.Step;
                    sb.ValueChanged += delegate(object sender, System.EventArgs args) {
                        int v = ((NjTui.RangeControl)sender).Value;
                        f.Value = v;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    return sb;
                }
                case FormKind.Slider: {
                    Slider sl = new Slider(x, y, w);
                    sl.Minimum = f.Min;
                    sl.Maximum = f.Max;
                    sl.SmallChange = f.Step;
                    sl.Value = f.Value;
                    sl.ValueChanged += delegate(object sender, System.EventArgs args) {
                        int v = ((NjTui.RangeControl)sender).Value;
                        f.Value = v;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    return sl;
                }
                case FormKind.Combo: {
                    ComboBox cb = new ComboBox(x, y, w);
                    cb.Items.AddRange(f.Items);
                    cb.Choose(f.Value);
                    cb.SelectedIndexChanged += delegate(object sender, System.EventArgs args) {
                        int v = ((NjTui.ComboBox)sender).SelectedIndex;
                        f.Value = v;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    return cb;
                }
                case FormKind.Check: {
                    CheckGroup cg = new CheckGroup(2, y, w + x - 2, new string[] { f.Label }, false);
                    cg.Checked[0] = f.Value != 0;
                    cg.CheckedChanged += delegate(object sender, System.EventArgs args) {
                        f.Value = cg.Checked[0] ? 1 : 0;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    return cg;
                }
                case FormKind.File: {
                    InputLine il = new InputLine(x, y, Math.Max(4, w - 6), f.Text);
                    Button browse = new Button(x + Math.Max(4, w - 6) + 1, y, "…", DialogResult.Cancelled);
                    il.TextChanged += delegate(object sender, System.EventArgs args) {
                        f.Text = il.Text;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    browse.Click += delegate(object sender, System.EventArgs args) {
                        FileDialogOptions o = new FileDialogOptions();
                        o.Mask = f.Mask;
                        o.Save = f.Save;
                        o.Preset = f.Text.Length > 0 ? f.Text : null;
                        string p = FileDialog.Ask(app, f.Label.Replace("~", ""), o);
                        if (p != null) {
                            il.Text = p;
                            il.Pos = p.Length;      // TextChanged tells the program
                        }
                    };
                    surface.Add(il);        // before the button: Tab goes text, then browse
                    return browse;
                }
                case FormKind.Lines: {
                    Memo m = new Memo(x, y, w, f.Rows, f.Text);
                    m.TextChanged += delegate(object sender, System.EventArgs args) {
                        f.Text = m.Text;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    return m;
                }
                case FormKind.Color: {
                    Button b = new Button(x + 3, y, "", DialogResult.Cancelled);
                    ColorSwatch sw = new ColorSwatch(x, y, 2, 1);
                    sw.Rgb = ColorModels.Xterm(Math.Max(0, Math.Min(255, f.Value)));
                    Button none = null;
                    if (f.AllowNone) {
                        none = new Button(x, y, "None", DialogResult.Cancelled);
                    }
                    b.Text = ColorText(f.Value);
                    b.Width = Hot.Length(b.Text) + 4;
                    b.Click += delegate(object sender, System.EventArgs args) {
                        int rgb = ColorDialog.DropDown(app, f.Label.Replace("~", ""), b.Bounds, ColorModels.Xterm(Math.Max(0, Math.Min(255, f.Value))));
                        if (rgb >= 0) {
                            f.Value = ColorModels.Nearest(rgb);
                            sw.Rgb = ColorModels.Xterm(f.Value);
                            b.Text = ColorText(f.Value);
                            b.Width = Hot.Length(b.Text) + 4;
                            if (none != null) {
                                none.Left = b.Left + b.Width + 1;
                            }
                            if (tell != null) {
                                tell(f);
                            }
                        }
                    };
                    surface.Add(sw);
                    if (none == null) {
                        return b;
                    }
                    none.Left = b.Left + b.Width + 1;
                    none.Click += delegate(object sender, System.EventArgs args) {
                        f.Value = -1;
                        sw.Rgb = ColorModels.Xterm(0);
                        b.Text = ColorText(-1);
                        b.Width = Hot.Length(b.Text) + 4;
                        none.Left = b.Left + b.Width + 1;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    surface.Add(b);
                    return none;
                }
                case FormKind.Fixed: {
                    InputLine il = new InputLine(x, y, Math.Min(w, 14), f.Shown());
                    il.TextChanged += delegate(object sender, System.EventArgs args) {
                        int v;
                        if (f.TryParse(il.Text, out v)) {
                            f.Value = Math.Max(f.Min, Math.Min(f.Max, v));
                            if (tell != null) {
                                tell(f);
                            }
                        }
                    };
                    return il;
                }
                default: {
                    InputLine il = new InputLine(x, y, w, f.Text);
                    il.TextChanged += delegate(object sender, System.EventArgs args) {
                        f.Text = il.Text;
                        if (tell != null) {
                            tell(f);
                        }
                    };
                    return il;
                }
            }
        }

        /// <summary>The caption of a colour button: the xterm index and its colour.</summary>
        static string ColorText(int index) {
            if (index < 0) {
                return "none";
            }
            index = Math.Max(0, Math.Min(255, index));
            return "#" + ColorModels.Xterm(index).ToString("X6") + " (" + index + ")";
        }
    }

    /// <summary>A modal form of typed fields with live apply.</summary>
    public static class FormDialog {

        /// <summary>
        /// Shows the fields; true when OK ended it (the fields hold the new values). live runs on every change with the
        /// changed field; on Cancel the old values are put back and live runs once for each field that had changed.
        /// startAtOk: the OK button has the focus, so that Enter takes the values as they stand.
        /// </summary>
        public static bool Ask(UiApp app, string title, List<FormField> fields, Action<FormField> live, bool startAtOk = false) {
            List<FormField> before = new List<FormField>();
            for (int i = 0; i < fields.Count; i++) {
                before.Add(fields[i].Copy());
            }
            Dialog d = new Dialog(title, 0, 0);
            d.HelpContext = "dialog:" + title;
            int w = 60;
            int h = 6;
            bool checks = false;
            for (int i = 0; i < fields.Count; i++) {
                h += fields[i].Kind == FormKind.Lines ? fields[i].Rows : 1;
                checks = checks || fields[i].Check != null;
            }
            d.Center(w, checks ? h + 1 : h, app);
            Label reason = null;
            Func<string> wrong = delegate() {
                for (int i = 0; i < fields.Count; i++) {
                    string r = fields[i].Check != null && (fields[i].Active == null || fields[i].Active()) ? fields[i].Check(fields[i].Text) : null;
                    if (r != null) {
                        return r;
                    }
                }
                return null;
            };
            Action show = delegate() {
                if (reason != null) {
                    reason.Text = Hot.Shorten(wrong() ?? "", w - 4);
                    reason.Width = Hot.Length(reason.Text);
                }
            };
            int y = FormRows.Build(d, app, fields, w, 2, delegate(FormField f) {
                show();
                if (live != null) {
                    live(f);
                }
            });
            if (checks) {
                reason = new Label(2, y, "", null);
                d.Add(reason);
                show();
                y++;
            }
            Button ok = new Button(w / 2 - 12, y + 1, "O~K~", DialogResult.Ok);
            ok.Default = true;
            ok.Click += delegate(object sender, System.EventArgs args) {
                if (wrong() == null) {
                    d.Close(DialogResult.Ok);
                }
            };
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, y + 1, "Cancel", 0));
            if (startAtOk) {
                d.FocusOn(ok);
            }
            app.Exec(d);
            if (d.Result == DialogResult.Ok) {
                return true;
            }
            for (int i = 0; i < fields.Count; i++) {
                FormField f = fields[i], o = before[i];
                bool changed = f.Value != o.Value || f.Text != o.Text;
                f.Value = o.Value;
                f.Text = o.Text;
                if (changed && live != null) {
                    live(f);
                }
            }
            return false;
        }
    }

    /// <summary>A form of labeled fields as a control: it lies in a window like any control, beside a list for example,
    /// and scrolls itself; Tab walks its fields and leaves it after the last one.</summary>
    public sealed class FormBox : Control {
        /// <summary>The surface that holds the field controls; its frame would lie just outside the box.</summary>
        sealed class Surface : ControlSurface {
            /// <summary>The box the surface belongs to.</summary>
            public FormBox Box;

            /// <inheritdoc/>
            public override bool FocusShown {
                get { return Box.Parent != null && Box.Parent.Focus == Box && Box.Parent.FocusShown; }
            }

            /// <summary>Draws the fields, the focused one last, and keeps it in sight.</summary>
            public void DrawFields(Screen s) {
                ScrollToFocus();
                SyncFocus();
                for (int i = 0; i < Controls.Count; i++) {
                    Controls[i].Layout();
                    if (Controls[i] != Focus) {
                        Controls[i].DrawState(s);
                    }
                }
                if (Focus != null) {
                    Focus.DrawState(s);
                }
            }

            /// <summary>The rows all fields take.</summary>
            public int Rows {
                get { return ContentRows(); }
            }

            /// <summary>A mouse event inside the box.</summary>
            public bool Mouse(KeyEvent e) {
                return RouteMouse(e);
            }
        }

        readonly Surface _surface = new Surface();
        List<FormField> _fields = new List<FormField>();
        bool _readOnly;
        int _width = -1;                    // the width the controls were made for (-1: make them)

        /// <summary>Runs on every change of a field by the user.</summary>
        public event Action<FormField> Changed;

        /// <summary>The text shown while there are no fields.</summary>
        public string EmptyText { get; set; } = "";

        /// <summary>A form box at a position with a size in cells.</summary>
        public FormBox(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Focusable = true;
            _surface.Box = this;
        }

        /// <summary>The fields shown; setting them (any number and kinds) makes the controls again, from the top. To show new
        /// values of the same fields, change them and set the list again.</summary>
        public List<FormField> Fields {
            get { return _fields; }
            set {
                _fields = value ?? new List<FormField>();
                _surface.ScrollY = 0;
                _width = -1;
            }
        }

        /// <summary>The fields show their values and take no changes; the arrow and page keys scroll.</summary>
        public bool ReadOnly {
            get { return _readOnly; }
            set {
                _readOnly = value;
                _width = -1;
            }
        }

        /// <summary>Makes the controls for the box as it is now, when the fields or its width changed.</summary>
        void Arrange() {
            _surface.App = App;
            _surface.Bounds = new Rect(Bounds.X - 1, Bounds.Y - 1, Bounds.W + 1, Bounds.H + 2);
            if (_width == Bounds.W) {
                return;
            }
            _width = Bounds.W;
            int at = _surface.Focus == null ? -1 : _surface.ControlList.IndexOf(_surface.Focus);
            _surface.ControlList.Clear();
            _surface.Focus = null;
            FormRows.Build(_surface, App, _fields, Math.Max(24, Bounds.W - 1), 1, delegate(FormField f) {
                Changed?.Invoke(f);
            });
            if (at >= 0 && at < _surface.Controls.Count && _surface.Controls[at].Focusable) {
                _surface.Focus = _surface.Controls[at];
            }
            if (_readOnly) {
                for (int i = 0; i < _surface.Controls.Count; i++) {
                    _surface.Controls[i].Enabled = false;
                }
                _surface.Focus = null;
            }
        }

        /// <summary>Draws the fields, or the empty text.</summary>
        public override void Draw(Screen s) {
            Arrange();
            byte body = Parent.BodyAttr;
            s.Fill(Bounds, ' ', body);
            Rect clip = s.Clip;
            int x = Math.Max(clip.X, Bounds.X), y = Math.Max(clip.Y, Bounds.Y);
            int right = Math.Min(clip.X + clip.W, Bounds.X + Bounds.W), bottom = Math.Min(clip.Y + clip.H, Bounds.Y + Bounds.H);
            s.Clip = new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
            if (_fields.Count == 0) {
                s.Text(Bounds.X + 1, Bounds.Y, Hot.Shorten(EmptyText, Math.Max(0, Bounds.W - 2)), body);
            }
            _surface.DrawFields(s);
            int total = _surface.Rows;
            if (total > Bounds.H) {
                ScrollLane.DrawV(s, App.Theme, Bounds.X + Bounds.W - 1, Bounds.Y, Bounds.H, body >> 4, total, _surface.ScrollY, Bounds.H);
            }
            s.Clip = clip;
        }

        /// <summary>Keys go to the focused field; Tab past the last one, Esc and Enter go on to the window.</summary>
        public override bool OnKey(KeyEvent e) {
            Arrange();
            if (_readOnly) {
                int step = e.Code == KeyCode.Up ? -1 : e.Code == KeyCode.Down ? 1
                    : e.Code == KeyCode.PgUp ? -Bounds.H : e.Code == KeyCode.PgDn ? Bounds.H : 0;
                _surface.ScrollY = Math.Max(0, Math.Min(_surface.ScrollY + step, _surface.Rows - Bounds.H));
                return step != 0;
            }
            if (e.Code == KeyCode.Tab) {
                Control before = _surface.Focus;
                int from = _surface.ControlList.IndexOf(before);
                _surface.MoveFocus(e.Shift ? -1 : 1);
                int to = _surface.ControlList.IndexOf(_surface.Focus);
                if (e.Shift ? to >= from : to <= from) {
                    _surface.Focus = before;       // at an end: the window's next control
                    return false;
                }
                return true;
            }
            return _surface.OnKey(e);
        }

        /// <summary>Mouse events go to the fields; the wheel scrolls.</summary>
        public override bool OnMouse(KeyEvent e) {
            Arrange();
            if (e.Mouse == MouseKind.Press && Parent != null) {
                Parent.FocusOn(this);
            }
            return _surface.Mouse(e);
        }
    }

    /// <summary>A docked window with a form that follows the selection: SetFields shows the fields of what is selected now.</summary>
    public class PropertyPane : DockingPane {
        /// <summary>Runs on every change of a field.</summary>
        public event Action<FormField> Changed;
        /// <summary>The text shown while there are no fields.</summary>
        public string EmptyText { get; set; } = "Nothing selected";
        List<FormField> _fields = new List<FormField>();

        /// <summary>A pane with a title.</summary>
        public PropertyPane(UiApp app, string title) : base(app, title, 36, 10) {
            Site = DockSite.Right;
        }

        /// <summary>The fields shown now.</summary>
        public List<FormField> Fields {
            get { return _fields; }
        }

        /// <summary>Shows other fields (null or empty: the empty text); the controls are made again.</summary>
        public void SetFields(List<FormField> fields) {
            _fields = fields ?? new List<FormField>();
            ControlList.Clear();
            Focus = null;
            ScrollY = 0;
            FormRows.Build(this, App, _fields, Math.Max(24, Inner.W), 1, delegate(FormField f) {
                if (Changed != null) {
                    Changed(f);
                }
            });
        }

        /// <summary>Draws the form, or the empty text while there are no fields.</summary>
        public override void DrawContent(Screen s) {
            base.DrawContent(s);
            if (_fields.Count == 0) {
                Rect r = Inner;
                s.Text(r.X + 1, r.Y + 1, Hot.Shorten(EmptyText, Math.Max(0, r.W - 2)), App.Theme.Tool);
            }
        }
    }
}
