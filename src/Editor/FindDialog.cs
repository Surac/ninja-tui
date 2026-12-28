// The Find and Replace dialogs of the library (Windows' common Find/Replace dialogs): text to find, new text,
// options (case, whole words, regular expression, prompt on replace), direction and origin in group boxes. Any
// window that searches uses it (the editor, the hex view, the help); the window does the search itself with the
// SearchOptions the dialog filled.
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The Find and Replace dialogs; the window that searches does the search itself with the SearchOptions they fill.</summary>
    public static class FindDialog {

        /// <summary>
        /// Asks for a search; fills o and returns Ok (Find / Replace), Extra (Replace all) or Cancelled. word is the
        /// proposed text (empty: the last one), history the earlier texts (Up/Down in the line; the new text is
        /// added), words false hides Whole words and Regular expression (byte searches).
        /// </summary>
        public static DialogResult Ask(UiApp app, SearchOptions o, bool replace, string word, List<string> history, bool words, string label) {
            Dialog d = new Dialog(replace ? "Replace" : "Find", 0, 0);
            int h = replace ? 21 : 18;           // the group boxes keep a blank column and row between them
            d.Center(60, h, app);
            d.HelpContext = replace ? "menu:Replace" : "menu:Find";
            InputLine find = new InputLine(3, 3, 54, word != null && word.Length > 0 ? word : o.Find);
            find.History = history;
            d.Add(new Label(2, 2, label ?? "~T~ext to Find", find));
            d.Add(find);
            InputLine rep = null;
            int y = 5;
            if (replace) {
                rep = new InputLine(3, 6, 54, o.Replace);
                d.Add(new Label(2, 5, "~N~ew Text", rep));
                d.Add(rep);
                y = 8;
            }
            List<string> names = new List<string>();
            names.Add("~C~ase Sensitive");
            if (words) {
                names.Add("~W~hole Words Only");
                names.Add("Regular E~x~pression");
                names.Add("Backsla~s~h Codes");
                names.Add("Wrap Aro~u~nd");
                if (replace) {
                    names.Add("~I~n Selection");
                }
            }
            if (replace) {
                names.Add("~P~rompt on Replace");
            }
            CheckGroup opts = new CheckGroup(3, y + 1, 24, names.ToArray(), false);
            opts.Checked[0] = o.CaseSensitive;
            if (words) {
                opts.Checked[1] = o.WholeWords;
                opts.Checked[2] = o.Regex;
                opts.Checked[3] = o.Extended;
                opts.Checked[4] = o.Wrap;
                if (replace) {
                    opts.Checked[5] = o.InSelection;
                }
            }
            if (replace) {
                opts.Checked[names.Count - 1] = o.PromptOnReplace;
            }
            if (words) {
                // a regular expression reads its own backslashes: Backslash Codes then has no say
                opts.Unavailable = new bool[names.Count];
                opts.Unavailable[3] = opts.Checked[2];
                opts.CheckedChanged += delegate(object sender, System.EventArgs args) { opts.Unavailable[3] = opts.Checked[2]; };
            }
            d.Add(new GroupBox("Options", opts));
            d.Add(opts);
            CheckGroup dir = new CheckGroup(33, y + 1, 22, new string[] { "Forwar~d~", "~B~ackward" }, true);
            dir.Value = o.Backward ? 1 : 0;
            d.Add(new GroupBox("Direction", dir));
            d.Add(dir);
            CheckGroup origin = new CheckGroup(33, y + 6, 22, new string[] { "~F~rom Cursor", "~E~ntire Scope" }, true);
            origin.Value = o.FromCursor ? 0 : 1;
            d.Add(new GroupBox("Origin", origin));
            d.Add(origin);
            Button ok = new Button(replace ? 4 : 14, h - 3, replace ? "Replace" : "Find", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            if (replace) {
                d.Add(new Button(18, h - 3, "Replace ~A~ll", DialogResult.Extra));
            }
            d.Add(new Button(replace ? 38 : 32, h - 3, "Cancel", 0));
            d.FocusOn(find);
            app.Exec(d);
            if (d.Result == DialogResult.Cancelled) {
                return DialogResult.Cancelled;
            }
            o.Find = find.Text;
            if (history != null && o.Find.Length > 0) {
                history.Remove(o.Find);
                history.Insert(0, o.Find);
            }
            o.Replace = rep != null ? rep.Text : o.Replace;
            o.CaseSensitive = opts.Checked[0];
            o.WholeWords = words && opts.Checked[1];
            o.Regex = words && opts.Checked[2];
            o.Extended = words && opts.Checked[3];
            o.Wrap = words && opts.Checked[4];
            o.InSelection = words && replace && opts.Checked[5];
            o.PromptOnReplace = replace && opts.Checked[names.Count - 1];
            o.Backward = dir.Value == 1;
            o.FromCursor = origin.Value == 0;
            o.IsReplace = replace;
            o.ReplaceAll = d.Result == DialogResult.Extra;
            return d.Result;
        }
    }
}
