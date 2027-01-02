// Docked layout of the text UI in the style of Visual Studio Code: activity bar, side bars, editor groups with
// tabs, a bottom panel, splitters that the mouse can drag; floating windows and dialogs stay on top. Also the
// timer services that keep the UI alive while something runs: posted actions from worker threads and animations.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>One button of the activity bar.</summary>
    public sealed class ActivityItem {
        /// <summary>The icon character.</summary>
        public char Icon { get; set; }
        /// <summary>Shown in the status line while the pointer is on the button.</summary>
        public string Hint { get; set; }
        /// <summary>The command the button runs.</summary>
        public string Command { get; set; }
        /// <summary>Highlighted when true</summary>
        public Func<bool> IsCurrent { get; set; }

        /// <summary>The small picture of the button (null: the library's picture of Icon, if it has one)</summary>
        public IconPicture Picture { get; set; }

        /// <summary>Button with icon, status line hint and command.</summary>
        public ActivityItem(char icon, string hint, string command, Func<bool> isCurrent) {
            Icon = icon;
            Hint = hint;
            Command = command;
            IsCurrent = isCurrent;
        }
    }

    /// <summary>A rectangle of the workbench that shows the windows of one dock site as tabs.</summary>
    public struct DockArea {
        /// <summary>The dock site.</summary>
        public DockSite Site;
        /// <summary>The group within the site.</summary>
        public int Group;
        /// <summary>The whole area</summary>
        public Rect All;
        /// <summary>Tab row</summary>
        public Rect Tabs;
        /// <summary>Below the bar</summary>
        public Rect Content;
    }

    /// <summary>Where a dragged window would go: a dock site and group with the screen part it would take, or floating.</summary>
    public struct DropPlace {
        /// <summary>False: the window floats</summary>
        public bool Dock;
        /// <summary>The dock site.</summary>
        public DockSite Site;
        /// <summary>The group within the site.</summary>
        public int Group;
        /// <summary>A new group below Group</summary>
        public bool Below;
        /// <summary>The rectangle shown while dragging.</summary>
        public Rect Preview;
        /// <summary>Name of the place ("floating", "new group below").</summary>
        public string Name;
    }

    /// <summary>Clickable part of a tab row.</summary>
    struct TabHit {
        public Rect R;
        public Window W;
        public bool Close;
        /// <summary>A title or layout button at the right of the row</summary>
        public TitleButton Button;
    }

    public partial class UiApp {
        /// <summary>
        /// Always true: the docked workbench is the only look (side bars, editor groups, panel, floating windows with a
        /// title bar). Setting it changes nothing; it stays so that programs which set it still compile.
        /// </summary>
        public bool Workbench {
            get { return true; }
            set { }
        }
        /// <summary>Width of the left side bar.</summary>
        public int LeftWidth { get; set; } = 34;
        /// <summary>True: a narrow screen gets a narrower left side bar (a quarter of it, at least 20 columns) until the user
        /// drags its edge.</summary>
        public bool SideBarFollowsWidth { get; set; }
        bool _leftDragged;
        /// <summary>False: document windows (those of the editor area) stay docked; they have no Float and no maximize
        /// button.</summary>
        public bool FloatDocuments { get; set; } = true;

        /// <summary>True for a window that may not float: a document while FloatDocuments is off.</summary>
        protected bool StaysDocked(Window w) {
            return !FloatDocuments && _solo == null && w != null && (w.Dock == DockSite.Editor || w.HomeDock == DockSite.Editor);
        }
        /// <summary>Width of the right side bar.</summary>
        public int RightWidth { get; set; } = 38;
        /// <summary>Height of the bottom panel.</summary>
        public int BottomHeight { get; set; } = 10;
        /// <summary>The left side bar is hidden.</summary>
        public bool LeftHidden { get; set; }
        /// <summary>The right side bar is hidden.</summary>
        public bool RightHidden { get; set; }
        /// <summary>The bottom panel is hidden.</summary>
        public bool BottomHidden { get; set; }
        /// <summary>Editors only (F5)</summary>
        public bool Maximized { get; set; }
        /// <summary>The panel takes the height of the editors</summary>
        public bool PanelMaximized { get; set; }
        /// <summary>Collapsed areas keep a narrow strip with their titles</summary>
        public bool LeftCollapsed { get; set; }
        /// <summary>The right side bar is collapsed to a strip.</summary>
        public bool RightCollapsed { get; set; }
        /// <summary>The bottom panel is collapsed to a strip.</summary>
        public bool BottomCollapsed { get; set; }
        /// <summary>Not pinned: collapses whenever a window outside the area becomes active</summary>
        public bool LeftAutoHide { get; set; }
        /// <summary>The right side bar is not pinned.</summary>
        public bool RightAutoHide { get; set; }
        /// <summary>The bottom panel is not pinned.</summary>
        public bool BottomAutoHide { get; set; }
        const int CollapsedWidth = 3;   // a title letter with a blank on both sides
        /// <summary>Columns per title or layout button: the icon and a gap, both clickable</summary>
        public const int ButtonWidth = 2;
        /// <summary>The "…" menu of a tab row</summary>
        public Func<DockArea, Window, Menu> WindowMenu { get; set; }
        /// <summary>Switches of a window (title bar, tab row)</summary>
        public Func<Window, List<TitleButton>> WindowButtons { get; set; }
        /// <summary>Layout buttons of an area's tab row</summary>
        public Func<DockArea, Window, List<TitleButton>> AreaButtons { get; set; }
        /// <summary>Editor groups side by side.</summary>
        public int EditorGroups { get; set; } = 1;
        /// <summary>The buttons of the activity bar.</summary>
        public List<ActivityItem> Activities { get; } = new List<ActivityItem>();
        /// <summary>Background jobs and other facts at the right of the status bar</summary>
        public string StatusRight { get; set; } = "";
        /// <summary>Command a click on StatusRight runs (empty: none)</summary>
        public string StatusRightCommand { get; set; } = "";
        /// <summary>Shorter StatusRight for a footer whose keys would not fit (empty: none)</summary>
        public string StatusRightShort { get; set; } = "";
        /// <summary>Paints the editor area when no editor is open</summary>
        public Action<Screen, Rect> DrawEmptyEditor { get; set; }
        /// <summary>A mouse press in the empty editor area; true when it was taken.</summary>
        public Func<KeyEvent, bool> EmptyEditorMouse { get; set; }
        readonly List<Window> _tabOrder = new List<Window>();
        readonly List<TabHit> _tabHits = new List<TabHit>();
        readonly List<Action> _posted = new List<Action>();
        readonly List<Func<bool>> _animations = new List<Func<bool>>();
        readonly List<int> _groupW = new List<int>();   // dragged widths of editor columns (all but the last); empty: even
        readonly List<int> _groupCol = new List<int>(); // column of each editor group; groups of one column are stacked
        readonly List<int> _groupH = new List<int>();   // dragged heights of editor groups; empty or -1: even
        /// <summary>Most editor groups.</summary>
        public int MaxEditorGroups { get; set; } = 4;
        /// <summary>Groups stacked in the side bars</summary>
        public int LeftGroups { get; set; } = 1;
        /// <summary>Groups stacked in the right side bar.</summary>
        public int RightGroups { get; set; } = 1;
        readonly List<int> _leftH = new List<int>();    // dragged heights of the groups of the side bars
        readonly List<int> _rightH = new List<int>();
        int _split;                     // splitter being dragged: 1 left, 2 right, 3 bottom, 10+c editor column c,
                                        // 1000+g the edge above editor group g
        /// <summary>Tab being dragged to another area</summary>
        Window _tabDrag;
        bool _tabMoved;
        Window _floatDrag;              // floating window moved by its title (it docks when dropped on a tab row or edge)
        int _dragAtX;
        int _dragAtY;
        int ActivityWidth { get { return Activities.Count > 0 ? 3 : 0; } }   // no activity bar without entries

        /// <summary>Runs an action on the UI thread at the next turn of the loop (safe from any thread).</summary>
        public void Post(Action a) {
            lock (_posted) {
                _posted.Add(a);
            }
            if (Term != null) {
                Term.Wake();
            }
        }

        readonly List<UiTimer> _timers = new List<UiTimer>();

        /// <summary>Runs an action on the UI thread every so many milliseconds (at least 10) until the timer is stopped.</summary>
        public UiTimer Every(int milliseconds, Action action) {
            UiTimer t = new UiTimer();
            t.Period = Math.Max(10, milliseconds);
            t.Due = Environment.TickCount64 + t.Period;
            t.Action = action;
            _timers.Add(t);
            Term?.Wake();
            return t;
        }

        /// <summary>Runs an action once on the UI thread after so many milliseconds, unless the timer is stopped before.</summary>
        public UiTimer After(int milliseconds, Action action) {
            UiTimer t = Every(milliseconds, action);
            t.Once = true;
            t.Due = Environment.TickCount64 + Math.Max(0, milliseconds);
            return t;
        }

        /// <summary>Runs the timers that are due; true when one ran.</summary>
        bool DueTimers(long now) {
            bool ran = false;
            for (int i = 0; i < _timers.Count; i++) {
                UiTimer t = _timers[i];
                if (!t.Stopped && !t.Busy && now >= t.Due) {
                    if (t.Once) {
                        t.Stop();
                    } else {
                        t.Due = now + t.Period;
                    }
                    ran = true;
                    t.Busy = true;          // a dialog the action opens runs the timers: not this one again
                    try {
                        t.Action();
                    } finally {
                        t.Busy = false;
                    }
                }
            }
            _timers.RemoveAll(delegate(UiTimer t) { return t.Stopped; });
            return ran;
        }

        const int FrameMs = 40;          // animation period: 25 frames a second
        long _nextFrame;                 // Environment.TickCount64 of the next animation frame

        /// <summary>Calls the function 25 times a second until it returns false.</summary>
        public void Animate(Func<bool> tick) {
            if (_animations.Count == 0) {
                _nextFrame = Environment.TickCount64;
            }
            _animations.Add(tick);
        }

        /// <summary>
        /// Runs the posted actions and, when a frame is due, the animations; true when something may have changed.
        /// Animations follow the clock, not the number of input events, so mouse moves neither speed them up nor stop them.
        /// </summary>
        bool RunTimers() {
            List<Action> todo = null;
            lock (_posted) {
                if (_posted.Count > 0) {
                    todo = new List<Action>(_posted);
                    _posted.Clear();
                }
            }
            if (todo != null) {
                for (int i = 0; i < todo.Count; i++) {
                    todo[i]();
                }
            }
            bool frame = false;
            long now = Environment.TickCount64;
            frame = DueTimers(now);
            if (_animations.Count > 0 && now >= _nextFrame) {
                frame = true;
                _nextFrame += FrameMs;
                if (_nextFrame <= now) {
                    _nextFrame = now + FrameMs;      // fell behind: skip frames instead of catching up in a burst
                }
                for (int i = _animations.Count - 1; i >= 0; i--) {
                    if (!_animations[i]()) {
                        _animations.RemoveAt(i);
                    }
                }
            }
            return todo != null || frame;
        }

        /// <summary>Milliseconds to wait for input: until the next animation frame while animations run.</summary>
        int InputTimeout {
            get {
                long now = Environment.TickCount64;
                long wait = _animations.Count == 0 ? 500 : Math.Min(FrameMs, _nextFrame - now);
                for (int i = 0; i < _timers.Count; i++) {
                    if (!_timers[i].Stopped) {
                        wait = Math.Min(wait, _timers[i].Due - now);
                    }
                }
                return wait < 0 ? 0 : (int)wait;
            }
        }

        /// <summary>Puts a window into a dock site (and editor group); it becomes the front tab there.</summary>
        public void DockWindow(Window w, DockSite site, int group) {
            if (_solo != null) {
                if (w == _solo && site != DockSite.Editor) {
                    return;                     // the solo window stays where it is
                }
                if (w != _solo && site == DockSite.Editor) {
                    w.HomeDock = site;          // it floats above the solo window until that ends (see Activate)
                    w.HomeGroup = Math.Max(0, Math.Min(group, EditorGroups - 1));
                    w.Dock = site;
                    w.Group = w.HomeGroup;
                    Activate(w);
                    return;
                }
                _soloFloats.Remove(w);          // moved somewhere by hand: it stays there
            }
            if (site == DockSite.Float && StaysDocked(w)) {
                return;
            }
            if (site != DockSite.Float) {
                w.HomeDock = site;
                w.HomeGroup = group;
            }
            w.Dock = site;
            w.Group = Stacks(site) ? Math.Max(0, group) : 0;
            if (Stacks(site) && w.Group >= GroupsOf(site)) {
                SetGroups(site, Math.Min(MaxEditorGroups, w.Group + 1));
                w.Group = Math.Min(w.Group, GroupsOf(site) - 1);
                _groupW.Clear();
                HeightsOf(site).Clear();
            }
            if (site == DockSite.Float && Screen != null) {
                Rect d = DesktopArea;
                w.Place(new Rect(d.X + d.W / 6, d.Y + d.H / 6, Math.Max(w.MinW, d.W * 2 / 3), Math.Max(w.MinH, d.H * 2 / 3)));
            }
            Activate(w);
        }

        /// <summary>Windows of one area in tab order.</summary>
        public List<Window> TabsOf(DockSite site, int group) {
            List<Window> list = new List<Window>();
            for (int i = 0; i < _tabOrder.Count; i++) {
                Window w = _tabOrder[i];
                if (w.Dock == site && (group < 0 || GroupOf(w) == group) && !HiddenBySolo(w) && Windows.Contains(w)) {
                    list.Add(w);
                }
            }
            return list;
        }

        /// <summary>The window shown in an area: the most recently active one docked there.</summary>
        public Window FrontOf(DockSite site, int group) {
            for (int i = Windows.Count - 1; i >= 0; i--) {
                Window w = Windows[i];
                if (w.Dock == site && (group < 0 || GroupOf(w) == group) && !HiddenBySolo(w)) {
                    return w;
                }
            }
            return null;
        }

        /// <summary>Editor group of a window, limited to the groups that exist.</summary>
        public int EditorGroupOf(Window w) {
            return Math.Min(w.Group, EditorGroups - 1);
        }

        /// <summary>
        /// True for the sites whose windows can stand in groups (the editors in columns and rows, the side bars in
        /// rows).
        /// </summary>
        public static bool Stacks(DockSite site) {
            return site == DockSite.Editor || site == DockSite.Left || site == DockSite.Right;
        }

        /// <summary>Number of groups of a site.</summary>
        public int GroupsOf(DockSite site) {
            return site == DockSite.Editor ? EditorGroups : site == DockSite.Left ? LeftGroups : site == DockSite.Right ? RightGroups : 1;
        }

        /// <summary>Sets the number of groups of a site.</summary>
        void SetGroups(DockSite site, int n) {
            n = Math.Max(1, n);
            if (site == DockSite.Editor) {
                EditorGroups = n;
            } else if (site == DockSite.Left) {
                LeftGroups = n;
            } else if (site == DockSite.Right) {
                RightGroups = n;
            }
        }

        /// <summary>Dragged heights of the groups of a site (per group, -1: even).</summary>
        List<int> HeightsOf(DockSite site) {
            return site == DockSite.Left ? _leftH : site == DockSite.Right ? _rightH : _groupH;
        }

        /// <summary>Group of a window in its site, limited to the groups that exist.</summary>
        public int GroupOf(Window w) {
            if (w == _solo) {
                return 0;
            }
            return Stacks(w.Dock) ? Math.Max(0, Math.Min(w.Group, GroupsOf(w.Dock) - 1)) : 0;
        }

        /// <summary>True when a side bar or panel shows (it has windows and is not hidden).</summary>
        public bool Shows(DockSite site) {
            if (Maximized) {
                return false;
            }
            if ((site == DockSite.Left && LeftHidden) || (site == DockSite.Right && RightHidden) || (site == DockSite.Bottom && BottomHidden)) {
                return false;
            }
            return FrontOf(site, -1) != null;
        }

        /// <summary>The areas of the current layout.</summary>
        public List<DockArea> Areas() {
            List<DockArea> list = new List<DockArea>();
            int top = 1;
            int h = Screen.Height - 2;
            int x0 = ActivityWidth;
            int x1 = Screen.Width;
            if (Shows(DockSite.Left)) {
                int w = LeftCollapsed ? CollapsedWidth : Math.Max(10, Math.Min(SideBarFollowsWidth && !_leftDragged ? Math.Min(LeftWidth, Math.Max(24, Screen.Width / 4)) : LeftWidth, x1 - x0 - 20));
                if (LeftCollapsed) {
                    list.Add(MakeArea(DockSite.Left, 0, new Rect(x0, top, w, h)));
                } else {
                    StackGroups(list, DockSite.Left, 0, LeftGroups - 1, x0, top, w, h);
                }
                x0 += w + 1;
            }
            if (Shows(DockSite.Right)) {
                int w = RightCollapsed ? CollapsedWidth : Math.Max(10, Math.Min(RightWidth, x1 - x0 - 20));
                if (RightCollapsed) {
                    list.Add(MakeArea(DockSite.Right, 0, new Rect(x1 - w, top, w, h)));
                } else {
                    StackGroups(list, DockSite.Right, 0, RightGroups - 1, x1 - w, top, w, h);
                }
                x1 -= w + 1;
            }
            int edH = h;
            int g = Math.Max(1, EditorGroups);
            SyncColumns();
            int cols = _groupCol[g - 1] + 1;
            if (Shows(DockSite.Bottom)) {
                int stacked = 1;                    // the groups of the fullest column need a row each and the gaps
                for (int k = 1, n = 1; k < g; k++) {
                    n = _groupCol[k] == _groupCol[k - 1] ? n + 1 : 1;
                    stacked = Math.Max(stacked, n);
                }
                int bh = BottomCollapsed ? 1 : PanelMaximized ? Math.Max(4, h - 2) : Math.Max(4, Math.Min(BottomHeight, h - 6));
                bh = Math.Max(1, Math.Min(bh, h - 2 * stacked));
                list.Add(MakeArea(DockSite.Bottom, 0, new Rect(x0, top + h - bh, x1 - x0, bh)));
                edH = h - bh - 1;   // one row of gap: the splitter above the panel
            }
            int total = x1 - x0 - (cols - 1);
            int narrow = Math.Max(1, Math.Min(10, total / cols));   // many columns in little room get narrower than 10
            int x = x0;
            bool dragged = _groupW.Count >= cols - 1 && cols > 1;
            int first = 0;
            if (_solo != null) {
                list.Add(MakeArea(DockSite.Editor, 0, new Rect(x0, top, x1 - x0, edH)));
                return list;
            }
            for (int c = 0; c < cols; c++) {
                int w = c == cols - 1 ? x1 - x : dragged ? _groupW[c] : total / cols;
                w = Math.Max(narrow, Math.Min(w, x1 - x - (cols - 1 - c) * (narrow + 1)));
                int last = first;
                while (last + 1 < g && _groupCol[last + 1] == c) {
                    last++;
                }
                StackGroups(list, DockSite.Editor, first, last, x, top, w, edH);
                first = last + 1;
                x += w + 1;
            }
            return list;
        }

        /// <summary>
        /// Areas for the groups first..last of a site stacked in a column (a row of gap between them); dragged
        /// heights stay, the last group takes the rest.
        /// </summary>
        void StackGroups(List<DockArea> list, DockSite site, int first, int last, int x, int top, int w, int h) {
            List<int> heights = HeightsOf(site);
            int rows = last - first + 1;
            int totalH = h - (rows - 1);
            int y = top;
            int low = Math.Max(1, Math.Min(4, totalH / rows));      // many rows in little room get lower than 4
            for (int k = first; k <= last; k++) {
                // groups without windows in a side bar take no room
                int hh = k == last ? top + h - y : (k < heights.Count && heights[k] > 0 ? heights[k] : totalH / rows);
                hh = Math.Max(low, Math.Min(hh, top + h - y - (last - k) * (low + 1)));
                list.Add(MakeArea(site, k, new Rect(x, y, w, hh)));
                y += hh + 1;
            }
        }

        /// <summary>
        /// Keeps one column entry per editor group: new groups get a column of their own, columns count up from 0
        /// without gaps.
        /// </summary>
        void SyncColumns() {
            int g = Math.Max(1, EditorGroups);
            while (_groupCol.Count > g) {
                _groupCol.RemoveAt(_groupCol.Count - 1);
            }
            while (_groupCol.Count < g) {
                _groupCol.Add(_groupCol.Count == 0 ? 0 : _groupCol[_groupCol.Count - 1] + 1);
            }
            int prev = 0;
            int prevRaw = _groupCol[0];
            _groupCol[0] = 0;
            for (int i = 1; i < _groupCol.Count; i++) {
                int raw = _groupCol[i];
                int c = raw == prevRaw ? prev : prev + 1;
                prevRaw = raw;
                _groupCol[i] = c;
                prev = c;
            }
        }

        /// <summary>Column of an editor group.</summary>
        public int ColumnOfGroup(int g) {
            SyncColumns();
            return _groupCol[Math.Max(0, Math.Min(g, _groupCol.Count - 1))];
        }

        /// <summary>Adds an editor group below group g in the same column; returns its number, or -1 at the group limit.</summary>
        public int InsertGroupBelow(int g) {
            return InsertGroupBelow(DockSite.Editor, g);
        }

        /// <summary>Adds a group below group g of a site (editors: in the same column); its number, or -1 at the limit.</summary>
        public int InsertGroupBelow(DockSite site, int g) {
            if (site != DockSite.Editor) {
                if (!Stacks(site) || GroupsOf(site) >= MaxEditorGroups) {
                    return -1;
                }
                g = Math.Max(0, Math.Min(g, GroupsOf(site) - 1));
                for (int i = 0; i < Windows.Count; i++) {
                    Window w = Windows[i];
                    if (w.Dock == site && GroupOf(w) > g) {
                        w.Group = GroupOf(w) + 1;
                    }
                }
                SetGroups(site, GroupsOf(site) + 1);
                HeightsOf(site).Clear();
                return g + 1;
            }
            if (EditorGroups >= MaxEditorGroups) {
                return -1;
            }
            SyncColumns();
            g = Math.Max(0, Math.Min(g, EditorGroups - 1));
            for (int i = 0; i < Windows.Count; i++) {
                Window w = Windows[i];
                if (w.Dock == DockSite.Editor && EditorGroupOf(w) > g) {
                    w.Group = EditorGroupOf(w) + 1;
                }
            }
            _groupCol.Insert(g + 1, _groupCol[g]);
            EditorGroups++;
            _groupH.Clear();
            return g + 1;
        }

        /// <summary>Forgets columns and dragged sizes of the editor groups: every group in a column of its own, even sizes.</summary>
        public void ResetGroupLayout() {
            _groupCol.Clear();
            _groupW.Clear();
            _groupH.Clear();
        }

        /// <summary>
        /// Even sizes at a splitter (its code from SplitterAt): the dragged widths of the editor columns or the
        /// dragged heights of the groups in a column are forgotten.
        /// </summary>
        public void EvenSizes(int code) {
            if (code >= 1000) {
                HeightsOf(SplitSite(code)).Clear();
            } else if (code >= 10) {
                _groupW.Clear();
            }
        }

        /// <summary>True when a side bar or the panel is collapsed to its strip.</summary>
        public bool IsCollapsed(DockSite site) {
            return (site == DockSite.Left && LeftCollapsed) || (site == DockSite.Right && RightCollapsed) || (site == DockSite.Bottom && BottomCollapsed);
        }

        /// <summary>True when a side bar or the panel is pinned (stays open); unpinned areas hide again by themselves.</summary>
        public bool IsPinned(DockSite site) {
            return !((site == DockSite.Left && LeftAutoHide) || (site == DockSite.Right && RightAutoHide) || (site == DockSite.Bottom && BottomAutoHide));
        }

        /// <summary>
        /// Pins a side bar or the panel (it stays open) or unpins it (it collapses at once and opens only while one
        /// of its windows is active).
        /// </summary>
        public void SetPinned(DockSite site, bool pinned) {
            if (site == DockSite.Left) {
                LeftAutoHide = !pinned;
            } else if (site == DockSite.Right) {
                RightAutoHide = !pinned;
            } else if (site == DockSite.Bottom) {
                BottomAutoHide = !pinned;
            }
            SetCollapsed(site, !pinned);
        }

        /// <summary>After a window became active: unpinned areas other than its own collapse.</summary>
        void AutoHide(Window w) {
            if (LeftAutoHide && w.Dock != DockSite.Left) {
                LeftCollapsed = true;
            }
            if (RightAutoHide && w.Dock != DockSite.Right) {
                RightCollapsed = true;
            }
            if (BottomAutoHide && w.Dock != DockSite.Bottom) {
                BottomCollapsed = true;
            }
        }

        /// <summary>Collapses a side bar or the panel to a strip, or opens it again; the keyboard leaves a collapsed area.</summary>
        public void SetCollapsed(DockSite site, bool on) {
            if (site == DockSite.Left) {
                LeftCollapsed = on;
            } else if (site == DockSite.Right) {
                RightCollapsed = on;
            } else if (site == DockSite.Bottom) {
                BottomCollapsed = on;
                if (on) {
                    PanelMaximized = false;
                }
            }
            Window a = ActiveWindow;
            if (on && a != null && a.Dock == site) {
                Window ed = FrontOf(DockSite.Editor, 0);
                if (ed != null) {
                    Activate(ed);
                }
            }
        }

        /// <summary>An area with its tab row on top.</summary>
        static DockArea MakeArea(DockSite site, int group, Rect r) {
            DockArea a = new DockArea();
            a.Site = site;
            a.Group = group;
            a.All = r;
            a.Tabs = new Rect(r.X, r.Y, r.W, 1);
            a.Content = new Rect(r.X + 1, r.Y + 1, Math.Max(0, r.W - 2), Math.Max(0, r.H - 2));   // inside the area's frame
            return a;
        }

        /// <summary>Bounds that put a window's interior exactly on the content rectangle (the frame lies outside, clipped).</summary>
        static Rect DockBounds(Rect content) {
            return new Rect(content.X - 1, content.Y - 1, content.W + 2, content.H + 2);
        }

        /// <summary>Draws activity bar, areas with tabs, splitters and the empty editor area.</summary>
        void DrawWorkbench(Screen s) {
            Rect all = new Rect(0, 1, s.Width, s.Height - 2);
            s.Fill(all, ' ', Theme.Empty);
            // activity bar
            s.Fill(new Rect(0, 1, ActivityWidth, s.Height - 2), ' ', Theme.Activity);
            for (int i = 0; i < Activities.Count && 1 + 2 * i < s.Height - 1; i++) {
                ActivityItem it = Activities[i];
                bool cur = it.IsCurrent != null && it.IsCurrent();
                bool hover = PointerX >= 0 && PointerX < ActivityWidth && PointerY == 1 + 2 * i;
                byte a = cur ? Theme.ActivitySel : hover ? Theme.Hover : Theme.Activity;
                if (cur) {
                    s.Put(0, 1 + 2 * i, s.Ascii ? '>' : '▌', Theme.ActivitySel);   // the current view: an accent stroke
                }
                s.Put(1, 1 + 2 * i, it.Icon, a);
                s.Picture(1, 1 + 2 * i, ActivityWidth > 2 ? 2 : 1, it.Picture ?? IconPicture.Of(it.Icon));
            }
            _tabHits.Clear();
            List<DockArea> areas = Areas();
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                if (IsCollapsed(ar.Site)) {
                    DrawCollapsed(s, ar);
                    continue;
                }
                DrawAreaFrame(s, ar);
                DrawTabs(s, ar);
                TintTopLine(s, ar);
                Window w = FrontOf(ar.Site, ar.Group);
                if (w == null) {
                    Rect empty = ar.Content;
                    if (ar.Site == DockSite.Editor && DrawEmptyEditor != null) {
                        s.Clip = empty;
                        DrawEmptyEditor(s, empty);
                        s.Clip = new Rect(0, 0, s.Width, s.Height);
                    }
                    continue;
                }
                Rect b = DockBounds(ar.Content);
                if (b.X != w.Bounds.X || b.Y != w.Bounds.Y || b.W != w.Bounds.W || b.H != w.Bounds.H) {
                    w.Bounds = b;
                    w.Zoomed = false;
                    w.Resized();
                }
                s.Clip = ar.Content;
                SixelChoice outer = s.Sixel;
                s.Sixel = w.Sixel;
                w.Draw(s);
                s.Sixel = outer;
                s.Clip = new Rect(0, 0, s.Width, s.Height);
            }
            TintSurfaces(s, areas);
            DrawSplitters(s, areas);
        }

        /// <summary>
        /// The splitter at a screen cell: 1 left side bar, 2 right side bar, 3 panel, 10+c left of editor column c,
        /// 1000+g above editor group g; 0 for none. Splitters are the gaps between the areas.
        /// </summary>
        int SplitterAt(int x, int y, List<DockArea> areas) {
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                Rect r = ar.All;
                if (ar.Site == DockSite.Left && x == r.X + r.W && y >= r.Y - 1 && y < r.Y + r.H) {
                    return 1;
                }
                if (ar.Site == DockSite.Right && x == r.X - 1 && y >= r.Y - 1 && y < r.Y + r.H) {
                    return 2;
                }
                if (ar.Site == DockSite.Bottom && y == r.Y - 1 && x >= r.X && x < r.X + r.W) {
                    return 3;
                }
                if (ar.Site == DockSite.Editor && ColumnOfGroup(ar.Group) > 0 && x == r.X - 1 && y >= r.Y - 1 && y < r.Y + r.H) {
                    return 10 + ColumnOfGroup(ar.Group);
                }
                if (RowEdge(ar, x, y)) {
                    return RowCode(ar);
                }
            }
            return 0;
        }

        /// <summary>True when a floating window covers a screen cell.</summary>
        bool FloatAt(int x, int y) {
            for (int i = 0; i < Windows.Count; i++) {
                if (Windows[i].Dock == DockSite.Float && Windows[i].Bounds.Contains(x, y)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Draws the splitters: the gaps between the areas get a color of their own; the one under the pointer or
        /// being dragged takes the accent color with an arrow in its middle.
        /// </summary>
        void DrawSplitters(Screen s, List<DockArea> areas) {
            int hot = _split > 0 ? _split : 0;
            if (hot == 0 && PointerY > 0 && Modal.Count == 0 && _menu < 0 && !FloatAt(PointerX, PointerY)) {     // a dialog, menu or floating window over the pointer: the splitter behind it is not hot
                hot = SplitterAt(PointerX, PointerY, areas);
            }
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                Rect r = ar.All;
                bool sideStacked = (ar.Site == DockSite.Left || ar.Site == DockSite.Right) && ar.Group > 0 && !IsCollapsed(ar.Site);
                if (sideStacked) {
                    SplitLine(s, r.X, r.Y - 1, r.W, false, hot == RowCode(ar));
                }
                if (ar.Site == DockSite.Left) {
                    SplitLine(s, r.X + r.W, sideStacked ? r.Y - 1 : r.Y, sideStacked ? r.H + 1 : r.H, true, hot == 1);
                } else if (ar.Site == DockSite.Right) {
                    SplitLine(s, r.X - 1, sideStacked ? r.Y - 1 : r.Y, sideStacked ? r.H + 1 : r.H, true, hot == 2);
                } else if (ar.Site == DockSite.Bottom) {
                    SplitLine(s, r.X, r.Y - 1, r.W, false, hot == 3);
                } else if (ar.Site == DockSite.Editor) {
                    int col = ColumnOfGroup(ar.Group);
                    bool stacked = ar.Group > 0 && ColumnOfGroup(ar.Group - 1) == col;
                    if (col > 0) {
                        SplitLine(s, r.X - 1, stacked ? r.Y - 1 : r.Y, stacked ? r.H + 1 : r.H, true, hot == 10 + col);
                    }
                    if (stacked) {
                        SplitLine(s, r.X, r.Y - 1, r.W, false, hot == 1000 + ar.Group);
                    }
                }
            }
        }

        /// <summary>One splitter: a colored gap, the accent color with an arrow when hot.</summary>
        void SplitLine(Screen s, int x, int y, int len, bool vertical, bool hot) {
            if (len <= 0 || (vertical && (x < 0 || x >= s.Width)) || (!vertical && (y < 1 || y >= s.Height - 1))) {
                return;
            }
            byte a = hot ? Theme.TabActive : Color.Attr(Theme.TabRow >> 4, Theme.TabRow >> 4);
            char c = s.Ascii && !hot ? (vertical ? ':' : '-') : ' ';
            for (int i = 0; i < len; i++) {
                int cx = vertical ? x : x + i;
                int cy = vertical ? y + i : y;
                s.Put(cx, cy, c, a);
                if (!hot && Theme.SplitterRgb >= 0) {
                    s.SetBgRgb(cx, cy, Theme.SplitterRgb);
                }
            }
            if (hot && len > 2) {
                s.Put(vertical ? x : x + len / 2, vertical ? y + len / 2 : y, s.Ascii ? (vertical ? '-' : '|') : vertical ? '↔' : '↕', a);
            }
        }

        /// <summary>Gives the side bars, the panel, the tab rows and the activity bar their surface colors (256-color terminals).</summary>
        void TintSurfaces(Screen s, List<DockArea> areas) {
            if (Theme.ActivitySurface != null) {
                s.TintBg(new Rect(0, 1, s.Width, s.Height - 2), Theme.ActivitySurface.Slot, Theme.ActivitySurface.Rgb);   // the page
                s.TintBg(new Rect(0, 1, s.Width, s.Height - 2), 0, Theme.ActivitySurface.Rgb);
            }
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                if (ar.Site == DockSite.Editor && Theme.EditorSurface != null) {
                    s.TintBg(ar.All, Theme.EditorSurface.Slot, Theme.EditorSurface.Rgb);
                }
            }
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                Surface body = ar.Site == DockSite.Left || ar.Site == DockSite.Right ? Theme.SideSurface : ar.Site == DockSite.Bottom ? Theme.PanelSurface : null;
                if (body != null) {
                    s.TintBg(ar.All, body.Slot, body.Rgb);
                }
                if (Theme.TabsSurface != null && IsCollapsed(ar.Site)) {
                    s.TintBg(ar.All, Theme.TabsSurface.Slot, Theme.TabsSurface.Rgb);
                }
            }
        }

        /// <summary>True when the active window lives in this area (its frame is the double accent line).</summary>
        bool HasFocus(DockArea ar) {
            Window a = ActiveWindow;
            return a != null && a.Dock == ar.Site && GroupOf(a) == ar.Group;
        }

        /// <summary>
        /// Draws the frame of an area: thin with round corners, or the double line in the accent color where the
        /// active window is. The top line is drawn by DrawTabs (titles and buttons sit in it).
        /// </summary>
        void DrawAreaFrame(Screen s, DockArea ar) {
            Rect r = ar.All;
            if (r.W < 2 || r.H < 2) {
                return;
            }
            bool focus = HasFocus(ar);
            byte a = focus ? Theme.TabRowFocus : Theme.Frame;
            char v = s.Ascii ? '|' : focus ? '║' : '│';
            char h = s.Ascii ? '-' : focus ? '═' : '─';
            int x2 = r.X + r.W - 1;
            int y2 = r.Y + r.H - 1;
            s.Fill(new Rect(r.X, r.Y + 1, r.W, r.H - 1), ' ', Theme.AreaBody);
            for (int y = r.Y + 1; y < y2; y++) {
                s.Put(r.X, y, v, a);
                s.Put(x2, y, v, a);
            }
            for (int x = r.X + 1; x < x2; x++) {
                s.Put(x, y2, h, a);
            }
            s.Put(r.X, y2, s.Ascii ? '+' : focus ? '╚' : '╰', a);
            s.Put(x2, y2, s.Ascii ? '+' : focus ? '╝' : '╯', a);
            if (!focus && Theme.FrameRgb >= 0) {
                for (int y = r.Y + 1; y <= y2; y++) {
                    s.SetFgRgb(r.X, y, Theme.FrameRgb);
                    s.SetFgRgb(x2, y, Theme.FrameRgb);
                }
                for (int x = r.X + 1; x < x2; x++) {
                    s.SetFgRgb(x, y2, Theme.FrameRgb);
                }
            }
        }

        /// <summary>Gives the thin line cells of a tab row their RGB frame color (titles and buttons keep theirs).</summary>
        void TintTopLine(Screen s, DockArea ar) {
            if (Theme.FrameRgb < 0 || HasFocus(ar)) {
                return;
            }
            for (int x = ar.Tabs.X; x < ar.Tabs.X + ar.Tabs.W; x++) {
                char c = s.CharAt(x, ar.Tabs.Y);
                if (c == '─' || c == '╭' || c == '╮' || c == '-' || c == '+') {
                    s.SetFgRgb(x, ar.Tabs.Y, Theme.FrameRgb);
                }
            }
        }

        /// <summary>Draws the tab row of an area and records the click regions.</summary>
        void DrawTabs(Screen s, DockArea ar) {
            List<Window> tabs = TabsOf(ar.Site, ar.Group);
            Window front = FrontOf(ar.Site, ar.Group);
            bool focus = HasFocus(ar);
            byte line = focus ? Theme.TabRowFocus : Theme.Frame;
            s.Fill(ar.Tabs, s.Ascii ? (focus ? '=' : '-') : (focus ? '═' : '─'), line);    // the top line of the frame
            if (ar.Tabs.W >= 2) {
                s.Put(ar.Tabs.X, ar.Tabs.Y, s.Ascii ? '+' : focus ? '╔' : '╭', line);
                s.Put(ar.Tabs.X + ar.Tabs.W - 1, ar.Tabs.Y, s.Ascii ? '+' : focus ? '╗' : '╮', line);
            }
            int x = ar.Tabs.X + 3;
            int end = DrawRowButtons(s, ar, front);
            int max = TabMaxWidth;              // too many tabs for the row: the front tab keeps its title, the others
            int need = 0;                       // get an even share of the rest, at least 10
            for (int i = 0; i < tabs.Count; i++) {
                need += TabCells(tabs[i], TabMaxWidth);
            }
            if (need > end - x && tabs.Count > 1) {
                int rest = end - x - OverflowCells;
                int others = 0;
                for (int i = 0; i < tabs.Count; i++) {
                    if (tabs[i] == front) {
                        rest -= TabCells(tabs[i], TabMaxWidth);
                    } else {
                        rest -= TabCells(tabs[i], 0);
                        others++;
                    }
                }
                max = Math.Max(10, Math.Min(TabMaxWidth, rest / Math.Max(1, others)));
            }
            _tabFront = front;
            _tabShare = max;
            // the tabs that fit, from a first one chosen so that the front tab is among them; a tab "+N ▾" lists the rest
            int first = 0;
            int fit = TabsFitting(tabs, 0, end - x - OverflowCells);
            int fi = tabs.IndexOf(front);
            while (fi >= first + fit && first < tabs.Count - 1) {
                first++;
                fit = TabsFitting(tabs, first, end - x - OverflowCells);
            }
            if (first == 0 && need <= end - x) {
                fit = tabs.Count;               // all fit when no "+N" is needed
            }
            for (int i = first; i < first + fit && i < tabs.Count && x < end - 4; i++) {
                Window w = tabs[i];
                bool isFront = w == front;
                byte a = isFront ? (focus ? Theme.TabActive : Theme.TabFront) : Theme.Tab;   // the front tab is a block
                int room = end - x - (TabCloses(w) ? 2 : 0) - 2 - (fit < tabs.Count ? OverflowCells : 0);    // the text between its blanks
                string t = Hot.ShortenName(TabText(w), Math.Min(w == front ? TabMaxWidth : max, room));
                if (t.Length < 1) {
                    break;
                }
                int len = t.Length + 2;
                if (w != ActiveWindow && PointerY == ar.Tabs.Y && PointerX >= x && PointerX < x + len + (TabCloses(w) ? 2 : 0)) {
                    a = Theme.Hover;
                }
                // every tab stands between two brackets in the frame line, so that tabs read as tabs; the brackets are
                // single or double as the line is (never a mixed character), the front tab has bold text
                s.Put(x - 1, ar.Tabs.Y, s.Ascii ? '|' : focus ? '╣' : '┤', line);
                s.Text(x, ar.Tabs.Y, " " + t + " ", a);
                if (isFront) {
                    for (int k = 0; k < len + (TabCloses(w) ? 2 : 0); k++) {
                        s.SetStyle(x + k, ar.Tabs.Y, Screen.StyleBold);
                    }
                }
                TabHit h = new TabHit();
                h.R = new Rect(x, ar.Tabs.Y, len, 1);
                h.W = w;
                _tabHits.Add(h);
                x += len;
                if (TabCloses(w)) {
                    s.Text(x, ar.Tabs.Y, s.Ascii ? "x " : "× ", a);
                    TabHit c = new TabHit();
                    c.R = new Rect(x, ar.Tabs.Y, 2, 1);
                    c.W = w;
                    c.Close = true;
                    _tabHits.Add(c);
                    x += 2;
                }
                s.Put(x, ar.Tabs.Y, s.Ascii ? '|' : focus ? '╠' : '├', line);
                int left = h.R.X - 1;
                s.TabEnd(left, ar.Tabs.Y, true, h.R.X, left, isFront);
                s.TabEnd(x, ar.Tabs.Y, false, h.R.X, x, isFront);
                x += 3;
            }
            int hidden = tabs.Count - fit;
            string more = "+" + hidden + (s.Ascii ? " v" : " ▾");
            if (hidden > 0 && x + more.Length + 2 < end) {
                // drawn as a tab of its own, so that it reads as "there are more tabs"; a click lists them
                List<Window> rest = new List<Window>();
                for (int i = 0; i < tabs.Count; i++) {
                    if (i < first || i >= first + fit) {
                        rest.Add(tabs[i]);
                    }
                }
                int len = more.Length + 2;
                byte a = PointerY == ar.Tabs.Y && PointerX >= x && PointerX < x + len ? Theme.Hover : Theme.Tab;
                s.Put(x - 1, ar.Tabs.Y, s.Ascii ? '|' : focus ? '╣' : '┤', line);
                s.Text(x, ar.Tabs.Y, " " + more + " ", a);
                s.Put(x + len, ar.Tabs.Y, s.Ascii ? '|' : focus ? '╠' : '├', line);
                s.TabEnd(x - 1, ar.Tabs.Y, true, x, x - 1, false);
                s.TabEnd(x + len, ar.Tabs.Y, false, x, x + len, false);
                TabHit h = new TabHit();
                h.R = new Rect(x, ar.Tabs.Y, len, 1);
                h.Button = new TitleButton(' ', ' ', hidden + " more tabs: click for the list", delegate() {
                    Menu m = new Menu("Tabs");
                    for (int i = 0; i < rest.Count; i++) {
                        Window w = rest[i];
                        m.Add(TabText(w).Replace('~', '-'), "", null, "Show this tab").Do(delegate() { Activate(w); });
                    }
                    OpenPopup(m, h.R.X, h.R.Y + 1, true);
                }, null);
                _tabHits.Add(h);
            }
        }

        const int OverflowCells = 8;            // the room of the "+N ▾" tab with its brackets

        /// <summary>Cells a tab takes in the row with its text cut to max: brackets, blanks, text, close mark, line cell.</summary>
        int TabCells(Window w, int max) {
            return Math.Min(max, TabText(w).Length) + 2 + (TabCloses(w) ? 2 : 0) + 3;
        }

        Window _tabFront;                       // DrawTabs: the front tab and the share of the others
        int _tabShare;

        /// <summary>How many tabs from first on fit into room cells.</summary>
        int TabsFitting(List<Window> tabs, int first, int room) {
            int n = 0;
            int used = 0;
            for (int i = first; i < tabs.Count; i++) {
                int c = TabCells(tabs[i], tabs[i] == _tabFront ? TabMaxWidth : _tabShare);
                if (used + c > room) {
                    break;
                }
                used += c;
                n++;
            }
            return Math.Max(1, n);
        }

        /// <summary>The longest tab title; longer ones are shortened with "…"</summary>
        public int TabMaxWidth { get; set; } = 24;

        /// <summary>
        /// Draws a collapsed area: an open button, then the window titles (down the strip of a side bar, along the
        /// row of the panel); clicking a title opens the area with that window in front.
        /// </summary>
        void DrawCollapsed(Screen s, DockArea ar) {
            Rect all = ar.All;
            s.Fill(all, ' ', Theme.TabRow);
            DockSite site = ar.Site;
            char icon = site == DockSite.Left ? '»' : site == DockSite.Right ? '«' : '▲';
            char ascii = site == DockSite.Left ? '>' : site == DockSite.Right ? '<' : '^';
            TitleButton open = new TitleButton(icon, ascii, "open the area again", delegate() { SetCollapsed(site, false); }, null);
            bool vertical = site != DockSite.Bottom;
            RowButton(s, ar, open, null, vertical ? ar.Tabs.X + 1 : ar.Tabs.X + 1);
            List<Window> tabs = TabsOf(site, -1);
            int x = ar.Tabs.X + 4;
            int y = ar.Tabs.Y + 2;
            int endX = all.X + all.W;
            int endY = all.Y + all.H;
            for (int i = 0; i < tabs.Count; i++) {
                Window w = tabs[i];
                int room = vertical ? endY - y - 2 : endX - x - 2;
                string t = Hot.ShortenName(TabText(w), Math.Min(TabMaxWidth, room));
                int len = t.Length;
                if (len < 2) {
                    break;
                }
                byte a = w == ActiveWindow ? Theme.TabActive : Theme.RowButtons;
                TabHit h = new TabHit();
                h.W = w;
                h.Button = new TitleButton(' ', ' ', "open " + TabText(w), delegate() { SetCollapsed(site, false); Activate(w); }, null);
                // a block of its own color, drawn like a folded drawer's title (Drawer.StripBlock)
                if (vertical) {
                    h.R = Drawer.StripBlock(s, ar.Tabs.X, y, all.W, t, a, true);
                    y += len + 3;
                } else {
                    h.R = Drawer.StripBlock(s, x, ar.Tabs.Y, 0, t, a, false);
                    x += len + 3;
                }
                _tabHits.Add(h);
            }
        }

        /// <summary>
        /// Draws the buttons at the right end of a tab row: the switches of the front window, the area's layout buttons
        /// and the menu button "…" with every action in words; returns where the tabs must end. When the row is short
        /// the switches go first, then the layout buttons; the menu button always stays. An empty editor area has none:
        /// there is nothing to split, enlarge or act on.
        /// </summary>
        int DrawRowButtons(Screen s, DockArea ar, Window front) {
            int end = ar.Tabs.X + ar.Tabs.W - 2;        // the corner and one line cell stay
            if (front == null && ar.Site == DockSite.Editor) {
                return end;
            }
            List<TitleButton> list = new List<TitleButton>();
            List<TitleButton> sw = front != null && WindowButtons != null ? WindowButtons(front) : new List<TitleButton>();
            List<TitleButton> area = AreaButtons != null ? AreaButtons(ar, front) : new List<TitleButton>();
            const int minTabs = 12;
            if (ar.Tabs.W - (sw.Count + area.Count + 1) * ButtonWidth - 1 >= minTabs) {
                list.AddRange(sw);
                list.AddRange(area);
            } else if (ar.Tabs.W - (area.Count + 1) * ButtonWidth - 1 >= minTabs) {
                list.AddRange(area);
            }
            if (WindowMenu != null) {
                DockArea where = ar;
                Window win = front;
                list.Add(new TitleButton('…', '=', "more: every action for this area and its window, in words", delegate() {
                    Menu m = WindowMenu(where, win);
                    if (m != null) {
                        OpenPopup(m, MouseX, MouseY);
                    }
                }, null));
            }
            int need = list.Count * ButtonWidth + 1;
            if (list.Count == 0 || ar.Tabs.W - need < 3) {
                return end;
            }
            int x = end - need + 1;
            int start = x - 1;
            s.Put(start, ar.Tabs.Y, ' ', Theme.RowButtons);
            for (int i = 0; i < list.Count; i++) {
                x = RowButton(s, ar, list[i], front, x);
            }
            return start;
        }

        /// <summary>What the thing under the pointer in the workbench does: a button, a tab (its full title), an activity.</summary>
        Window _moveOver;                       // the window that last got a pointer move
        /// <summary>True when the last pointer move went to a window (the screen is drawn again then).</summary>
        internal bool MoveDelivered;

        /// <summary>Gives a pointer move (no button down) to the window under the pointer that asks for it (Window.WantsMove); the one left gets OnPointerLeave.</summary>
        void DeliverMove(KeyEvent e) {
            Window over = null;
            for (int i = Windows.Count - 1; i >= 0 && over == null; i--) {
                Window w = Windows[i];
                if (w.Dock == DockSite.Float && w.Bounds.Contains(e.X, e.Y)) {
                    over = w;
                }
            }
            if (over == null && e.X >= ActivityWidth && e.Y > 0) {
                List<DockArea> areas = Areas();
                for (int i = 0; i < areas.Count && over == null; i++) {
                    if (areas[i].Content.Contains(e.X, e.Y) && !IsCollapsed(areas[i].Site)) {
                        over = FrontOf(areas[i].Site, areas[i].Group);
                    }
                }
            }
            if (over != null && !over.WantsMove) {
                over = null;
            }
            if (_moveOver != null && _moveOver != over) {
                _moveOver.OnPointerLeave();
                MoveDelivered = true;
            }
            _moveOver = over;
            if (over != null) {
                MoveDelivered = true;
                over.OnPointerMove(e);
            }
        }

        string WorkbenchHover(int x, int y) {
            for (int i = Windows.Count - 1; i >= 0; i--) {
                Window w = Windows[i];
                if (w.Dock == DockSite.Float && w.Bounds.Contains(x, y)) {
                    TitleButton fb = w.FrameButtonAt(x, y);
                    return fb != null ? fb.Hint : "";
                }
            }
            if (x < ActivityWidth) {
                if ((y - 1) % 2 == 0) {
                    int idx = (y - 1) / 2;
                    if (idx >= 0 && idx < Activities.Count) {
                        return Activities[idx].Hint;
                    }
                }
                return "";
            }
            List<DockArea> areas = Areas();
            for (int i = 0; i < areas.Count; i++) {
                Window fw = FrontOf(areas[i].Site, areas[i].Group);
                if (fw != null && areas[i].Content.Contains(x, y)) {
                    string wh = fw.HoverHint(x, y);
                    if (wh.Length > 0) {
                        return wh;
                    }
                }
            }
            int sp = SplitterAt(x, y, areas);
            if (sp == 3) {
                return "drag the line to change the panel height";
            }
            if (sp >= 1000) {
                return "drag the line to change the heights";
            }
            if (sp != 0) {
                return "drag the line to change the widths";
            }
            for (int i = 0; i < _tabHits.Count; i++) {
                TabHit h = _tabHits[i];
                if (!h.R.Contains(x, y)) {
                    continue;
                }
                if (h.Button != null) {
                    return h.Button.Hint;
                }
                if (h.Close) {
                    return "close " + TabText(h.W);
                }
                return h.W != null ? h.W.Title : "";
            }
            for (int i = 0; i < areas.Count; i++) {
                if (areas[i].Site == DockSite.Bottom && areas[i].Tabs.Contains(x, y)) {
                    return "drag the line to change the panel height";
                }
            }
            return "";
        }

        /// <summary>Draws one row button and records its click region; returns the next column.</summary>
        int RowButton(Screen s, DockArea ar, TitleButton b, Window front, int x) {
            byte a = front == null && ar.Site != DockSite.Float && IsCollapsed(ar.Site) ? Theme.TabRow : Theme.RowButtons;
            bool hover = PointerY == ar.Tabs.Y && PointerX >= x && PointerX < x + ButtonWidth;
            if (hover) {
                a = Theme.Hover;
            }
            s.Put(x, ar.Tabs.Y, s.Ascii ? b.Ascii : b.Icon, b.IsOn && !hover ? Theme.BarButtonOn : a);
            s.Put(x + 1, ar.Tabs.Y, ' ', a);
            s.Picture(x, ar.Tabs.Y, ButtonWidth, b.Picture ?? IconPicture.Of(b.Icon));
            TabHit h = new TabHit();
            h.R = new Rect(x, ar.Tabs.Y, ButtonWidth, 1);
            h.W = front;
            h.Button = b;
            _tabHits.Add(h);
            return x + ButtonWidth;
        }

        /// <summary>Title on a tab: the short title, a file name without its directory, and a dot for unsaved changes.</summary>
        static string TabText(Window w) {
            string t = w.TabTitle ?? w.Title;
            int slash = Math.Max(t.LastIndexOf('/'), t.LastIndexOf('\\'));
            if (w.TabTitle == null && slash >= 0 && slash < t.Length - 1) {
                t = t.Substring(slash + 1);
            }
            return t;
        }

        // Mouse in the workbench: floating windows, activity bar, splitters, tabs and the docked windows.
        /// <summary>Right click on the parts of the workbench itself (activity bar, splitters, empty areas)</summary>
        public Func<string, Menu> ChromeMenu { get; set; }

        /// <summary>Opens the menu of a workbench part at the pointer, if the application has one for it.</summary>
        void OpenChromeMenu(string what, KeyEvent e) {
            if (ChromeMenu == null || Modal.Count > 0) {
                return;
            }
            Menu m = ChromeMenu(what);
            if (m != null && m.Items.Count > 0) {
                OpenPopup(m, e.X, e.Y);
            }
        }

        bool WorkbenchMouse(KeyEvent e) {
            if (_split != 0 || _tabDrag != null) {
                DragWorkbench(e);
                return true;
            }
            for (int i = Windows.Count - 1; i >= 0; i--) {
                Window w = Windows[i];
                if (w.Dock == DockSite.Float && w.Bounds.Contains(e.X, e.Y)) {
                    if (w != ActiveWindow && e.Mouse == MouseKind.Press) {
                        Activate(w);
                    }
                    if (TryContextMenu(w, e)) {
                        return true;
                    }
                    w.DispatchMouse(e);
                    return true;
                }
            }
            if (e.X < ActivityWidth) {
                if (e.Mouse == MouseKind.Press && (e.Y - 1) % 2 == 0) {
                    int idx = (e.Y - 1) / 2;
                    if (idx >= 0 && idx < Activities.Count) {
                        if (e.Button == 2) {
                            OpenChromeMenu("activity:" + Activities[idx].Command, e);
                        } else {
                            Execute(Activities[idx].Command);
                        }
                    }
                } else if (e.Mouse == MouseKind.Press && e.Button == 2) {
                    OpenChromeMenu("activity:", e);
                }
                return true;
            }
            List<DockArea> areas = Areas();
            if (e.Mouse == MouseKind.Press) {
                for (int i = 0; EmptyEditorMouse != null && i < areas.Count; i++) {
                    if (areas[i].Site == DockSite.Editor && FrontOf(areas[i].Site, areas[i].Group) == null && areas[i].Content.Contains(e.X, e.Y)
                        && EmptyEditorMouse(e)) {
                        return true;
                    }
                }
                int sp = SplitterAt(e.X, e.Y, areas);
                if (sp != 0 && e.Button == 2) {
                    OpenChromeMenu("splitter:" + sp, e);
                    return true;
                }
                if (sp != 0) {
                    _split = sp;
                    return true;
                }
                for (int i = 0; i < _tabHits.Count; i++) {
                    TabHit h = _tabHits[i];
                    if (h.R.Contains(e.X, e.Y) && e.Button == 2 && h.W != null && WindowMenu != null) {
                        // right click on a tab: the window menu of its area
                        Activate(h.W);
                        for (int k = 0; k < areas.Count; k++) {
                            if (areas[k].Tabs.Contains(e.X, e.Y)) {
                                OpenPopup(WindowMenu(areas[k], h.W), e.X, e.Y + 1);
                                break;
                            }
                        }
                        return true;
                    }
                    if (h.R.Contains(e.X, e.Y) && e.Button == 1 && h.W != null && h.Button == null && h.W.Closable) {
                        CloseWindow(h.W);       // the middle button closes a tab, like in browsers and other editors
                        return true;
                    }
                    if (h.R.Contains(e.X, e.Y)) {
                        if (h.Button != null) {
                            if (h.W != null && h.W != ActiveWindow) {
                                Activate(h.W);
                            }
                            h.Button.Click();
                        } else if (h.Close) {
                            CloseWindow(h.W);
                        } else {
                            Activate(h.W);
                            _tabDrag = h.W == _solo ? null : h.W;
                            _tabMoved = false;
                        }
                        return true;
                    }
                }
                for (int i = 0; i < areas.Count; i++) {
                    if (areas[i].Site == DockSite.Bottom && areas[i].Tabs.Contains(e.X, e.Y)) {
                        _split = 3;             // the panel's tab row is its splitter
                        return true;
                    }
                }
            }
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                if (!ar.Content.Contains(e.X, e.Y)) {
                    continue;
                }
                if (IsCollapsed(ar.Site)) {
                    if (e.Mouse == MouseKind.Press && e.Button == 2) {
                        OpenChromeMenu("collapsed:" + ar.Site, e);
                    }
                    return true;
                }
                Window w = FrontOf(ar.Site, ar.Group);
                if (w == null) {
                    if (e.Mouse == MouseKind.Press && e.Button == 2) {
                        OpenChromeMenu("empty:" + ar.Site, e);
                    }
                    return true;
                }
                if (w != ActiveWindow && e.Mouse == MouseKind.Press) {
                    Activate(w);
                }
                if (TryContextMenu(w, e)) {
                    return true;
                }
                w.DispatchMouse(e);
                return true;
            }
            return true;
        }

        /// <summary>
        /// Moves the splitter left of editor column c to column x: the columns left of it keep their widths, the one
        /// just left of the splitter takes the change.
        /// </summary>
        void ResizeGroups(int c, int x) {
            List<DockArea> areas = Areas();
            int cols = ColumnOfGroup(EditorGroups - 1) + 1;
            List<int> widths = new List<int>();
            for (int i = 0; i < cols - 1; i++) {
                widths.Add(10);
            }
            int startOfLeft = -1;
            for (int i = 0; i < areas.Count; i++) {
                if (areas[i].Site != DockSite.Editor) {
                    continue;
                }
                int col = ColumnOfGroup(areas[i].Group);
                if (col < cols - 1) {
                    widths[col] = areas[i].All.W;
                }
                if (col == c - 1) {
                    startOfLeft = areas[i].All.X;
                }
            }
            if (c < 1 || startOfLeft < 0 || c - 1 >= widths.Count) {
                return;
            }
            widths[c - 1] = Math.Max(10, x - startOfLeft);
            _groupW.Clear();
            _groupW.AddRange(widths);
        }

        /// <summary>Site of a row splitter code (1000+g editors, 2000+g left side bar, 3000+g right side bar).</summary>
        static DockSite SplitSite(int code) {
            return code >= 3000 ? DockSite.Right : code >= 2000 ? DockSite.Left : DockSite.Editor;
        }

        /// <summary>Row splitter code of an area's upper edge.</summary>
        static int RowCode(DockArea ar) {
            return (ar.Site == DockSite.Right ? 3000 : ar.Site == DockSite.Left ? 2000 : 1000) + ar.Group;
        }

        /// <summary>True when the cell is the edge above an editor group that has another group above it in its column.</summary>
        bool RowEdge(DockArea ar, int x, int y) {
            if (!Stacks(ar.Site) || ar.Group == 0 || (ar.Site == DockSite.Editor && ColumnOfGroup(ar.Group) != ColumnOfGroup(ar.Group - 1)) || IsCollapsed(ar.Site)) {
                return false;
            }
            return y == ar.All.Y - 1 && x >= ar.All.X && x < ar.All.X + ar.All.W;
        }

        /// <summary>Moves the edge above editor group g to row y: the group above it takes the change.</summary>
        void ResizeRows(DockSite site, int g, int y) {
            List<DockArea> areas = Areas();
            List<int> heights = new List<int>();
            for (int i = 0; i < GroupsOf(site); i++) {
                heights.Add(-1);
            }
            int topOfUpper = -1;
            for (int i = 0; i < areas.Count; i++) {
                if (areas[i].Site != site || areas[i].Group >= heights.Count) {
                    continue;
                }
                heights[areas[i].Group] = areas[i].All.H;
                if (areas[i].Group == g - 1) {
                    topOfUpper = areas[i].All.Y;
                }
            }
            if (g < 1 || topOfUpper < 0) {
                return;
            }
            heights[g - 1] = Math.Max(4, y - topOfUpper);
            List<int> store = HeightsOf(site);
            store.Clear();
            store.AddRange(heights);
        }

        /// <summary>Dragging a splitter or a tab; releasing a tab over another area docks its window there.</summary>
        void DragWorkbench(KeyEvent e) {
            if (_split == 1) {
                LeftWidth = Math.Max(10, e.X - ActivityWidth);
                _leftDragged = true;
                LeftCollapsed = false;
            } else if (_split == 2) {
                RightWidth = Math.Max(10, Screen.Width - e.X - 1);
                RightCollapsed = false;
            } else if (_split == 3) {
                if (e.Mouse == MouseKind.Drag) {
                    BottomCollapsed = false;
                }
                BottomHeight = Math.Max(4, Screen.Height - 1 - e.Y);
                PanelMaximized = false;
            } else if (_split >= 1000) {
                ResizeRows(SplitSite(_split), _split % 1000, e.Y);
            } else if (_split >= 10) {
                ResizeGroups(_split - 10, e.X);
            } else if (_tabDrag != null) {
                _dragAtX = e.X;
                _dragAtY = e.Y;
                if (e.Mouse == MouseKind.Drag) {
                    _tabMoved = true;
                }
                if (e.Mouse == MouseKind.Release && _tabMoved) {
                    DropTab(_tabDrag, e.X, e.Y);
                    Hint = "";
                }
            }
            if (e.Mouse == MouseKind.Release) {
                _split = 0;
                _tabDrag = null;
            }
        }

        /// <summary>
        /// The place for a window dropped at a screen cell: the screen edges dock left, right and at the bottom (also
        /// when that area is empty), an area docks into it (its right fifth opens a new editor group), elsewhere the
        /// window floats. With tabRowOnly (a floating window moved by its title) only the edges and tab rows dock.
        /// </summary>
        public DropPlace DropAt(Window w, int x, int y, bool tabRowOnly) {
            DropPlace p = new DropPlace();
            Rect all = new Rect(ActivityWidth, 1, Screen.Width - ActivityWidth, Screen.Height - 2);
            if (x < ActivityWidth + 1) {
                return Place(DockSite.Left, 0, new Rect(all.X, all.Y, Math.Min(LeftWidth, all.W / 2), all.H), "side bar");
            }
            if (x >= Screen.Width - 2) {
                int rw = Math.Min(RightWidth, all.W / 2);
                return Place(DockSite.Right, 0, new Rect(all.X + all.W - rw, all.Y, rw, all.H), "secondary side bar");
            }
            if (y >= Screen.Height - 2) {
                int bh = Math.Min(BottomHeight, all.H / 2);
                return Place(DockSite.Bottom, 0, new Rect(all.X, all.Y + all.H - bh, all.W, bh), "panel");
            }
            List<DockArea> areas = Areas();
            for (int i = 0; i < areas.Count; i++) {
                DockArea ar = areas[i];
                Rect r = ar.All;
                if (!r.Contains(x, y) || (tabRowOnly && !ar.Tabs.Contains(x, y)) || (_solo != null && ar.Site == DockSite.Editor)) {
                    continue;
                }
                bool alone = w.Dock == ar.Site && GroupOf(w) == ar.Group && TabsOf(ar.Site, ar.Group).Count <= 1;
                if (ar.Site == DockSite.Editor && ar.Group == EditorGroups - 1 && x >= r.X + r.W * 4 / 5 && !alone) {
                    return Place(DockSite.Editor, EditorGroups, new Rect(r.X + r.W / 2, r.Y, r.W - r.W / 2, r.H), "new editor group");
                }
                if (Stacks(ar.Site) && !IsCollapsed(ar.Site) && r.H >= 8 && y >= r.Y + r.H * 4 / 5 && !alone && GroupsOf(ar.Site) < MaxEditorGroups) {
                    DropPlace below = Place(ar.Site, ar.Group, new Rect(r.X, r.Y + r.H / 2, r.W, r.H - r.H / 2), "new group below");
                    below.Below = true;
                    return below;
                }
                string name = ar.Site == DockSite.Editor ? "editor group " + (ar.Group + 1) : ar.Site == DockSite.Left ? "side bar" : ar.Site == DockSite.Right ? "secondary side bar" : "panel";
                return Place(ar.Site, ar.Group, r, name);
            }
            p.Dock = false;
            p.Name = "floating";
            return p;
        }

        /// <summary>A dock place with its preview.</summary>
        static DropPlace Place(DockSite site, int group, Rect preview, string name) {
            DropPlace p = new DropPlace();
            p.Dock = true;
            p.Site = site;
            p.Group = group;
            p.Preview = preview;
            p.Name = name;
            return p;
        }

        /// <summary>Docks a window in a new group below group g of a site (where groups stack).</summary>
        public void DockBelow(Window w, DockSite site, int g) {
            int ng = InsertGroupBelow(site, g);
            DockWindow(w, site, ng < 0 ? g : ng);
        }

        /// <summary>Docks a dragged tab where it was dropped, or lets it float there.</summary>
        void DropTab(Window w, int x, int y) {
            DropPlace p = DropAt(w, x, y, false);
            if (p.Dock && p.Below) {
                DockBelow(w, p.Site, p.Group);
            } else if (p.Dock) {
                DockWindow(w, p.Site, p.Group);
            } else if (!StaysDocked(w)) {
                DockWindow(w, DockSite.Float, 0);
                w.Place(new Rect(x - 2, y, w.Bounds.W, w.Bounds.H));
            }
            CompactGroups();
        }

        /// <summary>True when a window is open and its side bar or panel is not hidden.</summary>
        public bool PanelShown(Window w) {
            if (w == null || !Windows.Contains(w)) {
                return false;
            }
            return !(w.Dock == DockSite.Right && RightHidden) && !(w.Dock == DockSite.Left && LeftHidden) && !(w.Dock == DockSite.Bottom && BottomHidden);
        }

        /// <summary>
        /// Shows a side panel at the right, next to beside (when that is open there) as a tab of its group, or below
        /// it when stacked; a panel already in front closes, one behind another tab comes to the front, one the user
        /// docked elsewhere shows there. True when it shows now.
        /// </summary>
        public bool ToggleSidePanel(Window w, Window beside, bool stacked) {
            if (PanelShown(w)) {
                if (FrontOf(w.Dock, GroupOf(w)) == w) {
                    CloseWindow(w);
                    return false;
                }
                Activate(w);
                return true;
            }
            if (Windows.Contains(w)) {
                if (w.Dock == DockSite.Right) {
                    RightHidden = false;
                } else if (w.Dock == DockSite.Left) {
                    LeftHidden = false;
                } else if (w.Dock == DockSite.Bottom) {
                    BottomHidden = false;
                }
                Activate(w);
                return true;
            }
            AddWindow(w);
            RightHidden = false;
            if (beside != null && Windows.Contains(beside) && beside.Dock == DockSite.Right) {
                if (stacked) {
                    DockBelow(w, DockSite.Right, GroupOf(beside));
                } else {
                    DockWindow(w, DockSite.Right, GroupOf(beside));
                }
            } else {
                DockWindow(w, DockSite.Right, 0);
            }
            return true;
        }

        /// <summary>Puts two open side panels at the right one above the other (stacked) or as tabs of one group; the focus stays.</summary>
        public void ArrangeSidePanels(Window a, Window b, bool stacked) {
            if (a == null || b == null || !Windows.Contains(a) || !Windows.Contains(b)) {
                return;
            }
            Window front = ActiveWindow;
            RightHidden = false;
            DockWindow(a, DockSite.Right, 0);
            DockWindow(b, DockSite.Right, 0);
            CompactGroups();
            if (stacked) {
                DockBelow(b, DockSite.Right, 0);
            }
            if (front != null && Windows.Contains(front)) {
                Activate(front);
            }
        }

        /// <summary>A floating window reports its title drag; on release it docks when dropped on a tab row or an edge.</summary>
        public void FloatDragged(Window w, int x, int y, bool released) {
            _floatDrag = released ? null : w;
            _dragAtX = x;
            _dragAtY = y;
            if (released) {
                DropPlace p = DropAt(w, x, y, true);
                if (p.Dock && p.Below) {
                    DockBelow(w, p.Site, p.Group);
                    CompactGroups();
                    Hint = TabText(w) + " docked in the " + p.Name;
                } else if (p.Dock) {
                    DockWindow(w, p.Site, p.Group);
                    CompactGroups();
                    Hint = TabText(w) + " docked in the " + p.Name;
                } else {
                    Hint = "";
                }
            }
        }

        /// <summary>While a tab or a floating window is dragged: marks where it would dock and names the place.</summary>
        void DrawDropGuide(Screen s) {
            Window w = null;
            DropPlace p = new DropPlace();
            if (_tabDrag != null && _tabMoved) {
                w = _tabDrag;
                p = DropAt(w, _dragAtX, _dragAtY, false);
            } else if (_floatDrag != null) {
                w = _floatDrag;
                p = DropAt(w, _dragAtX, _dragAtY, true);
                if (!p.Dock) {
                    Hint = "drop on a tab row or a screen edge to dock " + TabText(w);
                    return;
                }
            }
            if (w == null) {
                return;
            }
            Hint = p.Dock ? "release to dock " + TabText(w) + " in the " + p.Name : "release to let " + TabText(w) + " float here";
            if (!p.Dock) {
                return;
            }
            Rect r = p.Preview;
            char h = s.Ascii ? '-' : '═';
            char v = s.Ascii ? '|' : '║';
            byte a = Theme.DropGuide;
            for (int x = r.X; x < r.X + r.W; x++) {
                s.Put(x, r.Y, h, a);
                s.Put(x, r.Y + r.H - 1, h, a);
            }
            for (int y = r.Y; y < r.Y + r.H; y++) {
                s.Put(r.X, y, v, a);
                s.Put(r.X + r.W - 1, y, v, a);
            }
            string label = " " + p.Name + " ";
            if (label.Length < r.W - 2) {
                s.Text(r.X + (r.W - label.Length) / 2, r.Y + r.H / 2, label, a);
            }
        }

        /// <summary>Removes empty editor groups (the windows of later groups move one group to the left).</summary>
        public void CompactGroups() {
            CompactSide(DockSite.Left);
            CompactSide(DockSite.Right);
            for (int g = EditorGroups - 1; g >= 0 && EditorGroups > 1 && _solo == null; g--) {
                if (FrontOf(DockSite.Editor, g) != null) {
                    continue;
                }
                for (int i = 0; i < Windows.Count; i++) {
                    if (Windows[i].Dock == DockSite.Editor && Windows[i].Group > g) {
                        Windows[i].Group--;
                    }
                }
                SyncColumns();
                _groupCol.RemoveAt(g);
                EditorGroups--;
                _groupW.Clear();
                _groupH.Clear();
                if (_groupCol.Count > 0) {
                    SyncColumns();
                }
            }
        }

        /// <summary>Removes empty groups of a side bar (the windows of later groups move one group up).</summary>
        void CompactSide(DockSite site) {
            for (int g = GroupsOf(site) - 1; g >= 0 && GroupsOf(site) > 1; g--) {
                if (FrontOf(site, g) != null) {
                    continue;
                }
                for (int i = 0; i < Windows.Count; i++) {
                    if (Windows[i].Dock == site && Windows[i].Group > g) {
                        Windows[i].Group--;
                    }
                }
                SetGroups(site, GroupsOf(site) - 1);
                HeightsOf(site).Clear();
            }
        }

        /// <summary>Moves the active editor into the next group (a new one when it is in the last group).</summary>
        public void SplitEditor() {
            Window w = ActiveWindow;
            if (w == null || w.Dock != DockSite.Editor || _solo != null) {
                return;
            }
            int g = EditorGroupOf(w) + 1;
            if (g >= 4) {
                return;
            }
            DockWindow(w, DockSite.Editor, g);
            CompactGroups();
        }

        /// <summary>Draws the status bar of the workbench: messages, menu hints or the items, facts at the right.</summary>
        void DrawWorkbenchStatus(Screen s) {
            StatusBar bar = Footer(s);
            bar.Blocks = true;
            bar.Padded = true;
            bar.Items = FooterKeys();
            bar.KeepKeys = 3;           // help, run and compile stay visible before the optional facts
            Window aw = ActiveWindow;
            List<StatusSegment> own = new List<StatusSegment>();      // the active window's segments (editor: position, encoding ...)
            if (aw != null) {
                aw.StatusSegments(own, Theme);
            }
            int infoLen = 0;
            for (int i = 0; i < own.Count; i++) {
                infoLen += own[i].Text.Length > 0 ? own[i].Text.Length + 3 : 0;
            }
            string facts = StatusRight;
            if (StatusRightShort.Length > 0) {
                // the keys come first: with too little room the short form of the facts stands at the right
                int need = 1;
                for (int i = 0; i < bar.Items.Count; i++) {
                    need += StatusStep(bar.Items[i]);
                }
                int rightLen = infoLen + StatusRight.Length + 3 + (Hint.Length > 0 ? Hint.Length + 3 : 0) + (Message.Length > 0 ? Message.Length + 3 : 0);
                if (need + rightLen + 2 > s.Width) {
                    facts = StatusRightShort;
                }
            }
            bar.Segments.Clear();
            bar.Text = "";
            bar.TextAttr = 0;
            if (_menu >= 0 && _item >= 0) {
                bar.Text = MenuStatusText(s);     // the whole line: the hint, not the segments
                bar.TextAttr = Theme.StatusBar;
                bar.DrawState(s);
                return;
            }
            if (Hover.Length > 0) {
                bar.Text = Hover;
            }
            bar.Segments.Add(new StatusSegment(Hint, Theme.StatusBar));
            StatusSegment f = new StatusSegment(facts, Theme.RowButtons);
            f.Command = Modal.Count == 0 && StatusRightCommand.Length > 0 ? StatusRightCommand : null;
            bar.Segments.Add(f);
            if (Message.Length > 0) {
                bar.KeepKeys = 0;       // a message is short-lived: the keys and the window's facts give way to it
                for (int i = 0; i < own.Count; i++) {
                    own[i].Optional = true;
                }
            }
            bar.Segments.AddRange(own);
            StatusSegment m = new StatusSegment(Message, Theme.StatusBarHot);
            m.CutLong = true;           // a long message is cut, not dropped
            bar.Segments.Add(m);
            bar.DrawState(s);
        }
    }
}
