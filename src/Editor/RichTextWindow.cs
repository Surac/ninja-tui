// A window around a RichMemo (RichMemo.cs): the memo does the work, the window gives it a pane, the file name as title
// and the right click menu.
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A pane with a RichMemo as a document editor; the file is Markdown at the memo's level.</summary>
    public class RichTextWindow : DockingPane, ISplitView {
        /// <summary>The editing control that fills the pane.</summary>
        public readonly RichMemo Memo = new RichMemo(1, 1, 1, 1);

        /// <summary>The box that holds the memo or, split, two views of the text.</summary>
        public SplitBox Splitter { get; private set; }

        /// <summary>The view with the keys.</summary>
        RichMemo Current {
            get { return (RichMemo)Splitter.Current; }
        }

        /// <summary>A rich text editor with a title; features says what it knows.</summary>
        public RichTextWindow(UiApp app, string title, RichFeatures features) : base(app, title, 1, 1) {
            Site = DockSite.Editor;
            Memo.Features = features;
            Memo.Bar = RichBar.Bottom;
            Memo.Saved += delegate(string path) {
                Title = System.IO.Path.GetFileName(path);
                TabTitle = Title;
            };
            Splitter = new SplitBox(Memo);
            Splitter.Left = Memo.Left;
            Splitter.Top = Memo.Top;
            Splitter.Width = Memo.Width;
            Splitter.Height = Memo.Height;
            Splitter.Anchor = Anchor.All;
            Add(Splitter);
        }

        /// <summary>The file the text was loaded from or saved to (null: none yet).</summary>
        public string FileName {
            get { return Memo.FileName; }
            set { Memo.FileName = value; }
        }

        /// <summary>The text changed since it was loaded or saved.</summary>
        public bool Modified {
            get { return Memo.Modified; }
            set { Memo.Modified = value; }
        }

        /// <summary>Loads a Markdown file (UTF-8).</summary>
        public void Load(string path) {
            Memo.Load(path);
        }

        /// <summary>Saves the text as a Markdown file; false when the write failed.</summary>
        public bool Save(string path) {
            return Current.Save(path);
        }

        /// <summary>Saves under the current name, or asks for one; false when cancelled or failed.</summary>
        public bool SaveOrAsk(bool asName) {
            return Current.SaveOrAsk(asName);
        }

        /// <summary>The formatting commands as a menu.</summary>
        public Menu FormatMenu() {
            return Current.FormatMenu();
        }

        /// <summary>Asks to save a changed text before the window closes.</summary>
        public override bool CanClose() {
            return Memo.AskSave(Title);
        }

        /// <inheritdoc/>
        public override List<StatusItem> FooterKeys() {
            List<StatusItem> k = new List<StatusItem>(App.Status);     // the program's keys, then the window's
            k.Add(new StatusItem("~Ctrl+F~ Find", "key:Ctrl+F"));
            k.Add(new StatusItem("~F3~ Next", "key:F3"));
            return k;
        }

        /// <inheritdoc/>
        public override Menu ContextMenu(int x, int y) {
            Arrange();
            return Inner.Contains(x, y) ? Splitter.MenuAt(x, y) : null;     // the control's menu, as in a dialog
        }
    }
}
