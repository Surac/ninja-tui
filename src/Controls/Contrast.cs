// Color contrast check of a theme by the rule axe-core uses (color-contrast, WCAG 2 AA 1.4.3): the contrast ratio
// (L1 + 0.05) / (L2 + 0.05) of the relative luminances of text and background must be at least 4.5:1;
// line drawing parts like scroll bars and splitters need 3:1 (WCAG 1.4.11), disabled items and shadows are exempt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NjTui {

    /// <summary>One color pair of a theme and the ratio it needs.</summary>
    public struct ContrastItem {
        /// <summary>Name of the theme field.</summary>
        public string Name;
        /// <summary>The color attribute (foreground and background).</summary>
        public byte Attr;
        /// <summary>4.5 text, 3.0 non-text parts, 0 exempt</summary>
        public double Need;
    }

    /// <summary>Computes and checks the contrast ratios of all color pairs of a theme.</summary>
    public static class Contrast {
        /// <summary>Minimum contrast ratio for text (WCAG 2 AA).</summary>
        public const double Text = 4.5;
        /// <summary>Minimum contrast ratio for non-text parts such as frames and bars (WCAG 2.1 AA).</summary>
        public const double Graphics = 3.0;
        /// <summary>Minimum contrast ratio for large text, such as the 2 to 5 row headings (WCAG 2 AA, SC 1.4.3).</summary>
        public const double LargeText = 3.0;

        /// <summary>Relative luminance of an sRGB color (WCAG 2 definition).</summary>
        public static double Luminance(int rgb) {
            double r = Channel((rgb >> 16) & 255);
            double g = Channel((rgb >> 8) & 255);
            double b = Channel(rgb & 255);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        /// <summary>Linear value of one 8-bit sRGB channel.</summary>
        static double Channel(int v) {
            double c = v / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        /// <summary>Contrast ratio of two colors as the terminal shows them (nearest 256-color palette entries; 1 to 21).</summary>
        public static double Ratio(int a, int b) {
            double la = Luminance(Screen.Rgb256(Screen.Index256(a)));
            double lb = Luminance(Screen.Rgb256(Screen.Index256(b)));
            if (la < lb) {
                double t = la;
                la = lb;
                lb = t;
            }
            return (la + 0.05) / (lb + 0.05);
        }

        /// <summary>Ratio of the foreground and background of an attribute in a theme.</summary>
        public static double Ratio(Theme t, byte attr) {
            return Ratio(t.Rgb[attr & 15], t.Rgb[(attr >> 4) & 15]);
        }

        /// <summary>Contrast ratio of two colors as a true color terminal shows them.</summary>
        static double TrueRatio(int a, int b) {
            double la = Luminance(a);
            double lb = Luminance(b);
            return la < lb ? (lb + 0.05) / (la + 0.05) : (la + 0.05) / (lb + 0.05);
        }

        /// <summary>Background of an attribute as the terminal shows it.</summary>
        static int BgOf(Theme t, byte attr) {
            return t.Rgb[(attr >> 4) & 15];
        }

        /// <summary>
        /// Fields must stand out of their dialog: input lines, lists, buttons and the tool surfaces need a visible step
        /// (ratio at least 1.2, or a frame) against the dialog background; adds one line per weak pair, returns their count.
        /// </summary>
        public static int FieldReport(Theme t, StringBuilder sb) {
            string[] names = { "Input", "List", "Button", "Tool", "ListScroll" };
            byte[] attrs = { t.Input, t.List, t.Button, t.Tool, t.ListScroll };
            int bad = 0;
            for (int i = 0; i < names.Length; i++) {
                double r = TrueRatio(BgOf(t, attrs[i]), BgOf(t, t.Dialog));
                if (r < 1.2) {
                    sb.Append("  weak " + names[i].PadRight(12) + " background " + r.ToString("0.00", CultureInfo.InvariantCulture) + ":1 against the dialog\n");
                    bad++;
                }
            }
            return bad;
        }

        /// <summary>Adds one pair to the list.</summary>
        static void Add(List<ContrastItem> l, string name, byte attr, double need) {
            ContrastItem c = new ContrastItem();
            c.Name = name;
            c.Attr = attr;
            c.Need = need;
            l.Add(c);
        }

        /// <summary>Every color pair the UI draws with, including the syntax colors of the editor.</summary>
        public static List<ContrastItem> Items(Theme t) {
            List<ContrastItem> l = new List<ContrastItem>();
            Add(l, "Desktop", t.Desktop, t.DesktopChar == ' ' ? 0 : Graphics);
            Add(l, "Menu", t.Menu, Text);
            Add(l, "MenuHot", t.MenuHot, Text);
            Add(l, "MenuSel", t.MenuSel, Text);
            Add(l, "MenuSelHot", t.MenuSelHot, Text);
            Add(l, "MenuDisabled", t.MenuDisabled, 0);
            for (int i = 0; i < t.Series.Length; i++) {
                Add(l, "Series" + (i + 1), Color.Attr(t.Series[i], (t.Tool >> 4) & 15), Graphics);
            }
            Add(l, "EditText", t.EditText, Text);
            Add(l, "EditFrame", t.EditFrame, Text);
            Add(l, "EditFrameIdle", t.EditFrameIdle, Text);
            Add(l, "EditSel", t.EditSel, Text);
            Add(l, "EditComment (syntax)", t.EditComment, Text);
            Add(l, "EditKeyword (syntax)", t.EditKeyword, Text);
            Add(l, "EditNumber (syntax)", t.EditNumber, Text);
            Add(l, "EditString (syntax)", t.EditString, Text);
            Add(l, "EditDirective (syntax)", t.EditDirective, Text);
            Add(l, "EditRegister (syntax)", t.EditRegister, Text);
            Add(l, "EditType (semantic)", t.EditType, Text);
            Add(l, "EditFunction (semantic)", t.EditFunction, Text);
            Add(l, "EditParameter (semantic)", t.EditParameter, Text);
            Add(l, "EditProperty (semantic)", t.EditProperty, Text);
            Add(l, "EditVariable (semantic)", t.EditVariable, Text);
            Add(l, "EditBreak", t.EditBreak, Text);
            Add(l, "EditExec", t.EditExec, Text);
            Add(l, "EditError", t.EditError, Text);
            Add(l, "EditScroll", t.EditScroll, Graphics);
            Add(l, "Dialog", t.Dialog, Text);
            Add(l, "DialogFrame", t.DialogFrame, Text);
            Add(l, "DialogHot", t.DialogHot, Text);
            Add(l, "LabelFocus", t.LabelFocus, Text);
            Add(l, "Input", t.Input, Text);
            Add(l, "InputSel", t.InputSel, Text);
            Add(l, "Button", t.Button, Text);
            Add(l, "ButtonFocus", t.ButtonFocus, Text);
            Add(l, "ButtonHot", t.ButtonHot, Text);
            Add(l, "List", t.List, Text);
            Add(l, "ListSel", t.ListSel, Text);
            Add(l, "ListFocusSel", t.ListFocusSel, Text);
            Add(l, "ListIdleSel", t.ListIdleSel, Text);
            Add(l, "ListScroll", t.ListScroll, Graphics);
            Add(l, "ClusterFocus", t.ClusterFocus, Text);
            Add(l, "ClusterHot", t.ClusterHot, Text);
            Add(l, "Tool", t.Tool, Text);
            Add(l, "ToolFrame", t.ToolFrame, Text);
            Add(l, "ToolSel", t.ToolSel, Text);
            Add(l, "ToolHot", t.ToolHot, Text);
            Add(l, "HelpLink", t.HelpLink, Text);
            Add(l, "HelpLinkSel", t.HelpLinkSel, Text);
            Add(l, "HelpHeading", t.HelpHeading, Text);
            Add(l, "Heading1", t.Heading1, LargeText);
            Add(l, "Heading2", t.Heading2, LargeText);
            Add(l, "Heading3", t.Heading3, LargeText);
            Add(l, "Heading4", t.Heading4, LargeText);
            Add(l, "Heading5", t.Heading5, Text);
            Add(l, "Heading6", t.Heading6, Text);
            Add(l, "HelpCode", t.HelpCode, Text);
            Add(l, "HelpEmph", t.HelpEmph, Text);
            Add(l, "HelpQuote", t.HelpQuote, Text);
            Add(l, "HelpQuoteBar", t.HelpQuoteBar, 0);
            Add(l, "HelpNote", t.HelpNote, Text);
            Add(l, "HelpTip", t.HelpTip, Text);
            Add(l, "HelpWarning", t.HelpWarning, Text);
            Add(l, "Status", t.Status, Text);
            Add(l, "StatusHot", t.StatusHot, Text);
            Add(l, "Error", t.Error, Text);
            Add(l, "Activity", t.Activity, Text);
            Add(l, "ActivitySel", t.ActivitySel, Text);
            Add(l, "TabRow", t.TabRow, Text);
            Add(l, "Tab", t.Tab, Text);
            Add(l, "TabActive", t.TabActive, Text);
            Add(l, "TabFront", t.TabFront, Text);
            Add(l, "Splitter", t.Splitter, Graphics);
            Add(l, "RowButtons", t.RowButtons, Text);
            Add(l, "TabRowFocus", t.TabRowFocus, Graphics);
            Add(l, "Hover", t.Hover, Text);
            Add(l, "StatusBar", t.StatusBar, Text);
            Add(l, "StatusBarHot", t.StatusBarHot, Text);
            Add(l, "Empty", t.Empty, Text);
            Add(l, "AboutText", t.AboutText, Text);
            Add(l, "AboutTitle", t.AboutTitle, Text);
            Add(l, "WinBar", t.WinBar, Text);
            Add(l, "WinBarIdle", t.WinBarIdle, Text);
            Add(l, "BarButtonOn", t.BarButtonOn, Graphics);
            Add(l, "ScrollTrack", t.ScrollTrack, 0);
            Add(l, "ScrollThumb", t.ScrollThumb, Graphics);
            Add(l, "DropGuide", t.DropGuide, Text);
            return l;
        }

        /// <summary>Writes a table of all pairs and returns the number of pairs below their minimum.</summary>
        public static int Report(Theme t, StringBuilder sb) {
            List<ContrastItem> l = Items(t);
            int bad = 0;
            sb.Append("theme ").Append(t.Name).Append('\n');
            for (int i = 0; i < l.Count; i++) {
                ContrastItem c = l[i];
                double r = Ratio(t, c.Attr);
                bool ok = c.Need == 0 || r + 1e-9 >= c.Need;
                if (!ok) {
                    bad++;
                }
                sb.Append(ok ? "  ok   " : "  FAIL ");
                sb.Append(c.Name.PadRight(24));
                sb.Append(string.Format(CultureInfo.InvariantCulture, "#{0:X6} on #{1:X6}  {2,5:0.00}:1", t.Rgb[c.Attr & 15], t.Rgb[(c.Attr >> 4) & 15], r));
                sb.Append(c.Need == 0 ? "  (exempt)" : string.Format(CultureInfo.InvariantCulture, "  (needs {0:0.0})", c.Need));
                sb.Append('\n');
            }
            bad += SurfaceReport(t, l, "side bar", t.SideSurface, sb);
            bad += SurfaceReport(t, l, "panel", t.PanelSurface, sb);
            bad += SurfaceReport(t, l, "activity bar", t.ActivitySurface, sb);
            bad += SurfaceReport(t, l, "tab rows", t.TabsSurface, sb);
            return bad;
        }

        /// <summary>
        /// Checks every pair whose background is the surface's slot once more on the surface color; returns the
        /// number of pairs below their minimum.
        /// </summary>
        static int SurfaceReport(Theme t, List<ContrastItem> l, string where, Surface sf, StringBuilder sb) {
            if (sf == null) {
                return 0;
            }
            int bad = 0;
            for (int i = 0; i < l.Count; i++) {
                ContrastItem c = l[i];
                if (c.Need == 0 || ((c.Attr >> 4) & 15) != sf.Slot) {
                    continue;
                }
                int fg = t.Rgb[c.Attr & 15];
                double r = Ratio(fg, sf.Rgb);
                bool ok = r + 1e-9 >= c.Need;
                if (!ok) {
                    bad++;
                }
                sb.Append(ok ? "  ok   " : "  FAIL ");
                sb.Append((c.Name + " (" + where + ")").PadRight(24));
                sb.Append(string.Format(CultureInfo.InvariantCulture, "#{0:X6} on #{1:X6}  {2,5:0.00}:1  (needs {3:0.0})", fg, sf.Rgb, r, c.Need));
                sb.Append('\n');
            }
            return bad;
        }
    }
}
