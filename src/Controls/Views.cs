// Views of the text UI: themes, windows (docked in the workbench or floating with a title bar), menu bar, status line.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>
    /// A surface color: cells whose background is a palette slot get another RGB background in one part of the
    /// screen (side bars, panel, tab rows), so the parts stand apart like in Visual Studio Code.
    /// </summary>
    public sealed class Surface {
        /// <summary>The palette slot whose background is replaced.</summary>
        public int Slot { get; set; }
        /// <summary>The RGB background used instead (0xRRGGBB).</summary>
        public int Rgb { get; set; }

        /// <summary>Surface that replaces the background slot by an RGB color.</summary>
        public Surface(int slot, int rgb) {
            Slot = slot;
            Rgb = rgb;
        }
    }

    /// <summary>
    /// Colors of the UI parts: attributes in the 16 color slots plus the RGB value of every slot
    /// (sent as the nearest of 256 colors when the terminal supports them); the default is the blue Turbo Pascal scheme.
    /// </summary>
    public sealed class Theme {
        /// <summary>The theme's name (Theme.ByName).</summary>
        public string Name { get; set; } = "dark";
        /// <summary>RGB of the 16 slots in CGA order, each an entry of the 256-color palette; the classic scheme is close to the VGA palette</summary>
        public int[] Rgb { get; set; } = {
            0x000000, 0x0000AF, 0x005F00, 0x00875F, 0x870000, 0xAF00AF, 0xAF5F00, 0xAFAFAF,
            0x585858, 0x5F5FFF, 0x5FFF5F, 0x5FFFFF, 0xFF8787, 0xFF5FFF, 0xFFFF5F, 0xFFFFFF
        };
        /// <summary>Desktop background behind the windows.</summary>
        public byte Desktop { get; set; } = Color.Attr(Color.Blue, Color.LightGray);
        /// <summary>Character that fills the desktop.</summary>
        public char DesktopChar { get; set; } = '░';
        /// <summary>Menu bar and pull-down menus.</summary>
        public byte Menu { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>Hot letter in a menu.</summary>
        public byte MenuHot { get; set; } = Color.Attr(Color.Red, Color.LightGray);
        /// <summary>Selected menu entry.</summary>
        public byte MenuSel { get; set; } = Color.Attr(Color.White, Color.Green);
        /// <summary>Hot letter of the selected menu entry.</summary>
        public byte MenuSelHot { get; set; } = Color.Attr(Color.Yellow, Color.Green);
        /// <summary>Grayed menu entry.</summary>
        public byte MenuDisabled { get; set; } = Color.Attr(Color.DarkGray, Color.LightGray);
        /// <summary>Editor text.</summary>
        public byte EditText { get; set; } = Color.Attr(Color.Yellow, Color.Blue);
        /// <summary>Frame of the active editor window.</summary>
        public byte EditFrame { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Frame of an inactive editor window.</summary>
        public byte EditFrameIdle { get; set; } = Color.Attr(Color.LightGray, Color.Blue);
        /// <summary>Selected text in the editor.</summary>
        public byte EditSel { get; set; } = Color.Attr(Color.Blue, Color.LightGray);
        /// <summary>Comments in the editor.</summary>
        public byte EditComment { get; set; } = Color.Attr(Color.LightGray, Color.Blue);
        /// <summary>Keywords in the editor.</summary>
        public byte EditKeyword { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Numbers in the editor.</summary>
        public byte EditNumber { get; set; } = Color.Attr(Color.LightCyan, Color.Blue);
        /// <summary>Strings in the editor.</summary>
        public byte EditString { get; set; } = Color.Attr(Color.LightGreen, Color.Blue);
        /// <summary>Directives in the editor.</summary>
        public byte EditDirective { get; set; } = Color.Attr(Color.LightMagenta, Color.Blue);
        /// <summary>Registers in the editor.</summary>
        public byte EditRegister { get; set; } = Color.Attr(Color.LightCyan, Color.Blue);
        /// <summary>Type names in the editor (semantic colours).</summary>
        public byte EditType { get; set; } = Color.Attr(Color.LightGreen, Color.Blue);
        /// <summary>Function names in the editor (semantic colours).</summary>
        public byte EditFunction { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Parameters in the editor (semantic colours).</summary>
        public byte EditParameter { get; set; } = Color.Attr(Color.LightGray, Color.Blue);
        /// <summary>Fields and properties in the editor (semantic colours).</summary>
        public byte EditProperty { get; set; } = Color.Attr(Color.LightCyan, Color.Blue);
        /// <summary>A variable that can change (semantic highlighting).</summary>
        public byte EditVariable { get; set; } = Color.Attr(Color.LightRed, Color.Blue);
        /// <summary>Line with a breakpoint.</summary>
        public byte EditBreak { get; set; } = Color.Attr(Color.White, Color.Red);
        /// <summary>Line where execution stands.</summary>
        public byte EditExec { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Line with an error.</summary>
        public byte EditError { get; set; } = Color.Attr(Color.White, Color.Red);
        /// <summary>The colors of the series of a chart and of the slices of a pie, as slots: in every scheme the same
        /// order of hues (cyan, green, yellow, magenta, red, blue, text, brown).</summary>
        public byte[] Series { get; set; } = { Color.LightCyan, Color.LightGreen, Color.Yellow, Color.LightMagenta, Color.LightRed, Color.LightBlue, Color.White, Color.Brown };
        /// <summary>Dialog body and text.</summary>
        public byte Dialog { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>Dialog frame.</summary>
        public byte DialogFrame { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>Hot letter in a dialog.</summary>
        public byte DialogHot { get; set; } = Color.Attr(Color.Red, Color.LightGray);
        /// <summary>Input line.</summary>
        public byte Input { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Selected text in an input line.</summary>
        public byte InputSel { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Button.</summary>
        public byte Button { get; set; } = Color.Attr(Color.White, Color.Green);
        /// <summary>Button with the focus.</summary>
        public byte ButtonFocus { get; set; } = Color.Attr(Color.LightCyan, Color.Green);
        /// <summary>Hot letter of a button.</summary>
        public byte ButtonHot { get; set; } = Color.Attr(Color.Yellow, Color.Green);
        /// <summary>List body.</summary>
        public byte List { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Selected list row.</summary>
        public byte ListSel { get; set; } = Color.Attr(Color.White, Color.Green);
        /// <summary>Selected list row while the list has the focus.</summary>
        public byte ListFocusSel { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Tool window body.</summary>
        public byte Tool { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Tool window frame.</summary>
        public byte ToolFrame { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Selected row in a tool window.</summary>
        public byte ToolSel { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Hot letter in a tool window.</summary>
        public byte ToolHot { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Link in the help.</summary>
        public byte HelpLink { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Selected link in the help.</summary>
        public byte HelpLinkSel { get; set; } = Color.Attr(Color.Yellow, Color.Blue);
        /// <summary>Heading in the help.</summary>
        public byte HelpHeading { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>The text color of the headings "#" to "######" of rendered pages and rich text, 0xRRGGBB; where the
        /// terminal shows 16 colors, Heading1 to Heading6 count.</summary>
        public int[] HeadingRgb { get; set; } = { 0xFFD75F, 0xFFAF5F, 0xFF8787, 0xD787D7, 0x87AFFF, 0x5FD7D7 };
        /// <summary>Big Markdown heading "#" (4 rows).</summary>
        public byte Heading1 { get; set; } = Color.Attr(Color.Yellow, Color.Cyan);
        /// <summary>Big Markdown heading "##" (4 rows).</summary>
        public byte Heading2 { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Big Markdown heading "###" (3 rows).</summary>
        public byte Heading3 { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Big Markdown heading "####" (3 rows).</summary>
        public byte Heading4 { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Markdown heading "#####" (bold).</summary>
        public byte Heading5 { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Markdown heading "######" (bold).</summary>
        public byte Heading6 { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Code in the help.</summary>
        public byte HelpCode { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>Emphasized text in the help.</summary>
        public byte HelpEmph { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Quote in the help.</summary>
        public byte HelpQuote { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Bar left of a quote in the help.</summary>
        public byte HelpQuoteBar { get; set; } = Color.Attr(Color.Blue, Color.Blue);
        /// <summary>Note box in the help.</summary>
        public byte HelpNote { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Tip box in the help.</summary>
        public byte HelpTip { get; set; } = Color.Attr(Color.White, Color.Green);
        /// <summary>Warning box in the help.</summary>
        public byte HelpWarning { get; set; } = Color.Attr(Color.White, Color.Red);
        /// <summary>Status line.</summary>
        public byte Status { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>Key text in the status line.</summary>
        public byte StatusHot { get; set; } = Color.Attr(Color.Red, Color.LightGray);
        /// <summary>Error message.</summary>
        public byte Error { get; set; } = Color.Attr(Color.White, Color.Red);
        /// <summary>A misspelled word: its background, the text keeps its own colour; where the terminal shows 16 colors
        /// (else SpellingRgb).</summary>
        public byte Spelling { get; set; } = Color.Attr(Color.White, Color.Red);
        /// <summary>The background of a misspelled word, 0xRRGGBB.</summary>
        public int SpellingRgb { get; set; } = 0x870000;
        // workbench (docked layout)
        /// <summary>Activity bar of the workbench.</summary>
        public byte Activity { get; set; } = Color.Attr(Color.White, Color.DarkGray);
        /// <summary>Selected button of the activity bar.</summary>
        public byte ActivitySel { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Tab row of a dock area.</summary>
        public byte TabRow { get; set; } = Color.Attr(Color.White, Color.DarkGray);
        /// <summary>The block of buttons at the end of a tab row</summary>
        public byte RowButtons { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>The top edge of the area with the active window</summary>
        public byte TabRowFocus { get; set; } = Color.Attr(Color.Yellow, Color.DarkGray);
        /// <summary>A button or tab under the pointer</summary>
        public byte Hover { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Tab of a docked window.</summary>
        public byte Tab { get; set; } = Color.Attr(Color.White, Color.DarkGray);
        /// <summary>Tab of the active window.</summary>
        public byte TabActive { get; set; } = Color.Attr(Color.White, Color.Black);
        /// <summary>Front tab of an area.</summary>
        public byte TabFront { get; set; } = Color.Attr(Color.Yellow, Color.Black);
        /// <summary>Thin frame of an area without the focus</summary>
        public byte Frame { get; set; } = Color.Attr(Color.LightGray, Color.Black);
        /// <summary>Inside an area's frame</summary>
        public byte AreaBody { get; set; } = Color.Attr(Color.LightGray, Color.Black);
        /// <summary>Splitters between the areas.</summary>
        public byte Splitter { get; set; } = Color.Attr(Color.LightGray, Color.Black);
        /// <summary>Status bar of the workbench.</summary>
        public byte StatusBar { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Key text in the status bar of the workbench.</summary>
        public byte StatusBarHot { get; set; } = Color.Attr(Color.Yellow, Color.Blue);
        /// <summary>Empty area (no window docked).</summary>
        public byte Empty { get; set; } = Color.Attr(Color.LightGray, Color.Black);
        // smaller parts
        /// <summary>Label whose linked control has the focus.</summary>
        public byte LabelFocus { get; set; } = Color.Attr(Color.Blue, Color.LightGray);
        /// <summary>Check box or radio button with the focus.</summary>
        public byte ClusterFocus { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Hot letter of a check box or radio button.</summary>
        public byte ClusterHot { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Scroll bar of a list.</summary>
        public byte ListScroll { get; set; } = Color.Attr(Color.Black, Color.Cyan);
        /// <summary>Marked list row that is not selected.</summary>
        public byte ListIdleSel { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>Scroll bar of an editor window.</summary>
        public byte EditScroll { get; set; } = Color.Attr(Color.LightGray, Color.Blue);
        /// <summary>Text of the About box.</summary>
        public byte AboutText { get; set; } = Color.Attr(Color.White, Color.Black);
        /// <summary>Title of the About box.</summary>
        public byte AboutTitle { get; set; } = Color.Attr(Color.Yellow, Color.Black);
        // window elements of the workbench
        /// <summary>Top bar of the active docked window</summary>
        public byte WinBar { get; set; } = Color.Attr(Color.White, Color.Cyan);
        /// <summary>Top bar of an inactive docked window.</summary>
        public byte WinBarIdle { get; set; } = Color.Attr(Color.Black, Color.LightGray);
        /// <summary>A switch that is on (bars, tab rows, frames)</summary>
        public byte BarButtonOn { get; set; } = Color.Attr(Color.White, Color.Black);
        /// <summary>The foreground counts; the window's background shows</summary>
        public byte ScrollTrack { get; set; } = Color.Attr(Color.Cyan, Color.Blue);
        /// <summary>Scroll bar thumb.</summary>
        public byte ScrollThumb { get; set; } = Color.Attr(Color.White, Color.Blue);
        /// <summary>Where a dragged window will dock</summary>
        public byte DropGuide { get; set; } = Color.Attr(Color.Yellow, Color.Black);
        // surfaces (256-color terminals only; null: the palette color stays)
        /// <summary>Surface of the side bars.</summary>
        public Surface SideSurface { get; set; }
        /// <summary>Surface of the bottom panel.</summary>
        public Surface PanelSurface { get; set; }
        /// <summary>Surface of the activity bar and the page around the editor area.</summary>
        public Surface ActivitySurface { get; set; }
        /// <summary>Surface of the tab rows.</summary>
        public Surface TabsSurface { get; set; }
        /// <summary>The editor area (the page around it is ActivitySurface)</summary>
        public Surface EditorSurface { get; set; }
        /// <summary>RGB color of disabled menu entries (-1: the slot of MenuDisabled)</summary>
        public int DisabledRgb { get; set; } = -1;
        /// <summary>RGB color of thin frame lines (-1: the slot of Frame)</summary>
        public int FrameRgb { get; set; } = -1;
        /// <summary>RGB background of input fields on the page and in panes (-1: the Input attribute)</summary>
        public int FieldRgb { get; set; } = -1;
        /// <summary>RGB background of input fields in dialogs (-1: the Input attribute)</summary>
        public int DialogFieldRgb { get; set; } = -1;
        /// <summary>RGB background of read-only fields (-1: the List attribute)</summary>
        public int LockedFieldRgb { get; set; } = -1;
        /// <summary>RGB color of the two edges of the focused field (-1: the White slot)</summary>
        public int FieldEdgeRgb { get; set; } = -1;
        /// <summary>RGB background of the scroll bar lane (-1: the body color)</summary>
        public int ScrollLaneRgb { get; set; } = -1;
        /// <summary>RGB color of the thumb as a solid block in the lane (-1: a glyph)</summary>
        public int ScrollThumbRgb { get; set; } = -1;
        /// <summary>RGB color of the gaps that are drag edges (-1: the DarkGray slot)</summary>
        public int SplitterRgb { get; set; } = -1;

        /// <summary>A new theme is the dark scheme.</summary>
        public Theme() {
            ApplyDark();
        }

        /// <summary>The bare property defaults, for a scheme that sets its own colors over them.</summary>
        Theme(bool bare) {
        }

        /// <summary>The dark scheme of the workbench, in the style of Visual Studio Code.</summary>
        public static Theme Dark() {
            return new Theme();
        }

        /// <summary>Sets the colors of the dark scheme.</summary>
        void ApplyDark() {
            Theme t = this;
            t.Name = "dark";
            t.Rgb = new int[] {
                0x1C1C1C, 0x005FAF, 0x87AF5F, 0x005F87, 0xAF0000, 0x5F0087, 0xD78787, 0xD0D0D0,
                0x303030, 0x5FAFD7, 0xAFD7AF, 0xAFD7FF, 0xFF875F, 0xD787AF, 0xFFFFAF, 0xFFFFFF
            };
            int bg = Color.Black;
            int bar = Color.DarkGray;
            t.Desktop = Color.Attr(Color.LightGray, bg);
            t.DesktopChar = ' ';
            t.Menu = Color.Attr(Color.LightGray, bar);
            t.MenuHot = Color.Attr(Color.Yellow, bar);
            t.MenuSel = Color.Attr(Color.White, Color.Blue);
            t.MenuSelHot = Color.Attr(Color.Yellow, Color.Blue);
            t.MenuDisabled = Color.Attr(Color.Black, bar);
            t.DisabledRgb = 0x7A7A7A;          // gray on 256-color terminals (16 colors: dim black)
            t.EditText = Color.Attr(Color.LightGray, bg);
            t.EditFrame = Color.Attr(Color.White, bg);
            t.EditFrameIdle = Color.Attr(Color.LightGray, bg);
            t.EditSel = Color.Attr(Color.White, Color.Cyan);
            t.EditComment = Color.Attr(Color.Green, bg);
            t.EditKeyword = Color.Attr(Color.LightBlue, bg);
            t.EditNumber = Color.Attr(Color.LightGreen, bg);
            t.EditString = Color.Attr(Color.Brown, bg);
            t.EditDirective = Color.Attr(Color.LightMagenta, bg);
            t.EditRegister = Color.Attr(Color.LightCyan, bg);
            t.EditType = Color.Attr(Color.LightCyan, bg);
            t.EditFunction = Color.Attr(Color.Yellow, bg);
            t.EditParameter = Color.Attr(Color.White, bg);
            t.EditProperty = Color.Attr(Color.White, bg);
            t.EditVariable = Color.Attr(Color.LightRed, bg);
            t.EditBreak = Color.Attr(Color.White, Color.Red);
            t.EditExec = Color.Attr(Color.Black, Color.Yellow);
            t.EditError = Color.Attr(Color.White, Color.Red);
            t.Spelling = Color.Attr(Color.White, Color.Red);
            t.SpellingRgb = 0x870000;
            t.EditScroll = Color.Attr(Color.LightGray, bg);
            t.Dialog = Color.Attr(Color.LightGray, bar);
            t.DialogFrame = Color.Attr(Color.White, bar);
            t.DialogHot = Color.Attr(Color.Yellow, bar);
            t.LabelFocus = Color.Attr(Color.White, bar);
            t.Input = Color.Attr(Color.White, bg);
            t.InputSel = Color.Attr(Color.White, Color.Cyan);
            t.Button = Color.Attr(Color.White, Color.Blue);
            t.ButtonFocus = Color.Attr(Color.Black, Color.LightBlue);
            t.ButtonHot = Color.Attr(Color.Yellow, Color.Blue);
            t.List = Color.Attr(Color.LightGray, bg);
            t.ListSel = Color.Attr(Color.White, bar);
            t.ListFocusSel = Color.Attr(Color.White, Color.Cyan);
            t.ListIdleSel = Color.Attr(Color.White, bar);
            t.ListScroll = Color.Attr(Color.LightGray, bg);
            t.ClusterFocus = Color.Attr(Color.White, Color.Cyan);
            t.ClusterHot = Color.Attr(Color.Yellow, bg);
            t.Tool = Color.Attr(Color.LightGray, bg);
            t.ToolFrame = Color.Attr(Color.White, bg);
            t.ToolSel = Color.Attr(Color.White, Color.Cyan);
            t.ToolHot = Color.Attr(Color.Yellow, bg);
            t.HelpLink = Color.Attr(Color.LightCyan, bg);
            t.HelpLinkSel = Color.Attr(Color.White, Color.Cyan);
            t.HelpHeading = Color.Attr(Color.White, bg);
            t.Heading1 = Color.Attr(Color.Yellow, bg);
            t.Heading2 = Color.Attr(Color.White, bg);
            t.Heading3 = Color.Attr(Color.LightCyan, bg);
            t.Heading4 = Color.Attr(Color.LightGreen, bg);
            t.Heading5 = Color.Attr(Color.Yellow, bg);
            t.Heading6 = Color.Attr(Color.LightCyan, bg);
            t.HelpCode = Color.Attr(Color.Brown, bg);
            t.HelpEmph = Color.Attr(Color.Yellow, bg);
            t.HelpQuote = Color.Attr(Color.Green, bg);
            t.HelpQuoteBar = Color.Attr(Color.Green, Color.Green);
            t.HelpNote = Color.Attr(Color.White, Color.Blue);
            t.HelpTip = Color.Attr(Color.Black, Color.Green);
            t.HelpWarning = Color.Attr(Color.White, Color.Red);
            t.Activity = Color.Attr(Color.LightGray, bar);
            t.ActivitySel = Color.Attr(Color.LightBlue, bar);
            t.Frame = Color.Attr(Color.DarkGray, bg);
            t.AreaBody = Color.Attr(Color.LightGray, bg);
            t.TabRow = Color.Attr(Color.LightGray, bar);
            t.RowButtons = Color.Attr(Color.White, bg);
            t.TabRowFocus = Color.Attr(Color.LightBlue, bg);
            t.Hover = Color.Attr(Color.White, Color.Blue);
            t.Tab = Color.Attr(Color.LightGray, bg);
            t.TabActive = Color.Attr(Color.Black, Color.LightBlue);
            t.TabFront = Color.Attr(Color.White, bg);
            t.Splitter = Color.Attr(Color.LightGray, bg);
            t.StatusBar = Color.Attr(Color.White, Color.Blue);
            t.StatusBarHot = Color.Attr(Color.Yellow, Color.Blue);
            t.Status = t.StatusBar;
            t.StatusHot = t.StatusBarHot;
            t.Error = Color.Attr(Color.White, Color.Red);
            t.Empty = Color.Attr(Color.LightGray, bg);
            t.AboutText = Color.Attr(Color.White, bg);
            t.AboutTitle = Color.Attr(Color.Yellow, bg);
            t.WinBar = Color.Attr(Color.White, Color.Cyan);
            t.WinBarIdle = Color.Attr(Color.LightGray, bar);
            t.BarButtonOn = Color.Attr(Color.Black, Color.LightBlue);
            t.ScrollTrack = Color.Attr(Color.DarkGray, bg);
            t.ScrollThumb = Color.Attr(Color.LightBlue, bg);
            t.DropGuide = Color.Attr(Color.Yellow, bg);
            t.SideSurface = new Surface(bg, 0x121212);      // side bars: a step above the page
            t.PanelSurface = new Surface(bg, 0x121212);     // panel: the same step
            t.ActivitySurface = new Surface(bar, 0x080808); // the page: activity bar, gaps between the areas
            t.TabsSurface = new Surface(bar, 0x262626);     // collapsed strips
            t.EditorSurface = new Surface(bg, 0x1C1C1C);    // editors: the lightest step
            t.FrameRgb = 0x767676;
            t.SplitterRgb = 0x303030;
            t.ScrollLaneRgb = 0x262626;
            t.FieldRgb = 0x3A3A3A;
            t.DialogFieldRgb = 0x121212;
            t.LockedFieldRgb = 0x262626;
            t.FieldEdgeRgb = 0x5FAFD7;
            t.ScrollThumbRgb = 0x585858;
        }

        /// <summary>The light scheme of the workbench, in the style of Visual Studio Code Light.</summary>
        public static Theme Light() {
            Theme t = new Theme(true);
            t.Name = "light";
            t.Series = new byte[] { Color.LightCyan, Color.LightGreen, Color.Brown, Color.LightMagenta, Color.LightRed, Color.LightBlue, Color.Black, Color.Red };
            t.Rgb = new int[] {
                0x1C1C1C, 0x005FAF, 0x005F00, 0x005F87, 0xD70000, 0xAF00AF, 0x875F00, 0xDADADA,
                0x585858, 0x0000FF, 0x005F5F, 0x005FAF, 0xAF0000, 0xAF00D7, 0xFFD787, 0xFFFFFF
            };
            int bg = Color.White;
            int bar = Color.LightGray;
            t.Desktop = Color.Attr(Color.DarkGray, bg);
            t.DesktopChar = ' ';
            t.Menu = Color.Attr(Color.Black, bar);
            t.MenuHot = Color.Attr(Color.Blue, bar);
            t.MenuSel = Color.Attr(Color.White, Color.Blue);
            t.MenuSelHot = Color.Attr(Color.White, Color.Blue);
            t.MenuDisabled = Color.Attr(Color.DarkGray, bar);
            t.EditText = Color.Attr(Color.Black, bg);
            t.EditFrame = Color.Attr(Color.Black, bg);
            t.EditFrameIdle = Color.Attr(Color.DarkGray, bg);
            t.EditSel = Color.Attr(Color.White, Color.Blue);
            t.EditComment = Color.Attr(Color.Green, bg);
            t.EditKeyword = Color.Attr(Color.LightBlue, bg);
            t.EditNumber = Color.Attr(Color.LightGreen, bg);
            t.EditString = Color.Attr(Color.LightRed, bg);
            t.EditDirective = Color.Attr(Color.LightMagenta, bg);
            t.EditRegister = Color.Attr(Color.LightCyan, bg);
            t.EditType = Color.Attr(Color.LightCyan, bg);
            t.EditFunction = Color.Attr(Color.Brown, bg);
            t.EditParameter = Color.Attr(Color.Black, bg);
            t.EditProperty = Color.Attr(Color.Black, bg);
            t.EditVariable = Color.Attr(Color.Red, bg);
            t.EditBreak = Color.Attr(Color.White, Color.Red);
            t.EditExec = Color.Attr(Color.Black, Color.Yellow);
            t.EditError = Color.Attr(Color.White, Color.Red);
            t.Spelling = Color.Attr(Color.Black, Color.LightRed);
            t.SpellingRgb = 0xFFAFAF;
            t.EditScroll = Color.Attr(Color.DarkGray, bg);
            t.Dialog = Color.Attr(Color.Black, bar);
            t.DialogFrame = Color.Attr(Color.Black, bar);
            t.DialogHot = Color.Attr(Color.Blue, bar);
            t.LabelFocus = Color.Attr(Color.Blue, bar);
            t.Input = Color.Attr(Color.Black, bg);
            t.InputSel = Color.Attr(Color.White, Color.Blue);
            t.Button = Color.Attr(Color.White, Color.Blue);
            t.ButtonFocus = Color.Attr(Color.White, Color.Black);
            t.ButtonHot = Color.Attr(Color.White, Color.Blue);
            t.List = Color.Attr(Color.Black, bg);
            t.ListSel = Color.Attr(Color.Black, bar);
            t.ListFocusSel = Color.Attr(Color.White, Color.Blue);
            t.ListIdleSel = Color.Attr(Color.Black, bar);
            t.ListScroll = Color.Attr(Color.DarkGray, bg);
            t.ClusterFocus = Color.Attr(Color.White, Color.Blue);
            t.ClusterHot = Color.Attr(Color.Blue, bg);
            t.Tool = Color.Attr(Color.Black, bg);
            t.ToolFrame = Color.Attr(Color.Black, bg);
            t.ToolSel = Color.Attr(Color.White, Color.Blue);
            t.ToolHot = Color.Attr(Color.Blue, bg);
            t.HelpLink = Color.Attr(Color.Blue, bg);
            t.HelpLinkSel = Color.Attr(Color.White, Color.Blue);
            t.HelpHeading = Color.Attr(Color.Black, bg);
            t.Heading1 = Color.Attr(Color.Brown, bg);
            t.Heading2 = Color.Attr(Color.Black, bg);
            t.Heading3 = Color.Attr(Color.Cyan, bg);
            t.Heading4 = Color.Attr(Color.Green, bg);
            t.Heading5 = Color.Attr(Color.Brown, bg);
            t.Heading6 = Color.Attr(Color.Cyan, bg);
            t.HelpCode = Color.Attr(Color.LightRed, bg);
            t.HelpEmph = Color.Attr(Color.LightMagenta, bg);
            t.HelpQuote = Color.Attr(Color.DarkGray, bg);
            t.HelpQuoteBar = Color.Attr(Color.LightCyan, Color.LightCyan);
            t.HelpNote = Color.Attr(Color.White, Color.Blue);
            t.HelpTip = Color.Attr(Color.White, Color.Green);
            t.HelpWarning = Color.Attr(Color.White, Color.Red);
            t.Status = Color.Attr(Color.White, Color.Blue);
            t.StatusHot = Color.Attr(Color.White, Color.Blue);
            t.Error = Color.Attr(Color.White, Color.Red);
            t.Activity = Color.Attr(Color.DarkGray, bar);
            t.ActivitySel = Color.Attr(Color.Blue, bar);
            t.Frame = Color.Attr(Color.DarkGray, bg);
            t.AreaBody = Color.Attr(Color.Black, bg);
            t.TabRow = Color.Attr(Color.DarkGray, bar);
            t.RowButtons = Color.Attr(Color.Black, bg);
            t.TabRowFocus = Color.Attr(Color.Blue, bg);
            t.Hover = Color.Attr(Color.White, Color.Blue);
            t.Tab = Color.Attr(Color.DarkGray, bg);
            t.TabActive = Color.Attr(Color.White, Color.Blue);
            t.TabFront = Color.Attr(Color.Black, bg);
            t.Splitter = Color.Attr(Color.DarkGray, bg);
            t.StatusBar = Color.Attr(Color.White, Color.Blue);
            t.StatusBarHot = Color.Attr(Color.White, Color.Blue);
            t.Empty = Color.Attr(Color.DarkGray, bg);
            t.AboutText = Color.Attr(Color.Black, bg);
            t.AboutTitle = Color.Attr(Color.Blue, bg);
            t.WinBar = Color.Attr(Color.White, Color.Blue);
            t.WinBarIdle = Color.Attr(Color.Black, bar);
            t.BarButtonOn = Color.Attr(Color.Black, Color.Yellow);
            t.ScrollTrack = Color.Attr(Color.LightGray, bg);
            t.ScrollThumb = Color.Attr(Color.Blue, bg);
            t.DropGuide = Color.Attr(Color.Blue, bg);
            t.HeadingRgb = new int[] { 0x875F00, 0xAF5F00, 0xAF005F, 0x8700AF, 0x005FAF, 0x005F5F };
            t.SideSurface = new Surface(bg, 0xEEEEEE);      // side bars: a step below the editor
            t.PanelSurface = new Surface(bg, 0xEEEEEE);     // panel: the same step
            t.ActivitySurface = new Surface(bar, 0xE4E4E4); // the page: activity bar, gaps between the areas
            t.TabsSurface = new Surface(bar, 0xDADADA);     // collapsed strips
            t.EditorSurface = new Surface(bg, 0xFFFFFF);    // editors
            t.FrameRgb = 0x949494;
            t.SplitterRgb = 0xC6C6C6;
            t.ScrollLaneRgb = 0xE4E4E4;
            t.FieldRgb = 0xD0D0D0;
            t.DialogFieldRgb = 0xFFFFFF;
            t.LockedFieldRgb = 0xE4E4E4;
            t.FieldEdgeRgb = 0x005FAF;
            t.ScrollThumbRgb = 0xAFAFAF;
            return t;
        }

        /// <summary>Names of the built-in schemes.</summary>
        public static string[] Names() {
            return new string[] { "dark", "light", "highcontrast.dark", "highcontrast.light" };
        }

        /// <summary>The name of a built-in scheme as lists show it.</summary>
        public static string TitleOf(string name) {
            switch (name) {
                case "dark": return "Dark";
                case "light": return "Light";
                case "highcontrast.dark": return "High Contrast Dark";
                case "highcontrast.light": return "High Contrast Light";
            }
            return name;
        }

        /// <summary>The built-in name a stored theme name stands for: itself, else the nearest one (unknown: dark).</summary>
        public static string Normalize(string name) {
            if (Array.IndexOf(Names(), name) >= 0) {
                return name;
            }
            if (name == "solarized-light") {
                return "light";
            }
            return name == "high-contrast" ? "highcontrast.dark" : "dark";
        }

        /// <summary>
        /// A scheme from a base scheme with another palette (the 16 slots) and its own surface shades: side bars,
        /// the page, collapsed strips, frame lines, the disabled gray, splitters, the scroll lane and its thumb.
        /// </summary>
        static Theme Palette(Theme t, string name, int[] rgb, int side, int page, int tabs, int frame, int disabled, int splitter, int lane, int thumb) {
            t.Name = name;
            t.Rgb = rgb;
            t.SideSurface = new Surface(t.SideSurface.Slot, side);
            t.PanelSurface = new Surface(t.PanelSurface.Slot, side);
            t.ActivitySurface = new Surface(t.ActivitySurface.Slot, page);
            t.TabsSurface = new Surface(t.TabsSurface.Slot, tabs);
            t.EditorSurface = new Surface(t.EditorSurface.Slot, rgb[t.EditorSurface.Slot]);
            t.FrameRgb = frame;
            t.DisabledRgb = disabled;
            t.SplitterRgb = splitter;
            t.ScrollLaneRgb = lane;
            t.ScrollThumbRgb = thumb;
            return t;
        }

        /// <summary>A built-in scheme by name (null when unknown).</summary>
        public static Theme ByName(string name) {
            // the 16 slots, as in Dark: 0 page, 1 status and menu selection, 2 comment, 3 selection, 4 error, 5 magenta,
            // 6 string, 7 text, 8 bars, 9 keyword, 10 number, 11 register, 12 light red, 13 directive, 14 yellow (hot
            // keys), 15 white (bright text)
            switch (name) {
                case "dark":
                    return Dark();
                case "light":
                    return Light();
                case "highcontrast.dark":   // black page, pure colors (WCAG AAA where the slots allow)
                    Theme dark = Dark();
                    dark.SpellingRgb = 0xAF0000;
                    dark.HeadingRgb = new int[] { 0xFFFF5F, 0xFFAF5F, 0xFF8787, 0xFF87FF, 0x87D7FF, 0x5FFFAF };
                    dark.FieldRgb = 0x303030;
                    dark.DialogFieldRgb = 0x000000;
                    dark.LockedFieldRgb = 0x1C1C1C;
                    dark.FieldEdgeRgb = 0xFFFF87;
                    return Palette(dark, name, new int[] {
                        0x000000, 0x0000D7, 0x5FFF5F, 0x005F87, 0xAF0000, 0xAF00AF, 0xFF8787, 0xFFFFFF,
                        0x262626, 0x87AFFF, 0xAFFFAF, 0xAFD7FF, 0xFF875F, 0xFF87D7, 0xFFFF87, 0xFFFFFF },
                        0x000000, 0x000000, 0x1C1C1C, 0xFFFFFF, 0x808080, 0x1C1C1C, 0xFFFFFF, 0x9E9E9E);
                case "highcontrast.light":  // white page, pure dark colors (slot 0 is the text, 15 the page)
                    Theme light = Light();
                    light.HeadingRgb = new int[] { 0x870000, 0x87005F, 0x5F0087, 0x0000AF, 0x00005F, 0x005F5F };
                    light.FieldRgb = 0xD0D0D0;
                    light.DialogFieldRgb = 0xFFFFFF;
                    light.LockedFieldRgb = 0xEEEEEE;
                    light.FieldEdgeRgb = 0x0000AF;
                    return Palette(light, name, new int[] {
                        0x000000, 0x00005F, 0x005F00, 0x005F87, 0x870000, 0x5F005F, 0x5F5F00, 0xE4E4E4,
                        0x444444, 0x0000AF, 0x005F5F, 0x000087, 0x5F0000, 0x87005F, 0xFFD700, 0xFFFFFF },
                        0xFFFFFF, 0xFFFFFF, 0xEEEEEE, 0x000000, 0x626262, 0x000000, 0xEEEEEE, 0x444444);
            }
            return null;
        }
    }

    /// <summary>Where a window lives in the workbench.</summary>
    public enum DockSite {
        /// <summary>Overlapping window above the docked ones</summary>
        Float,
        /// <summary>Editor area (tabs, split into groups)</summary>
        Editor,
        /// <summary>Side bar</summary>
        Left,
        /// <summary>Secondary side bar</summary>
        Right,
        /// <summary>Panel below the editors</summary>
        Bottom
    }

    /// <summary>Base of everything on the screen.</summary>
    public class View {
        /// <summary>The view's place on the screen.</summary>
        public Rect Bounds { get; set; }
        /// <summary>The UI the view belongs to.</summary>
        public virtual UiApp App { get; set; }
        /// <summary>Help topic F1 opens for the view ("": the default).</summary>
        public string HelpContext { get; set; } = "";
        /// <summary>Sixel for what the view and its controls draw, whatever the program's switches say (Setting: follow them).</summary>
        public SixelChoice Sixel { get; set; }

        /// <summary>Draws the view.</summary>
        public virtual void Draw(Screen s) {
        }

        /// <summary>Above 0: on a terminal that reports no releases, OnKeyUp comes this long after the last press of a key
        /// (a held key repeats and stays down).</summary>
        public int ReleaseAfterMs { get; set; }

        /// <summary>A key was let go (UiApp.EnhancedKeys on a terminal that reports it, or ReleaseAfterMs).</summary>
        public virtual void OnKeyUp(KeyEvent e) {
        }

        /// <summary>Handles a key; true when used.</summary>
        public virtual bool OnKey(KeyEvent e) {
            return false;
        }

        /// <summary>Handles a mouse event (screen coordinates); true when used.</summary>
        public virtual bool OnMouse(KeyEvent e) {
            return false;
        }
    }

    /// <summary>A small button in a title bar or tab row: an icon that runs an action; On shows it highlighted (a switch).</summary>
    public sealed class TitleButton {
        /// <summary>The icon character.</summary>
        public char Icon { get; set; }
        /// <summary>Icon for terminals without Unicode</summary>
        public char Ascii { get; set; }
        /// <summary>Shown in the status bar when the pointer is on it and when clicked</summary>
        public string Hint { get; set; }
        /// <summary>Runs on a click.</summary>
        public Action Click { get; set; }
        /// <summary>Null: a plain button</summary>
        public Func<bool> On { get; set; }
        /// <summary>The small picture of the button (null: the library's picture of Icon, if it has one)</summary>
        public IconPicture Picture { get; set; }

        /// <summary>Button with icons, hint, action and optional switch state.</summary>
        public TitleButton(char icon, char ascii, string hint, Action click, Func<bool> on) {
            Icon = icon;
            Ascii = ascii;
            Hint = hint;
            Click = click;
            On = on;
        }

        /// <summary>True when the button is a switch that is on.</summary>
        public bool IsOn {
            get { return On != null && On(); }
        }
    }

    /// <summary>A framed window with a title and a number, which can be moved, resized, zoomed and closed.</summary>
    public class Window : View {
        /// <summary>The title in the top frame line.</summary>
        public string Title { get; set; } = "";
        /// <summary>Window number shown in the top frame line (1 to 9; 0: none).</summary>
        public int Number { get; set; }
        /// <summary>The window is zoomed to the full desktop.</summary>
        public bool Zoomed { get; set; }
        /// <summary>Place before zooming.</summary>
        public Rect Normal { get; set; }
        /// <summary>The window has a close button.</summary>
        public bool Closable { get; set; } = true;
        /// <summary>The window can be resized.</summary>
        public bool Resizable { get; set; } = true;
        /// <summary>Smallest width.</summary>
        public int MinW { get; set; } = 16;
        /// <summary>Smallest height.</summary>
        public int MinH { get; set; } = 4;
        /// <summary>Frame color while the window is active.</summary>
        public byte FrameAttr { get; set; }
        /// <summary>Frame color while the window is inactive.</summary>
        public byte FrameIdleAttr { get; set; }
        /// <summary>Body color.</summary>
        public byte BodyAttr { get; set; }
        /// <summary>Edit, tool or dialog: which theme colors the frame and body use</summary>
        public string ColorRole { get; set; } = "";

        /// <summary>
        /// The active window sees a key before the program's key bindings (a viewer takes Ctrl+F or Ctrl+G that the
        /// program binds to its editor commands); true when it took the key.
        /// </summary>
        public virtual bool OnKeyFirst(KeyEvent e) {
            return false;
        }

        /// <summary>Takes the frame and body colors of the role from a theme (also after the theme changed).</summary>
        public void UseTheme(Theme t) {
            if (ColorRole == "edit") {
                FrameAttr = t.EditFrame;
                FrameIdleAttr = t.EditFrameIdle;
                BodyAttr = t.EditText;
            } else if (ColorRole == "tool") {
                FrameAttr = t.ToolFrame;
                FrameIdleAttr = t.ToolFrame;
                BodyAttr = t.Tool;
            } else if (ColorRole == "dialog") {
                FrameAttr = t.DialogFrame;
                FrameIdleAttr = t.DialogFrame;
                BodyAttr = t.Dialog;
            }
        }
        /// <summary>Where the window lives in the workbench.</summary>
        public DockSite Dock { get; set; } = DockSite.Float;
        /// <summary>False: always floats (boxes like About)</summary>
        public bool Dockable { get; set; } = true;
        /// <summary>Last docked place (a floating window can go back there)</summary>
        public DockSite HomeDock { get; set; } = DockSite.Float;
        /// <summary>Last docked group (with HomeDock).</summary>
        public int HomeGroup { get; set; }
        readonly List<TitleButton> _frameButtons = new List<TitleButton>();
        int _frameButtonsX;             // screen column of the first frame button
        /// <summary>Editor group (split) for Dock == Editor</summary>
        public int Group { get; set; }
        /// <summary>Short title on the tab (null: Title)</summary>
        public string TabTitle { get; set; }
        int _dragKind;                  // 1 move, 2 resize
        int _dragX;
        int _dragY;

        /// <summary>True while the frame is being dragged (move or resize).</summary>
        protected bool Dragging {
            get { return _dragKind != 0; }
        }

        /// <summary>Interior rectangle (inside the frame).</summary>
        public Rect Inner {
            get {
                int vb = VBar && Bounds.W > 6 ? 1 : 0;
                int hb = HBar && Bounds.H > 5 ? 1 : 0;
                int top = InnerTop;
                return new Rect(Bounds.X + 1, Bounds.Y + 1 + top, Bounds.W - 2 - vb, Bounds.H - 2 - hb - top);
            }
        }

        /// <summary>Rows at the top of the interior that the window keeps for itself (an editor's ruler); the content starts below.</summary>
        public virtual int InnerTop {
            get { return 0; }
        }

        /// <summary>The status bar segments of the window, rightmost first (default: its StatusInfo as one segment).</summary>
        public virtual void StatusSegments(List<StatusSegment> into, Theme t) {
            string info = StatusInfo();
            if (info.Length > 0) {
                into.Add(new StatusSegment(info, t.TabActive));
            }
        }

        // ---- scroll bars: always shown in windows that scroll (inside the frame, so also when docked) ----

        /// <summary>A vertical scroll bar right of the content.</summary>
        public bool VBar { get; set; }
        /// <summary>A horizontal scroll bar below the content</summary>
        public bool HBar { get; set; }
        /// <summary>Shows the scroll bars also when everything fits (else they hide then).</summary>
        public bool BarsAlways { get; set; }
        int _barDrag;                   // 1 vertical, 2 horizontal thumb dragged
        int _barGrab;                   // thumb offset where it was grabbed

        /// <summary>Vertical scroll state: total lines, first shown line, shown lines.</summary>
        public virtual void VScroll(out int total, out int top, out int visible) {
            total = 1;
            top = 0;
            visible = 1;
        }

        /// <summary>Scrolls so that a line is the first shown.</summary>
        public virtual void SetVTop(int top) {
        }

        /// <summary>Horizontal scroll state: widest line, first shown column, shown columns.</summary>
        public virtual void HScroll(out int total, out int left, out int visible) {
            total = 1;
            left = 0;
            visible = 1;
        }

        /// <summary>Scrolls so that a column is the first shown.</summary>
        public virtual void SetHLeft(int left) {
        }

        /// <summary>Thumb of a bar: start and length within the track.</summary>
        static void Thumb(int track, int total, int pos, int visible, out int start, out int len) {
            ScrollLane.Thumb(track, total, pos, visible, out start, out len);
        }

        /// <summary>Draws the scroll bars: arrows at the ends, the track and the thumb.</summary>
        void DrawBars(Screen s) {
            Rect r = Inner;
            int body = (BodyAttr >> 4) & 15;
            byte a = Color.Attr(App.Theme.ScrollThumb & 15, body);
            byte tr = Color.Attr(App.Theme.ScrollTrack & 15, body);
            bool thin = !s.Ascii;                       // a colored lane with a block thumb
            bool block = thin && s.Color256 && App.Theme.ScrollThumbRgb >= 0 && App.Theme.ScrollLaneRgb >= 0;
            if (VBar && Bounds.W > 6) {
                int total, top, visible;
                VScroll(out total, out top, out visible);
                ScrollLane.DrawV(s, App.Theme, r.X + r.W, r.Y, r.H, body, total, top, visible, BarsAlways);
            }
            if (HBar && Bounds.H > 5) {
                int total, left, visible;
                HScroll(out total, out left, out visible);
                ScrollLane.DrawH(s, App.Theme, r.X, r.Y + r.H, r.W, body, total, left, visible, BarsAlways);
                if (VBar && Bounds.W > 6 && !(thin && !BarsAlways && total <= visible && left <= 0)) {
                    s.Put(r.X + r.W, r.Y + r.H, ' ', thin ? tr : a);
                    if (thin && App.Theme.ScrollLaneRgb >= 0) {
                        s.SetBgRgb(r.X + r.W, r.Y + r.H, App.Theme.ScrollLaneRgb);
                    }
                }
            }
        }

        /// <summary>Mouse on a scroll bar: arrows step, the track pages, the thumb drags; true when the bar took the event.</summary>
        public bool BarMouse(KeyEvent e) {
            Rect r = Inner;
            if (_barDrag != 0) {
                if (e.Mouse == MouseKind.Drag) {
                    BarDrag(e, r);
                }
                if (e.Mouse == MouseKind.Release) {
                    _barDrag = 0;
                    App.Capture = null;
                }
                return true;
            }
            if (e.Mouse != MouseKind.Press || e.Button != 0) {
                return false;
            }
            if (VBar && Bounds.W > 6 && e.X == r.X + r.W && e.Y >= r.Y && e.Y < r.Y + r.H) {
                int total, top, visible, start, len;
                VScroll(out total, out top, out visible);
                Thumb(r.H - 2, total, top, visible, out start, out len);
                int i = e.Y - r.Y - 1;
                if (e.Y == r.Y) {
                    SetVTop(top - 1);
                } else if (e.Y == r.Y + r.H - 1) {
                    SetVTop(top + 1);
                } else if (i < start) {
                    SetVTop(top - visible);
                } else if (i >= start + len) {
                    SetVTop(top + visible);
                } else {
                    _barDrag = 1;
                    _barGrab = i - start;
                    App.Capture = this;
                }
                return true;
            }
            if (HBar && Bounds.H > 5 && e.Y == r.Y + r.H && e.X >= r.X && e.X < r.X + r.W) {
                int total, left, visible, start, len;
                HScroll(out total, out left, out visible);
                Thumb(r.W - 2, total, left, visible, out start, out len);
                int i = e.X - r.X - 1;
                if (e.X == r.X) {
                    SetHLeft(left - 4);
                } else if (e.X == r.X + r.W - 1) {
                    SetHLeft(left + 4);
                } else if (i < start) {
                    SetHLeft(left - visible);
                } else if (i >= start + len) {
                    SetHLeft(left + visible);
                } else {
                    _barDrag = 2;
                    _barGrab = i - start;
                    App.Capture = this;
                }
                return true;
            }
            return false;
        }

        /// <summary>Moves the content with a dragged thumb.</summary>
        void BarDrag(KeyEvent e, Rect r) {
            int total, pos, visible, start, len;
            if (_barDrag == 1) {
                VScroll(out total, out pos, out visible);
                int track = r.H - 2;
                Thumb(track, total, pos, visible, out start, out len);
                int want = e.Y - r.Y - 1 - _barGrab;
                int room = Math.Max(1, track - len);
                SetVTop((int)((long)Math.Max(0, Math.Min(room, want)) * Math.Max(0, total - visible) / room));
            } else {
                HScroll(out total, out pos, out visible);
                int track = r.W - 2;
                Thumb(track, total, pos, visible, out start, out len);
                int want = e.X - r.X - 1 - _barGrab;
                int room = Math.Max(1, track - len);
                SetHLeft((int)((long)Math.Max(0, Math.Min(room, want)) * Math.Max(0, total - visible) / room));
            }
        }

        /// <summary>Mouse for the window: the scroll bars first, then the window's own handling.</summary>
        public bool DispatchMouse(KeyEvent e) {
            if (BarMouse(e)) {
                return true;
            }
            return OnMouse(e);
        }

        /// <summary>A floating window draws its frame on the background of the title bar, as dialogs do.</summary>
        public bool BarFrame { get; set; }

        /// <summary>True when this window is the active one.</summary>
        public bool Active {
            get { return App != null && App.ActiveWindow == this; }
        }

        /// <summary>
        /// Draws the window: a floating one with its title bar and thin frame (DrawFloat), a docked one as its
        /// interior on the area's content (the workbench draws the tabs; the frame lies outside the clip).
        /// </summary>
        public override void Draw(Screen s) {
            if (FloatLook) {
                DrawFloat(s);
                return;
            }
            s.Fill(Bounds, ' ', BodyAttr);
            Rect clip = s.Clip;
            s.Clip = Inner;
            DrawContent(s);
            s.Clip = clip;
            DrawBars(s);
            DrawFrameExtras(s);
        }

        /// <summary>True for a floating window: a colored title bar and a thin frame (docked windows show tabs instead).</summary>
        bool FloatLook {
            get { return Dock == DockSite.Float; }
        }

        /// <summary>Column of the close button of a floating window (×, at the right end of the title bar).</summary>
        int FloatCloseX {
            get { return Bounds.X + Bounds.W - 3; }
        }

        /// <summary>Column of the maximize button of a floating window (left of the close button).</summary>
        int FloatZoomX {
            get { return Closable ? FloatCloseX - 2 : FloatCloseX; }
        }

        /// <summary>
        /// A floating window of the workbench: the title bar is a color block with the title at the left and the
        /// switches, maximize and close at the right; the rest has a thin frame with round corners.
        /// </summary>
        void DrawFloat(Screen s) {
            Theme t = App.Theme;
            byte fa = Active ? FrameAttr : FrameIdleAttr;
            byte bar = Active ? t.WinBar : t.WinBarIdle;
            s.Fill(Bounds, ' ', BodyAttr);
            if (ColorRole == "dialog" || BarFrame) {
                fa = bar;                   // the frame lies on the background of the title bar
            }
            s.Frame(Bounds, fa, false);
            if (!s.Ascii) {
                s.Put(Bounds.X, Bounds.Y + Bounds.H - 1, '╰', fa);
                s.Put(Bounds.X + Bounds.W - 1, Bounds.Y + Bounds.H - 1, '╯', fa);
            }
            s.Fill(new Rect(Bounds.X, Bounds.Y, Bounds.W, 1), ' ', bar);
            int right = Bounds.X + Bounds.W - 1;
            if (Closable) {
                s.Put(FloatCloseX, Bounds.Y, s.Ascii ? 'x' : '×', bar);
                s.Picture(FloatCloseX, Bounds.Y, 1, IconPicture.Of('×'));
                right = FloatCloseX - 1;
            }
            if (Resizable) {
                s.Put(FloatZoomX, Bounds.Y, Zoomed ? (s.Ascii ? 'o' : '▣') : (s.Ascii ? 'O' : '□'), bar);
                s.Picture(FloatZoomX, Bounds.Y, 1, IconPicture.Of(Zoomed ? '▣' : '□'));
                right = FloatZoomX - 1;
            }
            _frameButtons.Clear();
            List<TitleButton> list = Active && App.WindowButtons != null ? App.WindowButtons(this) : new List<TitleButton>();
            int bw = UiApp.ButtonWidth;
            int bx = right - list.Count * bw;
            if (list.Count > 0 && bx > Bounds.X + 8) {
                _frameButtonsX = bx;
                for (int i = 0; i < list.Count; i++) {
                    TitleButton b = list[i];
                    s.Put(bx + i * bw, Bounds.Y, s.Ascii ? b.Ascii : b.Icon, b.IsOn ? t.BarButtonOn : bar);
                    s.Picture(bx + i * bw, Bounds.Y, bw, b.Picture ?? IconPicture.Of(b.Icon));
                    _frameButtons.Add(b);
                }
                right = bx - 1;
            }
            string title = Title;
            int room = right - Bounds.X - 2;
            if (title.Length > room && room > 1) {
                title = "…" + title.Substring(title.Length - room + 1);
            }
            if (room > 1) {
                s.Text(Bounds.X + 2, Bounds.Y, title, bar);
            }
            if (Resizable && !s.Ascii) {
                s.Put(Bounds.X + Bounds.W - 1, Bounds.Y + Bounds.H - 1, '◢', fa);
            }
            Rect clip = s.Clip;
            s.Clip = Inner;
            DrawContent(s);
            s.Clip = clip;
            DrawBars(s);
            DrawFrameExtras(s);
        }

        /// <summary>Draws the interior.</summary>
        public virtual void DrawContent(Screen s) {
        }

        /// <summary>Draws scroll bars or indicators on the frame after the content.</summary>
        public virtual void DrawFrameExtras(Screen s) {
        }

        /// <summary>True when the window uses right clicks at this cell itself (no context menu opens there).</summary>
        public virtual bool OwnsRightClick(int x, int y) {
            return false;
        }

        /// <summary>True when the window wants the pointer moves over it (no button down) in OnPointerMove; a tool needs them for its position and brush outline.</summary>
        public virtual bool WantsMove {
            get { return false; }
        }

        /// <summary>The pointer moved over the window with no button down (only when WantsMove is true).</summary>
        public virtual void OnPointerMove(KeyEvent e) {
        }

        /// <summary>The pointer left the window (or went over another one) after OnPointerMove.</summary>
        public virtual void OnPointerLeave() {
        }

        /// <summary>Menu for a right click at a screen cell; null when the window has none of its own.</summary>
        public virtual Menu ContextMenu(int x, int y) {
            return null;
        }

        /// <summary>Keys of this window for the footer while it is active (null: the standard keys).</summary>
        public virtual List<StatusItem> FooterKeys() {
            return null;
        }

        /// <summary>Hint for the status line when the pointer rests on a part of the window (toolbars and the like).</summary>
        public virtual string HoverHint(int x, int y) {
            return "";
        }

        /// <summary>Facts for the status bar of the workbench (an editor shows its cursor position).</summary>
        public virtual string StatusInfo() {
            return "";
        }

        /// <summary>Asks before the window closes (editors ask to save); true when it may close.</summary>
        public virtual bool CanClose() {
            return true;
        }

        /// <summary>Called after the size changed.</summary>
        public virtual void Resized() {
        }

        /// <summary>Switches between the normal size and the whole desktop.</summary>
        public void ToggleZoom() {
            if (!Resizable) {
                return;
            }
            if (Zoomed) {
                Bounds = Normal;
                Zoomed = false;
            } else {
                Normal = Bounds;
                Bounds = App.DesktopArea;
                Zoomed = true;
            }
            Resized();
        }

        /// <summary>Moves and resizes the window to r, kept on the desktop.</summary>
        public void Place(Rect r) {
            Rect d = App.DesktopArea;
            if (r.W < MinW) {
                r.W = MinW;
            }
            if (r.H < MinH) {
                r.H = MinH;
            }
            if (r.W > d.W) {
                r.W = d.W;
            }
            if (r.H > d.H) {
                r.H = d.H;
            }
            if (r.X < d.X) {
                r.X = d.X;
            }
            if (r.Y < d.Y) {
                r.Y = d.Y;
            }
            if (r.X + r.W > d.X + d.W) {
                r.X = d.X + d.W - r.W;
            }
            if (r.Y + r.H > d.Y + d.H) {
                r.Y = d.Y + d.H - r.H;
            }
            if (Zoomed && r.X == Bounds.X && r.Y == Bounds.Y && r.W == Bounds.W && r.H == Bounds.H) {
                return;                 // a click or drag that moves nothing keeps the window zoomed
            }
            Bounds = r;
            Zoomed = false;
            Resized();
        }


        /// <summary>The title button of the frame at a screen cell, or null.</summary>
        public TitleButton FrameButtonAt(int x, int y) {
            if (y == Bounds.Y && _frameButtons.Count > 0 && x >= _frameButtonsX && x < _frameButtonsX + _frameButtons.Count * UiApp.ButtonWidth) {
                return _frameButtons[(x - _frameButtonsX) / UiApp.ButtonWidth];
            }
            return null;
        }

        /// <summary>Frame mouse handling: close box, zoom box, title buttons, moving by the title, resizing by the corner.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && e.Button == 0) {
                if (e.Y == Bounds.Y && _frameButtons.Count > 0 && e.X >= _frameButtonsX && e.X < _frameButtonsX + _frameButtons.Count * UiApp.ButtonWidth) {
                    TitleButton b = _frameButtons[(e.X - _frameButtonsX) / UiApp.ButtonWidth];
                    b.Click();
                    return true;
                }
                if (e.Y == Bounds.Y && FloatLook) {
                    if (Closable && e.X >= FloatCloseX && e.X <= FloatCloseX + 1) {
                        App.CloseWindow(this);
                        return true;
                    }
                    if (Resizable && e.X >= FloatZoomX && e.X <= FloatZoomX + 1) {
                        ToggleZoom();
                        return true;
                    }
                }

                if (e.Y == Bounds.Y) {
                    _dragKind = 1;
                    _dragX = e.X - Bounds.X;
                    _dragY = e.Y - Bounds.Y;
                    App.Capture = this;
                    return true;
                }
                if (Resizable && e.Y == Bounds.Y + Bounds.H - 1 && e.X >= Bounds.X + Bounds.W - 2) {
                    _dragKind = 2;
                    App.Capture = this;
                    return true;
                }
            }
            if (_dragKind != 0 && (e.Mouse == MouseKind.Drag || e.Mouse == MouseKind.Release)) {
                if (_dragKind == 1) {
                    Place(new Rect(e.X - _dragX, e.Y - _dragY, Bounds.W, Bounds.H));
                    if (Dock == DockSite.Float && Dockable) {
                        App.FloatDragged(this, e.X, e.Y, e.Mouse == MouseKind.Release);
                    }
                } else {
                    // the pointer on the status line must not push the window up
                    Rect d = App.DesktopArea;
                    int right = Math.Min(e.X, d.X + d.W - 1);
                    int bottom = Math.Min(e.Y, d.Y + d.H - 1);
                    Place(new Rect(Bounds.X, Bounds.Y, right - Bounds.X + 1, bottom - Bounds.Y + 1));
                }
                if (e.Mouse == MouseKind.Release) {
                    _dragKind = 0;
                    App.Capture = null;
                }
                return true;
            }
            return false;
        }
    }

    /// <summary>One entry of a pull-down menu ("-" = separator, "~" marks the hot letter).</summary>
    public sealed class MenuItem {
        /// <summary>The entry text ("-": separator, "~" marks the hot letter).</summary>
        public string Text { get; set; }
        /// <summary>The key shown at the right ("F2").</summary>
        public string KeyText { get; set; }
        internal string DefaultKey;     // the key the program gave (null: not looked at yet); a changed binding shows the new one
        /// <summary>The command the entry runs.</summary>
        public string Command { get; set; }
        /// <summary>Shown in the status line while the entry is selected.</summary>
        public string Hint { get; set; }
        /// <summary>Tells whether the entry is available (null: always).</summary>
        public Func<bool> Enabled { get; set; }
        /// <summary>A switch: shows a check mark when on</summary>
        public Func<bool> Checked { get; set; }
        /// <summary>Null: always in the menu; else only while it is true</summary>
        public Func<bool> Visible { get; set; }
        /// <summary>Why a grayed entry is not available (status line)</summary>
        public string WhyNot { get; set; } = "";
        /// <summary>Left out of the menu, found by the command palette</summary>
        public bool PaletteOnly { get; set; }
        /// <summary>Runs instead of Command (entries of a window menu)</summary>
        public Action Run { get; set; }
        /// <summary>The tool module the entry belongs to ("": the editor itself; see MenuModules)</summary>
        public string Module { get; set; } = "";

        /// <summary>Entry with text, shortcut text, command and status line hint.</summary>
        public MenuItem(string text, string keyText, string command, string hint) {
            Text = text;
            KeyText = keyText ?? "";
            Command = command;
            Hint = hint ?? "";
        }
    }

    /// <summary>A button of the tool bar in the menu bar: a short glyph text that runs a command; Group starts a new group.</summary>
    public sealed class ToolButton {
        /// <summary>The glyph text of the button.</summary>
        public string Text { get; set; }
        /// <summary>The command the button runs.</summary>
        public string Command { get; set; }
        /// <summary>Shown in the status line while the pointer is on the button.</summary>
        public string Hint { get; set; }
        /// <summary>The key of the command, added to the hint ("F9").</summary>
        public string Key { get; set; }
        /// <summary>The button starts a new group.</summary>
        public bool Group { get; set; }
        /// <summary>Tells whether the button is available (null: always).</summary>
        public Func<bool> Enabled { get; set; }
        /// <summary>Runs instead of the command (a tool bar in a dialog or window)</summary>
        public Action Action { get; set; }
        /// <summary>The small picture of a one-symbol button (null: the library's picture of the symbol, if it has one)</summary>
        public IconPicture Picture { get; set; }
        /// <summary>Drawn as chosen while true (the current tool of a palette)</summary>
        public Func<bool> Checked { get; set; }
        /// <summary>Where it was drawn last (-1: not shown)</summary>
        public int X { get; set; } = -1;
        /// <summary>Width as drawn last.</summary>
        public int W { get; set; }

        /// <summary>Button with its text, command, status line hint and shortcut text.</summary>
        public ToolButton(string text, string command, string hint, string key, bool group) {
            Text = text;
            Command = command;
            Hint = hint ?? "";
            Key = key ?? "";
            Group = group;
        }
    }

    /// <summary>A pull-down menu of the menu bar.</summary>
    public sealed class Menu {
        /// <summary>The title on the menu bar ("~" marks the hot letter).</summary>
        public string Title { get; set; }
        List<MenuItem> _items = new List<MenuItem>();
        readonly List<MenuItem> _all = new List<MenuItem>();

        /// <summary>The visible entries.</summary>
        public IReadOnlyList<MenuItem> Items {
            get { return _items; }
        }

        /// <summary>Every entry, also the hidden ones.</summary>
        public IReadOnlyList<MenuItem> All {
            get { return _all; }
        }
        /// <summary>Null: always on the menu bar; else only while it is true</summary>
        public Func<bool> Visible { get; set; }
        /// <summary>The tool module of the whole menu ("": the editor itself; see MenuModules)</summary>
        public string Module { get; set; } = "";
        /// <summary>Column of the title on the menu bar.</summary>
        public int X { get; set; }
        /// <summary>Width of the title on the menu bar (with its spaces)</summary>
        public int W { get; set; }

        /// <summary>Menu with a title such as "~F~ile".</summary>
        public Menu(string title) {
            Title = title;
        }

        /// <summary>Adds an entry.</summary>
        public Menu Add(string text, string keyText, string command, string hint) {
            return Add(new MenuItem(text, keyText, command, hint));
        }

        /// <summary>Adds an entry built by the caller.</summary>
        public Menu Add(MenuItem item) {
            _items.Add(item);
            _all.Add(item);
            return this;
        }

        /// <summary>Makes the last entry available only while a condition holds (else it is grayed out).</summary>
        public Menu When(Func<bool> enabled) {
            if (All.Count > 0) {
                All[All.Count - 1].Enabled = enabled;
            }
            return this;
        }

        /// <summary>Makes the last entry available only while a condition holds; why tells the status line what is missing.</summary>
        public Menu When(Func<bool> enabled, string why) {
            if (All.Count > 0) {
                All[All.Count - 1].Enabled = enabled;
                All[All.Count - 1].WhyNot = why ?? "";
            }
            return this;
        }

        /// <summary>The last entry runs an action instead of a command.</summary>
        public Menu Do(Action run) {
            if (All.Count > 0) {
                All[All.Count - 1].Run = run;
            }
            return this;
        }

        /// <summary>Shows a check mark before the last entry while a switch is on.</summary>
        public Menu Check(Func<bool> on) {
            if (All.Count > 0) {
                All[All.Count - 1].Checked = on;
            }
            return this;
        }

        /// <summary>Keeps the last entry in the menu only while a condition holds (entries that never apply are left out).</summary>
        public Menu Only(Func<bool> visible) {
            if (All.Count > 0) {
                All[All.Count - 1].Visible = visible;
            }
            return this;
        }

        /// <summary>
        /// Marks the last entry as part of a tool module (see MenuModules): without that module it is left out of the
        /// menu and the command palette.
        /// </summary>
        public Menu In(string module) {
            if (All.Count > 0) {
                All[All.Count - 1].Module = module ?? "";
            }
            return this;
        }

        /// <summary>Marks the whole menu as part of a tool module.</summary>
        public Menu OfModule(string module) {
            Module = module ?? "";
            return this;
        }

        /// <summary>True when the entry is shown: its module is there and its own condition holds.</summary>
        public static bool Shown(MenuItem it) {
            if (!MenuModules.Has(it.Module)) {
                return false;
            }
            return it.Visible == null || it.Visible();
        }

        /// <summary>Leaves the last entry out of the menu; the command palette still finds it.</summary>
        public Menu PaletteOnly() {
            if (All.Count > 0) {
                All[All.Count - 1].Visible = delegate() { return false; };
                All[All.Count - 1].PaletteOnly = true;
            }
            return this;
        }

        /// <summary>Adds a separator line.</summary>
        public Menu Separator() {
            return Add(new MenuItem("-", "", null, null));
        }

        /// <summary>
        /// Rebuilds the shown entries from all entries: hidden ones go, and so do separators that would stand at the
        /// top, at the bottom or next to another separator.
        /// </summary>
        public void Refresh() {
            bool any = false;
            for (int i = 0; i < All.Count; i++) {
                if (All[i].Visible != null || All[i].Module.Length > 0) {
                    any = true;
                    break;
                }
            }
            if (!any) {
                return;         // nothing to hide (context menus fill Items directly)
            }
            List<MenuItem> list = new List<MenuItem>();
            for (int i = 0; i < All.Count; i++) {
                MenuItem it = All[i];
                if (!Shown(it)) {
                    continue;
                }
                if (it.Text == "-" && (list.Count == 0 || list[list.Count - 1].Text == "-")) {
                    continue;
                }
                list.Add(it);
            }
            while (list.Count > 0 && list[list.Count - 1].Text == "-") {
                list.RemoveAt(list.Count - 1);
            }
            _items = list;
        }
    }

    /// <summary>
    /// The feature modules of the program, for the menus: every menu entry names the module it belongs to ("" for the
    /// core). A full edition has every module; a smaller edition names the ones it has with Only, and its menus show
    /// only their entries. The names are the program's own (for example "debug", "sim", "art").
    /// </summary>
    public static class MenuModules {
        static System.Collections.Generic.HashSet<string> _present;     // null: every module is there (the suite)

        /// <summary>True when a module is there ("" is always there).</summary>
        public static bool Has(string module) {
            if (string.IsNullOrEmpty(module) || _present == null) {
                return true;
            }
            return _present.Contains(module);
        }

        /// <summary>Sets the modules that are there (null: all of them).</summary>
        public static void Only(string[] modules) {
            if (modules == null) {
                _present = null;
                return;
            }
            _present = new System.Collections.Generic.HashSet<string>(modules);
        }

        /// <summary>True when every module is there.</summary>
        public static bool All {
            get { return _present == null; }
        }
    }

    /// <summary>One clickable entry of the status line.</summary>
    public sealed class StatusItem {
        /// <summary>"~F1~ Help"</summary>
        public string Text { get; set; }
        /// <summary>The command the item runs on a click.</summary>
        public string Command { get; set; }
        /// <summary>Column as last drawn on a StatusBar</summary>
        public int X0 { get; set; } = -1;
        internal string DefaultText;    // the text the program gave; the footer shows the key the command has now
        internal string LiveText;       // the text the footer made from it (a program that sets Text later is seen by this)

        /// <summary>Entry with text and command.</summary>
        public StatusItem(string text, string command) {
            Text = text;
            Command = command;
        }
    }

    /// <summary>Hot letter of a "~x~" text, or '\0'.</summary>
    public static class Hot {

        /// <summary>The character after the first '~'.</summary>
        public static char Letter(string s) {
            int i = s.IndexOf('~');
            return i >= 0 && i + 1 < s.Length ? char.ToUpperInvariant(s[i + 1]) : '\0';
        }

        /// <summary>Length of the text without the '~' marks.</summary>
        public static int Length(string s) {
            int n = 0;
            for (int i = 0; i < s.Length; i++) {
                if (s[i] != '~') {
                    n++;
                }
            }
            return n;
        }

        /// <summary>A title shortened to width characters: the end is kept (a file's extension), the middle gives way to "…".</summary>
        public static string Shorten(string t, int width) {
            if (width <= 0) {
                return "";
            }
            if (t.Length <= width) {
                return t;
            }
            if (width <= 3) {
                return t.Substring(0, width - 1) + "…";
            }
            int tail = Math.Min(t.Length, (width - 1) / 2);
            return t.Substring(0, width - 1 - tail) + "…" + t.Substring(t.Length - tail);
        }

        /// <summary>
        /// A file name cut to a width: the extension stays whole, the name before it loses its middle ("fil…_5.asm"),
        /// so that names that differ at the end stay apart; other texts as Shorten.
        /// </summary>
        public static string ShortenName(string t, int width) {
            if (t.Length <= width) {
                return t;
            }
            int dot = t.LastIndexOf('.');
            if (dot <= 0 || t.Length - dot > width / 2 || t.IndexOf(' ') >= 0) {
                return Shorten(t, width);
            }
            string ext = t.Substring(dot);
            return Shorten(t.Substring(0, dot), width - ext.Length) + ext;
        }

        /// <summary>The text without the '~' marks.</summary>
        public static string Plain(string s) {
            return s.Replace("~", "");
        }

        /// <summary>
        /// Breaks a text with '~' marks into rows of at most width visible characters at blanks ('\n' always
        /// breaks); a word longer than a row is cut. The marks stay in the rows.
        /// </summary>
        public static List<string> Wrap(string s, int width) {
            List<string> rows = new List<string>();
            if (width < 1) {
                width = 1;
            }
            string[] paras = s.Split('\n');
            for (int p = 0; p < paras.Length; p++) {
                string para = paras[p];
                int start = 0;                  // one pass over the text: a long help text in a narrow dialog stays fast
                while (true) {
                    int vis = 0, cut = -1, at = -1;
                    for (int i = start; i < para.Length; i++) {
                        if (para[i] == '~') {
                            continue;
                        }
                        if (vis == width) {
                            at = i;
                            break;
                        }
                        if (para[i] == ' ') {
                            cut = i;
                        }
                        vis++;
                    }
                    if (at < 0) {
                        rows.Add(para.Substring(start));
                        break;
                    }
                    if (para[at] == ' ') {
                        cut = at;
                    }
                    if (cut <= start) {
                        rows.Add(para.Substring(start, at - start));
                        start = at;
                    } else {
                        rows.Add(para.Substring(start, cut - start));
                        start = cut + 1;
                    }
                }
            }
            return rows;
        }
    }
}
