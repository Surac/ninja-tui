// tui-demo --fuzz-model, floating windows: the model knows the stacking order, every rectangle and the zoom state
// after clicks, moves by the title bar and resizing by the corner.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>A few floating windows that the mouse moves, sizes, zooms, raises and closes.</summary>
    sealed class WindowSubject : Subject {
        sealed class State {
            public Window Window;
            public Rect Bounds, Normal;
            public bool Zoomed;
        }

        readonly List<State> _stack = new List<State>();    // the last one is on top
        readonly int _count;
        UiApp _app;

        /// <summary>The number of windows comes from the random source.</summary>
        public WindowSubject(Random r) {
            _count = 1 + r.Next(4);
        }

        public override string Name { get { return "windows"; } }

        public override bool Modal { get { return false; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            app.WindowButtons = null;
            for (int i = 0; i < _count; i++) {
                State s = new State();
                s.Window = new Window();
                s.Window.Title = "Window " + i;
                s.Window.ColorRole = "edit";
                s.Window.UseTheme(app.Theme);
                s.Window.Dockable = false;
                s.Bounds = new Rect(3 + i * 9, 2 + i * 3, 30, 10);
                s.Window.Bounds = s.Bounds;
                app.AddWindow(s.Window);
                _stack.Add(s);
            }
        }

        /// <summary>The rectangle moved and cut so that it stays on the desktop.</summary>
        Rect Kept(int x, int y, int w, int h) {
            Rect d = _app.DesktopArea;
            w = Math.Min(Math.Max(w, 16), d.W);
            h = Math.Min(Math.Max(h, 4), d.H);
            x = Math.Min(Math.Max(x, d.X), d.X + d.W - w);
            y = Math.Min(Math.Max(y, d.Y), d.Y + d.H - h);
            return new Rect(x, y, w, h);
        }

        /// <summary>A move or size change ends the zoomed state; a drag that changes nothing keeps it.</summary>
        static void Put(State s, Rect r) {
            if (r.X != s.Bounds.X || r.Y != s.Bounds.Y || r.W != s.Bounds.W || r.H != s.Bounds.H) {
                s.Bounds = r;
                s.Zoomed = false;
            }
        }

        /// <summary>SGR mouse report.</summary>
        static string Report(int button, int x, int y, bool release) {
            return "\x1b[<" + button + ";" + (x + 1) + ";" + (y + 1) + (release ? "m" : "M");
        }

        public override string Step(Random r, out string what) {
            if (_stack.Count == 0) {
                what = "nothing";
                return "";
            }
            Rect d = _app.DesktopArea;
            State pickedWindow = _stack[r.Next(_stack.Count)];
            Rect b = pickedWindow.Bounds;
            int pick = r.Next(100);
            int x, y;
            if (pick < 35) {                        // the title bar
                x = b.X + r.Next(b.W);
                y = b.Y;
            } else if (pick < 45) {                 // the close and zoom buttons
                x = b.X + b.W - 2 - r.Next(5);
                y = b.Y;
                if (pick < 43) {
                    x = b.X + b.W - 5 + r.Next(2);
                }
            } else if (pick < 75) {                 // the corner
                x = b.X + b.W - 1 - r.Next(2);
                y = b.Y + b.H - 1;
            } else {
                x = d.X + r.Next(d.W);
                y = d.Y + r.Next(d.H);
            }
            State hit = null;
            for (int i = _stack.Count - 1; i >= 0 && hit == null; i--) {
                if (_stack[i].Bounds.Contains(x, y)) {
                    hit = _stack[i];
                }
            }
            string down = Report(0, x, y, false);
            if (hit == null) {
                what = "click desktop " + x + "," + y;
                return down + Report(0, x, y, true);
            }
            _stack.Remove(hit);
            _stack.Add(hit);
            b = hit.Bounds;
            string name = hit.Window.Title;
            if (y == b.Y && x >= b.X + b.W - 3 && x <= b.X + b.W - 2) {
                what = "close " + name;
                _stack.Remove(hit);
                return down + Report(0, x, y, true);
            }
            if (y == b.Y && x >= b.X + b.W - 5 && x <= b.X + b.W - 4) {
                what = "zoom " + name;
                if (hit.Zoomed) {
                    hit.Bounds = hit.Normal;
                } else {
                    hit.Normal = hit.Bounds;
                    hit.Bounds = d;
                }
                hit.Zoomed = !hit.Zoomed;
                return down + Report(0, x, y, true);
            }
            bool title = y == b.Y;
            bool corner = y == b.Y + b.H - 1 && x >= b.X + b.W - 2;
            bool moved = r.Next(4) != 0;
            int x2 = moved ? r.Next(_app.Screen.Width) : x, y2 = moved ? r.Next(_app.Screen.Height) : y;
            string send = down + (moved ? Report(32, x2, y2, false) : "") + Report(0, x2, y2, true);
            what = (title ? "title " : corner ? "corner " : "body ") + name + " " + x + "," + y + " to " + x2 + "," + y2;
            if (title) {
                Put(hit, Kept(x2 - (x - b.X), y2, b.W, b.H));
            } else if (corner) {
                // the corner sizes the window; its top left stays where it is
                Put(hit, Kept(b.X, b.Y, Math.Min(x2, d.X + d.W - 1) - b.X + 1, Math.Min(y2, d.Y + d.H - 1) - b.Y + 1));
            }
            return send;
        }

        public override string Check() {
            List<Window> have = new List<Window>();
            for (int i = 0; i < _app.Windows.Count; i++) {
                have.Add(_app.Windows[i]);
            }
            if (have.Count != _stack.Count) {
                return "window count: expected " + _stack.Count + ", is " + have.Count;
            }
            for (int i = 0; i < _stack.Count; i++) {
                State s = _stack[i];
                if (have[i] != s.Window) {
                    return "order: expected " + s.Window.Title + " at " + i + ", is " + have[i].Title;
                }
                Rect b = have[i].Bounds;
                if (b.X != s.Bounds.X || b.Y != s.Bounds.Y || b.W != s.Bounds.W || b.H != s.Bounds.H) {
                    return s.Window.Title + " rectangle: expected " + s.Bounds.X + "," + s.Bounds.Y + " " + s.Bounds.W + "x" + s.Bounds.H + ", is " + b.X + "," + b.Y + " " + b.W + "x" + b.H;
                }
                if (have[i].Zoomed != s.Zoomed) {
                    return s.Window.Title + " zoom: expected " + s.Zoomed + ", is " + have[i].Zoomed;
                }
            }
            return null;
        }
    }
}
