// tui-demo --fuzz: random input into the demo on a virtual terminal (NjTui.Testing.UiFuzzer). No programs are started,
// the host clipboard is off and writes stay in the current folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using NjTui;
using NjTui.Testing;

namespace TuiDemo {

    /// <summary>The demo's fuzz command.</summary>
    static class Fuzz {
        /// <summary>Runs --fuzz [--seconds N] [--seed N] [--out DIR] [--size WxH] [--replay F] [--minimize F] [--stack PATH] [--dump] [WHAT...];
        /// exit status 1 when there were findings.</summary>
        public static int Run(Demo target, string[] args) {
            FuzzOptions o = new FuzzOptions();
            o.Log = Stdio.Out;
            string minimize = null;
            List<string> what = new List<string>();
            for (int i = 1; i < args.Length; i++) {
                if (args[i] == "--dump") {
                    o.DumpScreen = true;
                } else if (!args[i].StartsWith("--", StringComparison.Ordinal)) {
                    what.Add(args[i]);
                } else if (i + 1 >= args.Length) {
                    Stdio.Out.WriteLine(args[i] + " needs a value");
                    return 2;
                } else {
                    string value = args[++i];
                    switch (args[i - 1]) {
                        case "--seconds": o.Seconds = double.Parse(value, CultureInfo.InvariantCulture); break;
                        case "--seed": o.Seed = int.Parse(value, CultureInfo.InvariantCulture); break;
                        case "--out": o.OutDir = value; break;
                        case "--replay": o.Replay = value; break;
                        case "--stack": o.StackTool = value; break;
                        case "--minimize": minimize = value; break;
                        case "--size":
                            o.Width = int.Parse(value.Split('x')[0], CultureInfo.InvariantCulture);
                            o.Height = int.Parse(value.Split('x')[1], CultureInfo.InvariantCulture);
                            break;
                        default:
                            Stdio.Out.WriteLine("unknown option " + args[i - 1]);
                            return 2;
                    }
                }
            }
            o.Args = what.ToArray();
            o.MenuLetters = "fvsbdh";      // File, View, Show, Big Text, Dialogs, Help
            CommandWindow.NoProcesses = true;
            Environment.SetEnvironmentVariable("NJTUI_CLIPBOARD", "off");
            o.Invariant = delegate(UiApp app) { return Windows(app) ?? Letters(app) ?? Buttons(app); };
            UiFuzzer f = new UiFuzzer(target, o);
            if (minimize != null) {
                return f.Minimize(minimize) != null ? 0 : 1;
            }
            FuzzResult r = f.Run();
            Stdio.Out.WriteLine("events " + r.Events + ", sessions " + r.Sessions + ", quits " + r.Quits + ", findings " + r.Findings + (r.Hang ? " (stopped at a hang)" : ""));
            return r.Findings > 0 ? 1 : 0;
        }

        /// <summary>No two controls of an open dialog answer to the same Alt letter: the second one could not be reached.</summary>
        static string Letters(UiApp app) {
            for (int m = 0; m < app.Modal.Count; m++) {
                Dialog d = app.Modal[m] as Dialog;
                if (d == null) {
                    continue;
                }
                Dictionary<char, string> taken = new Dictionary<char, string>();
                for (int i = 0; i < d.Controls.Count; i++) {
                    Control c = d.Controls[i];
                    if (!c.Visible) {
                        continue;
                    }
                    List<string> texts = new List<string>();
                    CheckGroup g = c as CheckGroup;
                    if (g != null) {
                        texts.AddRange(g.Items);
                    } else if (c.HotKey != '\0') {
                        texts.Add(c.HotKey.ToString());
                    }
                    for (int k = 0; k < texts.Count; k++) {
                        char hot = g != null ? Hot.Letter(texts[k]) : c.HotKey;
                        if (hot == '\0') {
                            continue;
                        }
                        string name = g != null ? texts[k] : c.GetType().Name + " \"" + c.Text + "\"";
                        if (taken.ContainsKey(hot)) {
                            return "letters: Alt+" + hot + " in \"" + d.Title + "\" for " + taken[hot] + " and " + name;
                        }
                        taken[hot] = name;
                    }
                }
            }
            return null;
        }

        static int _seenWidth, _seenHeight;

        /// <summary>The buttons of the dialog in front lie inside its frame, at the smallest screen and above.</summary>
        static string Buttons(UiApp app) {
            bool resized = app.Screen.Width != _seenWidth || app.Screen.Height != _seenHeight;
            _seenWidth = app.Screen.Width;
            _seenHeight = app.Screen.Height;
            if (resized) {
                return null;                        // a new size is drawn with the next turn
            }
            Dialog d = app.Modal.Count > 0 ? app.Modal[app.Modal.Count - 1] as Dialog : null;
            if (d == null || app.Screen.Width < 80 || app.Screen.Height < 24) {
                return null;
            }
            Rect r = d.Bounds;
            for (int i = 0; i < d.Controls.Count; i++) {
                if (d.Controls[i].Top + d.Controls[i].Height > r.H - 1) {
                    return null;                    // more rows than fit: the dialog scrolls them
                }
            }
            for (int i = 0; i < d.Controls.Count; i++) {
                Button b = d.Controls[i] as Button;
                if (b == null || !b.Visible || b.Bounds.W == 0) {
                    continue;
                }
                Rect c = b.Bounds;
                if (c.X <= r.X || c.X + c.W > r.X + r.W - 1 || c.Y <= r.Y || c.Y >= r.Y + r.H - 1 || c.Y >= app.Screen.Height) {
                    return "buttons: \"" + b.Text + "\" of \"" + d.Title + "\" at " + c.X + "," + c.Y + " outside the dialog " + r.X + "," + r.Y + " " + r.W + "x" + r.H + " on " + app.Screen.Width + "x" + app.Screen.Height;
                }
            }
            return null;
        }

        /// <summary>What must hold for the windows after every input: a size of at least the minimum, the title row
        /// reachable on the desktop, numbers that differ.</summary>
        static string Windows(UiApp app) {
            Rect desk = app.DesktopArea;
            HashSet<int> numbers = new HashSet<int>();
            for (int i = 0; i < app.Windows.Count; i++) {
                Window w = app.Windows[i];
                Rect b = w.Bounds;
                string where = " \"" + w.Title + "\" at " + b.X + "," + b.Y + " size " + b.W + "x" + b.H + " on " + desk.W + "x" + desk.H + " dock " + w.Dock + (w.Zoomed ? " zoomed" : "");
                if (w.Number > 0 && !numbers.Add(w.Number)) {
                    return "number: two windows have " + w.Number + where;
                }
                if (b.W < 1 || b.H < 1) {
                    return "size: empty window" + where;
                }
                if (w.Dock == DockSite.Float && (b.Y < desk.Y || b.Y >= desk.Y + desk.H || b.X >= desk.X + desk.W || b.X + b.W <= desk.X)) {
                    return "place: title row out of reach" + where;
                }
                if (w.Dock == DockSite.Float && desk.W >= 80 && desk.H >= 20 && (b.W < Math.Min(w.MinW, desk.W) || b.H < Math.Min(w.MinH, desk.H))) {
                    return "minimum: smaller than its minimum" + where;
                }
            }
            return null;
        }
    }
}
