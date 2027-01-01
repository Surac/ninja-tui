// tui-demo [FILE...]: shows what ninja-tui can do. Without arguments it opens a welcome page; the menu Show opens a window
// of every kind. An argument opens a file in the editor; "controls:", "chart:" and "hex:" open those, "sheet:" opens a SheetWindow,
// "md:FILE" opens the file with a live preview beside it, "list:FILE" as a line list with seals, "rich:FILE" as rich text with a seal on TODO lines, "wave:FILE" opens a VCD dump in the logic analyser, "notes:FILE" rich text with wiki links and tags, "wikiview:FILE" the same as a rendered page, "term:" a terminal on a loopback link, "icons:" a few text icons, "dots:" a dot bitmap (Sixel where the terminal has it), "frames:" a page with frames to arrange, "paper:FILE" rich text on small sheets with header and footer, "pageframes:FILE" the same with frames on the sheets, "chain:FILE" with two linked frames as columns, "pageview:FILE" the page view of a text, "overview:FILE" the source editor with its reduced view, "calendar:month" (week, year) a calendar, "checks:" a tree with check boxes, "cells:" a sheet that copies Markdown tables, "canvas:" the pixel canvas with its windows, "frame:" the commands of a program's frame, "typed:FILE" a rich text that corrects "teh" as typed, "hyphen:FILE" a rich text with divided words, "words:FILE" a rich text checked with the dictionary of the same name (.dic, .aff), "refs:FILE" a rich text with captions, cross references and an index, "write:FILE" with sizes and alignment per paragraph, "mount:DIR" a folder with a box file that a mount of the demo shows as a folder,
// "big:" opens a sample of the big fonts, "big:gray" the same with grey steps). tui-demo --script SCRIPT [FILE...] runs a test script, --fuzz feeds it random input
// against it on a virtual terminal (the line forms are those of NjTui.Testing.UiDriver.RunScript), --transfer runs a
// file transfer against another program (Transfer.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NjTui;
using NjTui.Testing;

namespace TuiDemo {

    // The cells of the demo sheet: texts by place, numbers aligned to the right.
    public sealed class DemoSheet : ISheetModel {
        readonly Dictionary<long, string> _cells = new Dictionary<long, string>();

        // One past the last used row.
        public int UsedRows {
            get {
                int n = 0;
                foreach (long k in _cells.Keys) {
                    n = Math.Max(n, (int)(k >> 32) + 1);
                }
                return n;
            }
        }

        // One past the last used column.
        public int UsedColumns {
            get {
                int n = 0;
                foreach (long k in _cells.Keys) {
                    n = Math.Max(n, (int)k + 1);
                }
                return n;
            }
        }

        // The text of a cell and where it stands.
        public SheetCell Cell(int row, int column) {
            SheetCell c = new SheetCell();
            c.Text = EditText(row, column);
            double number;
            c.NoWrap = double.TryParse(c.Text, CultureInfo.InvariantCulture, out number);
            c.Align = c.NoWrap ? SheetAlign.Right : SheetAlign.Left;
            if (c.Text.StartsWith("# ", StringComparison.Ordinal)) {    // a title in the big font
                c.Text = c.Text.Substring(2);
                c.Rows = 3;
            }
            if (c.Text.StartsWith("=", StringComparison.Ordinal)) {     // no formulas here: flag them
                c.Seal = new Seal('!', Color.Attr(Color.White, Color.Red), true);
            }
            if (c.Text.StartsWith("@", StringComparison.Ordinal)) {     // an object that draws itself
                c.PaintRows = 3;
                c.Paint = delegate(Screen s, Rect r, byte attr) {
                    s.Text(r.X, r.Y, "/-----\\", attr);
                    s.Text(r.X, r.Y + 1, "| box |", attr);
                    s.Text(r.X, r.Y + 2, "\\-----/", attr);
                };
            }
            return c;
        }

        // The stored text.
        public string EditText(int row, int column) {
            string text;
            return _cells.TryGetValue(((long)row << 32) | (uint)column, out text) ? text : "";
        }

        // A row whose first cell starts with "~" is filtered away.
        public bool Hidden(int row) {
            return EditText(row, 0).StartsWith("~", StringComparison.Ordinal);
        }

        // Stores or removes a text.
        public bool SetText(int row, int column, string text) {
            long key = ((long)row << 32) | (uint)column;
            if (text.Length == 0) {
                _cells.Remove(key);
            } else {
                _cells[key] = text;
            }
            return true;
        }

        // Removes the stored cells inside the rectangle.
        public void Clear(int firstRow, int firstColumn, int lastRow, int lastColumn) {
            List<long> gone = new List<long>();
            foreach (long k in _cells.Keys) {
                int row = (int)(k >> 32);
                int column = (int)k;
                if (row >= firstRow && row <= lastRow && column >= firstColumn && column <= lastColumn) {
                    gone.Add(k);
                }
            }
            for (int i = 0; i < gone.Count; i++) {
                _cells.Remove(gone[i]);
            }
        }
    }

    // A pane with a page of frames that can be split into two views.
    public sealed class FramesPane : DockingPane, ISplitView {
        // The box around the board.
        public SplitBox Splitter { get; private set; }

        // An empty pane in the editor area.
        public FramesPane(UiApp app) : base(app, "Frames", 1, 1) {
            Site = DockSite.Editor;
        }

