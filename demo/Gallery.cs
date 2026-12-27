// The parts of tui-demo that need no file: the dialog with the controls, the chart window and the welcome text.
using System;
using NjTui;

namespace TuiDemo {

    // Sample windows and dialogs of the demo.
    public static class Gallery {
        // The text of the welcome page.
        public const string WelcomeText = "# ninja-tui\n\nA text user interface library. The menu **Show** opens a window of every kind.\n\n"
            + "- Controls, chart, sheet, list\n- Editor, Markdown, rich text with big fonts\n- Terminal, logic analyser, hex view\n"
            + "- Pictures: blocks, Sixel, kitty\n\nCtrl+Q leaves the program.\n";

        // A dialog with the common controls, laid out for 80 x 24.
        public static void Controls(WorkbenchApp app) {
            Dialog d = new Dialog("Controls", 0, 0);
            d.Center(68, 20, app);
            InputLine name = new InputLine(14, 2, 24, "ninja");
            d.Add(new Label(2, 2, "~N~ame", name));
            d.Add(name);
            ComboBox combo = new ComboBox(14, 4, 24);
            combo.Items.Add("Half Blocks");
            combo.Items.Add("Quadrants");
            combo.Items.Add("Sixel");
            combo.SelectedIndex = 1;
            d.Add(new Label(2, 4, "~P~ictures", combo));
            d.Add(combo);
            CheckGroup checks = new CheckGroup(2, 7, 18, new string[] { "~B~old", "~I~talic", "~U~nderline" }, false);
            d.Add(new Label(2, 6, "Check Boxes", checks));
            d.Add(checks);
            CheckGroup radios = new CheckGroup(22, 7, 16, new string[] { "Le~f~t", "C~e~nter", "~R~ight" }, true);
            d.Add(new Label(22, 6, "Radio Buttons", radios));
            d.Add(radios);
            SpinBox spin = new SpinBox(14, 11, 10, 4);
            d.Add(new Label(2, 11, "Ro~w~s", spin));
            d.Add(spin);
            Slider slider = new Slider(14, 13, 24);
            slider.Value = 40;
            d.Add(new Label(2, 13, "~L~evel", slider));
            d.Add(slider);
            ListBox list = new ListBox(42, 2, 22, 6);
            for (int i = 1; i <= 12; i++) {
                list.Items.Add("List Entry " + i);
            }
            d.Add(list);
            TreeView tree = new TreeView(42, 9, 22, 6);
            TreeNode root = tree.Add("Project");
            root.Add("src").Add("main.cs");
            root.Add("data");
            root.Open = true;
            tree.LineMenu = delegate(int line) {
                Menu m = new Menu("Tree");
                m.Add("Copy ~N~ame", "", null, "the name of the entry to the clipboard").Do(delegate() { TextClipboard.Set(tree.SelectedNode.Text); });
                return m;
            };
            d.Add(tree);
            Button ok = new Button(0, 17, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(0, 17, "Cancel", 0));
            d.FocusOn(name);
            app.Exec(d);
        }

        // A chart window.
        public static void Chart(WorkbenchApp app) {
            ChartData data = new ChartData();
            data.Title = "Builds per Day";
            data.Categories.AddRange(new string[] { "Mon", "Tue", "Wed", "Thu", "Fri" });
            data.Series.Add(new ChartSeries("Debug", 12, 18, 9, 22, 15));
            data.Series.Add(new ChartSeries("Release", 3, 4, 2, 6, 9));
            Dialog d = new Dialog("Chart", 0, 0);
            d.Center(68, 20, app);
            d.Add(new ChartView(2, 2, 62, 14, data));
            Button ok = new Button(58, 17, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            app.Exec(d);
        }
    }
}
