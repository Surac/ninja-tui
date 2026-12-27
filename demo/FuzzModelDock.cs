// tui-demo --fuzz-model, the docking workbench: random docking, closing, splitting, dragging and new terminal sizes; the
// layout has to stay sound after every one: areas on the screen, apart from each other, windows in groups that exist.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Editor windows that are moved about the workbench.</summary>
    sealed class DockSubject : Subject {
        readonly Random _make;
        UiApp _app;
        int _made;
        string _op = "";

        /// <summary>The operations come from the random source.</summary>
        public DockSubject(Random make) {
            _make = make;
        }

        public override string Name { get { return "dock"; } }

        public override bool Modal { get { return false; } }

        public override void Build(UiApp app, Dialog d) {
            _app = app;
            Add();
            Add();
            app.Command("fuzz.op", Operate);
            app.Bind("F5", "fuzz.op");
        }

        /// <summary>One more editor, docked somewhere.</summary>
        void Add() {
            EditorWindow e = new EditorWindow(_app, new EditorOptions());
            e.TabTitle = "w" + _made++ + new string('x', _make.Next(3) == 0 ? 30 : 0);
            e.Dock = _make.Next(2) == 0 ? DockSite.Editor : (DockSite)_make.Next(5);
            _app.AddWindow(e);
        }

        /// <summary>Does one random thing to the layout.</summary>
        void Operate() {
            List<Window> all = _app.Windows;
            int op = _make.Next(14);
            if (all.Count == 0 || (op == 0 && all.Count < 9)) {
                _op = "add";
                Add();
                return;
            }
            Window w = all[_make.Next(all.Count)];
            DockSite site = (DockSite)_make.Next(Enum.GetValues(typeof(DockSite)).Length);
            int group = _make.Next(5);
            _op = "op " + op + " " + w.TabTitle + " " + site + " " + group;
            switch (op) {
                case 1: _app.CloseWindow(w); break;
                case 2: _app.DockWindow(w, site, group); break;
                case 3:
                    if (UiApp.Stacks(w.Dock)) {
                        _app.DockBelow(w, w.Dock, _app.GroupOf(w));
                    }
                    break;
                case 4: _app.SplitEditor(); break;
                case 5: _app.Activate(w); break;
                case 6: _app.ToggleSidePanel(w, all[_make.Next(all.Count)], _make.Next(2) == 0); break;
                case 7: _app.SetCollapsed(site, _make.Next(2) == 0); break;
                case 8: _app.SetPinned(site, _make.Next(2) == 0); break;
                case 9: _app.ResetGroupLayout(); break;
                case 10: _app.EvenSizes(_make.Next(4)); break;
                case 11: _app.CompactGroups(); break;
                case 12: _app.ArrangeSidePanels(w, all[_make.Next(all.Count)], _make.Next(2) == 0); break;
                case 13: _app.InsertGroupBelow(_make.Next(2) == 0 ? DockSite.Editor : DockSite.Left, group); break;
            }
        }

        public override string Step(Random r, out string what) {
            int pick = r.Next(100);
            if (pick < 50) {
                what = "F5";
                return "\x1b[15~";
            }
            if (pick < 53) {
                int w = 80 + r.Next(90), h = 24 + r.Next(25);
                what = "resize to " + w + "x" + h;
                Term.Resize(w, h);
                return null;
            }
            int x = r.Next(_app.Screen.Width), y = r.Next(_app.Screen.Height);
            if (r.Next(2) == 0) {                       // the tab rows and splitters are where things happen
                List<DockArea> areas = _app.Areas();
                if (areas.Count > 0) {
                    DockArea a = areas[r.Next(areas.Count)];
                    x = a.All.X + r.Next(Math.Max(1, a.All.W + 2)) - 1;
                    y = r.Next(2) == 0 ? a.All.Y : a.All.Y + r.Next(Math.Max(1, a.All.H + 2)) - 1;
                    x = Math.Max(0, Math.Min(_app.Screen.Width - 1, x));
                    y = Math.Max(0, Math.Min(_app.Screen.Height - 1, y));
                }
            }
            if (pick < 72) {
                what = "click " + x + "," + y;
                return Click(x, y);
            }
            int x2 = r.Next(_app.Screen.Width), y2 = r.Next(_app.Screen.Height);
            what = "drag " + x + "," + y + " to " + x2 + "," + y2;
            return "\x1b[<0;" + (x + 1) + ";" + (y + 1) + "M\x1b[<32;" + (x2 + 1) + ";" + (y2 + 1) + "M\x1b[<0;" + (x2 + 1) + ";" + (y2 + 1) + "m\x1b";
        }

        public override string Check() {
            if (_app.Modal.Count > 0) {
                return null;            // a question (save?) or a list is open: Esc of the next drag closes it
            }
            if ((_app.ActiveWindow != null) != (_app.Windows.Count > 0)) {
                return "active: no window is active";
            }
            List<DockArea> areas = _app.Areas();
            Screen s = _app.Screen;
            for (int i = 0; i < areas.Count; i++) {
                Rect a = areas[i].All;
                if (a.W <= 0 || a.H <= 0 || a.X < 0 || a.Y < 1 || a.X + a.W > s.Width || a.Y + a.H > s.Height - 1) {
                    return "area outside: " + areas[i].Site + " " + areas[i].Group + " at " + a.X + "," + a.Y + " " + a.W + "x" + a.H + " on " + s.Width + "x" + s.Height + " after " + _op;
                }
                for (int k = 0; k < i; k++) {
                    Rect b = areas[k].All;
                    if (a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H) {
                        return "areas overlap: " + areas[i].Site + " " + areas[i].Group + " at " + a.X + "," + a.Y + " " + a.W + "x" + a.H + " and "
                            + areas[k].Site + " " + areas[k].Group + " at " + b.X + "," + b.Y + " " + b.W + "x" + b.H + " on " + s.Width + "x" + s.Height + " after " + _op;
                    }
                }
            }
            for (int i = 0; i < _app.Windows.Count; i++) {
                Window w = _app.Windows[i];
                if (UiApp.Stacks(w.Dock) && (w.Group < 0 || w.Group >= _app.GroupsOf(w.Dock))) {
                    return "group: " + w.TabTitle + " stands in group " + w.Group + " of " + _app.GroupsOf(w.Dock) + " at " + w.Dock + " after " + _op;
                }
            }
            return null;
        }
    }
}
