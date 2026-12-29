using System;
using System.Collections.Generic;

namespace NjTui {
    /// <summary>The solo mode of the workbench: the editor area belongs to one window.</summary>
    public partial class UiApp {
        Window _solo;
        readonly List<Window> _soloFloats = new List<Window>();   // editor windows that float only while a window is solo

        /// <summary>
        /// A window that has the editor area for itself (null: off), for a part of a program that works like an
        /// application of its own. It has no other tabs beside it, no close button, and closing it (Ctrl+W, Alt+F3,
        /// CloseWindow) leaves it open; set Solo to null first. The other editor windows stay in Windows, unseen. An
        /// editor window that is added or activated meanwhile floats above it and docks when Solo ends. Set Solo to
        /// null before saving the window layout.
        /// </summary>
        public Window Solo {
            get { return _solo; }
            set {
                if (value == _solo) {
                    return;
                }
                if (value != null && !Windows.Contains(value)) {
                    AddWindow(value);
                }
                _solo = value;
                if (value != null) {
                    _soloFloats.Remove(value);
                    if (value.Dock != DockSite.Editor) {
                        DockWindow(value, DockSite.Editor, value.HomeGroup);
                    } else {
                        Activate(value);
                    }
                    return;
                }
                Window active = ActiveWindow;
                List<Window> back = new List<Window>();
                for (int i = 0; i < Windows.Count; i++) {
                    if (Windows[i].Dock == DockSite.Float && _soloFloats.Contains(Windows[i])) {
                        back.Add(Windows[i]);
                    }
                }
                _soloFloats.Clear();
                for (int i = 0; i < back.Count; i++) {
                    DockWindow(back[i], DockSite.Editor, Math.Min(back[i].HomeGroup, EditorGroups - 1));
                }
                if (active != null) {
                    Activate(active);
                }
                CompactGroups();
            }
        }

        /// <summary>True for an editor window that is not seen because another one is solo.</summary>
        internal bool HiddenBySolo(Window w) {
            return _solo != null && w != _solo && w.Dock == DockSite.Editor;
        }

        /// <summary>True when a tab has a close mark.</summary>
        bool TabCloses(Window w) {
            return w.Closable && w != _solo;
        }

        /// <summary>Lets an editor window that was asked for during solo mode float above the solo window.</summary>
        void FloatOverSolo(Window w) {
            w.HomeDock = DockSite.Editor;
            w.HomeGroup = w.Group;
            w.Dock = DockSite.Float;
            w.Group = 0;
            w.Zoomed = false;
            if (!_soloFloats.Contains(w)) {
                _soloFloats.Add(w);
            }
            if (Screen == null) {
                return;
            }
            List<DockArea> areas = Areas();
            for (int i = 0; i < areas.Count; i++) {
                if (areas[i].Site == DockSite.Editor) {
                    Rect r = areas[i].All;
                    w.Place(new Rect(r.X + 2, r.Y + 1, Math.Max(w.MinW, r.W - 4), Math.Max(w.MinH, r.H - 2)));
                }
            }
        }

        /// <summary>After a window went: the keyboard goes to the top floating window, else to the solo window, never to an unseen one.</summary>
        void ShowSoloFront() {
            if (ActiveWindow == null || !HiddenBySolo(ActiveWindow)) {
                return;
            }
            for (int i = Windows.Count - 1; i >= 0; i--) {
                if (Windows[i].Dock == DockSite.Float) {
                    Activate(Windows[i]);
                    return;
                }
            }
            Activate(_solo);
        }
    }
}
