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
        public RichMemo Current {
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
