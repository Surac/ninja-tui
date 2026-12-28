// How wide running text is set: a fixed page for rich text, a share of the window for Markdown pages and for the online
// help. One set for the whole program (UiApp.TextWidths), edited on the tabs of a settings dialog and kept
// by AppKit with the other settings.
using System;
using System.Globalization;

namespace NjTui {

    /// <summary>How wide running text is set: the page of rich text and the share of the window for Markdown and the help.</summary>
    public sealed class TextWidths {
        /// <summary>The least share of the window a page can be given.</summary>
        public const int MinPercent = 20;

        /// <summary>The width of a rich text page in columns, margins included; 0: the text follows the window.</summary>
        public int PageColumns { get; set; }
        /// <summary>The left margin of the page.</summary>
        public int PageLeft { get; set; }
        /// <summary>The right margin of the page.</summary>
        public int PageRight { get; set; }
        /// <summary>The share of the window a Markdown page takes, in percent; below 100 it stands in the middle.</summary>
        public int MarkdownPercent { get; set; } = 100;
        /// <summary>The share of the window the online help takes, in percent.</summary>
        public int HelpPercent { get; set; } = 100;

        /// <summary>The values as one setting: "columns,left,right,markdown,help".</summary>
        public override string ToString() {
            return string.Join(",", new string[] { Str(PageColumns), Str(PageLeft), Str(PageRight), Str(MarkdownPercent), Str(HelpPercent) });
        }

        /// <summary>A number as a setting writes it.</summary>
        static string Str(int n) {
            return n.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Takes the values from a setting as ToString writes it; what is missing or wrong keeps its value.</summary>
        public void Read(string text) {
            string[] parts = (text ?? "").Split(',');
            PageColumns = Number(parts, 0, PageColumns, 0, 999);
            PageLeft = Number(parts, 1, PageLeft, 0, 200);
            PageRight = Number(parts, 2, PageRight, 0, 200);
            MarkdownPercent = Number(parts, 3, MarkdownPercent, MinPercent, 100);
            HelpPercent = Number(parts, 4, HelpPercent, MinPercent, 100);
        }

        /// <summary>Entry i of parts as a number between low and high, else def.</summary>
        static int Number(string[] parts, int i, int def, int low, int high) {
            int n;
            if (i >= parts.Length || !int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                return def;
            }
            return Math.Max(low, Math.Min(high, n));
        }

        /// <summary>The pages "Rich Text", "Markdown" and "Help" of a settings dialog with a tab control at (1, 1); the
        /// returned action takes the fields into these values.</summary>
        public Action AddPages(TabControl tabs) {
            InputLine columns = new InputLine(34, 4, 6, Str(PageColumns));
            InputLine left = new InputLine(34, 6, 6, Str(PageLeft));
            InputLine right = new InputLine(34, 8, 6, Str(PageRight));
            Label leftName = new Label(3, 6, "~L~eft Margin", left), rightName = new Label(3, 8, "Ri~g~ht Margin", right);
            // margins are those of a page: a text that follows the window has none
            Action margins = delegate() {
                int width;
                bool page = int.TryParse(columns.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out width) && width > 0;
                left.Enabled = page;
                right.Enabled = page;
                leftName.Enabled = page;
                rightName.Enabled = page;
            };
            margins();
            columns.TextChanged += delegate(object sender, System.EventArgs args) { margins(); };
            tabs.AddPage("~R~ich Text", new Label(3, 4, "Page ~W~idth in Columns", columns), columns,
                leftName, left, rightName, right,
                new Label(3, 10, "Width 0: the text follows the window.", null));
            InputLine markdown = new InputLine(34, 4, 6, Str(MarkdownPercent));
            tabs.AddPage("~M~arkdown", new Label(3, 4, "Share of the Window in %", markdown), markdown);
            InputLine help = new InputLine(34, 4, 6, Str(HelpPercent));
            tabs.AddPage("~H~elp", new Label(3, 4, "Share of the Window in %", help), help);
            return delegate() {
                Read(string.Join(",", new string[] { columns.Text, left.Text, right.Text, markdown.Text, help.Text }));
            };
        }
    }
}
