// A terminal session as data (what PuTTY calls a saved session): the link (kind, address, serial settings) and the
// window's settings (emulation, character sets, encoding, modes, keys). It is written as "key=value" lines, so a
// program keeps its sessions as files; ConnectDialog edits one; TermWindow.Connect(profile) opens it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A saved terminal session: link and settings.</summary>
    public sealed class TermProfile {
        /// <summary>The kinds of link: loopback, serial, tcp (raw), telnet, pty (a program in a pseudo terminal), program (on pipes), wsl (a Linux shell).</summary>
        public static readonly string[] Kinds = { "loopback", "serial", "tcp", "telnet", "pty", "program", "wsl" };

        /// <summary>The session's name.</summary>
        public string Name { get; set; } = "";
        /// <summary>One of Kinds.</summary>
        public string Kind { get; set; } = "loopback";
        /// <summary>host:port for tcp and telnet, a command line for pty and program, a distribution for wsl (empty: the default one).</summary>
        public string Address { get; set; } = "";
        /// <summary>The serial port settings (Kind serial).</summary>
        public SerialSettings Serial { get; set; } = new SerialSettings();
        /// <summary>The emulation (TermEmulator.Emulations).</summary>
        public string Emulation { get; set; } = "xterm";
        /// <summary>The encoding (a TextEncoding name).</summary>
        public string Encoding { get; set; } = "utf-8";
        /// <summary>The G0 character set (an SCS final).</summary>
        public char G0 { get; set; } = 'B';
        /// <summary>The G1 character set.</summary>
        public char G1 { get; set; } = 'B';
        /// <summary>The host may switch the character sets.</summary>
        public bool HostSets { get; set; } = true;
        /// <summary>Line mode instead of char mode.</summary>
        public bool LineMode { get; set; }
        /// <summary>Local echo.</summary>
        public bool LocalEcho { get; set; }
        /// <summary>The hex display.</summary>
        public bool HexDisplay { get; set; }
        /// <summary>What Return sends: "\r", "\n" or "\r\n".</summary>
        public string NewLine { get; set; } = "\r";
        /// <summary>Backspace sends DEL (else BS).</summary>
        public bool BackspaceDel { get; set; } = true;
        /// <summary>A received LF also returns.</summary>
        public bool AutoCr { get; set; }
        /// <summary>F1-F12 go to the host.</summary>
        public bool FunctionKeys { get; set; } = true;
        /// <summary>The answerback message (ENQ).</summary>
        public string Answerback { get; set; } = "";

        /// <summary>A copy.</summary>
        public TermProfile Clone() {
            return FromText(ToText());
        }

        /// <summary>The usual defaults of a kind: emulation, Return, echo (a serial device or a raw socket does not echo or speak xterm).</summary>
        public void Defaults(string kind) {
            Kind = kind;
            if (kind == "serial" || kind == "tcp") {
                Emulation = "vt100";
            } else {
                Emulation = "xterm";
            }
            if (kind == "loopback") {
                LocalEcho = false;
            }
        }

        /// <summary>A short line for lists: "serial COM3 115200 8N1", "telnet host:23".</summary>
        public string Summary() {
            return Kind + " " + (Kind == "serial" ? Serial.ToString() : Address);
        }

        /// <summary>The profile as "key=value" lines.</summary>
        public string ToText() {
            StringBuilder sb = new StringBuilder();
            Line(sb, "name", Name);
            Line(sb, "kind", Kind);
            Line(sb, "address", Address);
            Line(sb, "port", Serial.Port);
            Line(sb, "baud", Serial.Baud.ToString(CultureInfo.InvariantCulture));
            Line(sb, "frame", Serial.DataBits.ToString(CultureInfo.InvariantCulture) + Serial.Parity + (Serial.StopBits == 15 ? "1.5" : Serial.StopBits.ToString(CultureInfo.InvariantCulture)));
            Line(sb, "flow", Serial.Flow);
            Line(sb, "dtr", Serial.Dtr ? "on" : "off");
            Line(sb, "rts", Serial.Rts ? "on" : "off");
            Line(sb, "emulation", Emulation);
            Line(sb, "encoding", Encoding);
            Line(sb, "g0", G0.ToString());
            Line(sb, "g1", G1.ToString());
            Line(sb, "hostsets", HostSets ? "on" : "off");
            Line(sb, "mode", LineMode ? "line" : "char");
            Line(sb, "echo", LocalEcho ? "on" : "off");
            Line(sb, "hex", HexDisplay ? "on" : "off");
            Line(sb, "return", NewLine == "\n" ? "lf" : NewLine == "\r\n" ? "crlf" : "cr");
            Line(sb, "backspace", BackspaceDel ? "del" : "bs");
            Line(sb, "lfreturns", AutoCr ? "on" : "off");
            Line(sb, "fkeys", FunctionKeys ? "host" : "program");
            Line(sb, "answerback", Answerback);
            return sb.ToString();
        }

        /// <summary>Adds one line (line ends in the value become spaces).</summary>
        static void Line(StringBuilder sb, string key, string value) {
            sb.Append(key);
            sb.Append('=');
            sb.Append((value ?? "").Replace('\r', ' ').Replace('\n', ' '));
            sb.Append('\n');
        }

        /// <summary>A profile from "key=value" lines (unknown keys and bad values are skipped).</summary>
        public static TermProfile FromText(string text) {
            TermProfile p = new TermProfile();
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++) {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) {
                    continue;
                }
                string k = lines[i].Substring(0, eq).Trim().ToLowerInvariant();
                string v = lines[i].Substring(eq + 1).Trim();
                bool on = v == "on" || v == "true" || v == "1";
                int n;
                switch (k) {
                    case "name": p.Name = v; break;
                    case "kind": if (Array.IndexOf(Kinds, v) >= 0) { p.Kind = v; } break;
                    case "address": p.Address = v; break;
                    case "port": p.Serial.Port = v; break;
                    case "baud": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0) { p.Serial.Baud = n; } break;
                    case "frame": ParseFrame(v, p.Serial); break;
                    case "flow": if (v == "none" || v == "rtscts" || v == "xonxoff") { p.Serial.Flow = v; } break;
                    case "dtr": p.Serial.Dtr = on; break;
                    case "rts": p.Serial.Rts = on; break;
                    case "emulation": if (Array.IndexOf(TermEmulator.Emulations, v) >= 0) { p.Emulation = v; } break;
                    case "encoding": if (TextEncoding.Known(v)) { p.Encoding = v; } break;
                    case "g0": if (v.Length == 1 && TermEmulator.SetIndex(v[0]) >= 0) { p.G0 = v[0]; } break;
                    case "g1": if (v.Length == 1 && TermEmulator.SetIndex(v[0]) >= 0) { p.G1 = v[0]; } break;
                    case "hostsets": p.HostSets = on; break;
                    case "mode": p.LineMode = v == "line"; break;
                    case "echo": p.LocalEcho = on; break;
                    case "hex": p.HexDisplay = on; break;
                    case "return": p.NewLine = v == "lf" ? "\n" : v == "crlf" ? "\r\n" : "\r"; break;
                    case "backspace": p.BackspaceDel = v != "bs"; break;
                    case "lfreturns": p.AutoCr = on; break;
                    case "fkeys": p.FunctionKeys = v != "program"; break;
                    case "answerback": p.Answerback = v; break;
                }
            }
            return p;
        }

        /// <summary>Reads a frame such as "8N1", "7E2" or "8N1.5" into serial settings; false when it is not one.</summary>
        public static bool ParseFrame(string v, SerialSettings s) {
            v = v.Trim().ToUpperInvariant();
            if (v.Length < 3 || v[0] < '5' || v[0] > '8' || "NOEMS".IndexOf(v[1]) < 0) {
                return false;
            }
            string stop = v.Substring(2);
            if (stop != "1" && stop != "2" && stop != "1.5") {
                return false;
            }
            s.DataBits = v[0] - '0';
            s.Parity = v[1];
            s.StopBits = stop == "1.5" ? 15 : stop[0] - '0';
            return true;
        }

        /// <summary>Writes the profile to a file.</summary>
        public void Save(string path) {
            TextStore.Current.WriteText(path, ToText());
        }

        /// <summary>Reads a profile from a file.</summary>
        public static TermProfile Load(string path) {
            return FromText(TextStore.Current.ReadText(path));
        }

        /// <summary>The TERM name of an emulation ("xterm", "vt100", "ansi", "vt52", "dumb").</summary>
        public static string TermType(string emulation) {
            return emulation == "tty" ? "dumb" : emulation;
        }

        /// <summary>
        /// Opens the profile's link (throws on failure); folder is where programs start, cols and rows the size a pseudo
        /// terminal starts with. CommandWindow.NoProcesses (fuzzing) allows only the loopback.
        /// </summary>
        public ITermLink Open(string folder, int cols, int rows) {
            if (Kind == "loopback") {
                return new LoopbackLink();
            }
            if (CommandWindow.NoProcesses) {
                throw new IOException("no links while fuzzing");
            }
            if (Kind == "serial") {
                if (Serial.Port.Length == 0) {
                    throw new IOException("no serial port given");
                }
                return SerialPorts.Current.Connect(Serial);
            }
            if (Kind == "tcp" || Kind == "telnet") {
                string a = Address.Trim();
                int colon = a.LastIndexOf(':');
                int port = Kind == "telnet" ? 23 : 0;
                string host = a;
                if (colon > 0) {
                    if (!int.TryParse(a.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out port)) {
                        port = 0;
                    }
                    host = a.Substring(0, colon);
                }
                if (host.Length == 0 || port <= 0 || port > 65535) {
                    throw new IOException("write the address as host:port");
                }
                if (Kind == "telnet") {
                    return TermTransports.Current.Telnet(host, port, 5000);
                }
                ITermLink tcp = TermTransports.Current.Tcp(host, port, 5000);
                return Serial.Flow == "xonxoff" ? new XonXoffLink(tcp, Serial.Baud) : tcp;
            }
            if (Kind == "wsl") {
                return TermTransports.Current.Terminal(PtyLink.LinuxShell(Address.Trim()), folder, cols, rows, TermType(Emulation));
            }
            string cmd = Address.Trim().Length > 0 ? Address.Trim() : PtyLink.DefaultShell();
            if (Kind == "pty") {
                return TermTransports.Current.Terminal(cmd, folder, cols, rows, TermType(Emulation));
            }
            return TermTransports.Current.Program(cmd, folder);
        }
    }

    /// <summary>The kinds of link, in the order of TermProfile.Kinds.</summary>
    enum LinkKind {
        Loopback,
        Serial,
        Tcp,
        Telnet,
        Pty,
        Program,
        Wsl
    }

    /// <summary>The Connect dialog: the kind of link, its address or serial settings and the emulation.</summary>
    public static class ConnectDialog {
        /// <summary>The frames offered for serial ports.</summary>
        public static readonly string[] Frames = { "8N1", "8E1", "8O1", "8N2", "7E1", "7O1", "7N1", "7E2", "7N2" };

        /// <summary>Edits a copy of the profile; the edited copy, null when cancelled.</summary>
        public static TermProfile Ask(UiApp app, TermProfile start) {
            TermProfile p = start.Clone();
            Dialog d = new Dialog("Connect", 0, 0);
            int w = 68;                         // the design width: on a narrower screen the dialog scales its controls (Dialog.Fit) and returns to this width when the screen grows
            int h = Math.Min(19, app.Screen.Height);
            d.Center(w, h, app);
            string[] names = { "~L~oopback", "~S~erial Port", "~T~CP (Raw)", "Tel~n~et", "~P~seudo Terminal", "P~r~ogram (Pipes)", "Linu~x~ Shell (WSL)" };
            CheckGroup kind = new CheckGroup(2, 3, 24, names, true);
            kind.Value = Math.Max(0, Array.IndexOf(TermProfile.Kinds, p.Kind));
            d.Add(new Label(2, 2, "Connection", null));
            d.Add(kind);
            int rx = 28;
            int rw = Math.Max(10, w - rx - 3);
            InputLine addr = new InputLine(rx, 4, rw, p.Address);
            Label addrName = new Label(rx, 3, "~A~ddress", addr);
            d.Add(addrName);
            d.Add(addr);
            Label hint = new Label(rx, 5, "", null);
            hint.Width = rw;
            hint.Height = 2;
            d.Add(hint);
            InputLine port = new InputLine(9, 11, 18, p.Serial.Port);
            port.Choices = SerialPorts.Current.Ports();
            Label portName = new Label(2, 11, "P~o~rt", port);
            d.Add(portName);
            d.Add(port);
            InputLine baud = new InputLine(36, 11, 12, p.Serial.Baud.ToString(CultureInfo.InvariantCulture));
            List<string> bauds = new List<string>();
            for (int i = 0; i < SerialSettings.Bauds.Length; i++) {
                bauds.Add(SerialSettings.Bauds[i].ToString(CultureInfo.InvariantCulture));
            }
            baud.Choices = bauds;
            Label baudName = new Label(29, 11, "~B~aud", baud);
            d.Add(baudName);
            d.Add(baud);
            ComboBox frame = new ComboBox(9, 13, 8);
            frame.Items.AddRange(Frames);
            string cur = p.Serial.DataBits.ToString(CultureInfo.InvariantCulture) + p.Serial.Parity + (p.Serial.StopBits == 15 ? "1.5" : p.Serial.StopBits.ToString(CultureInfo.InvariantCulture));
            if (Array.IndexOf(Frames, cur) < 0) {
                frame.Items.Add(cur);
            }
            frame.Choose(frame.Items.IndexOf(cur));
            Label frameName = new Label(2, 13, "~F~rame", frame);
            d.Add(frameName);
            d.Add(frame);
            ComboBox flow = new ComboBox(36, 13, 10);
            flow.Items.Add("none");
            flow.Items.Add("rtscts");
            flow.Items.Add("xonxoff");
            flow.Choose(Math.Max(0, flow.Items.IndexOf(p.Serial.Flow)));
            Label flowName = new Label(29, 13, "Flo~w~", flow);
            d.Add(flowName);
            d.Add(flow);
            ComboBox emu = new ComboBox(rx + 11, 9, Math.Min(rw - 11, 28));
            for (int i = 0; i < TermEmulator.EmulationNames.Length; i++) {
                emu.Items.Add(TermEmulator.EmulationNames[i]);
            }
            emu.Choose(Math.Max(0, Array.IndexOf(TermEmulator.Emulations, p.Emulation)));
            d.Add(new Label(rx, 9, "~E~mulation", emu));
            d.Add(emu);
            string[] hints = {
                "What is sent comes back (a test).",
                "The settings below; the port list shows this computer's ports.",
                "host:port, for example localhost:7000 (no Telnet commands).",
                "host or host:port (23 when left out); sends the terminal type and size.",
                "A command in a real terminal: empty for the shell, or ssh user@host.",
                "A command on pipes (no terminal): its standard input and output.",
                "A Linux distribution of WSL (empty: the default one); on Linux the shell.",
            };
            List<string> distros = null;
            // which of the fields a kind of link reads
            Action reads = delegate() {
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
                addrName.Enabled = address;
                Control[] line = { port, portName, baud, baudName, frame, frameName, flow, flowName };
                for (int i = 0; i < line.Length; i++) {
                    line[i].Enabled = serial;
                }
            };
            Action showHint = delegate() {
                reads();
                hint.Text = hints[Math.Max(0, Math.Min(hints.Length - 1, kind.Value))];
                if (kind.Value == 6 && distros == null) {
                    distros = PtyLink.WslDistributions();
                }
                addr.Choices = kind.Value == 6 && distros.Count > 0 ? distros : null;
            };
            int lastKind = kind.Value;
            kind.CheckedChanged += delegate(object sender, System.EventArgs args) {
                if (kind.Value != lastKind) {
                    lastKind = kind.Value;
                    emu.Choose(Math.Max(0, Array.IndexOf(TermEmulator.Emulations, kind.Value == 1 || kind.Value == 2 ? "vt100" : "xterm")));
                }
                showHint();
            };
            showHint();
            Button ok = new Button(w / 2 - 12, h - 3, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, h - 3, "Cancel", 0));
            d.FocusOn(kind);
            app.Exec(d);
            if (d.Result != DialogResult.Ok) {
                return null;
            }
            p.Kind = TermProfile.Kinds[Math.Max(0, Math.Min(TermProfile.Kinds.Length - 1, kind.Value))];
            p.Address = addr.Text.Trim();
            p.Serial.Port = port.Text.Trim();
            int b;
            if (int.TryParse(baud.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out b) && b > 0) {
                p.Serial.Baud = b;
            }
            TermProfile.ParseFrame(frame.Text, p.Serial);
            p.Serial.Flow = flow.Text;
            p.Emulation = TermEmulator.Emulations[Math.Max(0, emu.SelectedIndex)];
            return p;
        }
    }
}
