// The demo's Dialogs menu (every ready dialog of the library, its answer on the status line) and the page of gestures.
using System;
using System.Collections.Generic;
using System.Threading;
using NjTui;

namespace TuiDemo {

    // The ready dialogs and the gesture page.
    public static class Dialogs {
        const string Gestures = "# Gestures\n\n"
            + "| Gesture | Effect |\n|---|---|\n"
            + "| F10, Alt+letter | menu bar |\n"
            + "| Right click | menu of what is under the pointer |\n"
            + "| Double click | open or edit |\n"
            + "| Ctrl+F, F3, Shift+F3 | find, next, previous |\n"
            + "| Ctrl+C, X, V, A | copy, cut, paste, select all |\n"
            + "| Esc | close a menu or dialog, change nothing |\n"
            + "| Enter | default button |\n"
            + "| Wheel | scroll, the cursor stays |\n"
            + "| Ctrl+Q | leave |\n";

        // The menu with one entry per dialog.
        public static Menu DialogMenu(WorkbenchApp app) {
            Menu menu = new Menu("~D~ialogs");
            Add(menu, "~M~essage Box", delegate() {
                int i = app.MessageBox("Message", "Which way?", "~L~eft", "~R~ight", "Cancel");
                app.Message = i == 0 ? "Left" : i == 1 ? "Right" : "Nothing chosen";
            });
            Add(menu, "~C~onfirm", delegate() {
                app.Message = app.Confirm("Delete", "Delete the draft?", "~D~elete") ? "Deleted" : "Kept";
            });
            Add(menu, "~I~nput", delegate() {
                string name = app.InputBox("Rename", "~N~ew Name", "draft");
                app.Message = name == null ? "Cancelled" : "Name: " + name;
            });
            Add(menu, "~O~pen File...", delegate() {
                FileDialogOptions o = new FileDialogOptions();
                o.Mask = "*.md";
                string path = FileDialog.Ask(app, "Open", o);
                app.Message = path == null ? "Cancelled" : "Open " + path;
            });
            Add(menu, "~S~ave File As...", delegate() {
                string path = FileDialog.Ask(app, "Save As", "*.md", true);
                app.Message = path == null ? "Cancelled" : "Save to " + path;
            });
            Add(menu, "~F~orm", delegate() {
                List<FormField> fields = new List<FormField>();
                fields.Add(FormField.TextLine("title", "~T~itle", "Draft"));
                fields.Add(FormField.Number("copies", "Co~p~ies", 1, 1, 99, 1));
                fields.Add(FormField.ColorIndex("color", "Co~l~our", 4));
                app.Message = FormDialog.Ask(app, "Print", fields, null) ? "Copies: " + fields[1].Value : "Cancelled";
            });
            Add(menu, "Co~u~lour", delegate() {
                int rgb = ColorDialog.Ask(app, "Colour", 0x3060c0);
                app.Message = rgb < 0 ? "Cancelled" : "Colour #" + rgb.ToString("x6");
            });
            Add(menu, "C~h~aracter Map", delegate() {
                string ch = CharMapDialog.Ask(app);
                app.Message = ch == null ? "Cancelled" : "Character " + ch;
            });
            Add(menu, "Insert Clipar~t~...", delegate() {
                string clip = ClipartDialog.Ask(app);
                app.Message = clip == null ? "Cancelled" : "Clipart of " + clip.Split('\n').Length + " lines";
            });
            Add(menu, "~W~ork with Progress", delegate() {
                bool done = BusyDialog.Run(app, "Counting", delegate(BusyDialog job) {
                    for (int i = 0; i <= 50 && !job.CancelRequested; i++) {
                        job.Report("counting", i, 50);
                        Thread.Sleep(10);
                    }
                });
                app.Message = done ? "Counted" : "Stopped";
            });
            return menu;
        }

        // The menu with the page of gestures.
        public static Menu HelpMenu(WorkbenchApp app) {
            Menu menu = new Menu("~H~elp");
            Add(menu, "~G~estures", delegate() {
                MarkdownWindow page = new MarkdownWindow(app);
                page.Current.ShowLive(new HelpSystem().AddText("gestures", "Gestures", ""), delegate() { return Gestures; });
                app.AddWindow(page);
                app.DockWindow(page, DockSite.Editor, 0);
            });
            AppKit kit = new AppKit(app);
            Add(menu, "~K~eyboard Shortcuts...", kit.ShowKeys);
            return menu;
        }

        // Adds an entry that runs an action.
        static void Add(Menu menu, string text, Action run) {
            MenuItem item = new MenuItem(text, "", null, "");
            item.Run = run;
            menu.Add(item);
        }
    }
}
