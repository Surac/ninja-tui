// Split views for a window that draws its document itself: the window keeps one set of scroll and cursor fields, and
// PaneViews swaps the numbers of the two views in and out of them around drawing and input.
using System;

namespace NjTui {

    /// <summary>What a window that draws its document itself gives PaneViews.</summary>
    public interface IPaneContent {
        /// <summary>The numbers that differ from view to view (scroll position, cursor) as the window holds them now.</summary>
        int[] SaveView();

        /// <summary>Takes such numbers into the window.</summary>
        void LoadView(int[] view);

        /// <summary>Draws the document into PaneViews.Area with the numbers the window holds now.</summary>
        void PaintPane(Screen s);
    }

    /// <summary>One of the views: a rectangle and the numbers it had when the keys left it.</summary>
    public sealed class ViewPane : Control, ISplittable {
        readonly PaneViews _views;
        internal int[] View;

        /// <summary>A view of a window's document.</summary>
        internal ViewPane(PaneViews views) {
            _views = views;
        }

        /// <inheritdoc/>
        public Control NewView() {
            ViewPane second = new ViewPane(_views);
            second.View = _views.Content.SaveView();
            return second;
        }

        /// <inheritdoc/>
        public void SyncView(Control first) {
        }

        /// <inheritdoc/>
        public void LeaveView() {
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            _views.Paint(this, s);
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            return false;                           // the window handles the mouse on the view that has the keys
        }
    }

    /// <summary>The split box of a window that draws its document itself.</summary>
    public sealed class PaneViews {
        /// <summary>The box that splits.</summary>
        public readonly SplitBox Box;
        internal readonly IPaneContent Content;
        ViewPane _shown;                            // the view whose numbers the window holds
        ViewPane _drawing;                          // the view being drawn or wheeled (null: the one with the keys)

        /// <summary>One view of a window's document to begin with.</summary>
        public PaneViews(IPaneContent content) {
            Content = content;
            _shown = new ViewPane(this);
            Box = new SplitBox(_shown);
            Box.CurrentChanged += Swap;
        }

        /// <summary>Lays the box into a rectangle of the window.</summary>
        public SplitBox Lay(Window host, UiApp app, Rect r) {
            Box.App = app;
            Box.Host = host;
            Box.Bounds = r;
            Box.Arrange();
            return Box;
        }

        /// <summary>The rectangle the window's document code works in.</summary>
        public Rect Area {
            get { return (_drawing ?? _shown).Bounds; }
        }

        /// <summary>True while the view with the keys is worked on.</summary>
        public bool Current {
            get { return _drawing == null; }
        }

        /// <summary>The view with the keys, as a number (0 or 1).</summary>
        public int Index {
            get { return (_drawing ?? _shown) == Box.First ? 0 : 1; }
        }

        /// <summary>The keys went to the other view: its numbers come into the window.</summary>
        void Swap() {
            _shown.View = Content.SaveView();
            _shown = (ViewPane)Box.Current;
            Content.LoadView(_shown.View);
        }

        /// <summary>Draws one view.</summary>
        internal void Paint(ViewPane pane, Screen s) {
            if (pane == _shown) {
                Content.PaintPane(s);
                return;
            }
            int[] keep = Content.SaveView();
            Content.LoadView(pane.View);
            _drawing = pane;
            Content.PaintPane(s);
            pane.View = Content.SaveView();         // drawing may have kept the view inside the document
            _drawing = null;
            Content.LoadView(keep);
        }

        /// <summary>
        /// For the wheel over the view without the keys: its numbers come into the window until Return. False when the
        /// pointer is over the view with the keys (or elsewhere).
        /// </summary>
        public bool Borrow(int x, int y) {
            ViewPane other = (ViewPane)(Box.Current == Box.First ? Box.Second : Box.First);
            if (Box.Split == ViewSplit.None || other == null || !other.Bounds.Contains(x, y)) {
                return false;
            }
            _shown.View = Content.SaveView();
            Content.LoadView(other.View);
            _drawing = other;
            return true;
        }

        /// <summary>Ends Borrow: the view keeps the new numbers, the window has its own again.</summary>
        public void Return() {
            _drawing.View = Content.SaveView();
            _drawing = null;
            Content.LoadView(_shown.View);
        }
    }
}
