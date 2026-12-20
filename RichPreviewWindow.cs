// A page of Markdown shown by a read-only RichMemo: a live preview that follows an edited text, or a file that links lead
// to. The lighter sibling of HelpWindow (no topic list, index, search or images; tables do not wrap).
using System;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A pane that shows Markdown as a page with a read-only RichMemo; links to other Markdown files open in it.</summary>
    public class RichPreviewWindow : DockingPane {
        /// <summary>The page.</summary>
        public readonly RichMemo Memo = new RichMemo(1, 1, 1, 1);
        /// <summary>The current text of an edited Markdown file (null: not live); the page follows it.</summary>
        public Func<string> Source;
        /// <summary>The folder relative links start from.</summary>
        public string BaseDir = "";
        /// <summary>An address on the web was clicked.</summary>
        public Action<string> External;
        /// <summary>A link to a file that is not Markdown was clicked: its path.</summary>
        public Action<string> OpenFile;
        string _shown;                  // the text the page was made from

        /// <summary>A preview with a title.</summary>
        public RichPreviewWindow(UiApp app, string title) : base(app, title, 1, 1) {
            Site = DockSite.Editor;
            Memo.Features = RichFeatures.All;
            Memo.ReadOnly = true;
            Memo.Anchors = Anchor.All;
            Memo.LinkClicked = Follow;
            Add(Memo);
        }

        /// <summary>Shows a text and, when source is not null, follows it as it changes.</summary>
        public void Show(string markdown, Func<string> source, string baseDir) {
            Source = source;
            BaseDir = baseDir ?? "";
            Memo.SetMarkdown(markdown);
            _shown = markdown;
        }

        /// <summary>Follows a link: the web goes to External, a Markdown file (with or without #anchor) opens in this page, any other file to OpenFile.</summary>
        void Follow(string target) {
            if (target.IndexOf("://", StringComparison.Ordinal) > 0 || target.StartsWith("mailto:", StringComparison.Ordinal)) {
                if (External != null) {
                    External(target);
                }
                return;
            }
            string anchor = "";
            int h = target.IndexOf('#');
            if (h >= 0) {
                anchor = target.Substring(h);
                target = target.Substring(0, h);
            }
            string path = Path.GetFullPath(Path.Combine(BaseDir, target));
            if (!File.Exists(path)) {
                App.Message = "Not found: " + target;
                return;
            }
            if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) {
                Show(File.ReadAllText(path, Encoding.UTF8), null, Path.GetDirectoryName(path));
                Title = "Preview - " + Path.GetFileName(path);
                if (anchor.Length > 0) {
                    Memo.GoToAnchor(anchor);
                }
            } else if (OpenFile != null) {
                OpenFile(path);
            }
        }

        /// <inheritdoc/>
        public override void DrawContent(Screen s) {
            if (Source != null) {
                string txt = Source();
                if (txt != null && txt != _shown) {
                    Memo.SetMarkdown(txt);          // the view stays where it was
                    _shown = txt;
                }
            }
            base.DrawContent(s);
        }
    }
}
