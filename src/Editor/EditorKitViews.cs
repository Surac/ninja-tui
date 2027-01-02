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
        public HelpSystem Help { get; set; } = new HelpSystem();
        /// <summary>The data inspector of the hex views (made on first use; null before).</summary>
        public HexInspector Inspector { get; set; }
        /// <summary>Opens a file in an editor tab and returns it (links in the Markdown preview, Ctrl+E on it); null: links only show their target.</summary>
        public Func<string, EditorWindow> OpenPath { get; set; }
        /// <summary>Makes the editor that takes a hex view's place when it goes back to text (null: a plain EditorWindow with Options).</summary>
        public Func<EditorWindow> NewEditor { get; set; }
        MarkdownWindow _preview;            // the live preview window, or null
        EditorWindow _mdSource;         // the editor the preview shows, or null
        bool _mdOnly;                   // the preview stands in place of its editor

        /// <summary>
        /// Registers view.hex, view.hexinspector, view.mdpreview, view.mdonly and the hex switches hex.unit1/2/4/8 and
        /// hex.endian (called by AddCommands).
        /// </summary>
        void AddViewCommands() {
            HexCommands hex = Hex;             // registers view.hex, hex.unit1/2/4/8 and hex.endian
            App.Command("view.hexinspector", ToggleInspector);
            App.Command("view.mdpreview", ToggleMarkdownPreview);
            App.Command("view.mdonly", ToggleMarkdownOnly);
        }

        /// <summary>Adds the entries for hex view, inspector and Markdown preview to a menu (ViewItems does).</summary>
        void ViewModeItems(Menu m) {
            m.Add("He~x~ View", "", "view.hex", "The bytes of the active text in a hex view in its place; again goes back to the text")
                .When(delegate() { return App.ActiveWindow is HexWindow || App.ActiveWindow is EditorWindow; }, "No file is open")
                .Check(delegate() { return App.ActiveWindow is HexWindow; })
                .Add("Hex Ins~p~ector", "", "view.hexinspector", "What the bytes at the hex cursor mean: numbers, times, text").Check(delegate() { return App.PanelShown(Inspector); })
                .Separator()
                .Add("Mar~k~down Preview", "", "view.mdpreview", "The active Markdown text rendered beside it; it follows the typing")
                .When(HasEditor, "No file is open")
                .Check(delegate() { return PreviewOpen(); })
                .Add("Markdown Page Onl~y~", "", "view.mdonly", "Only the rendered page in place of the Markdown text; again for the text")
                .When(HasEditor, "No file is open")
                .Check(delegate() { return _mdOnly && PreviewOpen(); });
        }

        /// <summary>The hex view's commands (EditorKit uses them; a program without a kit makes its own HexCommands).</summary>
        public HexCommands Hex {
            get {
                if (_hex == null) {
                    _hex = new HexCommands(App, delegate() { return NewEditor != null ? NewEditor() : new EditorWindow(App, Options); });
                }
                return _hex;
            }
        }
        HexCommands _hex;

        /// <summary>Opens a file: a binary one (HexCommands.LooksBinary) in a hex view, else nothing happens and the result is null.</summary>
        public HexWindow OpenBinary(string path) {
            return Hex.OpenBinary(path);
        }

        /// <summary>Opens a file in a hex view (HexCommands.Open).</summary>
        public HexWindow OpenHex(string path) {
            return Hex.Open(path);
        }

        /// <summary>Saves the active hex view (HexCommands.Save).</summary>
        public bool SaveHex(bool ask) {
            return Hex.Save(ask);
        }

        /// <summary>View &gt; Hex view (HexCommands.Toggle).</summary>
        public void ToggleHex() {
            Hex.Toggle();
        }
        /// <summary>View &gt; Hex inspector: shows the inspector at the right (made on first use), or closes it; the hex view keeps the focus.</summary>
        public void ToggleInspector() {
            if (Inspector == null) {
                Inspector = new HexInspector(App);
            }
            Window front = App.ActiveWindow;
            if (App.ToggleSidePanel(Inspector, Outline, Stacked) && front is HexWindow) {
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
            string id = "preview:" + (e.Current.FileName ?? "noname");
            string title = e.Current.FileName != null ? Path.GetFileName(e.Current.FileName) : (e.TabTitle ?? "untitled.md");
            HelpTopic topic = Help.AddText(id, title, e.Current.GetText());
            topic.BaseDir = e.Current.FileName != null ? Path.GetDirectoryName(e.Current.FileName) : Directory.GetCurrentDirectory();
            topic.SourcePath = e.Current.FileName;
            bool fresh = !PreviewOpen();
            if (fresh) {
                MarkdownWindow hw = new MarkdownWindow(App);
                _preview = hw;
                hw.View.External = delegate(string url) { App.Message = url; };
                hw.View.OpenFile = delegate(string path, int line) {
                    EditorWindow o = OpenPath != null ? OpenPath(path) : null;
                    if (o == null) {
                        App.Message = path;
                    } else if (line > 0) {
                        o.Current.MoveTo(line - 1, 0, false);
                    }
                };
                hw.TitlePrefix = "Preview - ";
                hw.View.EditSource = delegate(string path) {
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
            _preview.Current.ShowLive(topic, delegate() { return App.Windows.Contains(src) ? src.Current.GetText() : null; });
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

        /// <summary>The switch buttons the kit adds to a tab row: Markdown preview for Markdown editors, unit, byte order, inspector and back for hex views.</summary>
        public List<TitleButton> ViewButtons(Window w) {
            List<TitleButton> list = new List<TitleButton>();
            EditorWindow e = w as EditorWindow;
            if (e != null && e.Current.Language == Lang.Markdown) {
                list.Add(Button('▤', 'P', "Markdown preview on/off (View > Markdown Preview)", "view.mdpreview", delegate() { return PreviewOf(e); }));
                list.Add(Button('≣', 'V', "only the rendered page (View > Markdown Page Only)", "view.mdonly", null));
            }
            HexWindow hx = w as HexWindow;
            if (hx != null) {
                list.Add(Button('1', '1', "8-bit bytes", "hex.unit1", delegate() { return hx.Current.Unit == 1; }));
                list.Add(Button('2', '2', "16-bit values", "hex.unit2", delegate() { return hx.Current.Unit == 2; }));
                list.Add(Button('4', '4', "32-bit values", "hex.unit4", delegate() { return hx.Current.Unit == 4; }));
                list.Add(Button('8', '8', "64-bit values", "hex.unit8", delegate() { return hx.Current.Unit == 8; }));
                list.Add(Button('⇅', 'E', "byte order of the values: big endian on, little endian off", "hex.endian", delegate() { return hx.Current.BigEndian; }));
                list.Add(Button('ⓘ', 'i', "the data inspector at the right (View > Hex Inspector)", "view.hexinspector", delegate() { return App.PanelShown(Inspector); }));
                list.Add(Button('⬡', 'X', "back to the text (View > Hex View)", "view.hex", delegate() { return true; }));
            }
            if (w == _preview && PreviewOpen()) {
                list.Add(Button('≣', 'V', _mdOnly ? "back to the Markdown text with the preview beside it" : "only the rendered page (View > Markdown Page Only)", "view.mdonly", delegate() { return _mdOnly; }));
            }
            return list;
        }

        /// <summary>A tab row button that runs a command.</summary>
        TitleButton Button(char icon, char ascii, string hint, string command, Func<bool> on) {
            return new TitleButton(icon, ascii, hint, delegate() { App.Execute(command); }, on);
        }
    }
}