        // Puts the board into the pane.
        public void Show(FrameBoard board) {
            Splitter = new SplitBox(board);
            Splitter.Left = board.Left;
            Splitter.Top = board.Top;
            Splitter.Width = board.Width;
            Splitter.Height = board.Height;
            Splitter.Anchor = Anchor.All;
            Add(Splitter);
        }
    }

    // A window with a line of every big font.
    public sealed class BigSample : Window {
        // Draw with grey steps.
        public bool Smooth;

        // Takes the colors of a tool window.
        public BigSample(UiApp app) {
            App = app;
            Title = "Big Fonts";
            ColorRole = "tool";
            UseTheme(app.Theme);
        }

        // Draws 2 to 5 rows with each kind of pixels.
        public override void DrawContent(Screen s) {
            int y = Inner.Y;
            PixelRaster[] kinds = new PixelRaster[] { PixelRaster.Half, PixelRaster.Quadrant, PixelRaster.Sextant, PixelRaster.Sixel };
            for (int rows = 2; rows <= 5; rows++) {
                for (int k = 0; k < kinds.Length; k++) {
                    s.Text(Inner.X + 1, y + 1, kinds[k].ToString(), BodyAttr);
                    string text = rows == 4 ? "Büro fett" : rows == 3 ? "Büro kursiv" : "Büro Ninja MW";
                    s.Big(Inner.X + 11, y, text, BigFont.Get(rows, rows == 4, rows == 3), BodyAttr, Smooth, kinds[k]);
                    y += rows;
                }
            }
        }
    }

    // A window with a few text icons in the raster the program draws with.
    public sealed class IconSample : Window {
        // Takes the colors of a tool window.
        public IconSample(UiApp app) {
            App = app;
            Title = "Icons";
            ColorRole = "tool";
            UseTheme(app.Theme);
        }

        // Draws two rows of icons.
        public override void DrawContent(Screen s) {
            string[] names = { "arrow-up", "bolt", "bell", "calendar", "envelope", "folder",
                "gear", "house", "lock", "magnifying-glass", "star", "trash" };
            for (int i = 0; i < names.Length; i++) {
                TextIcons.Draw(s, Inner.X + 1 + i % 6 * (TextIcons.Width + 1), Inner.Y + i / 6 * (TextIcons.Height + 1), TextIcons.IndexOf(names[i]), BodyAttr);
            }
        }
    }

