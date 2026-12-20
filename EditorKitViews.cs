// The hex view and the Markdown preview for EditorKit programs. View > Hex view shows the
// active text's bytes in a hex view in its place and goes back again (changed bytes become the text); binary files
// open in a hex view directly (OpenFile). View > Markdown preview renders the active Markdown text beside it and
// follows the typing; Markdown preview only puts the page in place of the text. The hex inspector is a side panel
// at the right. The tab rows of Markdown editors and hex views get switch buttons for these.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    public sealed partial class EditorKit {
        /// <summary>The help system the Markdown preview puts its pages into (a program may set its own).</summary>
        public HelpSystem Help = new HelpSystem();
        /// <summary>The data inspector of the hex views (made on first use; null before).</summary>
        public HexInspector Inspector;
        /// <summary>Opens a file in an editor tab and returns it (links in the Markdown preview, Ctrl+E on it); null: links only show their target.</summary>
        public Func<string, EditorWindow> OpenPath;
        /// <summary>Makes the editor that takes a hex view's place when it goes back to text (null: a plain EditorWindow with Options).</summary>
        public Func<EditorWindow> NewEditor;
        Window _preview;                // the live preview window (a HelpWindow or a RichPreviewWindow), or null
        /// <summary>The preview is a RichMemo page (RichPreviewWindow: lighter, tables do not wrap, no images) instead of the help viewer.</summary>
        public bool RichPreview = true;
        EditorWindow _mdSource;         // the editor the preview shows, or null
        bool _mdOnly;                   // the preview stands in place of its editor

        /// <summary>
        /// Registers view.hex, view.hexinspector, view.mdpreview, view.mdonly and the hex switches hex.unit1/2/4/8 and
        /// hex.endian (called by AddCommands).
        /// </summary>
        void AddViewCommands() {
            App.Command("view.hex", ToggleHex);
            App.Command("view.hexinspector", ToggleInspector);
            App.Command("view.mdpreview", ToggleMarkdownPreview);
            App.Command("view.mdonly", ToggleMarkdownOnly);
            App.Command("view.richpreview", delegate() {
                RichPreview = !RichPreview;
                if (PreviewOpen() && _mdSource != null && App.Windows.Contains(_mdSource)) {
                    ShowMarkdownPreview(_mdSource);
                }
            });
            int[] units = { 1, 2, 4, 8 };
            for (int i = 0; i < units.Length; i++) {
                int u = units[i];
                App.Command("hex.unit" + u, delegate() {
                    HexView h = App.ActiveWindow as HexView;
                    if (h != null) {
                        h.SetUnit(u, h.BigEndian);
                    }
                });
            }
            App.Command("hex.endian", delegate() {
                HexView h = App.ActiveWindow as HexView;
                if (h != null) {
                    h.SetUnit(h.Unit, !h.BigEndian);
                }
            });
        }

        /// <summary>Adds the entries for hex view, inspector and Markdown preview to a menu (ViewItems does).</summary>
        void ViewModeItems(Menu m) {
            m.Add("He~x~ view", "", "view.hex", "The bytes of the active text in a hex view in its place; again goes back to the text")
                .When(delegate() { return App.ActiveWindow is HexView || App.ActiveWindow is EditorWindow; }, "No file is open")
                .Check(delegate() { return App.ActiveWindow is HexView; })
                .Add("Hex ins~p~ector", "", "view.hexinspector", "What the bytes at the hex cursor mean: numbers, times, text").Check(delegate() { return App.PanelShown(Inspector); })
                .Add("Mar~k~down preview", "", "view.mdpreview", "The active Markdown text rendered beside it; it follows the typing")
                .When(HasEditor, "No file is open")
                .Check(delegate() { return PreviewOpen(); })
                .Add("Markdown page onl~y~", "", "view.mdonly", "Only the rendered page in place of the Markdown text; again for the text")
                .When(HasEditor, "No file is open")
                .Check(delegate() { return _mdOnly && PreviewOpen(); })
                .Add("Rich ~t~ext preview", "", "view.richpreview", "Show the Markdown page with the rich text control (lighter: tables do not wrap, no images) instead of the help viewer")
                .Check(delegate() { return RichPreview; });
        }

        /// <summary>Opens a file: a binary one (HexView.LooksBinary) in a hex view, else nothing happens and the result is null.</summary>
        public HexView OpenBinary(string path) {
            string full = Path.GetFullPath(path);
            return File.Exists(full) && HexView.LooksBinary(full) ? OpenHex(full) : null;
        }

        /// <summary>Opens a file in a hex view tab (or brings its hex view to the front); null with a message box when it cannot be read.</summary>
        public HexView OpenHex(string path) {
            string full = Path.GetFullPath(path);
            for (int i = 0; i < App.Windows.Count; i++) {
                HexView h = App.Windows[i] as HexView;
                if (h != null && h.FileName != null && string.Equals(h.FileName, full, StringComparison.Ordinal)) {
                    App.Activate(h);
                    return h;
                }
            }
            HexView w = new HexView(App);
            try {
                w.Load(full);
            } catch (IOException ex) {
                App.MessageBox("Hex view", "Cannot read " + full + ":\n" + ex.Message, "O~K~");
                return null;
            } catch (UnauthorizedAccessException ex) {
                App.MessageBox("Hex view", "Cannot read " + full + ":\n" + ex.Message, "O~K~");
                return null;
            }
            w.TabTitle = Path.GetFileName(full);
            App.AddWindow(w);
            App.DockWindow(w, DockSite.Editor, App.ActiveWindow != null && App.ActiveWindow.Dock == DockSite.Editor ? App.EditorGroupOf(App.ActiveWindow) : 0);
            App.Activate(w);
            return w;
        }

        /// <summary>
        /// Saves the active hex view (asks for a name when it has none or ask is set); true when the active window is
        /// a hex view, so the program's Save does not save a text instead.
        /// </summary>
        public bool SaveHex(bool ask) {
            HexView h = App.ActiveWindow as HexView;
            if (h == null) {
                return false;
            }
            if (ask || h.FileName == null) {
                string f = FileDialog.Ask(App, "Save Bytes As", "*", true, null, h.FileName ?? "untitled.bin", false);
                if (f == null) {
                    return true;
                }
                h.FileName = Path.GetFullPath(f);
                h.UpdateTitle();
                h.TabTitle = Path.GetFileName(h.FileName);
            }
            if (h.Save()) {
                App.Message = "Saved " + h.Data.Count + " bytes to " + h.FileName;
                if (h.Source != null && App.Windows.Contains(h.Source) && h.FileName == h.Source.FileName) {
                    // the text under the view now has the file's bytes
                    h.Source.SetText(h.Text());
                    h.Source.Modified = false;
                }
            }
            return true;
        }

        /// <summary>View &gt; Hex view: the active text as bytes in a hex view in its place; in a hex view back to the text.</summary>
        public void ToggleHex() {
            HexView h = App.ActiveWindow as HexView;
            if (h != null) {
                HexBack(h);
                return;
            }
            EditorWindow e = App.ActiveWindow as EditorWindow;
            if (e == null) {
                App.Message = "Hex view: activate an editor first";
                return;
            }
            HexView w = new HexView(App);
            w.LoadText(e);
            w.TabTitle = e.TabTitle ?? e.Title;
            // the editor stays open as the tab behind the hex view
            w.Bounds = e.Bounds;
            App.AddWindow(w);
            if (e.Dock == DockSite.Editor) {
                App.DockWindow(w, DockSite.Editor, App.EditorGroupOf(e));
            }
            App.Activate(w);
        }

        /// <summary>From a hex view back to text: its editor again (with the changed bytes), or the file opened as text.</summary>
        void HexBack(HexView h) {
            EditorWindow e = h.Source;
            if (e != null && App.Windows.Contains(e)) {
                if (h.Modified) {
                    e.SetText(h.Text());
                    e.Modified = true;
                }
                h.Modified = false;
                App.CloseWindow(h);
                App.Activate(e);
                return;
            }
            if (h.FileName == null) {
                App.Message = "These bytes have no file: save them first (Save as)";
                return;
            }
            if (h.Modified) {
                int r = App.MessageBox("Unsaved changes", "Save the changes to " + Path.GetFileName(h.FileName) + " before showing it as text?", "~S~ave", "~D~on't save", "Cancel");
                if (r == 2 || r < 0 || r == 0 && !h.Save()) {
                    return;
                }
                h.Modified = false;
            }
            string f = h.FileName;
            Rect b = h.Bounds;
            DockSite dock = h.Dock;
            int g = dock == DockSite.Editor ? App.EditorGroupOf(h) : 0;
            EditorWindow t = NewEditor != null ? NewEditor() : new EditorWindow(App, Options);
            try {
                t.Load(f);
            } catch (IOException ex) {
                App.MessageBox("Open", "Cannot read " + f + ":\n" + ex.Message, "O~K~");
                return;
            } catch (UnauthorizedAccessException ex) {
                App.MessageBox("Open", "Cannot read " + f + ":\n" + ex.Message, "O~K~");
                return;
            }
            App.CloseWindow(h);
            t.TabTitle = Path.GetFileName(f);
            t.Kind = Languages.Guess(f, t.Lines);
            t.Bounds = b;
            App.AddWindow(t);
            if (dock == DockSite.Editor) {
                App.DockWindow(t, DockSite.Editor, g);
            }
            App.Activate(t);
        }

        /// <summary>View &gt; Hex inspector: shows the inspector at the right (made on first use), or closes it; the hex view keeps the focus.</summary>
        public void ToggleInspector() {
            if (Inspector == null) {
                Inspector = new HexInspector(App);
            }
            Window front = App.ActiveWindow;
            if (App.ToggleSidePanel(Inspector, Outline, Stacked) && front is HexView) {
                App.Activate(front);
            }
        }

        /// <summary>True while a Markdown preview window is open.</summary>
        bool PreviewOpen() {
            return _preview != null && App.Windows.Contains(_preview);
        }

        /// <summary>True while the preview shows this editor's text.</summary>
        public bool PreviewOf(EditorWindow e) {
            return PreviewOpen() && _mdSource == e;
        }

        /// <summary>
        /// View &gt; Markdown preview: shows the active Markdown text rendered beside it, or closes the preview; from
        /// another Markdown editor the preview changes to that text.
        /// </summary>
        public void ToggleMarkdownPreview() {
            EditorWindow other = App.ActiveWindow as EditorWindow;
            if (other != null && other != _mdSource && PreviewOpen()) {
                ShowMarkdownPreview(other);
                return;
            }
            if (PreviewOpen()) {
                App.CloseWindow(_preview);
                _preview = null;
                _mdOnly = false;
                return;
            }
            EditorWindow e = App.ActiveWindow as EditorWindow;
            if (e == null) {
                App.Message = "Markdown preview: activate an editor first";
                return;
            }
            ShowMarkdownPreview(e);
        }

        /// <summary>View &gt; Markdown page only: the rendered page in place of the text; again shows the text with the preview beside it.</summary>
        public void ToggleMarkdownOnly() {
            if (_mdOnly && PreviewOpen() && _mdSource != null && App.Windows.Contains(_mdSource)) {
                _mdOnly = false;
                App.DockWindow(_preview, DockSite.Editor, App.EditorGroupOf(_mdSource) + 1);
                App.CompactGroups();
                App.Activate(_mdSource);
                return;
            }
            EditorWindow e = App.ActiveWindow as EditorWindow;
            if (e == null && App.ActiveWindow == _preview && _mdSource != null && App.Windows.Contains(_mdSource)) {
                e = _mdSource;
            }
            if (e == null) {
                App.Message = "Markdown page only: activate an editor first";
                return;
            }
            ShowMarkdownPreview(e);
            _mdOnly = true;
            App.DockWindow(_preview, DockSite.Editor, App.EditorGroupOf(e));
            App.CompactGroups();
            App.Activate(_preview);
        }

        /// <summary>Opens (or reuses) the preview window for an editor, in a new group to its right; it follows the editor's text.</summary>
        void ShowMarkdownPreview(EditorWindow e) {
            string id = "preview:" + (e.FileName ?? "noname");
            string title = e.FileName != null ? Path.GetFileName(e.FileName) : (e.TabTitle ?? "untitled.md");
            if (RichPreview) {
                ShowRichPreview(e, title);
                return;
            }
            if (_preview is RichPreviewWindow) {
                App.CloseWindow(_preview);          // the kind of preview was switched
                _preview = null;
            }
            HelpTopic topic = Help.AddText(id, title, e.GetText());
            topic.BaseDir = e.FileName != null ? Path.GetDirectoryName(e.FileName) : Directory.GetCurrentDirectory();
            topic.SourcePath = e.FileName;
            bool fresh = !PreviewOpen();
            if (fresh) {
                HelpWindow hw = new HelpWindow(App, Help);
                _preview = hw;
                hw.External = delegate(string url) { App.Message = url; };
                hw.OpenFile = delegate(string path, int line) {
                    EditorWindow o = OpenPath != null ? OpenPath(path) : null;
                    if (o == null) {
                        App.Message = path;
                    } else if (line > 0) {
                        o.MoveTo(line - 1, 0, false);
                    }
                };
                hw.TitlePrefix = "Preview - ";
                hw.EditSource = delegate(string path) {
                    EditorWindow o = OpenPath != null ? OpenPath(path) : null;
                    if (o != null) {
                        ShowMarkdownPreview(o);
                    }
                };
                Rect d = App.DesktopArea;
                _preview.Bounds = new Rect(d.X + d.W / 2, d.Y, d.W - d.W / 2, d.H);
            }
            EditorWindow src = e;
            _mdSource = e;
            ((HelpWindow)_preview).Preview(topic, delegate() { return App.Windows.Contains(src) ? src.GetText() : null; });
            _preview.Title = "Preview - " + title;
            _preview.TabTitle = "Preview " + title;
            _mdOnly = false;
            if (fresh) {
                App.AddWindow(_preview);
            }
            if (fresh || _preview.Dock == DockSite.Editor && App.EditorGroupOf(_preview) == App.EditorGroupOf(e)) {
                App.DockWindow(_preview, DockSite.Editor, App.EditorGroupOf(e) + 1);
                App.CompactGroups();
            }
            App.Activate(e);
        }

        /// <summary>The RichMemo flavour of ShowMarkdownPreview.</summary>
        void ShowRichPreview(EditorWindow e, string title) {
            if (_preview != null && !(_preview is RichPreviewWindow) && PreviewOpen()) {
                App.CloseWindow(_preview);          // the kind of preview was switched
                _preview = null;
            }
            bool fresh = !PreviewOpen();
            RichPreviewWindow rp = fresh ? new RichPreviewWindow(App, "Preview - " + title) : (RichPreviewWindow)_preview;
            if (fresh) {
                _preview = rp;
                rp.External = delegate(string url) { App.Message = url; };
                rp.OpenFile = delegate(string path) {
                    EditorWindow o = OpenPath != null ? OpenPath(path) : null;
                    if (o == null) {
                        App.Message = path;
                    }
                };
                Rect d = App.DesktopArea;
                rp.Bounds = new Rect(d.X + d.W / 2, d.Y, d.W - d.W / 2, d.H);
            }
            EditorWindow src = e;
            _mdSource = e;
            rp.Show(e.GetText(), delegate() { return App.Windows.Contains(src) ? src.GetText() : null; }, e.FileName != null ? Path.GetDirectoryName(e.FileName) : Directory.GetCurrentDirectory());
            rp.Title = "Preview - " + title;
            rp.TabTitle = "Preview " + title;
            _mdOnly = false;
            if (fresh) {
                App.AddWindow(rp);
            }
            if (fresh || rp.Dock == DockSite.Editor && App.EditorGroupOf(rp) == App.EditorGroupOf(e)) {
                App.DockWindow(rp, DockSite.Editor, App.EditorGroupOf(e) + 1);
                App.CompactGroups();
            }
            App.Activate(e);
        }

        /// <summary>The switch buttons the kit adds to a tab row: Markdown preview for Markdown editors, unit, byte order, inspector and back for hex views.</summary>
        public List<TitleButton> ViewButtons(Window w) {
            List<TitleButton> list = new List<TitleButton>();
            EditorWindow e = w as EditorWindow;
            if (e != null && e.Language == Lang.Markdown) {
                list.Add(Button('▤', 'P', "Markdown preview on/off (View > Markdown preview)", "view.mdpreview", delegate() { return PreviewOf(e); }));
                list.Add(Button('≣', 'V', "only the rendered page (View > Markdown page only)", "view.mdonly", null));
            }
            HexView hx = w as HexView;
            if (hx != null) {
                list.Add(Button('1', '1', "8-bit bytes", "hex.unit1", delegate() { return hx.Unit == 1; }));
                list.Add(Button('2', '2', "16-bit values", "hex.unit2", delegate() { return hx.Unit == 2; }));
                list.Add(Button('4', '4', "32-bit values", "hex.unit4", delegate() { return hx.Unit == 4; }));
                list.Add(Button('8', '8', "64-bit values", "hex.unit8", delegate() { return hx.Unit == 8; }));
                list.Add(Button('⇅', 'E', "byte order of the values: big endian on, little endian off", "hex.endian", delegate() { return hx.BigEndian; }));
                list.Add(Button('ⓘ', 'i', "the data inspector at the right (View > Hex inspector)", "view.hexinspector", delegate() { return App.PanelShown(Inspector); }));
                list.Add(Button('⬡', 'X', "back to the text (View > Hex view)", "view.hex", delegate() { return true; }));
            }
            if (w == _preview && PreviewOpen()) {
                list.Add(Button('≣', 'V', _mdOnly ? "back to the Markdown text with the preview beside it" : "only the rendered page (View > Markdown page only)", "view.mdonly", delegate() { return _mdOnly; }));
            }
            return list;
        }

        /// <summary>A tab row button that runs a command.</summary>
        TitleButton Button(char icon, char ascii, string hint, string command, Func<bool> on) {
            return new TitleButton(icon, ascii, hint, delegate() { App.Execute(command); }, on);
        }
    }
}
