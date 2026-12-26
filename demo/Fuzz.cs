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
            UiFuzzer f = new UiFuzzer(target, o);
            if (minimize != null) {
                return f.Minimize(minimize) != null ? 0 : 1;
            }
            FuzzResult r = f.Run();
            Stdio.Out.WriteLine("events " + r.Events + ", sessions " + r.Sessions + ", quits " + r.Quits + ", findings " + r.Findings + (r.Hang ? " (stopped at a hang)" : ""));
            return r.Findings > 0 ? 1 : 0;
        }
    }
}
