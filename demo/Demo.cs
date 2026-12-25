// tui-demo [FILE...]: a small editor built on ninja-tui alone. tui-demo --script SCRIPT [FILE...] runs a test script
// against it on a virtual terminal (the line forms are those of NjTui.Testing.UiDriver.RunScript).
using System;
using System.IO;
using NjTui;
using NjTui.Testing;

namespace TuiDemo {

    // The demo program.
    public sealed class Demo : IFuzzTarget {
        // Builds the workbench with a File menu and a window per file, runs it until it quits.
        public void Run(VirtualTerminal term, string[] args, Action<UiApp> attach) {
            Languages.RegisterBuiltIn();
            WorkbenchApp app = new WorkbenchApp();
            Menu file = new Menu("~F~ile");
            file.Add("E~x~it", "Ctrl+Q", "demo.exit", "Leave the program");
            app.Menus.Add(file);
            app.Command("demo.exit", delegate() {
                app.Quit = true;
            });
            app.Bind("Ctrl+Q", "demo.exit");
            app.Open(term);
            for (int i = 0; i < args.Length; i++) {
                EditorWindow w = new EditorWindow(app, new EditorOptions());
                w.Load(args[i]);
                app.AddWindow(w);
                app.DockWindow(w, DockSite.Editor, 0);
            }
            if (attach != null) {
                attach(app);
            }
            app.Run();
            app.Close();
        }

        // Entry: the program on the console, or a test script.
        public static int Main(string[] args) {
            if (args.Length >= 2 && args[0] == "--script") {
                string[] files = new string[args.Length - 2];
                Array.Copy(args, 2, files, 0, files.Length);
                return UiDriver.RunScript(new Demo(), files, File.ReadAllLines(args[1]), Stdio.Out) == 0 ? 0 : 1;
            }
            new Demo().Run(null, args, null);
            return 0;
        }
    }
}
