// The terminal features as a kit, like EditorKit for texts: a program that wants terminals (a PuTTY- or miniterm-like
// tool, an IDE with a serial console) creates a TermKit, adds its menu and gets commands, keys, saved sessions and the
// settings dialog. TermSettingsDialog is the whole set of a session's settings on tabs: connection, serial line,
// terminal, keyboard and the saved sessions.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace NjTui {

    /// <summary>The settings of a terminal session on tabs: connection, serial line, terminal, keyboard, saved sessions.</summary>
    public static class TermSettingsDialog {
        /// <summary>The parities offered, in the letters of SerialSettings.Parity.</summary>
        static readonly string[] Parities = { "none", "odd", "even", "mark", "space" };

        /// <summary>
        /// Edits a copy of the profile; sessions (null: no Saved tab) is the folder of .term files. Returns the copy and
        /// whether the user chose Connect, or null when cancelled.
        /// </summary>
        public static TermProfile Ask(UiApp app, TermProfile start, string sessions, out bool connect) {
            connect = false;
            int w = 76;                         // the design width (Dialog.Fit scales it to a narrow screen and back)
            int h = Math.Min(18, app.Screen.Height);
            Dialog d = new Dialog("Terminal Settings", w, h);
            d.GrowTall = false;
            d.GrowWide = false;                 // the pages behind the front one would not grow with it
            d.Center(w, h, app);
            d.HelpContext = "dialog:terminal settings";
            TabControl tabs = new TabControl(1, 1, w - 2, h - 3);
            tabs.Flat = true;
            int fw = Math.Max(12, w - 34);              // the right column's field width

            // Connection
            string[] kinds = { "~L~oopback", "~S~erial Port", "Raw TC~P~", "T~e~lnet", "Pseudo Ter~m~inal", "Pro~g~ram (Pipes)", "Linu~x~ Shell (WSL)" };
            CheckGroup kind = new CheckGroup(3, 4, 24, kinds, true);
            Label lKind = new Label(2, 3, "Connection", null);
            InputLine addr = new InputLine(30, 4, fw, "");
            Label lAddr = new Label(29, 3, "~A~ddress", addr);
            Label hint = new Label(30, 5, "", null);
            hint.Width = fw;
            hint.Height = 2;
            InputLine name = new InputLine(30, 9, fw, "");
            Label lName = new Label(29, 8, "Sess~i~on Name", name);
            tabs.AddPage("Co~n~nection", lKind, kind, lAddr, addr, hint, lName, name);

            // Serial line
            InputLine port = new InputLine(15, 4, 20, "");
            port.Choices = SerialPorts.Current.Ports();
            InputLine baud = new InputLine(15, 6, 14, "");
            List<string> bauds = new List<string>();
            for (int i = 0; i < SerialSettings.Bauds.Length; i++) {
                bauds.Add(SerialSettings.Bauds[i].ToString(CultureInfo.InvariantCulture));
            }
            baud.Choices = bauds;
            ComboBox bits = new ComboBox(15, 8, 8);
            bits.Items.AddRange(new string[] { "5", "6", "7", "8" });
            ComboBox parity = new ComboBox(15, 10, 10);
            parity.Items.AddRange(Parities);
            ComboBox stop = new ComboBox(50, 4, 8);
            stop.Items.AddRange(new string[] { "1", "1.5", "2" });
            ComboBox flow = new ComboBox(50, 6, 12);
            flow.Items.AddRange(new string[] { "none", "rtscts", "xonxoff" });
            CheckGroup lines = new CheckGroup(39, 8, 30, new string[] { "~D~TR On", "RT~S~ On (not with rtscts)" }, false);
            Label serialHint = new Label(3, 12, "Takes effect on Connect; DTR, RTS and break also from the right-click menu.", null);
            serialHint.Width = w - 6;
            Label lPort = new Label(2, 4, "~P~ort", port), lBaud = new Label(2, 6, "~B~aud", baud), lBits = new Label(2, 8, "Data B~i~ts", bits);
            Label lParity = new Label(2, 10, "P~a~rity", parity), lStop = new Label(39, 4, "St~o~p Bits", stop), lFlow = new Label(39, 6, "~F~low", flow);
            tabs.AddPage("Se~r~ial Line", lPort, port, lBaud, baud, lBits, bits, lParity, parity, lStop, stop, lFlow, flow, lines, serialHint);

            // Terminal
            ComboBox emu = new ComboBox(15, 3, 30);
            for (int i = 0; i < TermEmulator.EmulationNames.Length; i++) {
                emu.Items.Add(TermEmulator.EmulationNames[i]);
            }
            string encoding = start.Encoding;
            Label encName = new Label(15, 5, "", null);
            encName.Width = 30;
            Button encButton = new Button(47, 5, "~S~elect...", DialogResult.Cancelled);
            encButton.Click += delegate(object sender, System.EventArgs args) {
                string e = EncodingDialog.Ask(app, "Terminal Encoding", encoding);
                if (e != null) {
                    encoding = e;
                    encName.Text = TextEncoding.DisplayName(e);
                }
            };
            ComboBox g0 = new ComboBox(15, 7, 22);
            ComboBox g1 = new ComboBox(48, 7, 22);
            for (int i = 0; i < TermEmulator.SetNames.Length; i++) {
                g0.Items.Add(TermEmulator.SetNames[i]);
                g1.Items.Add(TermEmulator.SetNames[i]);
            }
            CheckGroup modes = new CheckGroup(3, 9, 34, new string[] { "~L~ine Mode", "Lo~c~al Echo", "He~x~ Display", "LF Also Ret~u~rns", "~H~ost May Switch Sets" }, false);
            InputLine answer = new InputLine(40, 10, Math.Max(8, w - 44), "");
            tabs.AddPage("~T~erminal",
                new Label(2, 3, "~E~mulation", emu), emu, new Label(2, 5, "Enco~d~ing", encButton), encName, encButton,
                new Label(2, 7, "G~0~ Set", g0), g0, new Label(39, 7, "G~1~ Set", g1), g1, modes,
                new Label(39, 9, "~A~nswerback (ENQ)", answer), answer);

            // Keyboard
            CheckGroup ret = new CheckGroup(3, 4, 24, new string[] { "~C~R", "~L~F", "CR L~F~" }, true);
            CheckGroup bs = new CheckGroup(32, 4, 24, new string[] { "~D~EL (0x7F)", "~B~S (0x08)" }, true);
            CheckGroup fkeys = new CheckGroup(3, 9, w - 6, new string[] { "F1-F12 Go to the ~H~ost (Else They Stay with This Program)" }, false);
            Label keyHint = new Label(3, 11, "Shift+Ins pastes, Ctrl+Ins copies, Shift+PgUp/PgDn scroll back.", null);
            keyHint.Width = w - 6;
            tabs.AddPage("~K~eyboard", new Label(2, 3, "Return Sends", ret), ret, new Label(31, 3, "Backspace Sends", bs), bs, fkeys, keyHint);

            // Saved sessions
            ListBox saved = null;
            if (sessions != null) {
                saved = new ListBox(3, 4, Math.Max(10, w - 22), Math.Max(3, h - 9));
                Button load = new Button(w - 16, 4, "~L~oad", DialogResult.Cancelled);
                Button save = new Button(w - 16, 6, "~S~ave", DialogResult.Cancelled);
                Button del = new Button(w - 16, 8, "~D~elete", DialogResult.Cancelled);
                tabs.AddPage("Sa~v~ed", new Label(2, 3, "Saved Sessions (.term)", saved), saved, load, save, del);
                ListBox list = saved;
                Action reload = delegate() {
                    list.Items.Clear();
                    if (FileSystem.Of(sessions).FolderExists(sessions)) {
                        string[] f = FileSystem.Of(sessions).Files(sessions, "*.term").ToArray();
                        Array.Sort(f, StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < f.Length; i++) {
                            list.Items.Add(Path.GetFileNameWithoutExtension(f[i]));
                        }
                    }
                    list.SelectedIndex = Math.Min(Math.Max(0, list.SelectedIndex), list.Items.Count - 1);
                };
                reload();
                TermProfile cur = start.Clone();
                Action fillLater = null;
                load.Click += delegate(object sender, System.EventArgs args) {
                    if (list.SelectedIndex < 0 || list.SelectedIndex >= list.Items.Count) {
                        return;
                    }
                    try {
                        cur = TermProfile.Load(Path.Combine(sessions, list.Items[list.SelectedIndex] + ".term"));
                        fillLater();
                        app.Message = "Loaded " + cur.Name;
                    } catch (Exception ex) {
                        app.MessageBox("Load Session", ex.Message, "O~K~");
                    }
                };
                save.Click += delegate(object sender, System.EventArgs args) {
                    TermProfile p = Read();
                    string n = p.Name.Length > 0 ? p.Name : app.InputBox("Save Session", "~N~ame", "");
                    if (n == null || n.Trim().Length == 0) {
                        return;
                    }
                    n = TermKit.FileName(n.Trim());
                    p.Name = n;
                    name.Text = n;
                    try {
                        FileSystem.Of(sessions).MakeFolder(sessions);
                        p.Save(Path.Combine(sessions, n + ".term"));
                        reload();
                        list.SelectedIndex = list.Items.IndexOf(n);
                        app.Message = "Saved session " + n;
                    } catch (Exception ex) {
                        app.MessageBox("Save Session", ex.Message, "O~K~");
                    }
                };
                del.Click += delegate(object sender, System.EventArgs args) {
                    if (list.SelectedIndex < 0 || list.SelectedIndex >= list.Items.Count) {
                        return;
                    }
                    string n = list.Items[list.SelectedIndex];
                    if (!app.Confirm("Delete Session", "Delete the session " + n + "?", "~D~elete")) {
                        return;
                    }
                    try {
                        string session = Path.Combine(sessions, n + ".term");
                        FileSystem.Of(session).Delete(session);
                        reload();
                    } catch (Exception ex) {
                        app.MessageBox("Delete Session", ex.Message, "O~K~");
                    }
                };
                list.ItemActivate += delegate(object sender, System.EventArgs args) { load.Press(); };
                fillLater = delegate() { Fill(cur); };
            }

            string[] hints = {
                "What is sent comes back (a test).",
                "The port and its settings on the Serial line tab.",
                "host:port, for example localhost:7000 (no Telnet commands).",
                "host or host:port (23 when left out); sends the terminal type and size.",
                "A command in a real terminal: empty for the shell, or ssh user@host.",
                "A command on pipes (no terminal): its standard input and output.",
                "A Linux distribution of WSL (empty: the default one); on Linux the shell.",
            };
            int lastKind = 0;
            List<string> distros = null;
            // which of the fields a kind of link reads, and RTS, which rtscts drives itself
            void Reads() {
                bool address = false, serial = false;
                switch ((LinkKind)kind.Value) {
                    case LinkKind.Loopback:
                        break;
                    case LinkKind.Serial:
                        serial = true;
                        break;
                    case LinkKind.Tcp:
                    case LinkKind.Telnet:
                    case LinkKind.Pty:
                    case LinkKind.Program:
                    case LinkKind.Wsl:
                        address = true;
                        break;
                }
                addr.Enabled = address;
                lAddr.Enabled = address;
                Control[] line = { port, lPort, baud, lBaud, bits, lBits, parity, lParity, stop, lStop, flow, lFlow, lines };
                for (int i = 0; i < line.Length; i++) {
                    line[i].Enabled = serial;
                }
                lines.Unavailable = new bool[] { false, flow.Text == "rtscts" };
            }
            flow.SelectedIndexChanged += delegate(object sender, System.EventArgs args) { Reads(); };
            kind.CheckedChanged += delegate(object sender, System.EventArgs args) {
                hint.Text = hints[Math.Max(0, Math.Min(hints.Length - 1, kind.Value))];
                if (kind.Value == 6 && distros == null) {
                    distros = PtyLink.WslDistributions();
                }
                addr.Choices = kind.Value == 6 && distros.Count > 0 ? distros : null;
                if (kind.Value != lastKind) {
                    emu.Choose(Math.Max(0, Array.IndexOf(TermEmulator.Emulations, kind.Value == 1 || kind.Value == 2 ? "vt100" : "xterm")));
                }
                lastKind = kind.Value;
                Reads();
            };

            // the controls from a profile and back
            void Fill(TermProfile p) {
                kind.Value = Math.Max(0, Array.IndexOf(TermProfile.Kinds, p.Kind));
                lastKind = kind.Value;              // a loaded profile keeps its own emulation
                kind.OnToggled();
                addr.Text = p.Address;
                addr.Pos = addr.Text.Length;
                name.Text = p.Name;
                name.Pos = name.Text.Length;
                port.Text = p.Serial.Port;
                baud.Text = p.Serial.Baud.ToString(CultureInfo.InvariantCulture);
                bits.Choose(Math.Max(0, bits.Items.IndexOf(p.Serial.DataBits.ToString(CultureInfo.InvariantCulture))));
                parity.Choose(Math.Max(0, "NOEMS".IndexOf(p.Serial.Parity)));
                stop.Choose(p.Serial.StopBits == 15 ? 1 : p.Serial.StopBits == 2 ? 2 : 0);
                flow.Choose(Math.Max(0, flow.Items.IndexOf(p.Serial.Flow)));
                Reads();
                lines.Checked[0] = p.Serial.Dtr;
                lines.Checked[1] = p.Serial.Rts;
                emu.Choose(Math.Max(0, Array.IndexOf(TermEmulator.Emulations, p.Emulation)));
                encoding = p.Encoding;
                encName.Text = TextEncoding.DisplayName(encoding);
                g0.Choose(Math.Max(0, TermEmulator.SetIndex(p.G0)));
                g1.Choose(Math.Max(0, TermEmulator.SetIndex(p.G1)));
                modes.Checked[0] = p.LineMode;
                modes.Checked[1] = p.LocalEcho;
                modes.Checked[2] = p.HexDisplay;
                modes.Checked[3] = p.AutoCr;
                modes.Checked[4] = p.HostSets;
                answer.Text = p.Answerback;
                ret.Value = p.NewLine == "\n" ? 1 : p.NewLine == "\r\n" ? 2 : 0;
                bs.Value = p.BackspaceDel ? 0 : 1;
                fkeys.Checked[0] = p.FunctionKeys;
            }

            TermProfile Read() {
                TermProfile p = new TermProfile();
                p.Kind = TermProfile.Kinds[Math.Max(0, Math.Min(TermProfile.Kinds.Length - 1, kind.Value))];
                p.Address = addr.Text.Trim();
                p.Name = name.Text.Trim();
                p.Serial.Port = port.Text.Trim();
                int b;
                p.Serial.Baud = int.TryParse(baud.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out b) && b > 0 ? b : start.Serial.Baud;
                p.Serial.DataBits = 5 + Math.Max(0, bits.SelectedIndex);
                p.Serial.Parity = "NOEMS"[Math.Max(0, parity.SelectedIndex)];
                p.Serial.StopBits = stop.SelectedIndex == 1 ? 15 : stop.SelectedIndex == 2 ? 2 : 1;
                p.Serial.Flow = flow.SelectedIndex < 0 ? "none" : flow.Items[flow.SelectedIndex];
                p.Serial.Dtr = lines.Checked[0];
                p.Serial.Rts = lines.Checked[1];
                p.Emulation = TermEmulator.Emulations[Math.Max(0, emu.SelectedIndex)];
                p.Encoding = encoding;
                p.G0 = TermEmulator.SetFinals[Math.Max(0, g0.SelectedIndex)][0];
                p.G1 = TermEmulator.SetFinals[Math.Max(0, g1.SelectedIndex)][0];
                p.LineMode = modes.Checked[0];
                p.LocalEcho = modes.Checked[1];
                p.HexDisplay = modes.Checked[2];
                p.AutoCr = modes.Checked[3];
                p.HostSets = modes.Checked[4];
                p.Answerback = answer.Text;
                p.NewLine = ret.Value == 1 ? "\n" : ret.Value == 2 ? "\r\n" : "\r";
                p.BackspaceDel = bs.Value == 0;
                p.FunctionKeys = fkeys.Checked[0];
                return p;
            }

            Fill(start);
            tabs.AddTo(d);
            Button ok = new Button(w / 2 - 20, h - 2, "OK", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 - 8, h - 2, "Connect", DialogResult.Extra));
            d.Add(new Button(w / 2 + 7, h - 2, "Cancel", 0));
            d.FocusOn(kind);
            app.Exec(d);
            if (d.Result != DialogResult.Ok && d.Result != DialogResult.Extra) {
                return null;
            }
            connect = d.Result == DialogResult.Extra;
            return Read();
        }
    }

    /// <summary>
    /// The terminal features for a program: terminal windows on links, the Terminal menu, its commands (term.*) and
    /// keys, saved sessions in a folder and the settings dialog.
    /// </summary>
    public sealed class TermKit {
        readonly UiApp _app;
        TermWindow _last;

        /// <summary>The folder of saved sessions (.term files); null: no saved sessions.</summary>
        public string SessionFolder { get; set; }
        /// <summary>Where a new terminal window goes (default: docked at the bottom).</summary>
        public DockSite NewDock { get; set; } = DockSite.Bottom;
        /// <summary>The folder programs start in (null: the current one).</summary>
        public string Folder { get; set; }
        /// <summary>A new terminal window was made (a program sets its own defaults here).</summary>
        public event Action<TermWindow> Made;

        /// <summary>The kit for an application; registers its commands.</summary>
        public TermKit(UiApp app) {
            _app = app;
            Commands();
        }

        /// <summary>The active terminal window, else the one used last, else none.</summary>
        public TermWindow Active {
            get {
                TermWindow t = _app.ActiveWindow as TermWindow;
                if (t != null) {
                    _last = t;
                    return t;
                }
                if (_last != null && _app.Windows.Contains(_last)) {
                    return _last;
                }
                for (int i = _app.Windows.Count - 1; i >= 0; i--) {
                    t = _app.Windows[i] as TermWindow;
                    if (t != null) {
                        _last = t;
                        return t;
                    }
                }
                return null;
            }
        }

        /// <summary>True when there is a terminal window.</summary>
        public bool HasTerminal() {
            return Active != null;
        }

        /// <summary>A new terminal window, docked at NewDock and active (not connected).</summary>
        public TermWindow NewWindow() {
            TermWindow t = new TermWindow(_app);
            t.Box.Folder = Folder;
            t.Box.SessionFolder = SessionFolder;
            if (Made != null) {
                Made(t);
            }
            t.Dock = NewDock;           // before AddWindow: a window the program's DefaultDock lets float is placed at its
            _app.AddWindow(t);          // smallest size, and what a link delivers at once would be wrapped to that
            _app.DockWindow(t, NewDock, 0);
            _app.Activate(t);
            _last = t;
            return t;
        }

        /// <summary>The active terminal, or a new one when there is none.</summary>
        TermWindow Target() {
            TermWindow t = Active;
            return t != null ? t : NewWindow();
        }

        /// <summary>Opens a profile in a new terminal window.</summary>
        public TermWindow Open(TermProfile p) {
            TermWindow t = NewWindow();
            t.Connect(p);
            return t;
        }

        /// <summary>The settings dialog for the active terminal (a new one when there is none); applies and connects as chosen.</summary>
        public void Settings() {
            TermWindow t = Target();
            t.Box.SessionFolder = SessionFolder;
            t.Box.AskSettings();
        }

        /// <summary>The saved sessions; Enter opens one in the active terminal (a new one when there is none).</summary>
        public void Sessions() {
            if (SessionFolder == null) {
                return;
            }
            List<string> names = new List<string>();
            if (FileSystem.Of(SessionFolder).FolderExists(SessionFolder)) {
                string[] f = FileSystem.Of(SessionFolder).Files(SessionFolder, "*.term").ToArray();
                Array.Sort(f, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < f.Length; i++) {
                    names.Add(Path.GetFileNameWithoutExtension(f[i]));
                }
            }
            if (names.Count == 0) {
                _app.MessageBox("Sessions", "No saved sessions yet: Terminal > Save Session.", "O~K~");
                return;
            }
            Dialog d = new Dialog("Sessions", 0, 0);
            int w = Math.Min(50, _app.Screen.Width);
            int h = Math.Min(names.Count + 6, Math.Min(18, _app.Screen.Height));
            d.Center(w, h, _app);
            ListBox list = new ListBox(2, 2, w - 4, h - 6);
            list.Items.AddRange(names);
            list.ItemActivate += delegate(object sender, System.EventArgs args) { d.Close(DialogResult.Ok); };
            d.Add(list);
            Button open = new Button(w / 2 - 12, h - 3, "~O~pen", DialogResult.Ok);
            open.Default = true;
            d.Add(open);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(list);
            _app.Exec(d);
            if (d.Result != DialogResult.Ok || list.SelectedIndex < 0 || list.SelectedIndex >= names.Count) {
                return;
            }
            try {
                Target().Connect(TermProfile.Load(Path.Combine(SessionFolder, names[list.SelectedIndex] + ".term")));
            } catch (Exception ex) {
                _app.MessageBox("Sessions", ex.Message, "O~K~");
            }
        }

        /// <summary>Saves the active terminal's profile under a name in SessionFolder.</summary>
        public void SaveSession() {
            TermWindow t = Active;
            if (t == null || SessionFolder == null) {
                return;
            }
            TermProfile p = t.Box.Profile();
            string name = _app.InputBox("Save Session", "~N~ame", p.Name.Length > 0 ? p.Name : FileName(p.Summary()));
            if (name == null || name.Trim().Length == 0) {
                return;
            }
            p.Name = FileName(name.Trim());
            try {
                FileSystem.Of(SessionFolder).MakeFolder(SessionFolder);
                p.Save(Path.Combine(SessionFolder, p.Name + ".term"));
                t.Box.KeepLink(p);
                _app.Message = "Saved session " + p.Name;
            } catch (Exception ex) {
                _app.MessageBox("Save Session", ex.Message, "O~K~");
            }
        }

        /// <summary>A name made fit for a file name (characters a file name cannot hold become '-').</summary>
        public static string FileName(string name) {
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) {
                name = name.Replace(bad[i], '-');
            }
            return name.Replace('/', '-').Replace('\\', '-').Replace(':', '-');
        }

        /// <summary>Runs an action on the active terminal when there is one.</summary>
        void On(Action<TermWindow> a) {
            TermWindow t = Active;
            if (t != null) {
                a(t);
            }
        }

        /// <summary>The commands term.* (see TerminalMenu for what each does).</summary>
        void Commands() {
            _app.Command("term.new", delegate() { NewWindow().Box.AskConnect(); });
            _app.Command("term.connect", delegate() { Target().Box.AskConnect(); });
            _app.Command("term.disconnect", delegate() { On(delegate(TermWindow t) { t.Box.Disconnect(); }); });
            _app.Command("term.settings", Settings);
            _app.Command("term.sessions", Sessions);
            _app.Command("term.savesession", SaveSession);
            _app.Command("term.options", delegate() { On(delegate(TermWindow t) { _app.OpenPopup(t.Box.OptionsMenu(), t.Inner.X, t.Inner.Y); }); });
            _app.Command("term.copy", delegate() { On(delegate(TermWindow t) { t.Box.Copy(); }); });
            _app.Command("term.paste", delegate() { On(delegate(TermWindow t) { t.Box.Paste(TextClipboard.Get()); }); });
            _app.Command("term.charsets", delegate() { On(delegate(TermWindow t) { t.Box.AskCharsets(); }); });
            _app.Command("term.encoding", delegate() { On(delegate(TermWindow t) { t.Box.AskEncoding(); }); });
            _app.Command("term.sendtext", delegate() { On(delegate(TermWindow t) { t.Box.AskSendText(); }); });
            _app.Command("term.sendhex", delegate() { On(delegate(TermWindow t) { t.Box.AskSendHex(); }); });
            _app.Command("term.sendfile", delegate() { On(delegate(TermWindow t) { t.Box.AskSendFile(); }); });
            _app.Command("term.ymodemsend", delegate() { On(delegate(TermWindow t) { t.Box.AskYmodemSend(); }); });
            _app.Command("term.ymodemreceive", delegate() { On(delegate(TermWindow t) { t.Box.AskYmodemReceive(); }); });
            _app.Command("term.transfersend", delegate() { On(delegate(TermWindow t) { t.Box.AskTransferSend(); }); });
            _app.Command("term.transferreceive", delegate() { On(delegate(TermWindow t) { t.Box.AskTransferReceive(); }); });
            _app.Command("term.capture", delegate() { On(delegate(TermWindow t) { t.Box.AskCapture(); }); });
            _app.Command("term.break", delegate() { On(delegate(TermWindow t) { ITermSerial s = t.Box.BaseLink as ITermSerial; if (s != null) { s.SendBreak(); } }); });
            _app.Command("term.clear", delegate() { On(delegate(TermWindow t) { t.Box.Clear(); }); });
            _app.Command("term.reset", delegate() { On(delegate(TermWindow t) { t.Box.Emu.Reset(); }); });
        }

        /// <summary>Binds the kit's keys: Alt+O the options of the active terminal.</summary>
        public void BindKeys() {
            _app.Bind("Alt+O", "term.options");
        }

        /// <summary>The Terminal menu: windows, sessions, settings, sending, capture.</summary>
        public Menu TerminalMenu() {
            Func<bool> has = HasTerminal;
            Func<bool> linked = delegate() { TermWindow t = Active; return t != null && t.Box.Link != null; };
            Func<bool> serial = delegate() { TermWindow t = Active; return t != null && t.Box.BaseLink is ITermSerial; };
            Menu m = new Menu("~T~erminal")
                .Add("~N~ew Terminal...", "", "term.new", "A new terminal window and the Connect dialog")
                .Add("~C~onnect...", "", "term.connect", "Loopback, a serial port, TCP, Telnet, a shell in a pseudo terminal or a program")
                .Add("~D~isconnect", "", "term.disconnect", "Close the link of the active terminal").When(linked, "Not connected")
                .Separator()
                .Add("~S~ettings...", "", "term.settings", "Connection, serial line, terminal, keyboard and saved sessions on tabs")
                .Add("Character S~e~ts...", "", "term.charsets", "G0 and G1: ASCII, DEC Special Graphics or a national set").When(has, "No terminal")
                .Add("Enc~o~ding...", "", "term.encoding", "The encoding of the bytes").When(has, "No terminal");
            if (SessionFolder != null) {
                m.Separator()
                    .Add("Sess~i~ons...", "", "term.sessions", "The saved sessions: open one")
                    .Add("Save Session ~A~s...", "", "term.savesession", "Save the link and the settings under a name").When(has, "No terminal");
            }
            m.Separator()
                .Add("Co~p~y", "Ctrl+Ins", "term.copy", "The selection, or the screen without one").When(has, "No terminal")
                .Add("Paste", "Shift+Ins", "term.paste", "The clipboard to the host").When(linked, "Not connected")
                .Separator()
                .Add("Send ~T~ext...", "", "term.sendtext", "A text with \\e \\r \\n \\t \\xNN escapes").When(linked, "Not connected")
                .Add("Send B~y~tes (Hex)...", "", "term.sendhex", "Bytes written in hex, such as 1B 5B 41").When(linked, "Not connected")
                .Add("Send ~F~ile...", "", "term.sendfile", "The bytes of a file").When(linked, "Not connected")
                .Add("Send with ~M~odem Protocol...", "", "term.transfersend", "A file with XMODEM, YMODEM, ZMODEM or Kermit").When(linked, "Not connected")
                .Add("Recei~v~e with Modem Protocol...", "", "term.transferreceive", "Files with XMODEM, YMODEM, ZMODEM or Kermit, or from a Kermit server").When(linked, "Not connected")
                .Add("Send Brea~k~", "", "term.break", "Hold the serial line at space for a quarter second").When(serial, "Not a serial port")
                .Separator()
                .Add("Capt~u~re to File...", "", "term.capture", "Write every received byte to a file (again: stop)").When(has, "No terminal")
                .Separator()
                .Add("C~l~ear", "", "term.clear", "Empty the screen, the scrollback and the hex rows").When(has, "No terminal")
                .Add("~R~eset", "", "term.reset", "The emulator as after power on").When(has, "No terminal");
            return m;
        }
    }
}
