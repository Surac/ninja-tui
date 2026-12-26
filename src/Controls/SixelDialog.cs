// The dialog for the Sixel switches: one check box per kind of use, and Auto detect, which measures the terminal and
// proposes what a time budget for a full redraw allows.
using System;

namespace NjTui {

    /// <summary>Lets the user choose what is drawn with Sixel (UiApp.SixelUses), by hand or from a measurement.</summary>
    public static class SixelDialog {
        /// <summary>Shows the dialog; true when the user accepted (UiApp.SixelUses and SixelBudgetMs are set then).</summary>
        public static bool Show(UiApp app) {
            int w = 58, h = 15;
            Dialog d = new Dialog("Sixel pictures", w, h);
            d.Center(w, h, app);
            d.HelpContext = "menu:Sixel";
            SixelUse[] order = SixelProbe.Order;
            CheckGroup on = new CheckGroup(3, 2, 34, new string[] { "Small s~y~mbols", "~S~eals", "~T~ab edges", "~B~ig text", "~P~ictures" }, false);
            Label[] cost = new Label[order.Length];
            for (int i = 0; i < order.Length; i++) {
                on.Checked[i] = (app.SixelUses & order[i]) != 0;
                cost[i] = new Label(39, 2 + i, "", null);
                cost[i].Width = 14;
            }
            InputLine budget = new InputLine(20, 8, 6, app.SixelBudgetMs.ToString());
            string start = !app.HasSixel ? "This terminal shows no Sixel pictures." : !app.CanShowIcons ? "No cell size: no small pictures here." : "Auto detect measures this terminal.";
            Label note = new Label(3, 10, start, null);
            note.Width = w - 6;
            Button detect = new Button(3, h - 3, "~A~uto detect", 0);
            detect.Enabled = app.HasSixel;
            detect.Click += delegate(object sender, EventArgs args) {
                int[] ms = SixelProbe.Measure(app.Term, app.CellPixelW, app.CellPixelH);
                app.Screen.Invalidate();
                if (ms == null) {
                    note.Text = "The terminal does not answer: choose by hand.";
                    return;
                }
                int limit;
                if (!int.TryParse(budget.Text, out limit) || limit < 0) {
                    limit = app.SixelBudgetMs;
                }
                SixelUse proposed = SixelProbe.Propose(ms, limit);
                for (int i = 0; i < order.Length; i++) {
                    on.Checked[i] = (proposed & order[i]) != 0;
                    cost[i].Text = ms[i] + " ms";
                }
                note.Text = "Proposal for " + limit + " ms; change it as you like.";
            };
            d.Add(on);
            for (int i = 0; i < order.Length; i++) {
                d.Add(cost[i]);
            }
            d.Add(new Label(3, 8, "~R~edraw budget", budget));
            d.Add(budget);
            d.Add(new Label(27, 8, "ms", null));
            d.Add(note);
            d.Add(detect);
            Button ok = new Button(w - 23, h - 3, "O~K~", 1);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w - 13, h - 3, "Cancel", 0));
            d.FocusOn(on);
            app.Exec(d);
            if (d.Result != 1) {
                return false;
            }
            SixelUse uses = SixelUse.None;
            for (int i = 0; i < order.Length; i++) {
                if (on.Checked[i]) {
                    uses |= order[i];
                }
            }
            app.SixelUses = uses;
            int set;
            if (int.TryParse(budget.Text, out set) && set >= 0) {
                app.SixelBudgetMs = set;
            }
            return true;
        }
    }
}
