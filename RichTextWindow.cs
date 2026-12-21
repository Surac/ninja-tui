// A window that edits a rich text document: a RichMemo that fills the pane, Markdown files in and out, a right click
// menu with the formatting commands, and the usual questions about unsaved changes when it closes.
using System;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A pane with a RichMemo as a document editor; the file is Markdown at the memo's level.</summary>
    public class RichTextWindow : DockingPane {
        /// <summary>The editing control that fills the pane.</summary>
        public readonly RichMemo Memo = new RichMemo(1, 1, 1, 1);
        /// <summary>The file the text was loaded from or saved to (null: none yet).</summary>
        public string FileName;
        /// <summary>The text changed since it was loaded or saved.</summary>
        public bool Modified;

        /// <summary>A rich text editor with a title; features says what it knows.</summary>
        public RichTextWindow(UiApp app, string title, RichFeatures features) : base(app, title, 1, 1) {
            Site = DockSite.Editor;
            Memo.Features = features;
            Memo.Bar = RichBar.Bottom;
            Memo.Anchors = Anchor.All;
            Memo.Changed = delegate() { Modified = true; };
            Add(Memo);
        }

        /// <summary>Loads a Markdown file (UTF-8).</summary>
        public void Load(string path) {
            Memo.SetMarkdown(File.ReadAllText(path, Encoding.UTF8));
            FileName = Path.GetFullPath(path);
            Modified = false;
        }

        /// <summary>Saves the text as a Markdown file (UTF-8, line feeds); false when the write failed (the user has been told).</summary>
        public bool Save(string path) {
            try {
                FileGuard.Check(path);
                File.WriteAllText(path, Memo.ToMarkdown() + "\n", new UTF8Encoding(false));
            } catch (IOException ex) {
                App.MessageBox("Save", "Cannot write " + path + ":\n" + ex.Message, "O~K~");
                return false;
            } catch (UnauthorizedAccessException ex) {
                App.MessageBox("Save", "Cannot write " + path + ":\n" + ex.Message, "O~K~");
                return false;
            }
            FileName = Path.GetFullPath(path);
            Title = Path.GetFileName(path);
            TabTitle = Title;
            Modified = false;
            return true;
        }

        /// <summary>Saves under the current name, or asks for one; false when cancelled or failed.</summary>
        public bool SaveOrAsk(bool asName) {
            string f = FileName;
            if (asName || f == null) {
                f = FileDialog.Ask(App, "Save Rich Text As", "*.md", true, FileName != null ? Path.GetDirectoryName(FileName) : null);
                if (f == null) {
                    return false;
                }
            }
            return Save(f);
        }

        /// <summary>Asks to save a changed text before the window closes.</summary>
        public override bool CanClose() {
            if (!Modified) {
                return true;
            }
            int r = App.MessageBox("Rich text", Title + " has changes that are not saved.", "~S~ave", "~D~iscard", "Cancel");
            if (r == 0) {
                return SaveOrAsk(false);
            }
            return r == 1;
        }

        /// <summary>The formatting commands as a menu (right click; a program can add it to its Format menu).</summary>
        public Menu FormatMenu() {
            Menu m = new Menu("Format");
            Entry(m, "~B~old", "Alt+B", delegate() { Memo.ToggleBold(); });
            Entry(m, "~I~talic", "Alt+I", delegate() { Memo.ToggleItalic(); });
            Entry(m, "~U~nderline", "Alt+U", delegate() { Memo.ToggleUnderline(); });
            Entry(m, "~C~olor...", "Alt+R", delegate() {
                int rgb = ColorDialog.Ask(App, "Text color", 0xFFFFFF);
                if (rgb >= 0) {
                    Memo.SetColor(rgb);
                }
            });
            Entry(m, "~L~ink...", "Alt+K", delegate() {
                string url = App.InputBox("Link", "~A~ddress (empty: no link)", Memo.LinkAtCaret() ?? "");
                if (url != null) {
                    Memo.SetLink(url.Trim());
                }
            });
            m.Separator();
            Entry(m, "~B~ullet list", "Alt+N", delegate() { Memo.ToggleBullet(); });
            Entry(m, "~N~umbered list", "Alt+L", delegate() { Memo.ToggleNumbered(); });
            Entry(m, "Insert ~t~able", "Alt+T", delegate() { Memo.InsertTable(2, 2); });
            Entry(m, "~A~lign table", "Alt+A", delegate() { Memo.AlignTable(); });
            return m;
        }

        /// <summary>Adds a menu entry: its text, its key (shown only), what it does.</summary>
        static void Entry(Menu m, string text, string keys, Action run) {
            m.Add(text, keys, null, "");
            m.All[m.All.Count - 1].Run = run;
        }

        /// <summary>Right click: the formatting commands.</summary>
        public override Menu ContextMenu(int x, int y) {
            return Inner.Contains(x, y) ? FormatMenu() : null;
        }
    }
}
