// Two views of one document side by side or one above the other, with a divider the mouse drags. The first view makes
// the second one of the same content (ISplittable); each view keeps its own cursor and scroll position, and keys go to
// the one clicked last. A window with a document view in it offers the split through ISplitView.
using System;

namespace NjTui {

    /// <summary>How a SplitBox is divided.</summary>
    public enum ViewSplit {
        /// <summary>One view.</summary>
        None,
        /// <summary>Two views side by side.</summary>
        Columns,
        /// <summary>Two views one above the other.</summary>
        Rows
    }

    /// <summary>A control that can show its content a second time: what a SplitBox splits.</summary>
    public interface ISplittable {
        /// <summary>Another view of the same content, with a cursor and scroll position of its own.</summary>
        Control NewView();

        /// <summary>
        /// Called on each view before it is drawn or gets input: takes over what the program set on the first view and
        /// keeps its cursor inside the content another view may have shortened.
        /// </summary>
        void SyncView(Control first);

        /// <summary>The keys go to the other view now.</summary>
        void LeaveView();
    }

    /// <summary>A window whose document view can be split; the workbench offers the commands for it.</summary>
    public interface ISplitView {
        /// <summary>The box that holds the view or views.</summary>
        SplitBox Splitter { get; }
    }

    /// <summary>A control that shows one document view, or two of them with a movable divider.</summary>
    public sealed class SplitBox : Control {
        const double MinShare = 0.1;

        readonly Control _first;
        Control _second;
        ViewSplit _split;
        double _at = 0.5;               // the share of the first view
        int _current;                   // 0 first, 1 second: where the keys go
        bool _dragging;

        /// <summary>A box around a view (a control).</summary>
        public SplitBox(ISplittable first) {
            _first = (Control)first;
            _first.FocusRule = delegate() { return Focused && _current == 0; };
        }

        /// <summary>One view, or two side by side or one above the other.</summary>
        public ViewSplit Split {
            get { return _split; }
            set {
                if (value == _split) {
                    return;
                }
                if (value != ViewSplit.None && _second == null) {
                    _second = ((ISplittable)_first).NewView();
                    _second.FocusRule = delegate() { return Focused && _current == 1; };
                }
                _split = value;
                if (value == ViewSplit.None) {
                    Use(0);
                }
                Arrange();
                if (SplitChanged != null) {
                    SplitChanged();
                }
            }
        }

        /// <summary>The share of the first view (0.1 to 0.9), as the divider stands.</summary>
        public double At {
            get { return _at; }
            set {
                double at = Math.Max(MinShare, Math.Min(1 - MinShare, value));
                if (at == _at) {
                    return;
                }
                _at = at;
                Arrange();
                if (SplitChanged != null) {
                    SplitChanged();
                }
            }
        }

        /// <summary>The view that has the keys: what the program's commands work on.</summary>
        public Control Current {
            get { return _current == 1 ? _second : _first; }
        }

        /// <summary>The first view.</summary>
        public Control First {
            get { return _first; }
        }

        /// <summary>The second view (null until the box was split once).</summary>
        public Control Second {
            get { return _second; }
        }

        /// <summary>Another view took the keys.</summary>
        public event Action CurrentChanged;

        /// <summary>The box was split or joined, or the divider moved.</summary>
        public event Action SplitChanged;

        /// <summary>Gives the keys to a view.</summary>
        void Use(int view) {
            if (view != _current) {
                ((ISplittable)Current).LeaveView();
                _current = view;
                if (CurrentChanged != null) {
                    CurrentChanged();
                }
            }
        }

        /// <summary>The column or row of the divider.</summary>
        int Divider() {
            int all = _split == ViewSplit.Columns ? Bounds.W : Bounds.H;
            int at = (int)Math.Round(all * _at);
            return Math.Max(1, Math.Min(all - 2, at));
        }

        /// <summary>Gives the views their places inside the box as it is now.</summary>
        public void Arrange() {
            Rect r = Bounds;
            Rect a = r;
            Rect b = r;
            if (_split == ViewSplit.Columns) {
                int d = Divider();
                a = new Rect(r.X, r.Y, d, r.H);
                b = new Rect(r.X + d + 1, r.Y, Math.Max(0, r.W - d - 1), r.H);
            } else if (_split == ViewSplit.Rows) {
                int d = Divider();
                a = new Rect(r.X, r.Y, r.W, d);
                b = new Rect(r.X, r.Y + d + 1, r.W, Math.Max(0, r.H - d - 1));
            }
            Place(_first, a);
            if (_second != null && _split != ViewSplit.None) {
                Place(_second, b);
            }
        }

        /// <summary>One view into a rectangle, with this box's owner.</summary>
        void Place(Control c, Rect r) {
            c.App = App;
            c.Host = Host;
            c.Parent = Parent;
            c.Width = r.W;
            c.Height = r.H;
            c.Bounds = r;
            ((ISplittable)c).SyncView(_first);
        }

        /// <summary>True when a screen cell belongs to the second view.</summary>
        bool OverSecond(int x, int y) {
            return _split != ViewSplit.None && _second.Bounds.Contains(x, y);
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Arrange();
            _first.DrawState(s);
            if (_split == ViewSplit.None) {
                return;
            }
            _second.DrawState(s);
            byte a = Host != null ? Host.FrameIdleAttr : App.Theme.DialogFrame;
            if (_split == ViewSplit.Columns) {
                for (int y = 0; y < Bounds.H; y++) {
                    s.Put(Bounds.X + Divider(), Bounds.Y + y, s.Ascii ? '|' : '│', a);
                }
            } else {
                for (int x = 0; x < Bounds.W; x++) {
                    s.Put(Bounds.X + x, Bounds.Y + Divider(), s.Ascii ? '-' : '─', a);
                }
            }
        }

        /// <inheritdoc/>
        public override void OnKeyUp(KeyEvent e) {
            Arrange();
            Current.OnKeyUp(e);
        }

        /// <inheritdoc/>
        public override bool OnKey(KeyEvent e) {
            Arrange();
            return Current.OnKey(e);
        }

        /// <summary>A click gives the keys to the view under the pointer; the divider is dragged; the rest goes to the views.</summary>
        public override bool OnMouse(KeyEvent e) {
            Arrange();
            if (_dragging) {
                if (e.Mouse == MouseKind.Release) {
                    _dragging = false;
                    if (App.Capture == this) {
                        App.Capture = null;
                    }
                } else if (e.Mouse == MouseKind.Drag) {
                    int all = _split == ViewSplit.Columns ? Bounds.W : Bounds.H;
                    int at = _split == ViewSplit.Columns ? e.X - Bounds.X : e.Y - Bounds.Y;
                    At = all > 0 ? (double)at / all : _at;
                }
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 0 && _split != ViewSplit.None && Bounds.Contains(e.X, e.Y)) {
                int at = _split == ViewSplit.Columns ? e.X - Bounds.X : e.Y - Bounds.Y;
                if (at == Divider()) {
                    _dragging = true;
                    App.Capture = this;
                    return true;
                }
            }
            bool second = OverSecond(e.X, e.Y);
            if (e.Mouse == MouseKind.Press && (second || _first.Bounds.Contains(e.X, e.Y))) {
                Use(second ? 1 : 0);
            }
            return (second ? _second : _first).OnMouse(e);
        }

        /// <inheritdoc/>
        public override Menu MenuAt(int x, int y) {
            Arrange();
            bool second = OverSecond(x, y);
            if (second || _first.Bounds.Contains(x, y)) {
                Use(second ? 1 : 0);
            }
            return (second ? _second : _first).MenuAt(x, y);
        }
    }
}
