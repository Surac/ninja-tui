// tui-demo [FILE...]: a small editor built on ninja-tui alone (the file name "sheet:" opens a SheetView,
// "md:FILE" opens the file with a live preview beside it, "list:FILE" as a line list with seals, "rich:FILE" as rich text with a seal on TODO lines, "wave:FILE" opens a VCD dump in the logic analyser, "term:" a terminal on a loopback link, "dots:" a dot bitmap (Sixel where the terminal has it), "write:FILE" with sizes and alignment per paragraph,
// "big:" opens a sample of the big fonts, "big:gray" the same with grey steps). tui-demo --script SCRIPT [FILE...] runs a test script
// against it on a virtual terminal (the line forms are those of NjTui.Testing.UiDriver.RunScript).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
            return c;
        }

        // The stored text.
        public string EditText(int row, int column) {
            string text;
            return _cells.TryGetValue(((long)row << 32) | (uint)column, out text) ? text : "";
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

    // A window with a line of every big font.
    public sealed class BigSample : Window {
        // Draw with grey steps.
        public bool Smooth;

        // Takes the colors of a tool window.
        public BigSample(UiApp app) {
            App = app;
            Title = "Big fonts";
            ColorRole = "tool";
            UseTheme(app.Theme);
        }

        // Draws 3, 4 and 5 rows, normal and bold.
        public override void DrawContent(Screen s) {
            int y = Inner.Y;
            for (int rows = 3; rows <= 5; rows++) {
                s.Big(Inner.X + 1, y, "Büro Ninja MWm", BigFont.Get(rows, false), BodyAttr, Smooth);
                y += rows;
                s.Big(Inner.X + 1, y, "Büro Ninja MWm", BigFont.Get(rows, true), BodyAttr, Smooth);
                y += rows;
            }
        }
    }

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
                if (args[i] == "big:" || args[i] == "big:gray") {
                    BigSample big = new BigSample(app);
                    big.Smooth = args[i] == "big:gray";
                    app.AddWindow(big);
                    app.DockWindow(big, DockSite.Editor, 0);
                    continue;
                }
                if (args[i] == "sheet:") {
                    SheetView sheet = new SheetView(app, "Sheet");
                    sheet.Model = new DemoSheet();
                    sheet.CellMenu = delegate(int row, int column) {
                        Menu cell = new Menu("");
                        MenuItem empty = new MenuItem("~E~mpty", "Del", null, "Empty the selected cells");
                        empty.Run = sheet.ClearSelection;
                        cell.Items.Add(empty);
                        cell.All.Add(empty);
                        return cell;
                    };
                    app.AddWindow(sheet);
                    app.DockWindow(sheet, DockSite.Editor, 0);
                    continue;
                }
                if (args[i].StartsWith("list:", StringComparison.Ordinal)) {
                    string[] rows = File.ReadAllLines(args[i].Substring(5));
                    TextView list = new TextView(app, "List", delegate() { return new List<string>(rows); });
                    list.LineSeal = delegate(int line) {        // lines that name an effect carry a seal
                        return rows[line].Contains("fx") ? new Seal('*', Color.Attr(Color.Yellow, Color.Magenta), false) : new Seal();
                    };
                    list.Refresh();
                    app.AddWindow(list);
                    app.DockWindow(list, DockSite.Editor, 0);
                    continue;
                }
                if (args[i].StartsWith("wave:", StringComparison.Ordinal)) {
                    WaveView wave = new WaveView(app, VcdReader.Parse(File.ReadAllText(args[i].Substring(5))));
                    app.AddWindow(wave);
                    app.DockWindow(wave, DockSite.Editor, 0);
                    continue;
                }
                if (args[i] == "dots:") {
                    DotBitmap dots = new DotBitmap(640, 480);
                    for (int k = 0; k <= 16; k++) {
                        dots.Line(0, k * 479 / 16, k * 639 / 16, 479);
                        dots.Line(639, k * 479 / 16, 639 - k * 639 / 16, 0);
                    }
                    PictureWindow picture = new PictureWindow(app, "Dots");
                    picture.Picture.Mode = app.HasSixel ? PictureMode.Sixel : PictureMode.Blocks;
                    picture.Picture.Cells = PictureCells.Quadrant;
                    picture.Picture.KeepLit = true;
                    picture.Picture.SetPicture(dots.Pixels(640, 480, 0x40FF40, 0x000000), 640, 480, 1.0);
                    app.AddWindow(picture);
                    app.DockWindow(picture, DockSite.Editor, 0);
                    continue;
                }
                if (args[i] == "term:") {
                    TermWindow shell = new TermWindow(app);
                    app.AddWindow(shell);
                    app.DockWindow(shell, DockSite.Editor, 0);
                    shell.Box.Connect(new LoopbackLink());
                    continue;
                }
                if (args[i].StartsWith("write:", StringComparison.Ordinal)) {
                    RichTextWindow write = new RichTextWindow(app, "Write", RichFeatures.Lists | RichFeatures.Layout);
                    write.Load(args[i].Substring(6));
                    write.Memo.Bar = RichBar.Top;
                    write.Memo.SetParagraph(0, 4, RichAlign.Center, true);
                    if (write.Memo.ParagraphCount > 2) {
                        write.Memo.SetParagraph(2, 3, RichAlign.Justify, false);
                    }
                    app.AddWindow(write);
                    app.DockWindow(write, DockSite.Editor, 0);
                    continue;
                }
                if (args[i].StartsWith("rich:", StringComparison.Ordinal)) {
                    RichTextWindow rich = new RichTextWindow(app, "Rich", RichFeatures.Lists);
                    rich.Load(args[i].Substring(5));
                    rich.Memo.LineSeal = delegate(int line) {
                        List<RichRun> runs = rich.Memo.Runs(line);
                        bool todo = runs.Count > 0 && runs[0].Text.StartsWith("TODO", StringComparison.Ordinal);
                        return todo ? new Seal('!', Color.Attr(Color.White, Color.Red), true) : new Seal();
                    };
                    app.AddWindow(rich);
                    app.DockWindow(rich, DockSite.Editor, 0);
                    continue;
                }
                bool preview = args[i].StartsWith("md:", StringComparison.Ordinal);
                EditorWindow w = new EditorWindow(app, new EditorOptions());
                w.Load(preview ? args[i].Substring(3) : args[i]);
                app.AddWindow(w);
                app.DockWindow(w, DockSite.Editor, 0);
                if (preview) {
                    HelpTopic topic = new HelpSystem().AddText("preview", "Preview", w.GetText());
                    topic.BaseDir = Path.GetDirectoryName(w.FileName);
                    MarkdownWindow page = new MarkdownWindow(app);
                    page.ShowLive(topic, w.GetText);
                    page.View.SealsRight = true;
                    page.View.LineSeal = delegate(int line) {
                        string[] source = w.GetText().Split('\n');
                        bool head = line < source.Length && source[line].StartsWith("#", StringComparison.Ordinal);
                        return head ? new Seal('*', Color.Attr(Color.White, Color.Magenta), false) : new Seal();
                    };
                    app.AddWindow(page);
                    app.DockWindow(page, DockSite.Editor, 1);
                    app.Activate(w);
                }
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