    // A spelling checker that knows a few typos: what a program plugs into EditorBox.Spelling and RichMemo.Spelling.
    public sealed class DemoSpelling : ISpellChecker {
        readonly Dictionary<string, string> _typos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "teh", "the" }, { "recieve", "receive" }, { "speling", "spelling" }, { "adress", "address" } };

        // True for one of the typos.
        public bool IsMisspelled(string word) {
            return _typos.ContainsKey(word);
        }

        // The right spelling.
        public IList<string> Suggest(string word) {
            string right;
            return _typos.TryGetValue(word, out right) ? new string[] { right } : new string[0];
        }

        // The typo is a word from now on.
        public void Add(string word) {
            _typos.Remove(word);
        }
    }

    // The demo program.
    public sealed class Demo : IFuzzTarget {
        // Opens what one argument names: a window kind with its file, or a file in the editor.
        void Show(WorkbenchApp app, string what) {
            if (what == "controls:") {
                Gallery.Controls(app);
                return;
            }
            if (what == "chart:") {
                Gallery.Chart(app);
                return;
            }
            if (what == "hex:") {
                HexWindow hex = new HexWindow(app);
                hex.Load(Sample("notes.md"));
                app.AddWindow(hex);
                app.DockWindow(hex, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("calendar:", StringComparison.Ordinal)) {       // a week, month or year with a few entries
                DockingPane pane = new DockingPane(app, "Calendar", 1, 1);
                CalendarView days = new CalendarView(1, 1, 1, 1);
                days.Anchor = Anchor.All;
                days.Span = what == "calendar:week" ? CalendarSpan.Week : what == "calendar:year" ? CalendarSpan.Year : CalendarSpan.Month;
                days.Day = new DateTime(2026, 12, 15);
                days.Entries = delegate(DateTime day) {
                    List<CalendarEntry> list = new List<CalendarEntry>();
                    if (day.Year == 2026 && day.Month == 12 && day.Day == 15) {
                        list.Add(new CalendarEntry { Text = "09:00 Review", Color = 0x87D7FF, Seal = 'R' });
                        list.Add(new CalendarEntry { Text = "14:00 Dentist", Color = 0xFFD75F });
                        list.Add(new CalendarEntry { Text = "19:00 Choir", Color = -1 });
                    }
                    if (day.Month == 12 && day.Day == 31) {
                        list.Add(new CalendarEntry { Text = "New Year's Eve", Color = 0xFF8787, Seal = '!' });
                    }
                    return list;
                };
                pane.Add(days);
                app.AddWindow(pane);
                app.DockWindow(pane, DockSite.Editor, 0);
                return;
            }
            if (what == "frame:" || what == "frame:start") {   // the frame of a program: its commands and the command list
                app.AppName = "tui-demo";
                app.TitleRgb = 0x008700;
                AppFrame frame = new AppFrame(app, "ninja-office", "0.1", "The demo as a program of a family.");
                frame.OpenFile = delegate(string file) { return true; };
                SettingsPage own = new SettingsPage { Title = "~D~emo" };
                own.Build = delegate(int x, int y, int w, List<Control> controls) {
                    controls.Add(new CheckGroup(x, y, w, new string[] { "A Setting of the ~P~rogram" }, false));
                    return null;
                };
                frame.Kit.SettingsPages.Add(own);
                app.Menus.Clear();
                app.Menus.Add(frame.FileMenu());
                app.Menus.Add(frame.EditMenu());
                app.Menus.Add(frame.SearchMenu());
                app.Menus.Add(frame.ViewMenu());
                frame.Neighbors.Add(new AppNeighbor { Title = "~W~riter", Hint = "The text program", Running = delegate() { return true; }, Open = delegate() { app.Message = "Writer opened."; } });
                frame.Neighbors.Add(new AppNeighbor { Title = "~C~alc", Hint = "The sheet program", Open = delegate() { app.Message = "Calc opened."; } });
                app.Menus.Add(frame.ProgramsMenu());
                app.Menus.Add(frame.HelpMenu());
                if (what == "frame:start") {                     // F9 shows the start window of a program without a file
                    frame.NewDocument = delegate() { app.Message = "A new document."; };
                    app.Command("demo.start", frame.ShowStartWindow);
                    app.Bind("F9", "demo.start");
                }
                return;
            }
            if (what.StartsWith("files:", StringComparison.Ordinal)) {    // a file tree with the start surface beside it
                app.AppName = "tui-demo";
                AppFrame family = new AppFrame(app, "ninja-office", "0.1", "The demo as a program of a family.");
                // a new folder for every run: the test moves files about
                string root = Path.Combine(Path.GetFullPath(what.Substring(6)), Path.GetRandomFileName());
                Directory.CreateDirectory(Path.Combine(root, "sub"));
                File.WriteAllText(Path.Combine(root, "a.txt"), "first");
                File.WriteAllText(Path.Combine(root, "b.md"), "# second");
                FileKit files = new FileKit(app, root);
                files.SetRoot(root);
                files.Tree.Files.OpenFile = delegate(string file) { app.Message = "Open " + Path.GetFileName(file); };
                family.OpenFile = delegate(string file) { return true; };
                family.NewDocument = delegate() { app.Message = "A new document."; };
                family.StartWindow = true;
                app.Menus.Clear();
                Menu file = family.FileMenu();
                files.FileItems(file);
                app.Menus.Add(file);
                app.Menus.Add(family.ViewMenu());
                app.Menus.Add(family.HelpMenu());
                app.LayoutFile = Path.Combine(root, "..", "layouts");
                files.Show();
                return;
            }
            if (what == "cells:") {                    // a sheet whose copies are Markdown tables
                SheetWindow cells = new SheetWindow(app, "Cells");
                DemoSheet model = new DemoSheet();
                model.SetText(0, 0, "Item");
                model.SetText(0, 1, "Euro");
                model.SetText(1, 0, "Rent");
                model.SetText(1, 1, "900");
                model.SetText(9, 2, "@box");
                cells.Box.Model = model;
                cells.Box.ExchangeKind = "demo";
                cells.Box.CopyFull = delegate(int row, int column, int lastRow, int lastColumn) { return "demo 1"; };
                app.AddWindow(cells);
                app.DockWindow(cells, DockSite.Editor, 0);
                return;
            }
            if (what == "hexback:") {                  // an editor of an EditorKit with its hex view
                EditorKit editors = new EditorKit(app, new EditorOptions());
                editors.AddCommands();
                app.Bind("F9", "view.hex");
                EditorWindow edit = new EditorWindow(app, editors.Options);
                edit.Current.SetText("abc\n");
                edit.Title = "note";
                app.AddWindow(edit);
                app.DockWindow(edit, DockSite.Editor, 0);
                app.Bind("F8", "demo.editor");
                app.Command("demo.editor", delegate() { app.Activate(edit); });
                return;
            }
            if (what == "tree:") {                     // a file tree that keeps its open folders; F9 starts it anew
                string folder = Path.Combine(Path.GetTempPath(), "tui-demo-tree-" + Environment.ProcessId);
                Directory.CreateDirectory(Path.Combine(folder, "letters"));
                File.WriteAllText(Path.Combine(folder, "letters", "inner.txt"), "");
                app.TreeStateFile = Path.Combine(folder, "state.trees");
                FileTreeWindow shown = null;
                app.Command("demo.tree", delegate() {
                    if (shown != null) {
                        app.Windows.Remove(shown);
                        shown.Files.Watch = false;
                    }
                    shown = new FileTreeWindow(app, folder);
                    app.AddWindow(shown);
                    app.DockWindow(shown, DockSite.Editor, 0);
                });
                app.Bind("F9", "demo.tree");
                app.Execute("demo.tree");
                return;
            }
            if (what == "canvas:") {                   // the pixel canvas with its kit
                DemoPicture picture = new DemoPicture();
                ArtKit kit = new ArtKit(app, picture);
                kit.AddTool(new DemoPen(picture));
                Menu pictures = new Menu("Pict~u~re");
                kit.AddViewMenu(pictures);
                app.Menus.Add(pictures);
                kit.BindKeys();
                kit.ShowTools();
                kit.ShowCanvas();
                return;
            }
            if (what == "form:") {                     // a form as a control beside a list
                DockingPane pane = new DockingPane(app, "Cards", 62, 10);
                ListBox names = new ListBox(1, 1, 18, 8);
                names.Items.Add("Anna");
                names.Items.Add("Ben");
                names.Anchor = Anchor.Left | Anchor.Top | Anchor.Bottom;
                FormBox form = new FormBox(20, 1, 40, 8);
                form.Anchor = Anchor.Left | Anchor.Top | Anchor.Right;
                form.Changed += delegate(FormField changed) { app.Message = "Changed " + changed.Name + ": " + changed.Text + changed.Value; };
                Action show = delegate() {
                    List<FormField> fields = new List<FormField>();
                    fields.Add(FormField.TextLine("name", "~N~ame", names.SelectedIndex == 0 ? "Anna" : "Ben"));
                    fields.Add(FormField.Switch("member", "~M~ember", names.SelectedIndex == 0));
                    fields.Add(FormField.Choice("kind", "~K~ind", 0, "Private", "Business"));
                    fields.Add(FormField.TextBlock("note", "N~o~te of the Card with a Long Label", "", 4));
                    for (int i = 1; i <= names.SelectedIndex * 8; i++) {
                        fields.Add(FormField.TextLine("extra" + i, "Extra " + i, "value " + i));
                    }
                    form.Fields = fields;
                };
                names.SelectedIndexChanged += delegate(object sender, System.EventArgs args) {
                    show();
                };
                names.SelectedIndex = 0;
                show();
                pane.Add(names);
                pane.Add(form);
                app.AddWindow(pane);
                app.DockWindow(pane, DockSite.Editor, 0);
                return;
            }
            if (what == "checks:") {                   // a tree with check boxes and sizes
                DockingPane pane = new DockingPane(app, "Modules", 1, 1);
                TreeView tree = new TreeView(1, 1, 1, 1);
                tree.Anchor = Anchor.All;
                TreeNode all = tree.Add("Kernel");
                all.Open = true;
                all.Check = TreeCheck.Mixed;
                all.Note = "3.9K";
                TreeNode core = all.Add("Core");
                core.Check = TreeCheck.Checked;
                core.CheckDisabled = true;
                core.Note = "2.1K";
                TreeNode files = all.Add("Files");
                files.Check = TreeCheck.Unchecked;
                files.Note = "1.8K";
                tree.CheckToggled = delegate(TreeNode n) {
                    app.Message = n.Text + (n.Check == TreeCheck.Checked ? " on" : " off");
                };
                pane.Add(tree);
                app.AddWindow(pane);
                app.DockWindow(pane, DockSite.Editor, 0);
                return;
            }
            if (what == "icons:") {
                IconSample icons = new IconSample(app);
                app.AddWindow(icons);
                app.DockWindow(icons, DockSite.Editor, 0);
                return;
            }
            if (what == "big:" || what == "big:gray") {
                BigSample big = new BigSample(app);
                big.Smooth = what == "big:gray";
                app.AddWindow(big);
                app.DockWindow(big, DockSite.Editor, 0);
                return;
            }
            if (what == "sheet:") {
                SheetWindow sheet = new SheetWindow(app, "Sheet");
                sheet.Box.Model = new DemoSheet();
                sheet.Box.ReferenceText = delegate(int row, int column, int lastRow, int lastColumn) {   // "=" then click or arrows
                    string first = SheetBox.ColumnName(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
                    bool one = row == lastRow && column == lastColumn;
                    return one ? first : first + ":" + SheetBox.ColumnName(lastColumn) + (lastRow + 1).ToString(CultureInfo.InvariantCulture);
                };
                sheet.Box.CellMenu = delegate(int row, int column) {
                    Menu cell = new Menu("");
                    MenuItem empty = new MenuItem("~E~mpty", "Del", null, "Empty the selected cells");
                    empty.Run = sheet.Current.ClearSelection;
                    cell.Add(empty);
                    cell.Separator();
                    cell.Add("Free~z~e Panes", "", null, "keep the rows above and the columns left of this cell in view")
                        .Do(delegate() { sheet.Current.FrozenRows = row; sheet.Current.FrozenColumns = column; });
                    cell.Add("U~n~freeze", "", null, "every row and column scrolls again")
                        .Do(delegate() { sheet.Current.FrozenRows = 0; sheet.Current.FrozenColumns = 0; })
                        .When(delegate() { return sheet.Current.FrozenRows > 0 || sheet.Current.FrozenColumns > 0; });
                    return cell;
                };
                app.AddWindow(sheet);
                app.DockWindow(sheet, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("list:", StringComparison.Ordinal)) {
                string[] rows = File.ReadAllLines(what.Substring(5));
                TextWindow list = new TextWindow(app, "List", delegate() { return new List<string>(rows); });
                list.Box.LineSeal = delegate(int line) {        // lines that name an effect carry a seal
                    return rows[line].Contains("fx") ? new Seal('*', Color.Attr(Color.Yellow, Color.Magenta), false) : new Seal();
                };
                list.Box.Refresh();
                app.AddWindow(list);
                app.DockWindow(list, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("wave:", StringComparison.Ordinal)) {
                WaveWindow wave = new WaveWindow(app, VcdReader.Parse(File.ReadAllText(what.Substring(5))));
                app.AddWindow(wave);
                app.DockWindow(wave, DockSite.Editor, 0);
                return;
            }
            if (what == "frames:") {
                FramesPane pane = new FramesPane(app);
                FrameBoard board = new FrameBoard(1, 1, 1, 1);
                board.Anchor = Anchor.All;
                board.PageWidth = 60;
                board.PageHeight = 40;
                board.Frames.Add(new FrameBox(2, 1, 30, 4));
                board.Frames.Add(new FrameBox(8, 7, 24, 6));
                board.Frames[0].Tag = "Headline";
                board.Frames[1].Tag = "Text Frame";
                board.DrawContent = delegate(Screen s, FrameBox frame, Rect r) {
                    s.Fill(r, ' ', app.Theme.List);
                    s.Text(r.X, r.Y, (string)frame.Tag, app.Theme.List);
                };
                pane.Show(board);
                app.AddWindow(pane);
                app.DockWindow(pane, DockSite.Editor, 0);
                return;
            }
            if (what == "dots:") {
                DotBitmap dots = new DotBitmap(640, 480);
                for (int k = 0; k <= 16; k++) {
                    dots.Line(0, k * 479 / 16, k * 639 / 16, 479);
                    dots.Line(639, k * 479 / 16, 639 - k * 639 / 16, 0);
                }
                PictureWindow picture = new PictureWindow(app, "Dots");
                picture.Picture.Raster = app.HasSixel ? PixelRaster.Sixel : PixelRaster.Quadrant;
                picture.Picture.KeepLit = true;
                picture.Picture.SetPicture(dots.Pixels(640, 480, 0x40FF40, 0x000000), 640, 480, 1.0);
                app.AddWindow(picture);
                app.DockWindow(picture, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("mount:", StringComparison.Ordinal)) {
                ShowMount(app, Path.GetFullPath(what.Substring(6)));
                return;
            }
            if (what == "term:") {
                TermWindow shell = new TermWindow(app);
                app.AddWindow(shell);
                app.DockWindow(shell, DockSite.Editor, 0);
                shell.Box.Connect(new LoopbackLink());
                return;
            }
            if (what.StartsWith("refs:", StringComparison.Ordinal)) {           // a rich text with captions and cross references
                RichTextWindow refs = new RichTextWindow(app, "Write", RichFeatures.All | RichFeatures.Breaks | RichFeatures.References | RichFeatures.Index | RichFeatures.Scripts | RichFeatures.Layout | RichFeatures.Comments);
                refs.Memo.Load(what.Substring(5));
                app.AddWindow(refs);
                app.DockWindow(refs, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("hyphen:", StringComparison.Ordinal)) {         // a rich text whose long words are divided
                RichTextWindow split = new RichTextWindow(app, "Write", RichFeatures.All | RichFeatures.Breaks);
                split.Memo.Load(what.Substring(7));
                split.Memo.Hyphenator = delegate(string word) {       // a toy rule: behind a vowel that two letters follow
                    List<int> places = new List<int>();
                    for (int i = 2; i + 1 < word.Length; i++) {
                        if ("aeiou".IndexOf(word[i - 1]) >= 0 && "aeiou".IndexOf(word[i]) < 0) {
                            places.Add(i);
                        }
                    }
                    return places;
                };
                app.AddWindow(split);
                app.DockWindow(split, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("typed:", StringComparison.Ordinal)) {          // a rich text that corrects as you type
                RichTextWindow fix = new RichTextWindow(app, "Write", RichFeatures.All | RichFeatures.Breaks);
                fix.Memo.Load(what.Substring(6));
                fix.Memo.Typed += delegate(RichTyped typed) {
                    if (typed.Word == "teh") {
                        fix.Memo.Replace(typed.Paragraph, typed.WordStart, typed.Word.Length, "the");
                    }
                };
                app.AddWindow(fix);
                app.DockWindow(fix, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("spell:", StringComparison.Ordinal)) {          // a rich text with a spelling checker
                RichTextWindow prose = new RichTextWindow(app, "Spelling", RichFeatures.All);
                prose.Memo.Load(what.Substring(6));
                prose.Memo.Spelling = new DemoSpelling();
                app.AddWindow(prose);
                app.DockWindow(prose, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("words:", StringComparison.Ordinal)) {          // the same with a dictionary in files
                RichTextWindow checkedText = new RichTextWindow(app, "Spelling", RichFeatures.All);
                checkedText.Memo.Load(what.Substring(6));
                checkedText.Memo.Spelling = new SpellDictionary(Path.ChangeExtension(what.Substring(6), null));
                app.AddWindow(checkedText);
                app.DockWindow(checkedText, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("spelledit:", StringComparison.Ordinal)) {      // the same in the source editor
                EditorWindow plain = new EditorWindow(app, new EditorOptions());
                plain.Box.Load(what.Substring(10));
                plain.Box.Spelling = new DemoSpelling();
                app.AddWindow(plain);
                app.DockWindow(plain, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("overview:", StringComparison.Ordinal)) {      // the source editor with the reduced view
                EditorOptions reduced = new EditorOptions();
                reduced.Overview = true;
                EditorWindow source = new EditorWindow(app, reduced);
                source.Box.Load(what.Substring(9));
                app.AddWindow(source);
                app.DockWindow(source, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("paper:", StringComparison.Ordinal)) {
                RichTextWindow paper = new RichTextWindow(app, "Paper", RichFeatures.Lists | RichFeatures.Layout | RichFeatures.Breaks | RichFeatures.Contents | RichFeatures.Blocks | RichFeatures.Image | RichFeatures.Footnotes);
                paper.Memo.Load(what.Substring(6));
                RichPageSetup sheet = new RichPageSetup();
                sheet.Columns = 50;
                sheet.Rows = 14;
                sheet.Left = 5;
                sheet.Right = 5;
                sheet.Header = "Head {page} of {pages}";
                paper.Memo.PageSetup = sheet;
                app.AddWindow(paper);
                app.DockWindow(paper, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("pageframes:", StringComparison.Ordinal)) {
                RichTextWindow layout = new RichTextWindow(app, "Layout", RichFeatures.Lists | RichFeatures.Blocks | RichFeatures.Breaks | RichFeatures.Frames);
                layout.Memo.Load(what.Substring(11));
                RichPageSetup sheet = new RichPageSetup();
                sheet.Columns = 60;
                sheet.Rows = 20;
                sheet.Left = 5;
                sheet.Right = 5;
                layout.Memo.PageSetup = sheet;
                layout.Memo.LoadFrames(new List<RichPageFrame> {
                    new RichPageFrame { Column = 30, Row = 4, Width = 18, Height = 5, Data = "Picture" },
                    new RichPageFrame { Column = 2, Row = 0, Width = 12, Height = 3, Data = "Master", Master = true },
                    new RichPageFrame { Column = 44, Row = 0, Width = 12, Height = 3, Data = "Titles", Master = true, Kind = "Title" }
                });
                layout.Memo.LoadPageKinds(new string[] { "Title" });
                RichMemo writer = null;
                layout.Memo.FrameEditor = delegate(int i) {
                    writer = new RichMemo(0, 0, 1, 1);
                    writer.Features = RichFeatures.Text;
                    writer.SetMarkdown(layout.Memo.Frames[i].Data);
                    return writer;
                };
                layout.Memo.FrameEditEnded += delegate(int i) {
                    if (i >= 0 && i < layout.Memo.Frames.Count) {
                        RichPageFrame f = layout.Memo.Frames[i];
                        f.Data = writer.ToMarkdown().Trim();
                        layout.Memo.SetFrame(i, f);
                    }
                };
                Menu sheets = new Menu("Sh~e~ets");
                sheets.Add("~I~nsert Sheet Before", "", null, "An empty sheet before the first one").Do(delegate() {
                    layout.Memo.InsertSheet(0);
                    layout.Title = "Layout (" + layout.Memo.PageCount + " Sheets)";
                });
                app.Menus.Add(sheets);
                app.AddWindow(layout);
                app.DockWindow(layout, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("pageview:", StringComparison.Ordinal)) {
                RichTextWindow book = new RichTextWindow(app, "Page View", RichFeatures.Lists | RichFeatures.Blocks | RichFeatures.Breaks | RichFeatures.Frames | RichFeatures.Layout);
                book.Memo.Load(what.Substring(9));
                RichPageSetup leaf = new RichPageSetup();
                leaf.Columns = 60;
                leaf.Rows = 66;
                leaf.Left = 5;
                leaf.Right = 5;
                book.Memo.PageSetup = leaf;
                book.Memo.LoadFrames(new List<RichPageFrame> {
                    new RichPageFrame { Page = 1, Column = 10, Row = 10, Width = 40, Height = 16, Data = "Picture" }
                });
                app.AddWindow(book);
                app.DockWindow(book, DockSite.Editor, 0);
                book.Memo.PageView = true;
                return;
            }
            if (what.StartsWith("chain:", StringComparison.Ordinal)) {
                RichTextWindow news = new RichTextWindow(app, "Columns", RichFeatures.Lists | RichFeatures.Blocks | RichFeatures.Breaks | RichFeatures.Frames);
                news.Memo.Load(what.Substring(6));
                RichPageSetup page = new RichPageSetup();
                page.Columns = 60;
                page.Rows = 24;
                page.Left = 5;
                page.Right = 5;
                news.Memo.PageSetup = page;
                news.Memo.LoadFrames(new List<RichPageFrame> {
                    new RichPageFrame { Column = 5, Row = 8, Width = 23, Height = 6, Story = "news" },
                    new RichPageFrame { Column = 32, Row = 8, Width = 23, Height = 6, Story = "news" }
                });
                RichMemo story = new RichMemo(0, 0, 1, 1);
                story.Features = RichFeatures.Lists;
                StringBuilder words = new StringBuilder("First ");
                for (int i = 1; i <= 40; i++) {
                    words.Append("word").Append(i).Append(' ');
                }
                story.SetMarkdown(words.ToString().TrimEnd() + " last");
                news.Memo.FrameEditor = delegate(int i) {
                    return story;
                };
                news.Memo.DrawFrame = delegate(Screen screen, RichPageFrame frame, Rect at) {
                    RichFlow flow = new RichFlow(story.Document);
                    flow.Fill(delegate(int i) {
                        return i < 2 ? new RichFrame(23, 6) : null;
                    });
                    flow.Draw(screen, app.Theme, frame.Column < 30 ? 0 : 1, at.X, at.Y, 0, at.H);
                };
                app.AddWindow(news);
                app.DockWindow(news, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("write:", StringComparison.Ordinal)) {
                RichTextWindow write = new RichTextWindow(app, "Write", RichFeatures.Lists | RichFeatures.Layout | RichFeatures.Indent | RichFeatures.Breaks | RichFeatures.TabStops | RichFeatures.Ruler | RichFeatures.Blocks | RichFeatures.HeadingNumbers | RichFeatures.ListStyles | RichFeatures.Contents);
                write.Memo.Load(what.Substring(6));
                write.Memo.Bar = RichBar.Top;
                write.Memo.SetParagraph(0, 4, RichAlign.Center, true);
                if (write.Memo.ParagraphCount > 2) {
                    write.Memo.SetParagraph(2, 3, RichAlign.Justify, false);
                }
                app.AddWindow(write);
                app.DockWindow(write, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("rich:", StringComparison.Ordinal) || what.StartsWith("share:", StringComparison.Ordinal)) {
                RichTextWindow rich = new RichTextWindow(app, "Rich", RichFeatures.Lists | RichFeatures.Image | RichFeatures.Footnotes);
                rich.Memo.Fit = what.StartsWith("share:", StringComparison.Ordinal) ? RichFit.Markdown : RichFit.Page;
                rich.Memo.Load(what.Substring(what.IndexOf(':') + 1));
                rich.Memo.LineSeal = delegate(int line) {
                    List<RichRun> runs = rich.Memo.Runs(line);
                    bool todo = runs.Count > 0 && runs[0].Text.StartsWith("TODO", StringComparison.Ordinal);
                    return todo ? new Seal('!', Color.Attr(Color.White, Color.Red), true) : new Seal();
                };
                app.AddWindow(rich);
                app.DockWindow(rich, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("notes:", StringComparison.Ordinal)) {
                RichTextWindow notes = new RichTextWindow(app, "Notes", RichFeatures.Lists | RichFeatures.Blocks | RichFeatures.Link | RichFeatures.Formula);
                notes.Memo.FormulaClicked += delegate(int p) {
                    string changed = app.InputBox("Formula", "~S~ource", notes.Memo.FormulaOf(p));
                    if (changed != null) {
                        notes.Memo.SetFormula(p, changed);
                    }
                };
                notes.Memo.Load(what.Substring(6));
                notes.Memo.WikiLinks = true;
                notes.Memo.WikiSuggest = delegate(string prefix) {
                    string[] names = { "Garden Notes", "Plan", "Shopping" };
                    List<string> found = new List<string>();
                    for (int i = 0; i < names.Length; i++) {
                        if (names[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
                            found.Add(names[i]);
                        }
                    }
                    return found;
                };
                notes.Memo.LinkClicked += delegate(string target) {
                    app.Message = "Link " + target;
                    int hash = target.IndexOf('#');
                    if (hash > 0) {
                        notes.Memo.GoToAnchor(target.Substring(hash + 1));
                    }
                };
                app.AddWindow(notes);
                app.DockWindow(notes, DockSite.Editor, 0);
                return;
            }
            if (what.StartsWith("wikiview:", StringComparison.Ordinal)) {
                MarkdownWindow view = new MarkdownWindow(app);
                view.View.WikiLinks = true;
                view.View.LinkClicked += delegate(string target) {
                    app.Message = "Link " + target;
                };
                HelpTopic topic = new HelpSystem().AddText("wiki", "Wiki", File.ReadAllText(what.Substring(9)));
                view.Current.Show(topic);
                app.AddWindow(view);
                app.DockWindow(view, DockSite.Editor, 0);
                return;
            }
            bool preview = what.StartsWith("md:", StringComparison.Ordinal);
            EditorWindow w = new EditorWindow(app, new EditorOptions());
            w.Current.Load(preview ? what.Substring(3) : what);
            app.AddWindow(w);
            app.DockWindow(w, DockSite.Editor, 0);
            if (preview) {
                HelpTopic topic = new HelpSystem().AddText("preview", "Preview", w.Current.GetText());
                topic.BaseDir = Path.GetDirectoryName(w.Current.FileName);
                MarkdownWindow page = new MarkdownWindow(app);
                page.Current.ShowLive(topic, w.Current.GetText);
                page.View.SealsRight = true;
                string split = null;                    // the lines are cut once per text, not once per row
                string[] source = null;
                page.View.LineSeal = delegate(int line) {
                    string text = w.Current.GetText();
                    if (!string.Equals(text, split, StringComparison.Ordinal)) {
                        split = text;
                        source = text.Split('\n');
                    }
                    bool head = line < source.Length && source[line].StartsWith("#", StringComparison.Ordinal);
                    return head ? new Seal('*', Color.Attr(Color.White, Color.Magenta), false) : new Seal();
                };
                app.AddWindow(page);
                app.DockWindow(page, DockSite.Editor, 1);
                app.Activate(w);
            }
        }

        // A folder with a box that a mount shows as a folder: the tree, File > Open and a read only hex view.
        void ShowMount(WorkbenchApp app, string folder) {
            string box = Path.Combine(folder, "demo.box");
            FileGuard.Check(box);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(box, new byte[0]);
            FileSystem.Register(new MemoryMount(box));
            app.FileSaved += delegate(string path) { app.Message = "Saved " + Path.GetFileName(path); };
            app.Command("file.save", delegate() {
                EditorWindow edit = app.ActiveWindow as EditorWindow;
                if (edit != null) {
                    edit.Current.Save();
                }
            });
            app.Command("file.open", delegate() {
                string path = FileDialog.Ask(app, "Open", "*", false, folder);
                if (path != null) {
                    Show(app, path);
                }
            });
            app.Bind("F2", "file.save");
            app.Bind("F3", "file.open");
            app.Command("demo.hex", delegate() {
                HexWindow hex = new HexWindow(app);
                string readme = Path.Combine(box, "README.TXT");
                hex.Load(readme);
                hex.Box.ReadOnly = FileSystem.Of(readme).IsReadOnly(readme);
                app.AddWindow(hex);
                app.DockWindow(hex, DockSite.Editor, 0);
                app.Activate(hex);
            });
            app.Bind("F4", "demo.hex");
            FileTreeWindow tree = new FileTreeWindow(app, folder);
            tree.Files.OpenFile = delegate(string path) { Show(app, path); };
            app.AddWindow(tree);
            app.DockWindow(tree, DockSite.Left, 0);
            app.Activate(tree);
        }

        // A file of the samples folder beside the program.
        static string Sample(string name) {
            return Path.Combine(AppContext.BaseDirectory, "samples", name);
        }

        // The page a start without arguments shows.
        static void Welcome(WorkbenchApp app) {
            MarkdownWindow page = new MarkdownWindow(app);
            page.Current.ShowLive(new HelpSystem().AddText("welcome", "Welcome", ""), delegate() { return Gallery.WelcomeText; });
            app.AddWindow(page);
            app.DockWindow(page, DockSite.Editor, 0);
        }

        // The menu that opens a window of every kind.
        Menu ShowMenu(WorkbenchApp app) {
            Menu menu = new Menu("~S~how");
            string[][] entries = new string[][] {
                new string[] { "~C~ontrols", "controls:" },
                new string[] { "Ch~a~rt", "chart:" },
                new string[] { "~S~heet (Table)", "sheet:" },
                new string[] { "~L~ist with Seals", "list:" + Sample("layers.md") },
                new string[] { "~F~rames (Page Layout)", "frames:" },
                null,
                new string[] { "~E~ditor with Markdown Preview", "md:" + Sample("page.md") },
                new string[] { "~W~rite (Rich Text)", "write:" + Sample("write.md") },
                new string[] { "~B~ig Fonts", "big:gray" },
                new string[] { "~I~cons", "icons:" },
                new string[] { "~H~ex View", "hex:" },
                null,
                new string[] { "~T~erminal (Loopback)", "term:" },
                new string[] { "Wa~v~e (Logic Analyser)", "wave:" + Sample("wave.vcd") },
                new string[] { "~D~ots (Sixel)", "dots:" },
            };
            for (int i = 0; i < entries.Length; i++) {
                if (entries[i] == null) {
                    menu.Separator();
                    continue;
                }
                string what = entries[i][1];
                MenuItem item = new MenuItem(entries[i][0], "", null, "");
                item.Run = delegate() { Show(app, what); };
                menu.Add(item);
            }
            return menu;
        }

        // The menu that chooses the graphics raster where nothing chooses its own.
        static Menu PixelMenu(WorkbenchApp app) {
            return BlockCells.KindMenu("~G~raphics", delegate() { return app.Raster; }, delegate(PixelRaster? raster) { app.Raster = raster; });
        }

        // Builds the workbench with a File menu and a window per file, runs it until it quits.
        public void Run(VirtualTerminal term, string[] args, Action<UiApp> attach) {
            Languages.RegisterBuiltIn();
            DemoNames names = new DemoNames();          // the second colour layer, for C and C# texts
            SourceKinds.Of("a.c").Semantics = names;
            SourceKinds.Of("a.cs").Semantics = names;
            using WorkbenchApp app = new WorkbenchApp();
            Menu file = new Menu("~F~ile");
            file.Add("Se~t~tings...", "", null, "Editor options and the text widths on tabs")
                .Do(delegate() { EditorSettingsDialog.Ask(app, new EditorOptions()); });
            file.Add("~S~ixel Pictures...", "", null, "What is drawn with Sixel; measure the terminal")
                .Do(delegate() { SixelDialog.Show(app); });
            file.Separator();
            file.Add("E~x~it", "Ctrl+Q", "demo.exit", "Leave the program");
            app.Menus.Add(file);
            app.Command("demo.exit", delegate() {
                for (int i = 0; i < app.Windows.Count; i++) {   // a changed text asks before it is lost
                    if (!app.Windows[i].CanClose()) {
                        return;
                    }
                }
                app.Quit = true;
            });
            app.Bind("Ctrl+Q", "demo.exit");
            Menu view = new Menu("~V~iew");
            view.Add("Split ~S~ide by Side", "", "view.panes.columns", "Two views of the document, left and right");
            view.Add("Split ~T~op and Bottom", "", "view.panes.rows", "Two views of the document, one above the other");
            view.Add("~O~ne View", "", "view.panes.off", "Join the split view");
            app.Menus.Add(view);
            new SearchCommands(app, new SearchOptions(), new List<string>()).Register();
            Menu search = new Menu("Sea~r~ch");
            search.Add("~I~ncremental Search...", "", "search.incremental", "Search while typing");
            search.Add("Coun~t~ Matches", "", "search.count", "How often the text occurs");
            search.Add("~M~ark All Matches", "", "search.markall", "Mark every match");
            app.Menus.Add(search);
            app.Menus.Add(ShowMenu(app));
            app.Menus.Add(PixelMenu(app));
            app.Menus.Add(Dialogs.DialogMenu(app));
            app.Menus.Add(Dialogs.HelpMenu(app));
            app.Open(term);
            if (attach != null) {
                attach(app);            // before the windows: one of them may open a box and wait in it
            }
            if (args.Length == 0) {
                Welcome(app);
            }
            for (int i = 0; i < args.Length; i++) {
                Show(app, args[i]);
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
            if (args.Length >= 1 && args[0] == "--transfer") {
                return Transfer.Run(args);
            }
            if (args.Length >= 1 && args[0] == "--fuzz-readers") {
                return FuzzReaders.Run(args);
            }
            if (args.Length >= 1 && args[0] == "--fuzz-emulator") {
                return FuzzEmulator.Run(args);
            }
            if (args.Length >= 1 && args[0] == "--fuzz-roundtrip") {
                return FuzzRoundTrip.Run(args);
            }
            if (args.Length >= 1 && args[0] == "--fuzz-model") {
                return FuzzModel.Run(args);
            }
            if (args.Length >= 1 && args[0] == "--fuzz") {
                return Fuzz.Run(new Demo(), args);
            }
            new Demo().Run(null, args, null);
            return 0;
        }
    }
}
