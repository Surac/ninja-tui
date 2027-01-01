// The standard look and feel of the workbench, the one of the ninja IDE, which every WorkbenchApp has unless it sets its own:
// small switch buttons in the tab rows (line numbers, word wrap, whitespace of editors; split, maximize, pin and
// collapse of the areas), the "…" window menu of an area, right-click menus for editors, splitters, strips and empty
// areas, the welcome text of the empty editor area, and the view and window commands behind them with their keys
// (Ctrl+B side bar, Alt+J panel, Alt+Z maximize, Ctrl+\ split, F6 next window, Alt+F3 close). A program replaces any
// of them by setting the hook (WindowButtons, AreaButtons, WindowMenu, ContextMenuFor, ChromeMenu, DrawEmptyEditor),
// registering a command of the same name or binding the key again.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A UiApp with the standard workbench look, as the ninja IDE has it.</summary>
    public class WorkbenchApp : UiApp {
        /// <summary>Lines under the program's name in the empty editor area ("Ctrl+N        New file"); empty: the menu key only.</summary>
        public readonly List<string> WelcomeLines = new List<string>();
        readonly List<string[]> _welcomeKeys = new List<string[]>();       // key, command, text of AddWelcome

        /// <summary>A welcome line for a command: its key (the one it has now when the user moved it; left out without one) and a text; they come before WelcomeLines.</summary>
        public void AddWelcome(string key, string command, string text) {
            _welcomeKeys.Add(new string[] { key, command, text });
        }

        /// <summary>The standard workbench: hooks, commands and keys as described at the top of WorkbenchDefaults.cs.</summary>
        public WorkbenchApp() {
            WindowButtons = StandardWindowButtons;
            AreaButtons = StandardAreaButtons;
            WindowMenu = StandardWindowMenu;
            ContextMenuFor = StandardContextMenu;
            ChromeMenu = StandardChromeMenu;
            DrawEmptyEditor = DrawStandardWelcome;
            Command("view.layout.save", AskSaveWindowLayout);
            Command("view.layout.load", AskLoadWindowLayout);
            Command("view.linenumbers", delegate() { ToggleEditorOption(0); });
            Command("view.wordwrap", delegate() { ToggleEditorOption(1); });
            Command("view.whitespace", delegate() { ToggleEditorOption(2); });
            Command("view.ruler", delegate() { ToggleEditorOption(3); });
            Command("view.wrapguide", WrapGuideDialog);
            Command("view.overview", delegate() { ToggleEditorOption(4); });
            Command("view.split", delegate() { SplitEditorView(false); });
            Command("view.splitdown", delegate() { SplitEditorView(true); });
            Command("view.panes.columns", delegate() { SplitViews(ViewSplit.Columns); });
            Command("view.panes.rows", delegate() { SplitViews(ViewSplit.Rows); });
            Command("view.panes.off", delegate() { SplitViews(ViewSplit.None); });
            Command("view.sidebar", delegate() { ToggleArea(DockSite.Left); });
            Command("view.secondary", delegate() { ToggleArea(DockSite.Right); });
            Command("view.panel", delegate() { ToggleArea(DockSite.Bottom); });
            Command("view.panelmax", delegate() {
                PanelMaximized = !PanelMaximized;
                BottomCollapsed = false;
                BottomHidden = false;
            });
            Command("view.pinleft", delegate() { SetPinned(DockSite.Left, !IsPinned(DockSite.Left)); });
            Command("view.pinright", delegate() { SetPinned(DockSite.Right, !IsPinned(DockSite.Right)); });
            Command("view.pinpanel", delegate() { SetPinned(DockSite.Bottom, !IsPinned(DockSite.Bottom)); });
            Command("view.collapseleft", delegate() { SetCollapsed(DockSite.Left, !LeftCollapsed); });
            Command("view.collapseright", delegate() { SetCollapsed(DockSite.Right, !RightCollapsed); });
            Command("view.collapsepanel", delegate() { SetCollapsed(DockSite.Bottom, !BottomCollapsed); });
            Command("view.dockleft", delegate() { MoveActiveTo(DockSite.Left); });
            Command("view.dockright", delegate() { MoveActiveTo(DockSite.Right); });
            Command("view.dockbottom", delegate() { MoveActiveTo(DockSite.Bottom); });
            Command("view.dockeditor", delegate() { MoveActiveTo(DockSite.Editor); });
            Command("view.float", delegate() { MoveActiveTo(DockSite.Float); });
            Command("view.dockback", DockActiveBack);
            Command("view.nextgroup", FocusNextGroup);
            Command("window.zoom", ToggleMaximized);
            Command("window.close", delegate() {
                if (ActiveWindow != null && ActiveWindow.Closable) {      // a pane that cannot be closed (the file tree) stays
                    CloseWindow(ActiveWindow);
                }
            });
            Command("window.next", delegate() { CycleWindows(1); });
            Command("window.prev", delegate() { CycleWindows(-1); });
            Command("window.tile", TileEditorGroups);
            Command("window.cascade", JoinEditorGroups);
            Bind("Ctrl+B", "view.sidebar");
            CommandTitles["window.next"] = "Next Window";
            CommandTitles["window.prev"] = "Previous Window";
            CommandTitles["view.panel"] = "Panel";
            CommandTitles["view.sidebar"] = "Side Bar";
            Bind("Alt+J", "view.panel");
            Bind("Alt+Z", "window.zoom");
            Bind("Ctrl+\\", "view.split");
            Bind("F6", "window.next");
            Bind("Shift+F6", "window.prev");
            Bind("Alt+F3", "window.close");
        }

        /// <summary>Flips a display switch of the active editor's options: 0 line numbers, 1 word wrap, 2 whitespace, 3 ruler.</summary>
        void ToggleEditorOption(int which) {
            EditorWindow e = this.ActiveEditor();
            if (e == null || e.Current.Options == null) {
                return;
            }
            EditorOptions o = e.Current.Options;
            if (which == 0) {
                o.LineNumbers = !o.LineNumbers;
            } else if (which == 1) {
                o.WordWrap = !o.WordWrap;
            } else if (which == 2) {
                o.ShowWhitespace = !o.ShowWhitespace;
            } else if (which == 3) {
                o.Ruler = !o.Ruler;
            } else {
                o.Overview = !o.Overview;
            }
            for (int i = 0; i < Windows.Count; i++) {
                EditorWindow v = Windows[i] as EditorWindow;
                if (v != null) {
                    v.Current.ScrollToCursor();
                }
            }
        }

        /// <summary>View &gt; Wrap guide: the column of the guide line (empty: none) and whether word wrap breaks there.</summary>
        public void WrapGuideDialog() {
            EditorWindow e = this.ActiveEditor();
            if (e == null || e.Current.Options == null) {
                return;
            }
            EditorOptions o = e.Current.Options;
            Dialog d = new Dialog("Wrap Guide", 0, 0);
            d.Center(52, 10, this);
            InputLine col = new InputLine(3, 3, 8, o.WrapGuide > 0 ? o.WrapGuide.ToString() : "");
            col.Placeholder = "off";
            d.Add(new Label(2, 2, "~C~olumn (for Example 80; Empty: No Guide)", col));
            d.Add(col);
            CheckGroup g = new CheckGroup(3, 5, 46, new string[] { "~W~ord Wrap Breaks at the Guide" }, false);
            g.Checked[0] = o.WrapAtGuide;
            d.Add(g);
            int guide;
            g.Unavailable = new bool[] { !(int.TryParse(col.Text.Trim(), out guide) && guide > 0) };     // no guide, nothing to break at
            col.TextChanged += delegate(object sender, System.EventArgs args) {
                int now;
                g.Unavailable[0] = !(int.TryParse(col.Text.Trim(), out now) && now > 0);
            };
            Button ok = new Button(12, 7, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(26, 7, "Cancel", 0));
            d.FocusOn(col);
            Exec(d);
            if (d.Result != DialogResult.Ok) {
                return;
            }
            int n;
            o.WrapGuide = int.TryParse(col.Text.Trim(), out n) && n > 0 ? n : 0;
            o.WrapAtGuide = g.Checked[0];
            e.Current.ScrollToCursor();
            Message = o.WrapGuide > 0 ? "Wrap guide at column " + o.WrapGuide : "No wrap guide";
        }

        /// <summary>
        /// Shows the active text once more as a second view (own cursor, same lines and undo) in a new editor group
        /// beside it, or below it when down is set; a side window moves into a group of its own below its group.
        /// </summary>
        public void SplitEditorView(bool down) {
            Window aw = ActiveWindow;
            if (down && aw != null && (aw.Dock == DockSite.Left || aw.Dock == DockSite.Right)) {
                if (TabsOf(aw.Dock, GroupOf(aw)).Count <= 1 || GroupsOf(aw.Dock) >= MaxEditorGroups) {
                    Message = TabsOf(aw.Dock, GroupOf(aw)).Count <= 1 ? "The window is alone in its group" : "At most " + MaxEditorGroups + " groups";
                    return;
                }
                DockBelow(aw, aw.Dock, GroupOf(aw));
                Activate(aw);
                return;
            }
            if (Solo != null) {
                return;
            }
            EditorWindow e = aw as EditorWindow;
            if (e == null || e.Dock != DockSite.Editor) {
                e = this.ActiveEditor();
                if (e == null || e.Dock != DockSite.Editor) {
                    return;
                }
            }
            int g = down ? InsertGroupBelow(EditorGroupOf(e)) : EditorGroupOf(e) + 1;
            if (g < 0 || g >= MaxEditorGroups) {
                Message = "At most " + MaxEditorGroups + " editor groups";
                return;
            }
            if (!down && g < EditorGroups && ColumnOfGroup(g) == ColumnOfGroup(g - 1)) {
                g = EditorGroups;   // beside: the next group is stacked below, so open a new column
                if (g >= MaxEditorGroups) {
                    Message = "At most " + MaxEditorGroups + " editor groups";
                    return;
                }
            }
            EditorWindow view = new EditorWindow(this, e.Current.Options);
            view.BarsAlways = e.BarsAlways;
            e.ShareWith(view);
            view.Current.MoveTo(e.Current.CurL, e.Current.CurC, false);
            AddWindow(view);
            DockWindow(view, DockSite.Editor, g);
        }

        /// <summary>Splits the view of the active window in two, or joins them again.</summary>
        public void SplitViews(ViewSplit split) {
            ISplitView w = ActiveWindow as ISplitView;
            if (w == null) {
                Message = "This window has one view only";
                return;
            }
            w.Splitter.Split = split;
        }

        /// <summary>Shows or hides a side bar or the panel; the keyboard leaves an area that hides.</summary>
        public void ToggleArea(DockSite site) {
            if (site == DockSite.Left) {
                LeftHidden = !LeftHidden;
            } else if (site == DockSite.Right) {
                RightHidden = !RightHidden;
            } else if (site == DockSite.Bottom) {
                BottomHidden = !BottomHidden;
            } else {
                return;
            }
            Maximized = false;
            Window a = ActiveWindow;
            bool hidden = site == DockSite.Left ? LeftHidden : site == DockSite.Right ? RightHidden : BottomHidden;
            if (a != null && a.Dock == site && hidden) {
                Window ed = FrontOf(DockSite.Editor, 0);
                if (ed != null) {
                    Activate(ed);
                }
            }
        }

        /// <summary>Moves the active window to another dock site (Float: a free window).</summary>
        public void MoveActiveTo(DockSite site) {
            Window w = ActiveWindow;
            if (w == null || !w.Dockable) {
                return;
            }
            DockWindow(w, site, site == DockSite.Editor ? w.Group : 0);
            CompactGroups();
        }

        /// <summary>Puts the active floating window back where it was docked last (the editor area if it never was).</summary>
        public void DockActiveBack() {
            Window w = ActiveWindow;
            if (w == null || w.Dock != DockSite.Float) {
                return;
            }
            DockSite site = w.HomeDock != DockSite.Float ? w.HomeDock : DockSite.Editor;
            DockWindow(w, site, site == DockSite.Editor ? w.HomeGroup : 0);
            CompactGroups();
        }

        /// <summary>Gives the keyboard to the front window of the next editor group.</summary>
        public void FocusNextGroup() {
            Window a = ActiveWindow;
            int g = a != null && a.Dock == DockSite.Editor ? a.Group : -1;
            for (int k = 1; k <= EditorGroups; k++) {
                Window w = FrontOf(DockSite.Editor, (g + k) % EditorGroups);
                if (w != null) {
                    Activate(w);
                    return;
                }
            }
        }

        /// <summary>Editors fill the whole workbench and back (the keyboard goes to an editor).</summary>
        public void ToggleMaximized() {
            Maximized = !Maximized;
            Window a = ActiveWindow;
            if (Maximized && a != null && a.Dock != DockSite.Editor && a.Dock != DockSite.Float) {
                Window ed = FrontOf(DockSite.Editor, 0);
                if (ed != null) {
                    Activate(ed);
                }
            }
        }

        /// <summary>Activates the next (dir 1) or previous (dir -1) window in the stacking order.</summary>
        public void CycleWindows(int dir) {
            if (Windows.Count < 2) {
                return;
            }
            if (dir > 0) {
                for (int i = 0; i < Windows.Count; i++) {
                    if (!HiddenBySolo(Windows[i])) {
                        Activate(Windows[i]);
                        return;
                    }
                }
            } else {
                Window w = Windows[Windows.Count - 1];
                Windows.Remove(w);
                Windows.Insert(0, w);
                for (int i = Windows.Count - 1; i >= 0; i--) {
                    if (!HiddenBySolo(Windows[i])) {
                        Activate(Windows[i]);
                        return;
                    }
                }
            }
        }

        /// <summary>Every editor in its own group (at most MaxEditorGroups).</summary>
        public void TileEditorGroups() {
            if (Solo != null) {
                return;
            }
            int g = 0;
            for (int i = 0; i < Windows.Count; i++) {
                if (Windows[i].Dock == DockSite.Editor) {
                    Windows[i].Group = Math.Min(g, MaxEditorGroups - 1);
                    g++;
                }
            }
            ResetGroupLayout();
            EditorGroups = Math.Max(1, Math.Min(g, MaxEditorGroups));
        }

        /// <summary>All editors back into one group.</summary>
        public void JoinEditorGroups() {
            if (Solo != null) {
                return;
            }
            for (int i = 0; i < Windows.Count; i++) {
                if (Windows[i].Dock == DockSite.Editor) {
                    Windows[i].Group = 0;
                }
            }
            ResetGroupLayout();
            EditorGroups = 1;
        }

        /// <summary>A title button that runs a command.</summary>
        TitleButton CommandButton(char icon, char ascii, string hint, string command, Func<bool> on) {
            return new TitleButton(icon, ascii, hint, delegate() { Execute(command); }, on);
        }

        /// <summary>The pin of a side bar or the panel: pinned it stays open, else it collapses when you work elsewhere.</summary>
        TitleButton PinButton(DockSite site, string command) {
            return CommandButton(IsPinned(site) ? IconPicture.PinnedSymbol : IconPicture.UnpinnedSymbol, IsPinned(site) ? '|' : '-', IsPinned(site) ? "pinned: stays open; click to unpin (it then collapses when you work elsewhere)" : "not pinned: collapses when you work elsewhere; click to pin it open", command, delegate() { return IsPinned(site); });
        }

        /// <summary>The standard switches of a window in its tab row: line numbers, word wrap and whitespace of editors; dock back for floating windows.</summary>
        public List<TitleButton> StandardWindowButtons(Window w) {
            List<TitleButton> list = new List<TitleButton>();
            EditorWindow e = w as EditorWindow;
            if (e != null && e.Current.Options != null) {
                EditorOptions o = e.Current.Options;
                list.Add(CommandButton('#', '#', "line numbers on/off", "view.linenumbers", delegate() { return o.LineNumbers; }));
                list.Add(CommandButton('⏎', 'w', "word wrap on/off", "view.wordwrap", delegate() { return o.WordWrap; }));
                list.Add(CommandButton('¶', '.', "visible spaces and tabs on/off", "view.whitespace", delegate() { return o.ShowWhitespace; }));
            }
            if (w.Dock == DockSite.Float && w.Dockable) {
                list.Add(CommandButton('▣', 'D', "docked again (dock back)", "view.dockback", null));
            }
            return list;
        }

        /// <summary>The standard layout buttons of an area: split and maximize for editors, maximize for the panel, pin and collapse for side bars and the panel.</summary>
        public List<TitleButton> StandardAreaButtons(DockArea ar, Window front) {
            List<TitleButton> list = new List<TitleButton>();
            DockSite site = ar.Site;
            if (site == DockSite.Editor) {
                if (Solo == null) {
                    list.Add(CommandButton('◨', '|', "split: the file once more beside it", "view.split", null));
                    list.Add(CommandButton('⬓', '-', "split down: the file once more below it", "view.splitdown", null));
                }
                list.Add(CommandButton('□', 'O', "editors maximized on/off (Alt+Z)", "window.zoom", delegate() { return Maximized; }));
            } else if (site == DockSite.Bottom) {
                list.Add(CommandButton('□', 'O', "panel maximized on/off", "view.panelmax", delegate() { return PanelMaximized; }));
            }
            if (site == DockSite.Left) {
                list.Add(PinButton(site, "view.pinleft"));
                list.Add(CommandButton('«', '<', "side bar collapsed; click the strip to open it", "view.collapseleft", null));
            } else if (site == DockSite.Right) {
                list.Add(PinButton(site, "view.pinright"));
                list.Add(CommandButton('»', '>', "side bar collapsed; click the strip to open it", "view.collapseright", null));
            } else if (site == DockSite.Bottom) {
                list.Add(PinButton(site, "view.pinpanel"));
                list.Add(CommandButton('▼', 'v', "panel collapsed; click its row to open it", "view.collapsepanel", null));
            }
            return list;
        }

        /// <summary>Adds an entry that runs a command; on gives the check mark of a switch.</summary>
        static void Entry(Menu m, string text, string command, string hint, Func<bool> on) {
            MenuItem it = new MenuItem(text, "", command, hint);
            it.Checked = on;
            m.Add(it);
        }

        /// <summary>The standard "…" menu of a tab row: the switches of the front editor, the area's layout actions, moving and closing the window.</summary>
        public Menu StandardWindowMenu(DockArea ar, Window front) {
            Menu m = new Menu("Window");
            DockSite site = ar.Site;
            EditorWindow e = front as EditorWindow;
            ISplitView panes = front as ISplitView;
            if (panes != null) {
                SplitBox box = panes.Splitter;
                Entry(m, "Split View Side by Side", "view.panes.columns", "two views of this document, left and right", delegate() { return box.Split == ViewSplit.Columns; });
                Entry(m, "Split View Top and Bottom", "view.panes.rows", "two views of this document, one above the other", delegate() { return box.Split == ViewSplit.Rows; });
                Entry(m, "One View", "view.panes.off", "join the split view", delegate() { return box.Split == ViewSplit.None; });
                m.Separator();
            }
            if (e != null && e.Current.Options != null) {
                EditorOptions o = e.Current.Options;
                Entry(m, "Line Numbers", "view.linenumbers", "line numbers at the left", delegate() { return o.LineNumbers; });
                Entry(m, "Word Wrap", "view.wordwrap", "long lines continue on the next rows", delegate() { return o.WordWrap; });
                Entry(m, "Visible Spaces and Tabs", "view.whitespace", "spaces as ·, tabs as →", delegate() { return o.ShowWhitespace; });
                Entry(m, "Ruler", "view.ruler", "a column ruler above the text", delegate() { return o.Ruler; });
                Entry(m, "Source Overview", "view.overview", "the whole text reduced, in place of the scroll bar", delegate() { return o.Overview; });
                Entry(m, "Wrap Guide...", "view.wrapguide", "a line at the column where lines should end", delegate() { return o.WrapGuide > 0; });
                m.Separator();
            }
            if (site == DockSite.Editor) {
                if (Solo == null) {
                    Entry(m, "Split Editor", "view.split", "the file once more in a new editor group at the right", null);
                    Entry(m, "Split Editor Down", "view.splitdown", "the file once more in a new editor group below", null);
                }
                Entry(m, "Maximize Editors", "window.zoom", "editors use the whole screen (Alt+Z)", delegate() { return Maximized; });
            } else if (site == DockSite.Bottom) {
                Entry(m, "Maximize Panel", "view.panelmax", "the panel uses the whole height", delegate() { return PanelMaximized; });
            }
            if (site != DockSite.Editor) {
                string pin = site == DockSite.Left ? "view.pinleft" : site == DockSite.Right ? "view.pinright" : "view.pinpanel";
                string col = site == DockSite.Left ? "view.collapseleft" : site == DockSite.Right ? "view.collapseright" : "view.collapsepanel";
                string hide = site == DockSite.Left ? "view.sidebar" : site == DockSite.Right ? "view.secondary" : "view.panel";
                Entry(m, "Keep Open (Pin)", pin, "without the pin the area collapses when you work elsewhere", delegate() { return IsPinned(site); });
                Entry(m, "Collapse to a Strip", col, "a narrow strip with the titles; click a title to open it again", null);
                Entry(m, "Hide", hide, "the area disappears; the View menu shows it again", null);
            }
            if (front != null && front.Dockable && front != Solo) {
                if (m.Items.Count > 0) {
                    m.Separator();
                }
                if (site != DockSite.Left) {
                    Entry(m, "Move to the Left Side Bar", "view.dockleft", front.Title + " docked left", null);
                }
                if (site != DockSite.Editor) {
                    Entry(m, "Move to the Editor Area", "view.dockeditor", front.Title + " docked among the editors", null);
                }
                if (site != DockSite.Right) {
                    Entry(m, "Move to the Right Side Bar", "view.dockright", front.Title + " docked right", null);
                }
                if (site != DockSite.Bottom) {
                    Entry(m, "Move to the Panel", "view.dockbottom", front.Title + " docked at the bottom", null);
                }
                Entry(m, "Float", "view.float", front.Title + " as a free window", null);
            }
            if (front != null && front.Closable && front != Solo) {
                m.Separator();
                Entry(m, "Close", "window.close", "close " + front.Title + " (Alt+F3)", null);
            }
            return m;
        }

        /// <summary>
        /// The standard right-click menu of a window: for an editor the clipboard, find and replace (when the program
        /// has those commands), for a docked window the "…" menu of its area.
        /// </summary>
        public Menu StandardContextMenu(Window w, int x, int y) {
            HexWindow hx = w as HexWindow;
            if (hx != null && hx.Inner.Contains(x, y)) {
                return hx.Current.OptionsMenu();
            }
            EditorWindow e = w as EditorWindow;
            if (e != null) {
                int l, c;
                bool margin;
                if (!e.Current.PosAt(x, y, out l, out c, out margin) || margin) {
                    return null;
                }
                if (!e.Current.InSelection(l, c)) {
                    e.Current.MoveTo(l, c, false);
                }
                Menu m = e.Current.MenuAt(x, y) ?? new Menu("Edit");     // the same menu as in a dialog
                if (HasCommand("search.find")) {
                    m.Separator();
                    Entry(m, "~F~ind...", "search.find", "Search for text", null);
                    if (HasCommand("search.replace")) {
                        Entry(m, "~R~eplace...", "search.replace", "Search and replace text", null);
                    }
                }
                return m;
            }
            if (WindowMenu == null || w.Dock == DockSite.Float) {
                return null;
            }
            List<DockArea> areas = Areas();
            for (int i = 0; i < areas.Count; i++) {
                if (areas[i].Content.Contains(x, y)) {
                    return WindowMenu(areas[i], w);
                }
            }
            return null;
        }

        /// <summary>The standard right-click menu of the workbench itself: a splitter, a collapsed strip, an empty area or the activity bar.</summary>
        public Menu StandardChromeMenu(string what) {
            Menu m = new Menu("Workbench");
            int colon = what.IndexOf(':');
            string kind = colon >= 0 ? what.Substring(0, colon) : what;
            string arg = colon >= 0 ? what.Substring(colon + 1) : "";
            if (kind == "activity") {
                for (int i = 0; i < Activities.Count; i++) {
                    if (Activities[i].Command == arg) {
                        string hint = Activities[i].Hint;
                        int cut = hint.IndexOf(':');
                        m.Add("~O~pen " + (cut > 0 ? hint.Substring(0, cut) : hint), "", arg, hint);
                        m.Separator();
                    }
                }
                Entry(m, "~S~ide Bar", "view.sidebar", "the left side bar (Ctrl+B)", delegate() { return Shows(DockSite.Left) && !LeftHidden; });
                Entry(m, "Secondary Side ~B~ar", "view.secondary", "the right side bar", delegate() { return Shows(DockSite.Right) && !RightHidden; });
                Entry(m, "~P~anel", "view.panel", "the panel below the editors (Alt+J)", delegate() { return Shows(DockSite.Bottom) && !BottomHidden; });
            } else if (kind == "splitter") {
                int code;
                int.TryParse(arg, out code);
                if (code == 1) {
                    m.Add("~H~ide Side Bar", "Ctrl+B", "view.sidebar", "the left side bar goes away (Ctrl+B brings it back)");
                    m.Add("~C~ollapse Side Bar", "", "view.collapseleft", "the left side bar shrinks to a strip");
                } else if (code == 2) {
                    m.Add("~H~ide Secondary Side Bar", "", "view.secondary", "the right side bar goes away");
                    m.Add("~C~ollapse Secondary Side Bar", "", "view.collapseright", "the right side bar shrinks to a strip");
                } else if (code == 3) {
                    m.Add("~H~ide Panel", "Alt+J", "view.panel", "the panel goes away (Alt+J brings it back)");
                    m.Add("~M~aximize Panel", "", "view.panelmax", "the panel takes the height of the editors");
                } else {
                    int c = code;
                    MenuItem it = new MenuItem(c >= 1000 ? "~E~ven Heights" : "~E~ven Widths", "", null, "forget the dragged sizes of these groups");
                    it.Run = delegate() { EvenSizes(c); };
                    m.Add(it);
                }
            } else if (kind == "collapsed") {
                string cmd = arg == "Left" ? "view.collapseleft" : arg == "Right" ? "view.collapseright" : "view.collapsepanel";
                m.Add("~E~xpand", "", cmd, "open the area again");
            } else if (kind == "empty") {
                if (arg == "Editor" && HasCommand("file.new")) {
                    m.Add("~N~ew File", "", "file.new", "an empty editor");
                }
                if (arg == "Editor" && HasCommand("file.open")) {
                    m.Add("~O~pen...", "", "file.open", "open a file");
                }
                if (m.Items.Count == 0) {
                    return null;
                }
            }
            return m;
        }

        /// <summary>The standard empty editor area: the program's name spaced out, below it WelcomeLines (or the menu key).</summary>
        public void DrawStandardWelcome(Screen s, Rect r) {
            List<string> lines = new List<string>();
            string name = "";
            for (int i = 0; i < AppName.Length; i++) {
                name += (i > 0 ? " " : "") + AppName[i];
            }
            lines.Add(name);
            lines.Add("");
            for (int i = 0; i < _welcomeKeys.Count; i++) {
                string key = KeyFor(_welcomeKeys[i][1], _welcomeKeys[i][0]);
                if (key.Length > 0) {
                    lines.Add(key.PadRight(14) + _welcomeKeys[i][2]);
                }
            }
            if (WelcomeLines.Count > 0 || _welcomeKeys.Count > 0) {
                lines.AddRange(WelcomeLines);
            } else {
                lines.Add("F10           Menu");
            }
            int wide = 0;
            for (int i = 2; i < lines.Count; i++) {
                wide = Math.Max(wide, lines[i].Length);
            }
            int y = r.Y + Math.Max(0, (r.H - lines.Count) / 2);
            for (int i = 0; i < lines.Count; i++) {
                string t = lines[i];
                int x = r.X + Math.Max(0, (r.W - (i == 0 ? t.Length : wide)) / 2);
                s.Text(x, y + i, t, i == 0 ? Theme.TabFront : Theme.Empty);
            }
        }
    }
}
