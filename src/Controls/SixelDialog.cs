// The dialog for the Sixel switches: one check box per kind of use, and Auto detect, which measures the terminal and
// proposes what a time budget for a full redraw allows.
using System;

namespace NjTui {

    /// <summary>Lets the user choose what is drawn with Sixel (UiApp.SixelUses), by hand or from a measurement.</summary>
    public static class SixelDialog {
        /// <summary>Shows the dialog; true when the user accepted (UiApp.SixelUses and SixelBudgetMs are set then).</summary>
        public static bool Show(UiApp app) {
            int w = 58, h = 18;
            Dialog d = new Dialog("Sixel Pictures", w, h);
            d.Center(w, h, app);
            d.HelpContext = "menu:Sixel";
            SixelUse[] order = SixelProbe.Order;
            CheckGroup on = new CheckGroup(3, 2, 34, new string[] { "Small S~y~mbols", "~S~eals", "~T~ab Edges", "~B~ig Text", "~P~ictures", "Cells of ~M~any Colors" }, false);
            Label[] cost = new Label[order.Length];
            for (int i = 0; i < order.Length; i++) {
                on.Checked[i] = (app.SixelUses & order[i]) != 0;
                cost[i] = new Label(39, 2 + i, "", null);
                cost[i].Width = 14;
            }
            InputLine budget = new InputLine(20, 9, 6, app.SixelBudgetMs.ToString());
            CheckGroup auto = new CheckGroup(3, 10, 50, new string[] { "Swit~c~h Kinds Off and On to Keep the Budget" }, false);
            auto.Checked[0] = app.SixelAutomatic;
            double measured = app.SixelMsPerKB;
            string start = !app.HasSixel ? "This terminal shows no Sixel pictures." : !app.CanShowIcons ? "No cell size: no small pictures here." : "Auto detect measures this terminal.";
            Label note = new Label(3, 12, start, null);
            note.Width = w - 6;
            string off = app.SixelAutomatic && app.SixelDropped != SixelUse.None ? "Off now for the budget: " + app.SixelDropped : "";
            Label now = new Label(3, 13, off, null);
            now.Width = w - 6;
            Button detect = new Button(3, h - 3, "~A~uto Detect", DialogResult.Cancelled);
            detect.Enabled = app.HasSixel;
            detect.Click += delegate(object sender, EventArgs args) {
                double cost1k;
                int[] ms = SixelProbe.Measure(app.Term, app.CellPixelW, app.CellPixelH, out cost1k);
                app.Screen.Invalidate();
                if (ms == null) {
                    note.Text = "The terminal does not answer: choose by hand.";
                    return;
                }
                int limit;
                if (!int.TryParse(budget.Text, out limit) || limit < 0) {
                    limit = app.SixelBudgetMs;
                }
                measured = cost1k;
                SixelUse proposed = SixelProbe.Propose(ms, limit);
                for (int i = 0; i < order.Length; i++) {
                    if (order[i] != SixelUse.MixedCells) {      // more than the chosen raster: the user's own choice
                        on.Checked[i] = (proposed & order[i]) != 0;
                    }
                    cost[i].Text = ms[i] + " ms";
                }
                note.Text = "Proposal for " + limit + " ms; change it as you like.";
            };
            d.Add(on);
            for (int i = 0; i < order.Length; i++) {
                d.Add(cost[i]);
            }
            d.Add(new Label(3, 9, "~R~edraw Budget", budget));
            d.Add(budget);
            d.Add(new Label(27, 9, "ms", null));
            d.Add(auto);
            d.Add(note);
            d.Add(now);
            d.Add(detect);
            Button ok = new Button(w - 23, h - 3, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w - 13, h - 3, "Cancel", 0));
            d.FocusOn(on);
            app.Exec(d);
            if (d.Result != DialogResult.Ok) {
                return false;
            }
            SixelUse uses = SixelUse.None;
            for (int i = 0; i < order.Length; i++) {
                if (on.Checked[i]) {
                    uses |= order[i];
                }
            }
            app.SixelUses = uses;
            app.SixelAutomatic = auto.Checked[0];
            app.SixelMsPerKB = measured;
            int set;
            if (int.TryParse(budget.Text, out set) && set >= 0) {
                app.SixelBudgetMs = set;
            }
            return true;
        }
    }
}
