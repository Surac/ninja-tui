// The front end of a pixel program, ready to use (like EditorKit, FileKit, TermKit and DebugKit): a canvas on an
// IPixelDocument with the windows around it (navigator, layers, colours, tools with their options, history, preview),
// their commands, menu entries, keys and settings. A program creates the kit with its UiApp and document, gives it
// its tools (ITool) and models (ILayerModel, IHistory), and keeps what is its own: the document, the tools, the files.
// Windows are made when first shown, so a program can use only what it wants.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A window with the whole picture at full resolution (half blocks, Sixel by choice in its right-click menu).</summary>
    public class PreviewWindow : PictureWindow {
        /// <summary>A preview window.</summary>
        public PreviewWindow(UiApp app) : base(app, "Preview") {
            Site = DockSite.Right;
            Picture.EmptyText = "No Picture";
        }

        /// <summary>Takes the picture of a document (cover below 128 shows as grey).</summary>
        public void Update(IPixelDocument d) {
            if (d == null || d.Width <= 0 || d.Height <= 0) {
                Picture.SetPicture(null, 0, 0, 1.0);
                return;
            }
            int[] px = new int[d.Width * d.Height];
            int[] rgb = new int[d.Width];
            byte[] cover = new byte[d.Width];
            for (int y = 0; y < d.Height; y++) {
                d.Row(y, 0, d.Width, rgb, cover);
                for (int x = 0; x < d.Width; x++) {
                    px[y * d.Width + x] = cover[x] < 128 ? (((x >> 2) + (y >> 2)) % 2 == 0 ? 0x999999 : 0x666666) : rgb[x];
                }
            }
            Picture.SetPicture(px, d.Width, d.Height, 1.0);
        }
    }

    /// <summary>The commands, menus, windows and settings of a pixel program around a PixelCanvas.</summary>
    public sealed class ArtKit {
        /// <summary>The application the kit works in.</summary>
        public readonly UiApp App;
        /// <summary>The picture.</summary>
        public readonly IPixelDocument Document;
        /// <summary>The canvas (made by the constructor; add it to the workbench with ShowCanvas).</summary>
        public readonly PixelCanvas Canvas;
        /// <summary>The tool box (made by the constructor).</summary>
        public readonly ToolsWindow Tools;
        /// <summary>The options of the active tool (made by the constructor).</summary>
        public readonly PropertyPane Options;
        /// <summary>The navigator (made on first use).</summary>
        public NavigatorWindow Navigator;
        /// <summary>The layers window (made on first use, needs LayerModel).</summary>
        public LayersWindow Layers;
        /// <summary>The colours window (made on first use).</summary>
        public ColorsWindow Colors;
        /// <summary>The history window (made on first use, needs HistoryModel).</summary>
        public HistoryWindow History;
        /// <summary>The preview window (made on first use).</summary>
        public PreviewWindow Preview;
        /// <summary>What the layers window shows; set before ShowLayers.</summary>
        public ILayerModel LayerModel;
        /// <summary>The undo steps; set before ShowHistory; Edit &gt; Undo and Redo use it.</summary>
        public IHistory HistoryModel;
        /// <summary>The active tool changed.</summary>
        public Action<ITool> ToolChanged;
        ITool _tool;
        ToolOptions _bar = new ToolOptions();

        /// <summary>A kit for a program: makes the canvas, the tool box and the options pane; nothing is shown yet.</summary>
        public ArtKit(UiApp app, IPixelDocument document) {
            App = app;
            Document = document;
            Canvas = new PixelCanvas(app, "Canvas", document);
            Canvas.ShowRulers = true;
            Canvas.Pressed = delegate(PixelPointer p) {
                if (_tool != null) {
                    ToolContext c = Context(p);
                    _tool.Press(c);
                    Overlay();
                }
            };
            Canvas.Dragged = delegate(PixelPointer p) {
                if (_tool != null) {
                    _tool.Drag(Context(p));
                    Overlay();
                }
            };
            Canvas.Released = delegate(PixelPointer p) {
                if (_tool != null) {
                    _tool.Release(Context(p));
                    Overlay();
                }
            };
            Canvas.Hovered = delegate(PixelPointer p) {
                if (_tool != null) {
                    _tool.Hover(Context(p));
                    Overlay();
                }
            };
            Canvas.Left = delegate() {
                Canvas.Overlay.Clear();
            };
            Tools = new ToolsWindow(app);
            Tools.Chosen = Choose;
            Options = new PropertyPane(app, "Tool Options");
            Options.EmptyText = "No Options";
            Options.Changed += delegate(FormField f) {
                if (_bar.Changed != null) {
                    _bar.Changed(f);
                }
            };
        }

        /// <summary>The active tool.</summary>
        public ITool Current {
            get { return _tool; }
            set {
                int i = Tools.Tools.IndexOf(value);
                if (i >= 0) {
                    Tools.Choose(i);
                }
            }
        }

        /// <summary>Adds a tool to the tool box; the first one becomes active.</summary>
        public void AddTool(ITool tool) {
            Tools.Tools.Add(tool);
            if (_tool == null) {
                Tools.Choose(0);
            }
        }

        /// <summary>A tool became active: its options are made, the overlay is cleared.</summary>
        void Choose(ITool t) {
            _tool = t;
            _bar = new ToolOptions();
            t.Options(_bar);
            Options.SetFields(_bar.Fields);
            Canvas.Overlay.Clear();
            if (ToolChanged != null) {
                ToolChanged(t);
            }
        }

        /// <summary>The tool context of a pointer event.</summary>
        ToolContext Context(PixelPointer p) {
            ToolContext c = new ToolContext();
            c.X = p.X;
            c.Y = p.Y;
            c.Button = p.Button;
            c.Shift = p.Shift;
            c.Ctrl = p.Ctrl;
            c.Alt = p.Alt;
            c.Clicks = p.Clicks;
            c.Inside = p.Inside;
            c.Canvas = Canvas;
            return c;
        }

        /// <summary>The canvas shows the frames of the active tool.</summary>
        void Overlay() {
            Canvas.Overlay.Clear();
            if (_tool != null && _tool.Overlay != null) {
                foreach (Rect r in _tool.Overlay) {
                    Canvas.Overlay.Add(r);
                }
            }
        }

        /// <summary>Opens a window in its place (made on first use) or brings it to the front.</summary>
        void Show(Window w, DockSite site, int group) {
            if (!App.Windows.Contains(w)) {
                w.Dock = site;
                App.AddWindow(w);
                App.DockWindow(w, site, group);
            }
            if (w.Dock == DockSite.Right) {
                App.RightHidden = false;
            } else if (w.Dock == DockSite.Bottom) {
                App.BottomHidden = false;
            }
            App.Activate(w);
        }

        /// <summary>Opens the canvas in the editor area.</summary>
        public void ShowCanvas() {
            Show(Canvas, DockSite.Editor, 0);
        }

        /// <summary>Opens the navigator (F8) at the right.</summary>
        public void ShowNavigator() {
            if (Navigator == null) {
                Navigator = new NavigatorWindow(App, Canvas);
            }
            Show(Navigator, DockSite.Right, 0);
        }

        /// <summary>Opens the layers window (F7) at the right; needs LayerModel.</summary>
        public void ShowLayers() {
            if (Layers == null && LayerModel != null) {
                Layers = new LayersWindow(App, LayerModel);
            }
            if (Layers != null) {
                Show(Layers, DockSite.Right, 0);
            }
        }

        /// <summary>Opens the colours window at the right.</summary>
        public void ShowColors() {
            if (Colors == null) {
                Colors = new ColorsWindow(App);
            }
            Show(Colors, DockSite.Right, 0);
        }

        /// <summary>Opens the tool box at the left.</summary>
        public void ShowTools() {
            Show(Tools, DockSite.Left, 0);
        }

        /// <summary>Opens the options of the active tool at the right.</summary>
        public void ShowOptions() {
            Show(Options, DockSite.Right, 0);
        }

        /// <summary>Opens the history window at the right; needs HistoryModel.</summary>
        public void ShowHistory() {
            if (History == null && HistoryModel != null) {
                History = new HistoryWindow(App, HistoryModel);
            }
            if (History != null) {
                Show(History, DockSite.Right, 0);
            }
        }

        /// <summary>Opens the preview (F9) at the right.</summary>
        public void ShowPreview() {
            if (Preview == null) {
                Preview = new PreviewWindow(App);
            }
            Preview.Update(Document);
            Show(Preview, DockSite.Right, 0);
        }

        /// <summary>Brings the preview up to date (the program calls it after changes; the open preview does not follow by itself).</summary>
        public void RefreshPreview() {
            if (Preview != null) {
                Preview.Update(Document);
            }
        }

        /// <summary>Registers the commands of the kit (art.*); the menus and keys refer to them.</summary>
        void Commands() {
            App.Command("art.zoomin", delegate() { Canvas.ZoomBy(1, -1, -1); });
            App.Command("art.zoomout", delegate() { Canvas.ZoomBy(-1, -1, -1); });
            App.Command("art.fit", delegate() { Canvas.Fit(); });
            App.Command("art.actual", delegate() { Canvas.Actual(); });
            App.Command("art.rulers", delegate() { Canvas.ShowRulers = !Canvas.ShowRulers; });
            App.Command("art.grid", delegate() { Canvas.ShowGrid = !Canvas.ShowGrid; });
            App.Command("art.display", delegate() { App.OpenPopup(Canvas.DisplayMenu(), App.Screen.Width / 2 - 20, App.Screen.Height / 4); });
            App.Command("art.smooth", delegate() { Canvas.Smooth = !Canvas.Smooth; });
            App.Command("art.clearguides", delegate() {
                Canvas.GuidesX.Clear();
                Canvas.GuidesY.Clear();
            });
            App.Command("art.navigator", ShowNavigator);
            App.Command("art.layers", ShowLayers);
            App.Command("art.colors", ShowColors);
            App.Command("art.tools", ShowTools);
            App.Command("art.options", ShowOptions);
            App.Command("art.history", ShowHistory);
            App.Command("art.preview", ShowPreview);
            App.Command("art.undo", delegate() {
                if (HistoryModel != null) {
                    HistoryModel.Undo();
                }
            });
            App.Command("art.redo", delegate() {
                if (HistoryModel != null) {
                    HistoryModel.Redo();
                }
            });
            for (int i = 0; i < 9; i++) {
                int k = i;
                App.Command("art.tool." + (i + 1), delegate() { Tools.Choose(k); });
            }
        }

        bool _commands;

        /// <summary>Adds the view entries: zoom in and out, fit, actual size, rulers, grid, guides and the windows.</summary>
        public void AddViewMenu(Menu m) {
            if (!_commands) {
                Commands();
                _commands = true;
            }
            m.Add("Zoom ~I~n", "", "art.zoomin", "One zoom step in")
             .Add("Zoom O~u~t", "", "art.zoomout", "One zoom step out")
             .Add("~F~it in Window", "", "art.fit", "The largest zoom that shows the whole picture")
             .Add("~A~ctual Size", "", "art.actual", "Zoom 100 %")
             .Separator()
             .Add("~R~ulers", "", "art.rulers", "Pixel rulers along the top and left edge").Check(delegate() { return Canvas.ShowRulers; })
             .Add("~G~rid", "", "art.grid", "A grid between the pixels from zoom 300 % on").Check(delegate() { return Canvas.ShowGrid; })
             .Add("~P~ixel Display...", "", "art.display", "Sixel, half or quadrant blocks")
             .Add("~S~mooth Zoom Out", "", "art.smooth", "Below 100 % every shown pixel is the average of the pixels it covers").Check(delegate() { return Canvas.Smooth; })
             .Add("Clear Gui~d~es", "", "art.clearguides", "Remove the guides pulled out of the rulers")
             .Separator()
             .Add("~N~avigator", "F8", "art.navigator", "The whole picture with the visible part framed")
             .Add("~L~ayers", "F7", "art.layers", "The layers list").When(delegate() { return LayerModel != null; }, "The program has no layers")
             .Add("~C~olors", "", "art.colors", "Foreground and background colour, palette, colour models")
             .Add("~T~ools", "", "art.tools", "The tool box")
             .Add("Tool ~O~ptions", "", "art.options", "The options of the active tool")
             .Add("Pre~v~iew", "F9", "art.preview", "The picture at full resolution");
        }

        /// <summary>Adds undo, redo and the history window.</summary>
        public void AddEditMenu(Menu m) {
            if (!_commands) {
                Commands();
                _commands = true;
            }
            m.Add("~U~ndo", "Ctrl+Z", "art.undo", "Undo the last step").When(delegate() { return HistoryModel != null && HistoryModel.Current >= 0; }, "Nothing to undo")
             .Add("~R~edo", "Ctrl+Y", "art.redo", "Redo the step undone").When(delegate() { return HistoryModel != null && HistoryModel.Current < HistoryModel.Count - 1; }, "Nothing to redo")
             .Add("~H~istory", "", "art.history", "The undo steps by name").When(delegate() { return HistoryModel != null; }, "The program has no history");
        }

        /// <summary>Adds the tools (choose by name; the first nine also with Alt+1 to Alt+9).</summary>
        public void AddToolsMenu(Menu m) {
            if (!_commands) {
                Commands();
                _commands = true;
            }
            for (int i = 0; i < Tools.Tools.Count && i < 9; i++) {
                ITool t = Tools.Tools[i];
                m.Add(t.Name, "Alt+" + (i + 1), "art.tool." + (i + 1), "Use the " + t.Name + " tool");
            }
        }

        /// <summary>Binds F7, F8, F9 (layers, navigator, preview), Ctrl+Z and Ctrl+Y and Alt+1 to Alt+9 (the tools).</summary>
        public void BindKeys() {
            if (!_commands) {
                Commands();
                _commands = true;
            }
            App.Bind("F7", "art.layers");
            App.Bind("F8", "art.navigator");
            App.Bind("F9", "art.preview");
            App.Bind("Ctrl+Z", "art.undo");
            App.Bind("Ctrl+Y", "art.redo");
            for (int i = 1; i <= 9; i++) {
                App.Bind("Alt+" + i, "art.tool." + i);
            }
        }

        /// <summary>Reads the user's settings: rulers, grid, grid size and zoom (a missing file leaves the defaults).</summary>
        public void LoadSettings(string file) {
            if (file == null || !File.Exists(file)) {
                return;
            }
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++) {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) {
                    continue;
                }
                string k = lines[i].Substring(0, eq).Trim(), v = lines[i].Substring(eq + 1).Trim();
                int n;
                bool num = int.TryParse(v, out n);
                if (k == "rulers") {
                    Canvas.ShowRulers = v == "1";
                } else if (k == "grid") {
                    Canvas.ShowGrid = v == "1";
                } else if (k == "display") {
                    PixelRaster raster;
                    Canvas.Raster = Enum.TryParse(v, out raster) && Enum.IsDefined(raster) ? raster : (PixelRaster?)null;
                } else if (k == "smooth") {
                    Canvas.Smooth = v == "1";
                } else if (k == "gridstep" && num && n > 0 && n < 1000) {
                    Canvas.GridStep = n;
                } else if (k == "zoom" && num) {
                    Canvas.SetZoom(n, Math.Max(0, Canvas.ViewX), Math.Max(0, Canvas.ViewY));
                }
            }
        }

        /// <summary>Writes the user's settings (every write goes through FileGuard).</summary>
        public void SaveSettings(string file) {
            if (file == null) {
                return;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("rulers=").Append(Canvas.ShowRulers ? 1 : 0).Append('\n');
            sb.Append("grid=").Append(Canvas.ShowGrid ? 1 : 0).Append('\n');
            sb.Append("display=").Append(Canvas.Raster != null ? Canvas.Raster.Value.ToString() : "Auto").Append('\n');
            sb.Append("smooth=").Append(Canvas.Smooth ? 1 : 0).Append('\n');
            sb.Append("gridstep=").Append(Canvas.GridStep).Append('\n');
            sb.Append("zoom=").Append(Canvas.Zoom).Append('\n');
            try {
                FileGuard.Check(file);
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(file, sb.ToString());
            } catch (Exception ex) {
                App.Message = "Cannot save the settings: " + ex.Message;
            }
        }
    }
}
