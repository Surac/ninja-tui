// Dialogs and their controls: labels, input lines, buttons, check boxes, radio buttons and list boxes.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>
    /// The window edges a control follows when its pane is resized: only Left and Top = fixed place; Left and Right = stretches
    /// with the width; Right alone = moves with the right edge; the same for Top and Bottom.
    /// </summary>
    [Flags]
    public enum Anchor {
        /// <summary>Not anchored: keeps its place.</summary>
        None = 0,
        /// <summary>Keeps its distance to the left edge.</summary>
        Left = 1,
        /// <summary>Keeps its distance to the top edge.</summary>
        Top = 2,
        /// <summary>Keeps its distance to the right edge.</summary>
        Right = 4,
        /// <summary>Keeps its distance to the bottom edge.</summary>
        Bottom = 8,
        /// <summary>Anchored on all four sides: grows with the dialog.</summary>
        All = 15
    }

    /// <summary>A control inside a dialog; positions are relative to the dialog's top-left corner.</summary>
    public partial class Control : View {
        /// <summary>Fills an input field with the field color of the theme (the dialog one inside a dialog).</summary>
        internal void FieldGround(Screen s, Rect r, byte attr, bool locked) {
            Theme t = App.Theme;
            s.Fill(r, ' ', attr);
            int rgb = locked ? t.LockedFieldRgb : Parent is Dialog ? t.DialogFieldRgb : t.FieldRgb;
            TintField(s, r, rgb);
        }

        /// <summary>Gives the cells of a field its background color again, after text was written into it.</summary>
        internal static void TintField(Screen s, Rect r, int rgb) {
            for (int y = r.Y; y < r.Y + r.H && rgb >= 0; y++) {
                for (int x = r.X; x < r.X + r.W; x++) {
                    s.SetBgRgb(x, y, rgb);
                }
            }
        }

        /// <summary>Draws the two edges of the focused field into its padding columns, where they are blank.</summary>
        internal void FieldEdges(Screen s, Rect r) {
            if (!Focused || r.W < 2) {
                return;
            }
            Theme t = App.Theme;
            for (int y = r.Y; y < r.Y + r.H; y++) {
                for (int side = 0; side < 2; side++) {
                    int x = side == 0 ? r.X : r.X + r.W - 1;
                    if (s.CharAt(x, y) == ' ') {
                        s.Put(x, y, s.Ascii ? '|' : side == 0 ? '\u258C' : '\u2590', Color.Attr(Color.White, (t.Input >> 4) & 15));
                        s.SetBgRgb(x, y, Parent is Dialog ? t.DialogFieldRgb : t.FieldRgb);
                        s.SetFgRgb(x, y, t.FieldEdgeRgb);
                    }
                }
            }
        }

        /// <summary>Column relative to the dialog's top-left corner.</summary>
        public int Left { get; set; }
        /// <summary>Row relative to the dialog's top-left corner.</summary>
        public int Top { get; set; }
        /// <summary>Width in columns.</summary>
        public int Width { get; set; } = 1;
        /// <summary>Height in rows.</summary>
        public int Height { get; set; } = 1;
        /// <summary>The control can take the keyboard focus.</summary>
        public bool Focusable { get; set; } = true;
        /// <summary>True when the focus may go to the control now.</summary>
        public bool CanFocus {
            get { return Focusable && Enabled && Visible; }
        }

        /// <summary>Draws the control as its state says: not at all when not visible, grey when not enabled.</summary>
        public void DrawState(Screen s) {
            if (!Visible) {
                return;
            }
            SixelChoice outer = s.Sixel;
            if (Sixel != SixelChoice.Setting) {
                s.Sixel = Sixel;
            }
            Draw(s);
            s.Sixel = outer;
            if (!Enabled) {
                s.Dim(Bounds, App.Theme.DisabledRgb);
            }
        }
        /// <summary>The dialog or pane that holds the control</summary>
        public ControlSurface Parent { get; set; }

        /// <summary>Enter is the control's own key here (a new line), not the dialog's OK.</summary>
        public virtual bool TakesEnter {
            get { return false; }
        }

        /// <summary>The control's own UI, else that of the surface it is on: a control added to a dialog before the dialog
        /// is shown draws all the same.</summary>
        public override UiApp App {
            get { return base.App ?? Parent?.App; }
            set { base.App = value; }
        }
        /// <summary>A name tests find the control by (UiDriver.Find).</summary>
        public string Name { get; set; }
        /// <summary>A window that shows this control alone (no dialog): focused while the window is active</summary>
        public Window Host { get; set; }

        /// <summary>True when this control has the focus.</summary>
        public bool Focused {
            get { return FocusRule != null ? FocusRule() : Parent != null ? Parent.Focus == this && Parent.FocusShown : Host != null && Host.Active; }
        }

        /// <summary>Set by a box around views: says whether this one has the focus.</summary>
        internal Func<bool> FocusRule { get; set; }

        /// <summary>Which window edges the control keeps its distance to when a DockingPane is resized</summary>
        public Anchor Anchor { get; set; } = Anchor.Left | Anchor.Top;
        /// <summary>The place the program gave before Add (a DockingPane resizes from it)</summary>
        internal int DesignRX { get; set; }
        /// <summary>The place the program gave before Add (a DockingPane resizes from it)</summary>
        internal int DesignRY { get; set; }
        /// <summary>The place the program gave before Add (a DockingPane resizes from it)</summary>
        internal int DesignW { get; set; }
        /// <summary>The place the program gave before Add (a DockingPane resizes from it)</summary>
        internal int DesignH { get; set; }

        /// <summary>The row and height the program gave, before texts were wrapped (Flow)</summary>
        internal int BaseRY { get; set; } = -1;
        /// <summary>The height the program gave, before texts were wrapped (Flow).</summary>
        internal int BaseH { get; set; }
        /// <summary>The row and height Flow set last (a different value: the program moved it)</summary>
        internal int FlowRY { get; set; } = -1;
        /// <summary>The row and height Flow set last (a different value: the program moved it)</summary>
        internal int FlowH { get; set; } = -1;
        /// <summary>The column and width the program gave, for the dialog's full width</summary>
        internal int BaseRX { get; set; } = -1;
        /// <summary>The column and width the program gave, for the dialog's full width</summary>
        internal int BaseW { get; set; }
        /// <summary>The column and width Flow set last (Fit, a narrower screen)</summary>
        internal int FlowRX { get; set; } = -1;
        /// <summary>The column and width Flow set last (Fit, a narrower screen)</summary>
        internal int FlowW { get; set; } = -1;

        /// <summary>The rows the control needs when it may be width columns wide (wrapping controls grow; others keep H).</summary>
        public virtual int Measure(int width) {
            return Height;
        }

        /// <summary>Screen position from the owner's position.</summary>
        public void Layout() {
            Bounds = new Rect(Parent.Bounds.X + Left, Parent.Bounds.Y + Top - Parent.ScrollY, Width, Height);
        }

        /// <summary>Hot letter that moves the focus here (or presses the control).</summary>
        public virtual char HotKey {
            get { return '\0'; }
        }

        /// <summary>The hot letter was pressed (Alt+letter or the letter on a non-text control).</summary>
        public virtual void Press() {
        }
    }

    /// <summary>
    /// A window that holds controls: the focus, Tab order, hot keys, mouse routing and scrolling that a modal Dialog and a
    /// docked pane share.
    /// </summary>
    public abstract class ControlSurface : Window {
        readonly List<Control> _controls = new List<Control>();

        /// <summary>The controls of the surface, in Tab order (Add puts one in).</summary>
        public IReadOnlyList<Control> Controls {
            get { return _controls; }
        }

        /// <summary>The list behind Controls, for the library's own reordering.</summary>
        internal List<Control> ControlList {
            get { return _controls; }
        }
        /// <summary>The control with the keyboard focus.</summary>
        public Control Focus { get; set; }
        /// <summary>Sees every key before the controls</summary>
        public Func<KeyEvent, bool> KeyHook { get; set; }
        /// <summary>Rows the content is scrolled up (content taller than the window)</summary>
        public int ScrollY { get; set; }
        readonly LaneGrip _lane = new LaneGrip();   // mouse on the scroll lane of tall content
        Control _shownFocus;            // the focus the scrolling followed last (the wheel may move away from it)

        /// <summary>Notes what the surface needs to know of a control's place (a docked pane: the designed one).</summary>
        internal virtual void Place(Control c) {
        }

        /// <summary>Adds a control; the first focusable one gets the focus.</summary>
        public virtual Control Add(Control c) {
            c.Parent = this;
            c.App = App;
            _controls.Add(c);
            if (Focus == null && c.Focusable) {
                Focus = c;
            }
            return c;
        }

        /// <summary>Moves the focus to a control.</summary>
        public void FocusOn(Control c) {
            Focus = c;
        }

        /// <summary>True when the focused control shows its focus (a dialog always does; a docked pane only while it is the active window).</summary>
        public virtual bool FocusShown {
            get { return true; }
        }

        /// <summary>A control asks the window to end (a button with a result); a dialog closes, a pane ignores it.</summary>
        public virtual void Finish(DialogResult result) {
        }

        /// <summary>Escape reached no control: true when the window handled it (a dialog closes).</summary>
        protected virtual bool OnEscape() {
            return false;
        }

        /// <summary>Enter reached no control: true when the window handled it (a dialog presses its default button).</summary>
        protected virtual bool OnEnter() {
            return false;
        }

        /// <summary>The rows of the content below the frame line, down to the lowest control's bottom row.</summary>
        protected int ContentRows() {
            int bottom = 1;
            for (int i = 0; i < Controls.Count; i++) {
                bottom = Math.Max(bottom, Controls[i].Top + Controls[i].Height);
            }
            return bottom - 1;              // rows below the title row (RY 1 is the first content row)
        }

        /// <summary>
        /// Scrolls content taller than the frame so that a newly focused control is in sight, and keeps the scroll
        /// position inside the content.
        /// </summary>
        protected void ScrollToFocus() {
            int inner = Bounds.H - 2;
            int max = Math.Max(0, ContentRows() - inner);
            if (Focus != null && Focus != _shownFocus) {
                _shownFocus = Focus;
                if (Focus.Top - 1 < ScrollY) {
                    ScrollY = Focus.Top - 1;
                } else if (Focus.Top + Math.Min(Focus.Height, inner) - 1 > ScrollY + inner) {
                    ScrollY = Focus.Top + Math.Min(Focus.Height, inner) - 1 - inner;
                }
            }
            ScrollY = Math.Max(0, Math.Min(ScrollY, max));
        }

        /// <summary>Moves the focus to the next (dir 1) or previous (-1) focusable control.</summary>
        public void MoveFocus(int dir) {
            // the Tab order: by TabIndex, equal ones as they were added
            List<Control> order = new List<Control>(Controls);
            for (int a = 1; a < order.Count; a++) {
                Control c = order[a];
                int b = a - 1;
                for (; b >= 0 && order[b].TabIndex > c.TabIndex; b--) {
                    order[b + 1] = order[b];
                }
                order[b + 1] = c;
            }
            int i = order.IndexOf(Focus);
            for (int n = 0; n < order.Count; n++) {
                i = (i + dir + order.Count) % order.Count;
                if (order[i].CanFocus && order[i].TabStop) {
                    Focus = order[i];
                    return;
                }
            }
        }

        Control _entered;               // the control Enter was raised for
        bool _syncing;

        /// <summary>Raises Leave, Validating and Enter after Focus moved; false when Validating sent it back.</summary>
        internal bool SyncFocus() {
            if (Focus == _entered || _syncing) {
                return true;
            }
            _syncing = true;
            Control old = _entered;
            if (old != null && ControlList.Contains(old)) {
                old.OnLeaveFocus();
                if ((Focus == null || Focus.CausesValidation) && old.Enabled && old.Visible) {
                    System.ComponentModel.CancelEventArgs check = new System.ComponentModel.CancelEventArgs();
                    old.OnValidating(check);
                    if (check.Cancel) {
                        Focus = old;
                        old.OnEnterFocus();
                        _syncing = false;
                        return false;
                    }
                }
            }
            _entered = Focus;
            if (_entered != null) {
                _entered.OnEnterFocus();
            }
            _syncing = false;
            return true;
        }

        /// <summary>The menu of the control under the pointer (the last drawn first); that control gets the focus.</summary>
        public override Menu ContextMenu(int x, int y) {
            if (y <= Bounds.Y || y >= Bounds.Y + Bounds.H - 1) {
                return null;
            }
            for (int i = Controls.Count - 1; i >= 0; i--) {
                Control c = Controls[i];
                if (c.Visible && c.Bounds.Contains(x, y)) {
                    if (!c.Enabled) {
                        return null;
                    }
                    Menu m = c.MenuAt(x, y);
                    if (m != null && c.Focusable) {
                        Focus = c;
                        if (!SyncFocus()) {
                            return null;
                        }
                    }
                    return m;
                }
            }
            return null;
        }

        /// <summary>Keys: the hook, the focused control, Tab, Escape, Enter, then hot letters.</summary>
        public override bool OnKey(KeyEvent e) {
            SyncFocus();                    // the first focus is entered before its first key, not after it
            bool used = SurfaceKey(e);
            SyncFocus();
            return used;
        }

        /// <summary>The keys of a surface: the focused control first, then Tab, Esc, Enter and hot letters.</summary>
        bool SurfaceKey(KeyEvent e) {
            if (KeyHook != null && KeyHook(e)) {
                return true;
            }
            if (Focus != null && Focus.Enabled && Focus.Visible && Focus.KeyInput(e)) {
                return true;
            }
            if (e.Code == KeyCode.Tab) {
                MoveFocus(e.Shift ? -1 : 1);
                return true;
            }
            if (e.Code == KeyCode.Esc) {
                return OnEscape();
            }
            if (e.Code == KeyCode.Enter) {
                return OnEnter();
            }
            if (e.Code == KeyCode.Char && !e.Ctrl) {
                bool textFocus = Focus is InputLine;
                if ((e.Alt || !textFocus) && e.Ch > ' ') {      // a control without a hot letter has HotKey '\0': no key may match it
                    char c = char.ToUpperInvariant(e.Ch);
                    for (int i = 0; i < Controls.Count; i++) {
                        if (Controls[i].Enabled && Controls[i].Visible && Controls[i].HotKey == c) {
                            Controls[i].Press();
                            return true;
                        }
                    }
                    for (int i = 0; i < Controls.Count; i++) {   // a check box or radio item of its own letter
                        CheckGroup g = Controls[i] as CheckGroup;
                        if (g != null && g.Enabled && g.Visible && g.PressLetter(c)) {
                            Focus = g;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>Mouse inside the frame: the wheel and scroll lane of tall content, then the control under the pointer.</summary>
        protected bool RouteMouse(KeyEvent e) {
            bool inside = e.Y > Bounds.Y && e.Y < Bounds.Y + Bounds.H - 1;
            if (ContentRows() > Bounds.H - 2 && (e.Mouse == MouseKind.WheelUp || e.Mouse == MouseKind.WheelDown) && inside) {
                bool handled = false;
                for (int i = 0; i < Controls.Count && !handled; i++) {   // a list under the pointer scrolls itself
                    if (Controls[i].Bounds.Contains(e.X, e.Y) && Controls[i].Height > 1 && Controls[i].CanFocus) {
                        handled = Controls[i].MouseInput(e);
                    }
                }
                if (!handled) {
                    ScrollY += e.Mouse == MouseKind.WheelDown ? 3 : -3;
                    ScrollY = Math.Max(0, Math.Min(ScrollY, ContentRows() - (Bounds.H - 2)));
                }
                return true;
            }
            int sy = ScrollY;
            if (_lane.Mouse(e, this, ContentRows() > Bounds.H - 2 && e.X == Bounds.X + Bounds.W - 1 && inside, e.Y - Bounds.Y - 1, Bounds.H - 2, ContentRows(), Bounds.H - 2, ref sy)) {
                ScrollY = sy;
                return true;
            }
            for (int i = Controls.Count - 1; i >= 0; i--) {     // the last drawn first: a frame (tabs, group box) lies under its members
                Control c = Controls[i];
                if (c.Visible && ((c.Bounds.Contains(e.X, e.Y) && inside) || (App.Capture == c))) {
                    if (!c.Enabled) {
                        return true;            // used up: what lies under it must not get the click
                    }
                    if (c.Focusable && e.Mouse == MouseKind.Press) {
                        Focus = c;
                    }
                    if (e.Mouse == MouseKind.Press && !SyncFocus()) {
                        return true;            // the control left refused (Validating)
                    }
                    return c.MouseInput(e);
                }
            }
            return false;
        }
    }

    /// <summary>How a dialog was left.</summary>
    public enum DialogResult {
        /// <summary>Esc, Cancel, the close box, or the program ended: nothing is to be done.</summary>
        Cancelled,
        /// <summary>The main action.</summary>
        Ok,
        /// <summary>A second action that the dialog offers beside the main one ("Replace all", "Connect").</summary>
        Extra
    }

    /// <summary>A modal dialog with controls.</summary>
    public class Dialog : ControlSurface {
        /// <summary>Set when the dialog ends; the modal loop returns then.</summary>
        public bool Done { get; set; }
        /// <summary>How the dialog was left (the Result of the button that closed it; Cancelled while it is open).</summary>
        public DialogResult Result { get; set; }
        /// <summary>The entry that was chosen in a dialog that offers a list of equal buttons or entries (-1: none).</summary>
        public int Choice { get; set; } = -1;
        /// <summary>On a tall terminal the biggest list grows by the spare rows (the controls below move down)</summary>
        public bool GrowTall { get; set; } = true;
        /// <summary>On a wide terminal the dialog grows (to 1.5 times) and its wide controls with it</summary>
        public bool GrowWide { get; set; } = true;
        /// <summary>Set by DialogBuilder: sizes and arranges the dialog again for the terminal</summary>
        public Action<Dialog> Relayout { get; set; }
        internal Action Rearrange;      // places the controls anew when the terminal has another size
        int _arrangedW, _arrangedH;     // the screen size Rearrange ran for
        int _wantW;                     // the width Center was asked for
        int _centerW, _centerH;         // the screen size it was centered on

        /// <summary>Runs Rearrange when the screen has another size than the last time.</summary>
        internal void ArrangeForScreen() {
            if (Rearrange == null && _wantW > 0 && (App.Screen.Width != _centerW || App.Screen.Height != _centerH)) {
                // an open dialog on another screen size: within the new width, in the middle again (the height follows in Flow)
                _centerW = App.Screen.Width;
                _centerH = App.Screen.Height;
                int w = Math.Min(_wantW, MaxWidth(App.Screen));
                Bounds = new Rect(Math.Max(0, (App.Screen.Width - w) / 2), Math.Max(1, (App.Screen.Height - Bounds.H) / 2), w, Bounds.H);
                return;
            }
            if (Rearrange != null && (App.Screen.Width != _arrangedW || App.Screen.Height != _arrangedH)) {
                _arrangedW = App.Screen.Width;
                _arrangedH = App.Screen.Height;
                Rearrange();
            }
        }
        /// <summary>
        /// Name of a text icon (TextIcons.Names) shown at the left under the title; the dialog grows by its width and
        /// the controls move right (a dialog that gets too wide narrows as usual, its controls stay right of the icon).
        /// In a dialog built by DialogBuilder the icon takes a column left of the layout tree. Null: no icon. Not shown on a screen too narrow for it, nor in a dialog with a TabControl.
        /// </summary>
        public string Icon { get; set; }
        bool _iconPlaced;               // PlaceIcon ran (once, at the first Flow)
        /// <summary>The control that shows Icon in a dialog built by DialogBuilder (made by DialogBuilder.Arrange)</summary>
        internal IconControl IconView;

        /// <summary>Dialog with a title and size (use Center to place it).</summary>
        public Dialog(string title, int w, int h) {
            Title = title;
            Bounds = new Rect(0, 0, w, h);
            Resizable = false;
            Closable = true;
        }

        /// <summary>
        /// The largest dialog on a screen: 75 % of its width and 85 % of its height (user rule 2026-12-18). A small
        /// terminal (below 100 columns or 30 rows, the 80x24 minimum) lets a dialog use the whole room instead, so that
        /// it stays usable there.
        /// </summary>
        public static int MaxWidth(Screen s) {
            return s.Width < 100 ? s.Width : s.Width * 3 / 4;
        }

        /// <summary>The tallest dialog on a screen (see MaxWidth); always between the menu bar and the footer line.</summary>
        public static int MaxHeight(Screen s) {
            int room = Math.Max(3, s.Height - 2);
            return s.Height < 30 ? room : Math.Min(room, s.Height * 85 / 100);
        }

        /// <summary>The terminal has a new size; a box that hangs on a control closes itself.</summary>
        internal virtual void ScreenResized() {
        }

        /// <summary>Puts the dialog in the middle of the screen.</summary>
        public void Center(int w, int h, UiApp app) {
            App = app;
            Theme t = app.Theme;
            ColorRole = "dialog";
            UseTheme(t);
            _wantW = w;
            _centerW = app.Screen.Width;
            _centerH = app.Screen.Height;
            Bounds = new Rect(Math.Max(0, (app.Screen.Width - w) / 2), Math.Max(1, (app.Screen.Height - h) / 2), w, h);   // too wide: the left part stays visible
        }

        /// <summary>Ends the dialog with a result.</summary>
        public void Close(DialogResult result) {
            if (result != DialogResult.Cancelled) {             // digits typed into a number field count, drawn or not
                for (int i = 0; i < Controls.Count; i++) {
                    SpinBox spin = Controls[i] as SpinBox;
                    if (spin != null) {
                        spin.Commit();
                    }
                }
            }
            Result = result;
            Done = true;
        }

        /// <summary>Ends the dialog with the chosen entry.</summary>
        public void Choose(int choice) {
            Choice = choice;
            Close(DialogResult.Ok);
        }

        /// <summary>A button with a result ends the dialog.</summary>
        public override void Finish(DialogResult result) {
            Close(result);
        }

        /// <summary>Escape closes the dialog without a result.</summary>
        protected override bool OnEscape() {
            Close(DialogResult.Cancelled);
            return true;
        }

        /// <summary>Enter presses the default button (and is used up even without one).</summary>
        protected override bool OnEnter() {
            for (int i = 0; i < Controls.Count; i++) {
                Button b = Controls[i] as Button;
                if (b != null && b.Default && b.Enabled && b.Visible) {
                    b.Press();
                    return true;
                }
            }
            return true;
        }

        // The dialog is active while it is shown.
        /// <summary>The height the program gave the dialog (Flow)</summary>
        int _baseH = -1;
        int _flowH = -1;                // the height Flow set last
        int _baseW = -1;                // the width the program gave the dialog (Fit)
        int _flowW = -1;                // the width Fit set last

        /// <summary>Makes room for the Icon at the left (once): the dialog grows by the icon's width, the controls move right.</summary>
        void PlaceIcon() {
            _iconPlaced = true;
            if (Icon == null || TextIcons.IndexOf(Icon) < 0 || App == null || App.Screen == null) {
                return;
            }
            int extra = TextIcons.Width + 2;
            if (MaxWidth(App.Screen) - extra < 30) {
                return;                         // no room: the dialog stays as it is
            }
            for (int i = 0; i < Controls.Count; i++) {
                if (Controls[i] is TabControl) {
                    return;                     // tab pages: only the front one is in the dialog, the others would not move
                }
            }
            for (int i = 0; i < Controls.Count; i++) {
                Controls[i].Left += extra;
            }
            Add(new IconControl(2, 1, Icon));
            int h = Math.Max(Bounds.H, TextIcons.Height + 2);
            Bounds = new Rect(Math.Max(0, (App.Screen.Width - Bounds.W - extra) / 2), Bounds.Y, Bounds.W + extra, h);
        }

        /// <summary>
        /// Fits the dialog's width to the screen: narrower than the program made it when the screen is narrower (back
        /// to that width when it is wide again). Columns and the widths of wide controls (lists, input lines, longer
        /// texts) scale with it, so a list cuts its lines with "…" instead of running out of the frame; buttons follow
        /// the frame (ArrangeButtons).
        /// </summary>
        void Fit() {
            if (_baseW < 0 || Bounds.W != _flowW) {
                _baseW = Bounds.W;
            }
            for (int i = 0; i < Controls.Count; i++) {
                Control c = Controls[i];
                if (c.BaseRX < 0 || c.Left != c.FlowRX) {
                    c.BaseRX = c.Left;
                }
                if (c.FlowW < 0 || c.Width != c.FlowW) {
                    c.BaseW = c.Width;
                }
            }
            int least = 20;                                     // never narrower than its widest row of buttons
            for (int i = 0; i < Controls.Count; i++) {
                if (!(Controls[i] is Button)) {
                    continue;
                }
                int rowW = 3;                                   // the row ends one column before the frame and starts two after it
                for (int k = 0; k < Controls.Count; k++) {
                    if (Controls[k] is Button && Controls[k].Top == Controls[i].Top) {
                        rowW += Controls[k].Width + 2;
                    }
                }
                least = Math.Max(least, rowW);
            }
            int w = _baseW;
            if (App != null && App.Screen != null) {
                w = Math.Max(Math.Min(least, App.Screen.Width), Math.Min(_baseW, App.Screen.Width));     // the buttons always fit
                if (GrowWide && App.Screen.Width >= _baseW + 40) {
                    w = Math.Min(App.Screen.Width - 4, _baseW * 3 / 2);     // a wide terminal: wide controls (lists, input lines) take the room
                }
                w = Math.Min(w, Math.Max(least, MaxWidth(App.Screen)));     // at most 75 % of the screen
            }
            int left = 1;                                       // the first column the controls may scale into: right of an icon
            for (int i = 0; i < Controls.Count; i++) {
                if (Controls[i] is IconControl) {
                    left = Math.Max(left, Controls[i].Left + Controls[i].Width + 1);
                }
            }
            for (int i = 0; i < Controls.Count; i++) {
                Control c = Controls[i];
                if (c is Button || c is IconControl || (c is GroupBox && ((GroupBox)c).Follows)) {
                    c.FlowRX = c.Left;
                    c.FlowW = c.Width;
                    continue;
                }
                if (w == _baseW) {
                    c.Left = c.BaseRX;
                    c.Width = c.BaseW;
                } else {
                    int inner = Math.Max(1, _baseW - 1 - left);         // the columns inside the frame (right of an icon), scaled
                    int nInner = Math.Max(1, w - 1 - left);
                    int from = c.BaseRX >= left ? left : 1;
                    c.Left = Math.Max(from, from + (c.BaseRX - from) * nInner / inner);
                    int nw = c.BaseW >= 8 ? c.BaseW * nInner / inner : c.BaseW;     // short controls keep their width
                    c.Width = Math.Max(1, Math.Min(nw, w - 1 - c.Left));
                }
                c.FlowRX = c.Left;
                c.FlowW = c.Width;
            }
            for (int i = 0; i < Controls.Count; i++) {            // a frame around members follows them
                GroupBox g = Controls[i] as GroupBox;
                if (g != null && g.Follows) {
                    g.Fit();
                    g.FlowRX = g.Left;
                    g.FlowW = g.Width;
                }
            }
            if (w != Bounds.W) {
                int x = App != null && App.Screen != null ? Math.Max(0, (App.Screen.Width - w) / 2) : Bounds.X;
                Bounds = new Rect(x, Bounds.Y, w, Bounds.H);
            }
            _flowW = Bounds.W;
        }

        /// <summary>
        /// Wraps the texts of the controls to the room they have (up to the next control on their rows, else the
        /// frame) and moves what lies below a grown control down; the dialog grows with them, within the screen.
        /// </summary>
        public void Flow() {
            ArrangeForScreen();
            if (Relayout != null) {             // a dialog built by the layouter arranges itself
                Relayout(this);
                return;
            }
            if (!_iconPlaced) {
                PlaceIcon();
            }
            Fit();
            if (_baseH < 0 || Bounds.H != _flowH) {
                _baseH = Bounds.H;
            }
            for (int i = 0; i < Controls.Count; i++) {
                Control c = Controls[i];
                if (c.BaseRY < 0 || c.Top != c.FlowRY) {
                    c.BaseRY = c.Top;
                }
                if (c.FlowH < 0 || c.Height != c.FlowH) {
                    c.BaseH = c.Height;
                }
            }
            int extraRows = 0;                                  // a tall terminal: the biggest list takes the spare rows (at least 10, at most its own height)
            Control tall = null;
            if (GrowTall && App != null && App.Screen != null) {
                for (int i = 0; i < Controls.Count; i++) {
                    Control c = Controls[i];
                    if ((c is ListBox || c is ListView || c is TreeView) && c.BaseH >= 5 && (tall == null || c.BaseH > tall.BaseH)) {
                        tall = c;
                    }
                }
                int spare = MaxHeight(App.Screen) - 1 - _baseH;
                if (tall != null && spare >= 10 && App.Screen.Height >= 36) {
                    extraRows = Math.Min(spare, tall.BaseH);
                } else {
                    tall = null;
                }
            }
            int shrink = 0;                                     // a terminal grown too low: the biggest list gives up rows
            Control low = null;
            if (App != null && App.Screen != null && _baseH > MaxHeight(App.Screen)) {
                for (int i = 0; i < Controls.Count; i++) {
                    Control c = Controls[i];
                    if ((c is ListBox || c is ListView || c is TreeView) && c.BaseH > 3 && (low == null || c.BaseH > low.BaseH)) {
                        low = c;
                    }
                }
                if (low != null) {
                    shrink = Math.Min(_baseH - MaxHeight(App.Screen), low.BaseH - 3);
                }
            }
            int[] grow = new int[Controls.Count];
            int[] last = new int[Controls.Count];               // the last column each control covers
            for (int i = 0; i < Controls.Count; i++) {
                Control c = Controls[i];
                int right = Bounds.W - 2;                       // the last column inside the frame
                for (int k = 0; k < Controls.Count; k++) {
                    Control o = Controls[k];
                    if (o != c && o.Left > c.Left && o.BaseRY < c.BaseRY + c.BaseH && o.BaseRY + o.BaseH > c.BaseRY) {
                        right = Math.Min(right, o.Left - 2);
                    }
                }
                // a list measures as high as it is now: without the spare rows it goes back to its own height
                int need = c is ListBox || c is ListView || c is TreeView ? c.BaseH : c.Measure(Math.Max(1, right - c.Left + 1));
                if (c == tall) {
                    need = Math.Max(need, c.BaseH + extraRows);
                }
                grow[i] = Math.Max(0, need - c.BaseH);
                c.Height = c == low ? c.BaseH - shrink : Math.Max(c.BaseH, need);
                last[i] = grow[i] > 0 ? right : c.Left + Math.Max(1, c.Width) - 1;
            }
            bool[] done = new bool[Controls.Count];
            int oldBottom = 0, newBottom = 0;
            for (int n = 0; n < Controls.Count; n++) {          // top to bottom: a control moves by the most that any control above it pushes
                int best = -1;
                for (int k = 0; k < Controls.Count; k++) {
                    if (!done[k] && (best < 0 || Controls[k].BaseRY < Controls[best].BaseRY)) {
                        best = k;
                    }
                }
                done[best] = true;
                Control c = Controls[best];
                int d = 0;
                for (int k = 0; k < Controls.Count; k++) {      // only a control above in the same columns pushes, and only as far as it reaches
                    Control o = Controls[k];
                    if (k != best && done[k] && o.BaseRY + o.BaseH <= c.BaseRY && o.Left <= last[best] && last[k] >= c.Left) {
                        int gap = Math.Min(1, c.BaseRY - (o.BaseRY + o.BaseH));
                        d = Math.Max(d, o.Top + o.Height + gap - c.BaseRY);
                    }
                }
                c.Top = c.BaseRY + d;
                oldBottom = Math.Max(oldBottom, c.BaseRY + c.BaseH);
                newBottom = Math.Max(newBottom, c.Top + c.Height);
                c.FlowRY = c.Top;
                c.FlowH = c.Height;
            }
            int h = _baseH - shrink + Math.Max(0, newBottom - oldBottom);
            if (shrink > 0) {                                   // what lies below the shrunk list moves up with its end
                for (int i = 0; i < Controls.Count; i++) {
                    Control c = Controls[i];
                    if (c != low && c.BaseRY >= low.BaseRY + low.BaseH) {
                        c.Top -= shrink;
                        c.FlowRY = c.Top;
                    }
                }
            }
            if (App != null && App.Screen != null) {
                h = Math.Min(h, MaxHeight(App.Screen));          // at most 85 % of the screen, between the menu bar and the footer line; more content scrolls
            }
            if (h != Bounds.H) {
                int y = Bounds.Y - (h - Bounds.H) / 2;
                Bounds = new Rect(Bounds.X, Math.Max(App != null && App.Screen != null && App.Screen.Height > h ? 1 : 0, y), Bounds.W, h);
            }
            if (App != null && App.Screen != null) {          // a smaller screen (resize) moves the dialog back onto it
                Screen sc = App.Screen;
                int nx = Bounds.X + Bounds.W > sc.Width && Bounds.W <= sc.Width ? sc.Width - Bounds.W : Bounds.X;
                int ny = Bounds.Y + Bounds.H > sc.Height - 1 && Bounds.H <= sc.Height - 2 ? sc.Height - 1 - Bounds.H : Bounds.Y;
                if (nx != Bounds.X || ny != Bounds.Y) {
                    Bounds = new Rect(nx, ny, Bounds.W, Bounds.H);
                }
            }
            _flowH = Bounds.H;
        }

        /// <inheritdoc/>
        public override void Draw(Screen s) {
            Flow();
            s.Fill(Bounds, ' ', BodyAttr);
            // a thin round frame on the background of the title bar (the dialog stands out from the windows below), the
            // title as a colored bar with × at the right
            byte bar = App.Theme.WinBar;
            s.RoundFrame(Bounds, bar);
            s.Fill(new Rect(Bounds.X, Bounds.Y, Bounds.W, 1), ' ', bar);
            s.Text(Bounds.X + 2, Bounds.Y, Hot.Shorten(Title, Math.Max(0, Bounds.W - 6)), bar);
            s.Put(Bounds.X + Bounds.W - 3, Bounds.Y, s.Ascii ? 'x' : '×', bar);
            s.Picture(Bounds.X + Bounds.W - 3, Bounds.Y, 1, IconPicture.Of('×'));
            ArrangeButtons();
            ScrollToFocus();
            // controls draw inside the frame only: a text longer than its room is cut at the border
            Rect clip = s.Clip;
            int cx = Math.Max(clip.X, Bounds.X + 1), cy = Math.Max(clip.Y, Bounds.Y + 1);
            int cr = Math.Min(clip.X + clip.W, Bounds.X + Bounds.W - 1), cb = Math.Min(clip.Y + clip.H, Bounds.Y + Bounds.H - 1);
            s.Clip = new Rect(cx, cy, Math.Max(0, cr - cx), Math.Max(0, cb - cy));
            s.Overflows = s.Width >= 80 && s.Height >= 24 ? App.Overflows : null;     // smaller screens cannot hold every dialog
            s.RowsScroll = ContentRows() > Bounds.H - 2;                                // a taller dialog scrolls its rows
            SyncFocus();                                // the program may have set Focus
            if (Focus != null && !(Focus.Enabled && Focus.Visible)) {
                MoveFocus(1);                           // the program switched the focused control off
            }
            for (int i = 0; i < Controls.Count; i++) {
                Controls[i].Layout();
                if (Controls[i] != Focus) {
                    s.Context = s.Overflows != null ? "dialog \"" + Title + "\": " + Controls[i].GetType().Name + " " + Controls[i].Left + "," + Controls[i].Top : null;
                    Controls[i].DrawState(s);
                }
            }
            if (Focus != null) {
                s.Context = s.Overflows != null ? "dialog \"" + Title + "\": " + Focus.GetType().Name + " " + Focus.Left + "," + Focus.Top : null;
                Focus.DrawState(s);
            }
            s.Context = null;
            s.RowsScroll = false;
            s.Clip = clip;
            int total = ContentRows();
            if (total > Bounds.H - 2) {
                ScrollLane.DrawV(s, App.Theme, Bounds.X + Bounds.W - 1, Bounds.Y + 1, Bounds.H - 2, BodyAttr >> 4, total, ScrollY, Bounds.H - 2);
            }
        }

        /// <summary>
        /// The one button layout of every dialog. A row of buttons (no other control on it) sits at the right edge, two
        /// columns apart, in the order they were added with Cancel last. Buttons alone on their rows form a column at the
        /// right edge with their left edges in line (a button alone on its row in the right half). Other rows with
        /// buttons keep their places.
        /// </summary>
        void ArrangeButtons() {
            int loneW = 0;
            for (int pass = 0; pass < 2; pass++) {
                for (int i = 0; i < Controls.Count; i++) {
                    Button b = Controls[i] as Button;
                    if (b == null) {
                        continue;
                    }
                    List<Button> row = new List<Button>();
                    bool alone = true;
                    bool first = true;
                    for (int j = 0; j < Controls.Count; j++) {
                        if (Controls[j].Top != b.Top) {
                            continue;
                        }
                        Button o = Controls[j] as Button;
                        if (o == null) {
                            alone = false;
                            continue;
                        }
                        if (j < i) {
                            first = false;
                        }
                        row.Add(o);
                    }
                    if (!first) {
                        continue;
                    }
                    if (row.Count == 1 && (b.RightColumn || b.Left >= Bounds.W / 2)) {
                        b.RightColumn = true;
                        if (pass == 0) {
                            loneW = Math.Max(loneW, b.Width);
                        } else {
                            b.Left = Bounds.W - loneW - 3;
                        }
                        continue;
                    }
                    if (pass == 0 || !alone || row.Count == 1) {
                        continue;
                    }
                    // Cancel goes last
                    for (int k = 0; k < row.Count - 1; k++) {
                        if (Hot.Plain(row[k].Text) == "Cancel") {
                            Button c = row[k];
                            row.RemoveAt(k);
                            row.Add(c);
                            // Tab follows the row too
                            ControlList.Remove(c);
                            ControlList.Insert(ControlList.IndexOf(row[row.Count - 2]) + 1, c);
                            break;
                        }
                    }
                    int gap = 2;
                    int width = 0;
                    for (int k = 0; k < row.Count; k++) {
                        width += row[k].Width + gap;
                    }
                    if (Bounds.W - width - 1 < 2) {             // a narrow screen: the buttons move closer together
                        gap = 1;
                        width -= row.Count;
                    }
                    int x = Math.Max(1, Bounds.W - width - 1);
                    for (int k = 0; k < row.Count; k++) {
                        row[k].Left = x;
                        x += row[k].Width + gap;
                    }
                }
            }
            // buttons that share a row with other controls keep their places, unless the dialog became too narrow for
            // them (a smaller terminal): then they move left together until the last one ends before the frame
            for (int i = 0; i < Controls.Count; i++) {
                Button b = Controls[i] as Button;
                if (b == null) {
                    continue;
                }
                int right = 0;
                for (int j = 0; j < Controls.Count; j++) {
                    if (Controls[j] is Button && Controls[j].Top == b.Top) {
                        right = Math.Max(right, Controls[j].Left + Controls[j].Width);
                    }
                }
                int over = right - (Bounds.W - 2);
                if (over > 0) {
                    for (int j = 0; j < Controls.Count; j++) {
                        if (Controls[j] is Button && Controls[j].Top == b.Top) {
                            Controls[j].Left = Math.Max(1, Controls[j].Left - over);
                        }
                    }
                }
                if (b.Left < 1) {                                 // made for a tiny screen: never left of the frame
                    b.Left = 1;
                }
            }
        }

        /// <summary>Mouse: close box, then the control under the pointer.</summary>
        public override bool OnMouse(KeyEvent e) {
            int cx = Bounds.X + Bounds.W - 3;
            if (e.Mouse == MouseKind.Press && e.Y == Bounds.Y && e.X >= cx && e.X <= cx + 1) {
                Close(DialogResult.Cancelled);
                return true;
            }
            if (e.Mouse == MouseKind.Press && e.Button == 2) {
                Menu m = ContextMenu(e.X, e.Y);
                if (m != null && m.Items.Count > 0) {
                    App.OpenPopup(m, e.X, e.Y, true);
                    return true;
                }
            }
            return RouteMouse(e);
        }
    }

    /// <summary>Static text; with a link it moves the focus to that control by its hot letter.</summary>
    public sealed class Label : Control {
        /// <summary>The control that gets the focus when the hot letter is pressed (null: none).</summary>
        public Control Link { get; set; }

        /// <summary>Label at a position.</summary>
        public Label(int x, int y, string text, Control link) {
            Left = x;
            Top = y;
            Text = text;
            Link = link;
            Width = Hot.Length(text);
            Focusable = false;
        }

        List<string> _rows;             // the text wrapped to the label's room (Measure)

        /// <summary>A longer text ends its last row with "…" (1: a heading that never wraps)</summary>
        public int MaxRows { get; set; } = 3;

        /// <summary>Rows of the text wrapped to width columns, at most MaxRows.</summary>
        public override int Measure(int width) {
            _rows = Hot.Wrap(Text, width);
            if (_rows.Count > MaxRows) {
                string last = _rows[MaxRows - 1] + " " + _rows[MaxRows];
                _rows.RemoveRange(MaxRows - 1, _rows.Count - MaxRows + 1);
                _rows.Add(Hot.Length(last) >= width ? last.Substring(0, Math.Max(0, Math.Min(last.Length, width - 1))) + "…" : last + "…");
            }
            Width = Math.Min(Hot.Length(Text), width);
            return _rows.Count;
        }

        /// <summary>Draws the text with its hot letter, wrapped at blanks to the room the dialog gives it.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            bool f = Link != null && Link.Focused;
            if (_rows == null) {
                s.HotText(Bounds.X, Bounds.Y, Text, f ? t.LabelFocus : t.Dialog, t.DialogHot);
                return;
            }
            for (int i = 0; i < _rows.Count; i++) {
                s.HotText(Bounds.X, Bounds.Y + i, _rows[i], f ? t.LabelFocus : t.Dialog, t.DialogHot);
            }
        }

        /// <summary>The hot letter of the label.</summary>
        public override char HotKey {
            get { return Link != null ? Hot.Letter(Text) : '\0'; }
        }

        /// <summary>Focuses the linked control.</summary>
        public override void Press() {
            if (Link != null && Link.Enabled && Link.Visible) {
                Parent.FocusOn(Link);
            }
        }
    }

    /// <summary>One line of editable text.</summary>
    public sealed class InputLine : Control {
        /// <summary>Cursor position in the text.</summary>
        public int Pos { get; set; }
        int _scroll;
        bool _selectAll = true;
        /// <summary>Earlier entries, shown with Up and Down (null: no history).</summary>
        public List<string> History { get; set; }
        /// <summary>A filter line: Up/Down/PgUp/PgDn move this list or tree, which shows its selection as focused</summary>
        public Control Steers { get; set; }
        /// <summary>Dim text in the empty line: what to type there</summary>
        public string Placeholder { get; set; } = "";
        /// <summary>A drop-down with edit: values offered by the ▾ list (Alt+Down, F4, a click on ▾)</summary>
        public List<string> Choices { get; set; }
        /// <summary>What the list shows for each choice (null: the choices themselves)</summary>
        public List<string> ChoiceTexts { get; set; }
        /// <summary>Shows • for each character; the text cannot be copied</summary>
        public bool Password { get; set; }
        /// <summary>The text can be read, scrolled and copied, not changed</summary>
        public bool ReadOnly { get; set; }

        /// <summary>Input line with a width and initial text.</summary>
        public InputLine(int x, int y, int w, string text) {
            Left = x;
            Top = y;
            Width = w;
            Text = text ?? "";
            Pos = Text.Length;
        }

        /// <summary>Draws the visible part of the text and the cursor.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            int vw = Math.Max(0, Width - (Choices != null ? 4 : 2));    // visible text columns (a dialog squeezed by a tiny screen: none)
            Pos = Math.Max(0, Math.Min(Pos, Text.Length));
            if (Pos < _scroll) {
                _scroll = Pos;
            }
            if (Pos - _scroll > vw) {
                _scroll = Pos - vw;
            }
            byte field = ReadOnly ? t.List : t.Input;
            Rect row = new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), 1);
            FieldGround(s, row, field, ReadOnly);
            int ground = ReadOnly ? t.LockedFieldRgb : Parent is Dialog ? t.DialogFieldRgb : t.FieldRgb;
            string vis = _scroll < Text.Length ? Text.Substring(_scroll, Math.Min(vw, Text.Length - _scroll)) : "";
            if (Password) {
                vis = new string(s.Ascii ? '*' : '•', vis.Length);
            }
            s.Text(Bounds.X + 1, Bounds.Y, vis, Focused && _selectAll && Text.Length > 0 ? t.InputSel : field);
            if (Text.Length == 0 && Placeholder.Length > 0) {
                string ph = Placeholder.Length > Width - 2 ? Placeholder.Substring(0, Math.Max(0, Width - 3)) + (Width > 2 ? "…" : "") : Placeholder;
                s.Text(Bounds.X + 1, Bounds.Y, ph, Color.Attr(t.MenuDisabled & 15, (t.Input >> 4) & 15));
                for (int i = 0; i < ph.Length; i++) {
                    s.SetFgRgb(Bounds.X + 1 + i, Bounds.Y, t.DisabledRgb >= 0 ? t.DisabledRgb : 0x808080);   // dim: a hint, not text
                }
            }
            if (_scroll > 0) {
                s.Put(Bounds.X, Bounds.Y, '<', t.Input);
            }
            if (Text.Length - _scroll > vw) {
                s.Put(Bounds.X + vw + 1, Bounds.Y, '>', t.Input);
            }
            if (Choices != null && Width >= 4) {
                s.Put(Bounds.X + Width - 2, Bounds.Y, s.Ascii ? 'v' : '▾', t.Input);
            }
            if (!(Focused && _selectAll && Text.Length > 0)) {
                TintField(s, row, ground);
            } else {
                TintField(s, new Rect(Bounds.X, Bounds.Y, 1, 1), ground);
                TintField(s, new Rect(Bounds.X + 1 + vis.Length, Bounds.Y, Math.Max(0, Width - 1 - vis.Length), 1), ground);
            }
            FieldEdges(s, row);
            if (Focused) {
                s.CursorX = Bounds.X + 1 + Pos - _scroll;
                s.CursorY = Bounds.Y;
                s.CursorBlock = false;
            }
        }

        bool _editing;                  // several steps of one key: one TextChanged after them

        /// <inheritdoc/>
        protected override void OnTextChanged() {
            if (!_editing) {
                base.OnTextChanged();
            }
        }

        /// <inheritdoc/>
        protected internal override void OnEnterFocus() {
            _selectAll = true;          // coming back to a field selects its text, as the first visit does
            base.OnEnterFocus();
        }

        /// <summary>Editing keys; TextChanged once when the text changed; a filter line gives the list keys to its list.</summary>
        public override bool OnKey(KeyEvent e) {
            string before = Text;
            _editing = true;
            bool used = EditLine(e);
            _editing = false;
            if (before != Text) {
                base.OnTextChanged();
            }
            return used;
        }

        /// <summary>The keys of the field.</summary>
        bool EditLine(KeyEvent e) {
            if (Choices != null && ((e.Code == KeyCode.Down && e.Alt) || e.Code == KeyCode.F4)) {
                OpenChoices();
                return true;
            }
            if (Steers != null && (e.Code == KeyCode.Up || e.Code == KeyCode.Down || e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn)) {
                return Steers.OnKey(e);
            }
            ListBox steersList = Steers as ListBox;
            bool folds = Steers is TreeView || (steersList != null && steersList.Fold != null);
            if (Steers != null && Text.Length == 0 && folds && (e.Code == KeyCode.Left || e.Code == KeyCode.Right || e.Code == KeyCode.Home || e.Code == KeyCode.End) && !e.Ctrl && !e.Shift) {
                return Steers.OnKey(e);         // an empty filter: Left and Right fold and unfold the tree below
            }
            string before = Text;
            bool r = EditKey(e);
            return r;
        }

        /// <summary>The editing keys proper.</summary>
        bool EditKey(KeyEvent e) {
            bool sel = _selectAll;
            _selectAll = false;
            if (ReadOnly && ChangesText(e)) {
                _selectAll = sel;
                return e.Code == KeyCode.Char && !e.Ctrl && !e.Alt;     // typed letters are eaten, not passed on
            }
            if (e.Code == KeyCode.Char && !e.Ctrl && !e.Alt) {
                if (e.Ch < ' ' || e.Ch == '\x7f') {
                    return true;                                    // a control character is no text
                }
                if (sel) {
                    Text = "";
                    Pos = 0;
                }
                Text = Text.Insert(Pos, e.Ch.ToString());
                Pos++;
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'C' || e.Ch == 'c' || e.Ch == 'X' || e.Ch == 'x')) {
                if (Text.Length > 0 && !Password) {
                    TextClipboard.Set(Text);        // the line has no partial selection: all of it
                }
                if (e.Ch == 'X' || e.Ch == 'x') {
                    Text = "";
                    Pos = 0;
                } else {
                    _selectAll = sel;
                }
                return true;
            }
            bool ctrlV = e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'V' || e.Ch == 'v');
            if (e.Code == KeyCode.Paste || ctrlV) {
                string raw = (ctrlV ? TextClipboard.Get() : e.Text).Replace("\r", "").Replace("\n", " ").Replace("\t", " ");
                System.Text.StringBuilder pb = new System.Text.StringBuilder();
                for (int i = 0; i < raw.Length; i++) {              // other control characters (NUL, ESC ...) never enter a line
                    if (raw[i] >= ' ' && raw[i] != '\x7f') {
                        pb.Append(raw[i]);
                    }
                }
                string p = pb.ToString();
                if (sel) {
                    Text = "";
                    Pos = 0;
                }
                Text = Text.Insert(Pos, p);
                Pos += p.Length;
                return true;
            }
            if (e.Code == KeyCode.Backspace) {
                if (sel) {
                    Text = "";
                    Pos = 0;
                } else if (Pos > 0) {
                    int from = CharPairs.Step(Text, Pos, -1);
                    Text = Text.Remove(from, Pos - from);
                    Pos = from;
                }
                return true;
            }
            if (e.Code == KeyCode.Del || e.Is('G', true, false)) {
                if (sel) {
                    Text = "";
                    Pos = 0;
                } else if (Pos < Text.Length) {
                    Text = Text.Remove(Pos, CharPairs.Step(Text, Pos, 1) - Pos);
                }
                return true;
            }
            if (e.Is('Y', true, false)) {
                Text = "";
                Pos = 0;
                return true;
            }
            if (e.Ctrl && !e.Alt && (e.Code == KeyCode.Left || e.Code == KeyCode.Right)) {
                Pos = e.Code == KeyCode.Left ? WordStart(Pos) : NextWord(Pos);
                return true;
            }
            if (e.Code == KeyCode.Left || e.Is('S', true, false)) {
                if (Pos > 0) {
                    Pos = CharPairs.Step(Text, Pos, -1);
                }
                return true;
            }
            if (e.Code == KeyCode.Right || e.Is('D', true, false)) {
                if (Pos < Text.Length) {
                    Pos = CharPairs.Step(Text, Pos, 1);
                }
                return true;
            }
            if (e.Code == KeyCode.Home) {
                Pos = 0;
                return true;
            }
            if (e.Code == KeyCode.End) {
                Pos = Text.Length;
                return true;
            }
            if ((e.Code == KeyCode.Down || e.Code == KeyCode.Up) && History != null && History.Count > 0) {
                int i = History.IndexOf(Text);
                i = e.Code == KeyCode.Up ? (i <= 0 ? History.Count - 1 : i - 1) : (i < 0 || i >= History.Count - 1 ? 0 : i + 1);
                Text = History[i];
                Pos = Text.Length;
                return true;
            }
            _selectAll = sel;
            return false;
        }

        /// <summary>The start of the word before a position (a password has no words: the start of the line).</summary>
        int WordStart(int at) {
            if (Password) {
                return 0;
            }
            while (at > 0 && !EditorBox.IsWordChar(Text[at - 1])) {
                at--;
            }
            while (at > 0 && EditorBox.IsWordChar(Text[at - 1])) {
                at--;
            }
            return at;
        }

        /// <summary>The start of the word after a position (a password: the end of the line).</summary>
        int NextWord(int at) {
            if (Password) {
                return Text.Length;
            }
            while (at < Text.Length && EditorBox.IsWordChar(Text[at])) {
                at++;
            }
            while (at < Text.Length && !EditorBox.IsWordChar(Text[at])) {
                at++;
            }
            return at;
        }

        /// <summary>A key that would change the text (read-only lines refuse it).</summary>
        bool ChangesText(KeyEvent e) {
            if (e.Code == KeyCode.Char) {
                if (!e.Ctrl && !e.Alt) {
                    return true;
                }
                char c = char.ToUpperInvariant(e.Ch);
                return e.Ctrl && !e.Alt && (c == 'X' || c == 'V' || c == 'G' || c == 'Y');
            }
            if (e.Code == KeyCode.Paste || e.Code == KeyCode.Backspace || e.Code == KeyCode.Del) {
                return true;
            }
            return (e.Code == KeyCode.Up || e.Code == KeyCode.Down) && History != null;
        }

        /// <summary>Click sets the cursor.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && Choices != null && !ReadOnly && e.X >= Bounds.X + Width - 3) {
                OpenChoices();                  // the ▾ at the right end
                return true;
            }
            if (e.Mouse == MouseKind.Press) {
                _selectAll = false;
                Pos = CharPairs.Snap(Text, Math.Max(0, Math.Min(Text.Length, e.X - Bounds.X - 1 + _scroll)));
            }
            return true;
        }

        /// <summary>Opens the list of Choices below the line; the chosen value replaces the text.</summary>
        public void OpenChoices() {
            if (App == null || Choices == null || Choices.Count == 0 || ReadOnly) {
                return;
            }
            List<string> shown = ChoiceTexts != null && ChoiceTexts.Count == Choices.Count ? ChoiceTexts : Choices;
            DropList d = new DropList(App, Bounds, shown, Choices.IndexOf(Text), 12);
            App.Exec(d);
            if (d.Choice >= 0 && d.Choice < Choices.Count) {
                string before = Text;
                Text = Choices[d.Choice];
                Pos = Text.Length;
                _selectAll = true;
            }
        }
    }

    /// <summary>
    /// A push button that ends the dialog with its result (or runs an action).
    /// A text field of several rows: Enter starts a new row, Tab leaves the field.
    /// </summary>
    public sealed class Memo : Control {
        /// <summary>The text lines.</summary>
        public List<string> Lines { get; set; } = new List<string>();
        /// <summary>Cursor line.</summary>
        public int Row { get; set; }
        /// <summary>Cursor column.</summary>
        public int Col { get; set; }
        int _top;
        int _left;
        /// <summary>The rows can be read, scrolled and copied (Ctrl+C: all), not changed</summary>
        public bool ReadOnly { get; set; }

        /// <inheritdoc/>
        public override bool TakesEnter {
            get { return !ReadOnly; }
        }

        /// <summary>Field at a position with a size and an initial text ('\n' separates the rows).</summary>
        public Memo(int x, int y, int w, int h, string text) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Text = text;
        }

        /// <summary>The whole text, rows joined by '\n'.</summary>
        public override string Text {
            get { return string.Join("\n", Lines); }
            set {
                Lines = new List<string>((value ?? "").Replace("\r", "").Split('\n'));
                Row = Lines.Count - 1;
                Col = Lines[Row].Length;
                OnTextChanged();
            }
        }

        /// <summary>Keeps the cursor on the text (the program may have replaced Lines).</summary>
        void ClampCursor() {
            if (Lines.Count == 0) {
                Lines.Add("");
            }
            Row = Math.Max(0, Math.Min(Row, Lines.Count - 1));
            Col = CharPairs.Snap(Lines[Row], Math.Max(0, Math.Min(Col, Lines[Row].Length)));
        }

        /// <summary>Draws the visible rows and the cursor.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            ClampCursor();
            if (Row < _top) {
                _top = Row;
            }
            if (Row >= _top + Height) {
                _top = Row - Height + 1;
            }
            if (Col < _left) {
                _left = Col;
            }
            int vw = Math.Max(0, Width - 2);        // visible text columns
            if (Col - _left > vw) {
                _left = Col - vw;
            }
            byte field = ReadOnly ? t.List : t.Input;
            Rect box = new Rect(Bounds.X, Bounds.Y, Math.Max(0, Width), Math.Max(0, Height));
            FieldGround(s, box, field, ReadOnly);
            for (int i = 0; i < Height; i++) {
                int k = _top + i;
                if (k >= Lines.Count) {
                    break;
                }
                string l = Lines[k];
                string vis = _left < l.Length ? l.Substring(_left, Math.Min(vw, l.Length - _left)) : "";
                s.Text(Bounds.X + 1, Bounds.Y + i, vis, field);
            }
            TintField(s, box, ReadOnly ? App.Theme.LockedFieldRgb : Parent is Dialog ? App.Theme.DialogFieldRgb : App.Theme.FieldRgb);
            FieldEdges(s, box);
            if (Focused) {
                s.CursorX = Bounds.X + 1 + Col - _left;
                s.CursorY = Bounds.Y + Row - _top;
                s.CursorBlock = false;
            }
        }

        /// <summary>Inserts text at the cursor ('\n' starts a new row).</summary>
        void Insert(string text) {
            string[] parts = text.Replace("\r", "").Split('\n');
            string rest = Lines[Row].Substring(Col);
            Lines[Row] = Lines[Row].Substring(0, Col) + parts[0];
            for (int i = 1; i < parts.Length; i++) {
                Row++;
                Lines.Insert(Row, parts[i]);
            }
            Col = Lines[Row].Length;
            Lines[Row] += rest;
        }

        /// <summary>Editing and cursor keys; Tab and Esc go to the dialog.</summary>
        public override bool OnKey(KeyEvent e) {
            string before = HasTextChanged ? Text : null;
            bool used = EditKey(e);
            ClampCursor();                      // Up, Down and the pages may end between the halves of an emoji
            if (before != null && before != Text) {
                OnTextChanged();
            }
            return used;
        }

        /// <summary>The keys of the field.</summary>
        bool EditKey(KeyEvent e) {
            ClampCursor();
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'C' || e.Ch == 'c')) {
                TextClipboard.Set(Text);        // the field has no partial selection: all of it
                return true;
            }
            if (ReadOnly && (e.Code == KeyCode.Char || e.Code == KeyCode.Paste || e.Code == KeyCode.Enter || e.Code == KeyCode.Backspace || e.Code == KeyCode.Del)) {
                return e.Code == KeyCode.Char && !e.Ctrl && !e.Alt;     // typed letters are eaten; Enter goes to the dialog
            }
            switch (e.Code) {
                case KeyCode.Char:
                    if (e.Ctrl && !e.Alt && (e.Ch == 'V' || e.Ch == 'v')) {
                        Insert(TextClipboard.Get().Replace("\r", ""));
                        return true;
                    }
                    if (e.Ctrl || e.Alt) {
                        return false;
                    }
                    Insert(e.Ch.ToString());
                    return true;
                case KeyCode.Paste:
                    Insert(e.Text);
                    return true;
                case KeyCode.Enter:
                    Insert("\n");
                    return true;
                case KeyCode.Backspace:
                    if (Col > 0) {
                        int from = CharPairs.Step(Lines[Row], Col, -1);
                        Lines[Row] = Lines[Row].Remove(from, Col - from);
                        Col = from;
                    } else if (Row > 0) {
                        Col = Lines[Row - 1].Length;
                        Lines[Row - 1] += Lines[Row];
                        Lines.RemoveAt(Row);
                        Row--;
                    }
                    return true;
                case KeyCode.Del:
                    if (Col < Lines[Row].Length) {
                        Lines[Row] = Lines[Row].Remove(Col, CharPairs.Step(Lines[Row], Col, 1) - Col);
                    } else if (Row + 1 < Lines.Count) {
                        Lines[Row] += Lines[Row + 1];
                        Lines.RemoveAt(Row + 1);
                    }
                    return true;
                case KeyCode.Left:
                    if (Col > 0) {
                        Col = CharPairs.Step(Lines[Row], Col, -1);
                    } else if (Row > 0) {
                        Row--;
                        Col = Lines[Row].Length;
                    }
                    return true;
                case KeyCode.Right:
                    if (Col < Lines[Row].Length) {
                        Col = CharPairs.Step(Lines[Row], Col, 1);
                    } else if (Row + 1 < Lines.Count) {
                        Row++;
                        Col = 0;
                    }
                    return true;
                case KeyCode.Up:
                    if (Row > 0) {
                        Row--;
                        Col = Math.Min(Col, Lines[Row].Length);
                    }
                    return true;
                case KeyCode.Down:
                    if (Row + 1 < Lines.Count) {
                        Row++;
                        Col = Math.Min(Col, Lines[Row].Length);
                    }
                    return true;
                case KeyCode.Home:
                    Col = 0;
                    return true;
                case KeyCode.End:
                    Col = Lines[Row].Length;
                    return true;
                case KeyCode.PgUp:
                    Row = Math.Max(0, Row - Height);
                    Col = Math.Min(Col, Lines[Row].Length);
                    return true;
                case KeyCode.PgDn:
                    Row = Math.Min(Lines.Count - 1, Row + Height);
                    Col = Math.Min(Col, Lines[Row].Length);
                    return true;
            }
            return false;
        }

        /// <summary>A click puts the cursor on the cell.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press && Bounds.Contains(e.X, e.Y)) {
                ClampCursor();
                Row = Math.Min(Lines.Count - 1, _top + e.Y - Bounds.Y);
                Col = CharPairs.Snap(Lines[Row], Math.Min(Lines[Row].Length, Math.Max(0, _left + e.X - Bounds.X - 1)));
                return true;
            }
            return false;
        }
    }

    /// <summary>A push button that looks like [ OK ]: it ends the dialog with its Result or runs its Action.</summary>
    public sealed class Button : Control {
        internal override bool ClicksItself {
            get { return true; }
        }

        /// <summary>The dialog result the button sets when pressed.</summary>
        public DialogResult Result { get; set; }
        /// <summary>The default button: Enter presses it.</summary>
        public bool Default { get; set; }
        /// <summary>ArrangeButtons put it into the column at the right edge (it stays there)</summary>
        public bool RightColumn { get; set; }

        /// <summary>Button at a position.</summary>
        public Button(int x, int y, string text, DialogResult result) {
            Left = x;
            Top = y;
            Text = text;
            Result = result;
            Width = Hot.Length(text) + 4;
        }

        /// <summary>Draws the button as "[ Text ]" without a shadow; the focused button has its own color.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            byte a = Focused ? t.ButtonFocus : t.Button;
            s.Fill(new Rect(Bounds.X, Bounds.Y, Width, 1), ' ', a);
            s.Put(Bounds.X, Bounds.Y, '[', a);
            s.HotText(Bounds.X + 2, Bounds.Y, Text, a, t.ButtonHot);
            s.Put(Bounds.X + Width - 1, Bounds.Y, ']', a);
        }

        /// <summary>Space or Enter presses the focused button.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Enter || (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt)) {
                Press();
                return true;
            }
            return false;
        }

        /// <summary>Hot letter of the button.</summary>
        public override char HotKey {
            get { return Hot.Letter(Text); }
        }

        /// <summary>Runs the action or closes the dialog.</summary>
        public override void Press() {
            OnClick();
            if (!HasClick) {
                Parent.Finish(Result);          // a button without a Click handler closes the dialog with Result
            }
        }

        /// <summary>Click presses the button.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Release || e.Mouse == MouseKind.Press) {
                if (e.Mouse == MouseKind.Press) {
                    Press();
                }
            }
            return true;
        }
    }

    /// <summary>A group of check boxes or radio buttons (one per line).</summary>
    public sealed class CheckGroup : Control, IChoiceControl {
        /// <summary>The item texts, one per line.</summary>
        public string[] Items { get; set; }
        /// <summary>Radio buttons (one choice) instead of check boxes.</summary>
        public bool Radio { get; set; }
        /// <summary>The state of each item.</summary>
        public bool[] Checked { get; set; }
        /// <summary>Check boxes cycle [ ] -&gt; [X] -&gt; [-]</summary>
        public bool ThreeState { get; set; }
        /// <summary>Three-state: the box shows [-] (neither on nor off)</summary>
        public bool[] Mixed;
        /// <summary>Radio: the chosen index</summary>
        public int Value { get; set; }
        /// <summary>Items that cannot be turned or chosen now: drawn grey.</summary>
        public bool[] Unavailable { get; set; }
        int _cur;

        /// <summary>True when item i can be turned or chosen.</summary>
        bool Available(int i) {
            return Unavailable == null || i >= Unavailable.Length || !Unavailable[i];
        }

        /// <summary>Group at a position.</summary>
        public CheckGroup(int x, int y, int w, string[] items, bool radio) {
            Left = x;
            Top = y;
            Width = w;
            Height = items.Length;
            Items = items;
            Radio = radio;
            Checked = new bool[items.Length];
            Mixed = new bool[items.Length];
        }

        List<string>[] _rows;           // each item wrapped to the group's width (Measure)
        int[] _top;                     // the first row of each item

        /// <summary>A check box was turned (or another radio button chosen).</summary>
        public event EventHandler CheckedChanged;
        /// <summary>Another radio button is chosen.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises CheckedChanged, for radio buttons also SelectedIndexChanged.</summary>
        internal void OnToggled() {
            if (CheckedChanged != null) {
                CheckedChanged(this, EventArgs.Empty);
            }
            if (Radio && SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        int IChoiceControl.Count {
            get { return Items.Length; }
        }

        /// <summary>Radio buttons: the chosen one (Value); check boxes: the item the cursor is on, the one last turned.</summary>
        public int SelectedIndex {
            get { return Radio ? Value : _cur; }
        }

        void IChoiceControl.Choose(int index) {
            if (Radio && index >= 0 && index < Items.Length && index != Value) {
                Value = index;
                OnToggled();
            }
        }

        /// <summary>Rows of all items when each wraps to the group's own width (the text starts in column 5).</summary>
        public override int Measure(int width) {
            int room = Math.Max(1, Math.Min(Width, width) - 5);
            _rows = new List<string>[Items.Length];
            _top = new int[Items.Length];
            int n = 0;
            for (int i = 0; i < Items.Length; i++) {
                _rows[i] = Hot.Wrap(Items[i], room);
                _top[i] = n;
                n += _rows[i].Count;
            }
            if (width < Width) {
                Width = Math.Max(6, width);
            }
            return n;
        }

        /// <summary>Draws the boxes; an item too long for the group continues on the rows below its box.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            if (_rows == null || _rows.Length != Items.Length) {
                Measure(Width);
            }
            for (int i = 0; i < Items.Length; i++) {
                bool on = Radio ? Value == i : Checked[i];
                string box = Radio ? (on ? "(•)" : "( )") : (on ? "[X]" : "[ ]");
                if (!Radio && Mixed != null && i < Mixed.Length && Mixed[i]) {
                    box = "[-]";
                }
                if (s.Ascii && Radio) {
                    box = on ? "(*)" : "( )";
                }
                byte a = Focused && i == _cur ? t.ClusterFocus : t.List;
                int y = Bounds.Y + _top[i];
                s.Fill(new Rect(Bounds.X, y, Width, _rows[i].Count), ' ', t.List);
                s.Text(Bounds.X + 1, y, box, a);
                IconPicture mark = box == "[-]" ? IconPicture.BoxSome : Radio ? (on ? IconPicture.RadioOn : IconPicture.RadioOff) : (on ? IconPicture.BoxOn : IconPicture.BoxOff);
                s.Picture(Bounds.X + 1, y, 3, mark);
                for (int r = 0; r < _rows[i].Count; r++) {
                    s.HotText(Bounds.X + 5, y + r, _rows[i][r], t.List, t.ClusterHot);
                }
                if (!Available(i)) {
                    s.Dim(new Rect(Bounds.X, y, Width, _rows[i].Count), t.DisabledRgb);
                }
                if (Focused && i == _cur) {
                    s.CursorX = Bounds.X + 2;
                    s.CursorY = y;
                }
            }
        }

        /// <summary>The item shown on a row of the group, or -1.</summary>
        int ItemAt(int row) {
            if (_top == null) {
                return row < Items.Length ? row : -1;
            }
            for (int i = Items.Length - 1; i >= 0; i--) {
                if (row >= _top[i]) {
                    return row < _top[i] + _rows[i].Count ? i : -1;
                }
            }
            return -1;
        }

        /// <summary>Up/Down move, Space toggles or chooses.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Up) {
                _cur = (_cur + Items.Length - 1) % Items.Length;
                if (Radio && Available(_cur)) {
                    Value = _cur;
                    OnToggled();
                }
                return true;
            }
            if (e.Code == KeyCode.Down) {
                _cur = (_cur + 1) % Items.Length;
                if (Radio && Available(_cur)) {
                    Value = _cur;
                    OnToggled();
                }
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt) {
                Toggle(_cur);
                return true;
            }
            if (e.Code == KeyCode.Char && !e.Ctrl) {
                char c = char.ToUpperInvariant(e.Ch);
                for (int i = 0; i < Items.Length; i++) {
                    if (Hot.Letter(Items[i]) == c) {
                        _cur = i;
                        Toggle(i);
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Toggles or chooses the item with this hot letter; false when no item has it.</summary>
        public bool PressLetter(char c) {
            for (int i = 0; i < Items.Length; i++) {
                if (Hot.Letter(Items[i]) == c) {
                    _cur = i;
                    Toggle(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Toggles a check box or chooses a radio button.</summary>
        void Toggle(int i) {
            if (!Available(i)) {
                return;
            }
            if (Radio) {
                Value = i;
            } else if (ThreeState) {
                if (Mixed.Length != Items.Length) {
                    Array.Resize(ref Mixed, Items.Length);
                }
                if (Mixed[i]) {
                    Mixed[i] = false;
                    Checked[i] = false;
                } else if (Checked[i]) {
                    Checked[i] = false;
                    Mixed[i] = true;
                } else {
                    Checked[i] = true;
                }
            } else {
                Checked[i] = !Checked[i];
            }
            OnToggled();
        }

        /// <summary>Click toggles the item under the pointer.</summary>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press) {
                int i = ItemAt(e.Y - Bounds.Y);
                if (i >= 0 && i < Items.Length) {
                    _cur = i;
                    Toggle(i);
                }
            }
            return true;
        }
    }

    /// <summary>A scrolling list; Enter or a double click raises ItemActivate.</summary>
    public sealed class ListBox : Control, IChoiceControl {
        /// <summary>The item texts.</summary>
        public List<string> Items { get; } = new List<string>();
        /// <summary>The program's one list behaviour</summary>
        public readonly ListNav Nav = new ListNav();
        /// <summary>Runs before each paint, when the list has its final size: item texts that depend on the width are made here</summary>
        public Action Fitting { get; set; }
        /// <summary>Several items can be marked: Space, Shift+Up/Down, Ctrl+A, Ctrl/Shift+click</summary>
        public bool Multi { get; set; }
        /// <summary>Multi: the marked items (kept as long as Items)</summary>
        public List<bool> Checked { get; } = new List<bool>();
        /// <summary>Multi: true for a row that only heads a group (no check box, cannot be marked)</summary>
        public Func<int, bool> IsHeading { get; set; }
        int _anchor = -1;               // Multi: where a Shift range starts
        bool _show;                     // the selection was set from outside: bring it into view at the next paint
        readonly LaneGrip _lane = new LaneGrip();   // mouse on the scroll lane

        /// <summary>The selected item (setting it raises nothing; Choose does).</summary>
        public int SelectedIndex {
            get { return Nav.Selected; }
            set { Nav.Selected = value; _show = true; }
        }

        int IChoiceControl.Count {
            get { return Items.Count; }
        }

        void IChoiceControl.Choose(int index) {
            Sync();
            Nav.Move(index);
        }

        /// <summary>The chosen item is another one.</summary>
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raises SelectedIndexChanged.</summary>
        void OnSelectedIndexChanged() {
            if (SelectedIndexChanged != null) {
                SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        /// <summary>The first visible item.</summary>
        public int TopIndex {
            get { return Nav.Top; }
            set { Nav.Top = value; }
        }

        EventHandler _itemActivate;

        /// <summary>Enter or double click on an item.</summary>
        public event EventHandler ItemActivate {
            add {
                _itemActivate += value;
                Nav.Activate = delegate(int k) { _itemActivate(this, EventArgs.Empty); };
            }
            remove {
                _itemActivate -= value;
                if (_itemActivate == null) {
                    Nav.Activate = null;        // Enter goes to the default button again
                }
            }
        }

        /// <summary>One click opens an item (else a double click).</summary>
        public bool ClickActivates {
            get { return Nav.ClickActivates; }
            set { Nav.ClickActivates = value; }
        }

        /// <summary>A tree: Right (true) opens, Left (false) closes the item's branch.</summary>
        public Action<int, bool> Fold {
            get { return Nav.Fold; }
            set { Nav.Fold = value; }
        }

        /// <summary>List at a position.</summary>
        public ListBox(int x, int y, int w, int h) {
            Nav.Changed += delegate(int i) {
                OnSelectedIndexChanged();
            };
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Nav.Selected = 0;
            Nav.Label = delegate(int k) { return k < Items.Count ? Items[k] : null; };
        }

        /// <summary>Brings the list's numbers up to date.</summary>
        void Sync() {
            Nav.Count = Items.Count;
            Nav.Rows = Height;
            while (Checked.Count < Items.Count) {
                Checked.Add(false);
            }
            if (Checked.Count > Items.Count) {
                Checked.RemoveRange(Items.Count, Checked.Count - Items.Count);
            }
            if (Nav.Selected < 0 && Items.Count > 0) {
                Nav.Selected = 0;
            }
        }

        int[] _cols;                    // widths of the columns of items with tabs (null: no columns)
        string[] _colItems;             // the items and the width the columns were made for
        int _colWidth = -1;
        int[] _colsMade;

        /// <summary>
        /// Column widths for items with tab-separated cells: each column as wide as nine in ten of its cells (a few long
        /// ones are cut), then the widest column shrinks (to at least 6) until the row fits; the last one gets the rest.
        /// </summary>
        void Columns(int width) {
            if (_colItems != null && _colWidth == width && _colItems.Length == Items.Count) {
                bool same = true;
                for (int i = 0; same && i < _colItems.Length; i++) {
                    same = (object)_colItems[i] == (object)Items[i];
                }
                if (same) {
                    _cols = _colsMade;          // the same texts in the same width: the same columns
                    return;
                }
            }
            _colItems = Items.ToArray();
            _colWidth = width;
            _colsMade = null;
            _cols = null;
            int n = 1;
            for (int i = 0; i < _colItems.Length; i++) {
                int tabs = 0;
                for (int k = _colItems[i].IndexOf('\t'); k >= 0; k = _colItems[i].IndexOf('\t', k + 1)) {
                    tabs++;
                }
                n = Math.Max(n, tabs + 1);
            }
            if (n < 2) {
                return;
            }
            List<int>[] all = new List<int>[n];
            for (int j = 0; j < n; j++) {
                all[j] = new List<int>();
            }
            for (int i = 0; i < _colItems.Length; i++) {
                string s = _colItems[i];
                if (s.IndexOf('\t') < 0) {
                    continue;
                }
                int from = 0;
                for (int j = 0; j < n && from <= s.Length; j++) {
                    int to = s.IndexOf('\t', from);
                    if (to < 0) {
                        to = s.Length;
                    }
                    all[j].Add(to - from);
                    from = to + 1;
                }
            }
            int[] c = new int[n];
            for (int j = 0; j < n; j++) {
                List<int> lens = all[j];
                lens.Sort();
                c[j] = lens.Count == 0 ? 1 : Math.Max(1, lens[Math.Min(lens.Count - 1, lens.Count * 9 / 10)]);
            }
            int used = 0;
            for (int j = 0; j < n; j++) {
                used += c[j] + (j < n - 1 ? 2 : 0);
            }
            while (used > width) {
                int wide = -1;
                for (int j = 0; j < n; j++) {
                    if (c[j] > 6 && (wide < 0 || c[j] > c[wide])) {
                        wide = j;
                    }
                }
                if (wide < 0) {
                    break;
                }
                c[wide]--;
                used--;
            }
            c[n - 1] = Math.Max(1, c[n - 1] + width - used);
            _cols = c;
            _colsMade = c;
        }

        /// <summary>The text of an item in a width: its cells in the columns, cut with "…".</summary>
        string Row(string item, int width) {
            string[] p = item.Split('\t');
            if (_cols == null || p.Length == 1) {
                return Fit(item, width);
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int j = 0; j < p.Length && j < _cols.Length; j++) {
                bool last = j == _cols.Length - 1 || j == p.Length - 1;
                string cell = Fit(p[j], _cols[j]);
                sb.Append(last ? cell : cell.PadRight(_cols[j] + 2));
            }
            return Fit(sb.ToString(), width);
        }

        /// <summary>A text cut to a width with "…".</summary>
        static string Fit(string s, int width) {
            if (width <= 0) {
                return "";
            }
            return s.Length > width ? s.Substring(0, width - 1) + "…" : s;
        }

        /// <summary>True while the filter line that steers this list has the focus.</summary>
        bool SteeredFocus {
            get {
                if (Parent == null || Parent.Focus == null) {
                    return false;
                }
                InputLine f = Parent.Focus as InputLine;
                return f != null && f.Steers == this;
            }
        }

        /// <summary>Columns of the check column of a Multi list ("[X] ").</summary>
        const int BoxCols = 4;

        /// <summary>True when the items need the scroll lane.</summary>
        bool HasLane {
            get { return Items.Count > Height; }
        }

        /// <summary>Draws the visible items and the scroll lane.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            if (Fitting != null) {
                Fitting();
            }
            Sync();
            Nav.Fit(_show);
            _show = false;
            int tw = HasLane ? Width - 1 : Width;
            int box = Multi ? BoxCols : 0;      // a Multi list has a fixed check column: "[X] " or "[ ] " before every item
            Columns(tw - 2 - box);
            for (int i = 0; i < Height; i++) {
                int k = TopIndex + i;
                bool marked = Multi && k < Checked.Count && Checked[k];
                byte a = ListNav.RowAttr(t, k == SelectedIndex && k < Items.Count, (Focused || SteeredFocus) && k == SelectedIndex, t.List);
                s.Fill(new Rect(Bounds.X, Bounds.Y + i, tw, 1), ' ', a);
                if (k < Items.Count) {
                    bool heading = Multi && IsHeading != null && IsHeading(k);
                    if (Multi && !heading) {
                        byte ba = k == SelectedIndex ? a : (marked ? t.ListIdleSel : a);
                        s.Text(Bounds.X + 1, Bounds.Y + i, marked ? "[X]" : "[ ]", ba);
                        s.Picture(Bounds.X + 1, Bounds.Y + i, 3, marked ? IconPicture.BoxOn : IconPicture.BoxOff);
                    }
                    s.Text(Bounds.X + 1 + (heading ? 0 : box), Bounds.Y + i, Row(Items[k], tw - 2 - (heading ? 0 : box)), a);
                    if (marked) {
                        for (int j = 1 + box; j < tw - 1; j++) {
                            s.SetStyle(Bounds.X + j, Bounds.Y + i, Screen.StyleBold);
                        }
                    }
                }
            }
            if (HasLane) {
                ScrollLane.DrawV(s, t, Bounds.X + Width - 1, Bounds.Y, Height, (t.List >> 4) & 15, Items.Count, TopIndex, Height);
            }
            if (Focused) {
                s.CursorX = -1;
            }
        }

        /// <summary>The list keys (see ListNav); a Multi list also marks items.</summary>
        public override bool OnKey(KeyEvent e) {
            Sync();
            if (Multi && MultiKey(e)) {
                return true;
            }
            return Nav.Key(e);
        }

        /// <summary>Marking keys of a Multi list: Space toggles, Shift+Up/Down/PgUp/PgDn/Home/End mark a range, Ctrl+A all.</summary>
        bool MultiKey(KeyEvent e) {
            if (Items.Count == 0) {
                return false;
            }
            if (e.Code == KeyCode.Char && e.Ch == ' ' && !e.Ctrl && !e.Alt && SelectedIndex >= 0) {
                if (IsHeading != null && IsHeading(SelectedIndex)) {
                    return true;
                }
                Checked[SelectedIndex] = !Checked[SelectedIndex];
                _anchor = SelectedIndex;
                MarksChanged();
                return true;
            }
            if (e.Code == KeyCode.Char && e.Ctrl && !e.Alt && (e.Ch == 'A' || e.Ch == 'a')) {
                bool all = MarkedCount() == Items.Count;
                for (int i = 0; i < Checked.Count; i++) {
                    Checked[i] = !all;
                }
                MarksChanged();
                return true;
            }
            bool move = e.Code == KeyCode.Up || e.Code == KeyCode.Down || e.Code == KeyCode.PgUp || e.Code == KeyCode.PgDn || e.Code == KeyCode.Home || e.Code == KeyCode.End;
            if (move && e.Shift) {
                if (_anchor < 0) {
                    _anchor = Math.Max(0, SelectedIndex);
                }
                KeyEvent plain = new KeyEvent();
                plain.Code = e.Code;
                Nav.Key(plain);
                MarkRange(_anchor, SelectedIndex);
                return true;
            }
            if (move) {
                _anchor = -1;
            }
            return false;
        }

        /// <summary>Marks exactly the items from a to b (either order).</summary>
        void MarkRange(int a, int b) {
            int lo = Math.Min(a, b);
            int hi = Math.Max(a, b);
            for (int i = 0; i < Checked.Count; i++) {
                Checked[i] = i >= lo && i <= hi;
            }
            MarksChanged();
        }

        /// <summary>Number of marked items.</summary>
        public int MarkedCount() {
            int n = 0;
            for (int i = 0; i < Checked.Count; i++) {
                if (Checked[i]) {
                    n++;
                }
            }
            return n;
        }

        /// <summary>The marked items, or the selected one when none is marked.</summary>
        public List<int> MarkedOrSelected() {
            Sync();
            List<int> r = new List<int>();
            for (int i = 0; i < Checked.Count; i++) {
                if (Checked[i]) {
                    r.Add(i);
                }
            }
            if (r.Count == 0 && SelectedIndex >= 0 && SelectedIndex < Items.Count) {
                r.Add(SelectedIndex);
            }
            return r;
        }

        /// <summary>Multi: called after the marks changed</summary>
        public event Action MarksChangedAction;

        /// <summary>Tells the owner that the marks changed.</summary>
        void MarksChanged() {
            if (MarksChangedAction != null) {
                MarksChangedAction();
            }
        }

        /// <summary>The list mouse (see ListNav); a click on the scroll lane moves the view.</summary>
        public override bool OnMouse(KeyEvent e) {
            Sync();
            int top = TopIndex;
            if (_lane.Mouse(e, this, HasLane && e.X == Bounds.X + Width - 1, e.Y - Bounds.Y, Height, Items.Count, Height, ref top)) {
                TopIndex = top;
                Nav.Fit(false);
                return true;
            }
            int row = e.Y - Bounds.Y;
            bool onBox = Multi && e.X >= Bounds.X && e.X <= Bounds.X + BoxCols - 1;     // a click on "[ ]" toggles that item
            if (Multi && e.Mouse == MouseKind.Press && (e.Ctrl || e.Shift || onBox) && row >= 0 && row < Height && TopIndex + row < Items.Count) {
                int k = TopIndex + row;
                if (e.Shift) {
                    MarkRange(_anchor < 0 ? Math.Max(0, SelectedIndex) : _anchor, k);
                    if (_anchor < 0) {
                        _anchor = Math.Max(0, SelectedIndex);
                    }
                } else if (IsHeading == null || !IsHeading(k)) {
                    Checked[k] = !Checked[k];
                    _anchor = k;
                    MarksChanged();
                }
                Nav.Selected = k;
                return true;
            }
            Nav.Mouse(e, row);
            return true;
        }
    }

    /// <summary>One entry of a file dialog's type list: a name and its mask ("PNG image", "*.png"; several: "*.c;*.h").</summary>
    public sealed class FileType {
        /// <summary>What the list shows before the mask.</summary>
        public string Name { get; set; }
        /// <summary>The masks, separated by ';'.</summary>
        public string Mask { get; set; }

        /// <summary>A type with its name and mask.</summary>
        public FileType(string name, string mask) {
            Name = name;
            Mask = mask;
        }
    }

    /// <summary>What a file dialog asks for and how.</summary>
    public sealed class FileDialogOptions {
        /// <summary>A save dialog: a new name is fine, an existing file is asked about.</summary>
        public bool Save { get; set; }
        /// <summary>Choose a folder instead of a file: Select returns the dialog's current folder.</summary>
        public bool Folder { get; set; }
        /// <summary>Which files are listed, such as "*.txt;*.md" (empty: every file); with Types their masks count.</summary>
        public string Mask { get; set; } = "";
        /// <summary>The folder to start in (null or missing: the current folder, or the folder of Preset).</summary>
        public string Start { get; set; }
        /// <summary>The name in the name line (null: empty, the mask filters the list).</summary>
        public string Preset { get; set; }
        /// <summary>The text of the main button, such as "~C~reate" (null: Open, Save or Select).</summary>
        public string OkText { get; set; }
        /// <summary>Opening a name that does not exist offers to create the file (an editor's Open); else the dialog
        /// says that it does not exist and stays open (a file to read, such as a dump or a ROM).</summary>
        public bool Create { get; set; }
        /// <summary>A save dialog asks "Replace NAME?" before it returns a file that exists; off for a file that is
        /// appended to.</summary>
        public bool ConfirmOverwrite { get; set; } = true;
        /// <summary>An open dialog that shows the inside of a container (a path that is a file and a folder, such as a disk
        /// image of a mounted FileSystem) offers Open Container, which returns the container's own path.</summary>
        public bool OpenContainer { get; set; } = true;
        /// <summary>The types to choose from; the chosen mask filters the list, and in a save dialog sets the extension.</summary>
        public List<FileType> Types { get; } = new List<FileType>();
        /// <summary>The chosen type (index into Types); holds the last choice after the dialog.</summary>
        public int Type { get; set; }
        /// <summary>Draws a preview of the chosen file into a rectangle beside the list (null: no preview).</summary>
        public Action<Screen, Rect, string> Preview { get; set; }
    }

    /// <summary>The preview field of a file dialog: the program draws the chosen file.</summary>
    sealed class FilePreview : Control {
        public Action<Screen, Rect, string> Paint;
        public Func<string> File;

        public FilePreview(int x, int y, int w, int h) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Focusable = false;
        }

        /// <summary>Draws the file through the program's painter; a failing painter shows why.</summary>
        public override void Draw(Screen s) {
            Rect r = Bounds;
            s.Fill(r, ' ', App.Theme.List);
            string f = File();
            if (f == null) {
                return;
            }
            try {
                Paint(s, r, f);
            } catch (Exception ex) {
                s.Text(r.X, r.Y, Hot.Shorten(ex.Message, r.W), App.Theme.List);
            }
        }
    }

    /// <summary>
    /// File open/save dialog, the same in the whole IDE: name line, folder tree on the left (the path from the drive down
    /// to the current folder: choose a folder higher up to go up; Backspace goes up too), the matching files on the right.
    /// </summary>
    public static class FileDialog {
        /// <summary>Asks for a file name; mask such as "*.txt;*.md" (empty: every file); null when cancelled.</summary>
        public static string Ask(UiApp app, string title, string mask, bool save) {
            return Ask(app, title, mask, save, null);
        }

        /// <summary>Asks for a file name, starting in the folder start (the current folder when null or missing).</summary>
        public static string Ask(UiApp app, string title, string mask, bool save, string start) {
            FileDialogOptions o = new FileDialogOptions();
            o.Mask = mask;
            o.Save = save;
            o.Start = start;
            return Ask(app, title, o);
        }

        /// <summary>Asks for a folder: the dialog's current folder when Select is pressed; null when cancelled.</summary>
        public static string AskFolder(UiApp app, string title, string start) {
            FileDialogOptions o = new FileDialogOptions();
            o.Mask = "*";
            o.Folder = true;
            o.Start = start;
            return Ask(app, title, o);
        }

        /// <summary>A save name with the extension of a type whose first mask is "*.ext": added, or set instead of another type's.</summary>
        static string WithExtension(string name, FileDialogOptions o) {
            string ext = Extension(o.Types[o.Type].Mask);
            if (ext == null || name.Length == 0 || name.IndexOfAny(new char[] { '*', '?' }) >= 0 || name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) {
                return name;
            }
            string have = Path.GetExtension(name);
            for (int i = 0; i < o.Types.Count; i++) {
                if (have.Length > 0 && string.Equals(Extension(o.Types[i].Mask), have, StringComparison.OrdinalIgnoreCase)) {
                    return name.Substring(0, name.Length - have.Length) + ext;
                }
            }
            return have.Length == 0 ? name + ext : name;
        }

        /// <summary>".ext" of a mask that starts with "*.ext", else null.</summary>
        static string Extension(string mask) {
            string m = mask.Split(';')[0].Trim();
            return m.Length > 2 && m.StartsWith("*.", StringComparison.Ordinal) && m.IndexOfAny(new char[] { '*', '?' }, 1) < 0 ? m.Substring(1) : null;
        }

        /// <summary>The dialog behind every Ask.</summary>
        /// <summary>The dialog as the options say; null when cancelled.</summary>
        public static string Ask(UiApp app, string title, FileDialogOptions o) {
            bool save = o.Save;
            bool folder = o.Folder;
            bool create = o.Create;
            string start = o.Start;
            string preset = o.Preset;
            string okText = o.OkText;
            string mask = o.Mask;
            if (o.Types.Count > 0) {
                o.Type = Math.Max(0, Math.Min(o.Types.Count - 1, o.Type));
                mask = o.Types[o.Type].Mask;
            }
            bool types = o.Types.Count > 0;
            bool preview = o.Preview != null;
            if (preset != null && start == null) {
                string pd = Path.GetDirectoryName(Path.GetFullPath(preset));
                if (pd != null && FileSystem.Of(pd).FolderExists(pd)) {
                    start = pd;
                }
                preset = Path.GetFileName(preset);
            }
            Dialog d = new Dialog(title, 0, 0);
            int w = Math.Min(preview ? 120 : 90, Math.Max(76, app.Screen.Width - 4));     // planned for at least 80x24: on a smaller terminal the
            int h = Math.Min(24, Math.Max(22, app.Screen.Height - 2));    // dialog shrinks with it and grows back later
            d.Center(w, h, app);
            d.HelpContext = "dialog:" + title;
            int listW = w - 18;
            int viewW = preview ? listW * 7 / 20 : 0;
            int treeW = Math.Max(16, (listW - viewW) * 9 / 20);
            int filesW = listW - treeW - 1 - (preview ? viewW + 1 : 0);
            InputLine name = new InputLine(3, 3, listW, preset ?? "");
            name.Pos = name.Text.Length;
            name.Placeholder = folder ? "a folder name, or choose one below" : "a file name; a mask such as *.txt shows only those files";
            d.Add(new Label(2, 2, "~N~ame", name));
            d.Add(name);
            // the file list comes first in the Tab order (Name, Files, Folders), the folder tree stands left of it
            int rows = h - 9 - (types ? 1 : 0);
            ListBox tree = new ListBox(3, 6, treeW, rows);
            ListBox list = new ListBox(3 + treeW + 1, 6, filesW, rows);
            tree.ClickActivates = true;
            string shown = mask == "" || mask == "*" || mask == "*.*" ? "" : " (" + mask.Replace(";", " ") + ")";
            if (shown.Length > filesW - 6) {
                shown = shown.Substring(0, Math.Max(0, filesW - 7)) + "…)";
            }
            Label filesLabel = new Label(2 + treeW + 1, 5, "~F~iles" + shown, list);
            d.Add(filesLabel);
            d.Add(list);
            d.Add(new Label(2, 5, "Fol~d~ers", tree));
            d.Add(tree);
            Label dirLabel = new Label(2, h - 2, "", null);
            d.Add(dirLabel);
            Button ok = new Button(w - 14, 3, okText ?? (folder ? "~S~elect" : save ? "~S~ave" : "~O~pen"), DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            Button up = new Button(w - 14, 6, "~U~p", DialogResult.Extra);
            d.Add(up);
            d.Add(new Button(w - 14, 9, "Cancel", 0));
            Button container = null;
            if (o.OpenContainer && !save && !folder) {
                container = new Button(3, h - 3, "Open ~C~ontainer", DialogResult.Cancelled);
                d.Add(container);
            }
            FileBrowser fb = new FileBrowser(start != null && FileSystem.Of(start).FolderExists(start) ? Path.GetFullPath(start) : null, FileBrowser.SplitMasks(mask));
            string result = null;
            int treeTexts = -1;                 // the tree width the folder texts were made for
            Action folderTexts = delegate() {
                treeTexts = tree.Width;
                for (int i = 0; i < fb.Folders.Count; i++) {
                    tree.Items[i] = fb.FolderText(i, treeTexts - 3);    // a margin left and right, one column for the scroll lane
                }
            };
            tree.Fitting = delegate() {
                if (tree.Width != treeTexts && tree.Items.Count == fb.Folders.Count) {
                    folderTexts();
                }
            };
            Action fill = delegate() {
                if (name.Text.IndexOfAny(new char[] { '*', '?' }) >= 0) {
                    fb.Masks = FileBrowser.SplitMasks(name.Text);
                    fb.Load(fb.Dir);
                    filesLabel.Text = "~F~iles (" + name.Text.Replace(";", " ") + ")";
                    filesLabel.Width = Hot.Length(filesLabel.Text);
                }
                tree.Items.Clear();
                for (int i = 0; i < fb.Folders.Count; i++) {
                    tree.Items.Add("");
                }
                folderTexts();
                tree.SelectedIndex = fb.CurrentIndex;
                tree.TopIndex = Math.Max(0, tree.SelectedIndex - rows / 2);
                list.Items.Clear();
                list.Items.AddRange(fb.Files);
                list.SelectedIndex = 0;
                list.TopIndex = 0;
                string dir = fb.Dir + (fb.Error != null ? "  (" + fb.Error + ")" : "");
                dirLabel.Text = dir.Length > w - 4 ? "…" + dir.Substring(dir.Length - Math.Max(0, Math.Min(dir.Length, w - 5))) : dir;
                dirLabel.Width = dirLabel.Text.Length;
                if (container != null) {
                    FileSystem here = FileSystem.Of(fb.Dir);
                    container.Visible = here.FolderExists(fb.Dir) && here.Exists(fb.Dir);
                }
            };
            Action goUp = delegate() {
                if (fb.Up()) {
                    fill();
                }
            };
            if (types) {
                ComboBox kind = new ComboBox(11, 6 + rows, listW - 8);
                for (int i = 0; i < o.Types.Count; i++) {
                    kind.Items.Add(o.Types[i].Name + " (" + o.Types[i].Mask.Replace(";", " ") + ")");
                }
                kind.Choose(o.Type);
                kind.SelectedIndexChanged += delegate(object sender, System.EventArgs args) {
                    int v = ((NjTui.ComboBox)sender).SelectedIndex;
                    o.Type = v;
                    fb.Masks = FileBrowser.SplitMasks(o.Types[v].Mask);
                    fb.Load(fb.Dir);
                    filesLabel.Text = "~F~iles";
                    filesLabel.Width = Hot.Length(filesLabel.Text);
                    if (save) {
                        name.Text = WithExtension(name.Text, o);
                        name.Pos = name.Text.Length;
                    }
                    fill();
                };
                d.Add(new Label(2, 6 + rows, "~T~ype", kind));
                d.Add(kind);
            }
            if (preview) {
                FilePreview view = new FilePreview(3 + treeW + 1 + filesW + 1, 6, viewW, rows);
                view.Paint = o.Preview;
                view.File = delegate() {
                    if (name.Text.Length == 0 || name.Text.IndexOfAny(Path.GetInvalidPathChars()) >= 0) {
                        return null;
                    }
                    string f = Path.IsPathRooted(name.Text) ? name.Text : Path.Combine(fb.Dir, name.Text);
                    return FileSystem.Of(f).Exists(f) ? f : null;
                };
                d.Add(view);
            }
            Func<string, bool> accept = delegate(string entry) {
                if (entry == ".." || entry == "../" || entry == "..\\") {
                    goUp();
                    return false;
                }
                if (!folder && entry.Length == 0) {
                    return false;               // nothing typed or chosen yet
                }
                if (entry.IndexOfAny(Path.GetInvalidPathChars()) >= 0) {
                    app.MessageBox(title, "A file name cannot hold control characters such as NUL.", "O~K~");
                    return false;
                }
                if (folder && (entry.Length == 0 || entry == mask)) {
                    result = fb.Dir;
                    return true;
                }
                if (entry.IndexOfAny(new char[] { '*', '?' }) >= 0) {
                    fill();
                    return false;
                }
                string full = Path.IsPathRooted(entry) ? entry : Path.Combine(fb.Dir, entry);
                if (types && save && !FileSystem.Of(full).FolderExists(full)) {
                    full = WithExtension(full, o);
                }
                if (FileSystem.Of(full).FolderExists(full)) {
                    if (folder && d.Focus != list) {
                        result = Path.GetFullPath(full);
                        return true;
                    }
                    fb.Load(Path.GetFullPath(full));
                    name.Text = "";
                    name.Pos = 0;
                    fill();
                    return false;
                }
                if (!save && !folder && !FileSystem.Of(full).Exists(full)) {
                    // a name without its extension: the file the masks give it (notes → notes.txt)
                    for (int k = 0; k < fb.Masks.Length; k++) {
                        string m = fb.Masks[k];
                        if (m.StartsWith("*.", StringComparison.Ordinal) && m.IndexOfAny(new char[] { '*', '?' }, 1) < 0 && FileSystem.Of(full).Exists(full + m.Substring(1))) {
                            result = full + m.Substring(1);
                            return true;
                        }
                    }
                    // the one file of the list whose name starts with the text
                    string only = null;
                    int count = 0;
                    for (int k = 0; k < list.Items.Count; k++) {
                        if (list.Items[k].StartsWith(entry, StringComparison.OrdinalIgnoreCase)) {
                            only = list.Items[k];
                            count++;
                        }
                    }
                    if (count == 1) {
                        result = Path.Combine(fb.Dir, only);
                        return true;
                    }
                    if (!create) {
                        app.MessageBox("Open", Path.GetFileName(full) + " does not exist.", "OK");
                        return false;
                    }
                    if (app.MessageBox("Open", Path.GetFileName(full) + " does not exist. Create a new file with this name?", "~C~reate", "Cancel") != 0) {
                        return false;
                    }
                }
                if (save && !folder && o.ConfirmOverwrite && FileSystem.Of(full).Exists(full)
                    && !app.Confirm(title, Path.GetFileName(full) + " exists already. Replace it?", "~R~eplace")) {
                    return false;
                }
                result = folder ? fb.Dir : full;
                return true;
            };
            tree.ItemActivate += delegate(object sender, System.EventArgs args) {
                int i = ((NjTui.ListBox)sender).SelectedIndex;
                if (i >= 0 && i < fb.Folders.Count) {
                    fb.Load(fb.Folders[i].Path);
                    fill();
                }
            };
            tree.Nav.Fold = delegate(int i, bool open) {
                if (open) {
                    tree.SelectedIndex = i;
                    tree.Nav.Activate(i);       // Right: into the selected folder, Left: up (as the emulator's picker)
                } else {
                    goUp();
                }
            };
            list.SelectedIndexChanged += delegate(object sender, System.EventArgs args) {
                int i = ((NjTui.ListBox)sender).SelectedIndex;
                if (i >= 0 && i < list.Items.Count) {
                    name.Text = list.Items[i];
                    name.Pos = name.Text.Length;
                }
            };
            list.ItemActivate += delegate(object sender, System.EventArgs args) {
                int i = ((NjTui.ListBox)sender).SelectedIndex;
                if (i >= 0 && i < list.Items.Count && accept(list.Items[i])) {
                    d.Close(DialogResult.Ok);
                }
            };
            up.Click += delegate(object sender, System.EventArgs args) { goUp(); };
            if (container != null) {
                container.Click += delegate(object sender, System.EventArgs args) {
                    result = fb.Dir;
                    d.Close(DialogResult.Ok);
                };
            }
            name.TextChanged += delegate(object sender, System.EventArgs args) {
                string t = name.Text;
                if (t.Length == 0 || t.IndexOfAny(new char[] { '*', '?', '/', '\\' }) >= 0) {
                    return;
                }
                if (list.SelectedIndex >= 0 && list.SelectedIndex < list.Items.Count && list.Items[list.SelectedIndex] == t) {
                    return;                 // the name came from the list: the selection stays
                }
                for (int k = 0; k < list.Items.Count; k++) {
                    if (list.Items[k].StartsWith(t, StringComparison.OrdinalIgnoreCase)) {
                        list.SelectedIndex = k;
                        list.TopIndex = Math.Max(0, Math.Min(list.TopIndex, k));
                        if (k >= list.TopIndex + list.Height) {
                            list.TopIndex = k - list.Height + 1;
                        }
                        break;
                    }
                }
            };
            d.KeyHook = delegate(KeyEvent e) {
                // Backspace in the folder tree or the file list goes up one folder
                if (e.Code == KeyCode.Backspace && (d.Focus == tree || d.Focus == list)) {
                    goUp();
                    return true;
                }
                // Ctrl+R reads the folder again (as the Files tree and the emulator's picker)
                if (e.Code == KeyCode.Char && e.Ctrl && char.ToUpperInvariant(e.Ch) == 'R') {
                    fb.Load(fb.Dir);
                    fill();
                    return true;
                }
                // Left in the file list goes to the folder tree (as the emulator's picker)
                if (e.Code == KeyCode.Left && d.Focus == list) {
                    d.Focus = tree;
                    return true;
                }
                return false;
            };
            ok.Click += delegate(object sender, System.EventArgs args) {
                if (folder && d.Focus != tree && d.Focus != list) {
                    if (accept(name.Text.Trim())) {
                        d.Close(DialogResult.Ok);
                    }
                    return;
                }
                if (d.Focus == tree && tree.Items.Count > 0) {
                    tree.Nav.Activate(tree.SelectedIndex);
                    return;
                }
                if (d.Focus == list && list.Items.Count > 0) {
                    if (accept(list.Items[list.SelectedIndex])) {
                        d.Close(DialogResult.Ok);
                    }
                    return;
                }
                if (accept(name.Text.Trim())) {
                    d.Close(DialogResult.Ok);
                }
            };
            fill();
            d.FocusOn(name);
            app.Exec(d);
            return d.Result == DialogResult.Ok ? result : null;
        }
    }
}
