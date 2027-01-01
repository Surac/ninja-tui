// Application frame of the text UI: event loop, desktop with windows, menu bar, status line, modal dialogs,
// commands and key bindings.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>A key that runs a command.</summary>
    public sealed class KeyBinding {
        /// <summary>The key (KeyCode.Char: see Ch).</summary>
        public KeyCode Code { get; set; }
        /// <summary>The character of a Char key.</summary>
        public char Ch { get; set; }
        /// <summary>Ctrl must be held.</summary>
        public bool Ctrl { get; set; }
        /// <summary>Alt must be held.</summary>
        public bool Alt { get; set; }
        /// <summary>Shift must be held.</summary>
        public bool Shift { get; set; }
        /// <summary>The command the key runs.</summary>
        public string Command { get; set; }
        /// <summary>The key as written ("Ctrl+F9")</summary>
        public string Text { get; set; }

        /// <summary>True when the event is this key.</summary>
        public bool Matches(KeyEvent e) {
            // a terminal sends Ctrl+J as a line feed, which the input reads as Enter
            if (Code == KeyCode.Char && Ctrl && !Alt && !Shift && (Ch == 'J' || Ch == 'j') && e.Code == KeyCode.Enter && e.LineFeed && !e.Alt && !e.Shift) {
                return true;
            }
            // and Ctrl+/ as the byte of Ctrl+_
            if (Code == KeyCode.Char && Ch == '/' && Ctrl && !Alt && e.Code == KeyCode.Char && e.Ch == '_' && e.Ctrl && !e.Alt) {
                return true;
            }
            if (Code == KeyCode.None || e.Code != Code || e.Ctrl != Ctrl || e.Alt != Alt || e.Shift != Shift) {
                return false;
            }
            return Code != KeyCode.Char || char.ToUpperInvariant(e.Ch) == char.ToUpperInvariant(Ch);
        }
    }

    /// <summary>A tab in the menu bar (UiApp.MenuTabs).</summary>
    public sealed class MenuTab {
        /// <summary>The tab's caption.</summary>
        public string Text { get; set; }
        /// <summary>True while it is the current one (drawn highlighted and never folded away).</summary>
        public Func<bool> Selected { get; set; }
        /// <summary>A click on it, or its entry behind "+N".</summary>
        public Action Run { get; set; }
        internal int X = -1;

        /// <summary>A tab with a caption.</summary>
        public MenuTab(string text, Func<bool> selected, Action run) {
            Text = text;
            Selected = selected;
            Run = run;
        }
    }

    /// <summary>The running UI.</summary>
    public partial class UiApp : IDisposable {
        /// <summary>How wide rich text, Markdown pages and the online help are set.</summary>
        public TextWidths TextWidths { get; } = new TextWidths();

        internal FileKit Files;             // the file tree of the program (Quick Open lists its folder)

        /// <summary>The terminal the UI runs on.</summary>
        public ITerminal Term { get; set; }
        /// <summary>Turns the terminal's input into key events.</summary>
        public InputDecoder Input { get; set; }
        /// <summary>Told about every error the main loop catches (tests, fuzzing)</summary>
        public Action<Exception> ErrorSink { get; set; }
        /// <summary>The screen buffer.</summary>
        public Screen Screen { get; set; }
        /// <summary>Check mode (UI fuzzer): dialog parts whose text was cut at the frame</summary>
        public HashSet<string> Overflows { get; set; }
        /// <summary>The colors (the dark scheme until SetTheme picks another).</summary>
        public Theme Theme { get; set; } = Theme.Dark();
        /// <summary>The pull-down menus of the menu bar.</summary>
        public List<Menu> Menus { get; } = new List<Menu>();
        /// <summary>The key items of the status line.</summary>
        public List<StatusItem> Status { get; } = new List<StatusItem>();
        /// <summary>The windows, back to front.</summary>
        public List<Window> Windows { get; } = new List<Window>();
        /// <summary>The modal views (dialogs, open menus), the last one on top.</summary>
        public List<View> Modal { get; } = new List<View>();
        /// <summary>The view that gets all mouse events while a button is held (null: none).</summary>
        public View Capture { get; set; }
        /// <summary>Set to end the main loop.</summary>
        public bool Quit { get; set; }
        /// <summary>Shown in the status line in place of the key items, such as a pending key prefix ("^K").</summary>
        public string Hint { get; set; } = "";
        /// <summary>One-line message in the status line until the next key or MessageMs</summary>
        public string Message { get; set; } = "";
        /// <summary>Milliseconds a message stays (0: until the next key)</summary>
        public int MessageMs { get; set; } = 4000;
        string _shownMessage = "";
        long _messageSince;
        readonly Dictionary<string, Action> _commands = new Dictionary<string, Action>(StringComparer.Ordinal);
        readonly List<KeyBinding> _keys = new List<KeyBinding>();
        int _menu = -1;                 // selected menu of the bar (-1: bar not active)
        int _item = -1;                 // selected entry of the open drop-down (-1: drop-down closed)
        int _menuTop;                   // first entry shown when a drop-down is taller than the screen
        Menu _popup;                    // a menu opened at the pointer (_menu == Menus.Count while it is open)
        int _popupX;
        int _popupY;
        /// <summary>What the thing under the pointer does (status line)</summary>
        public string Hover { get; set; } = "";
        /// <summary>Shown as an accent block at the left of the menu bar (workbench)</summary>
        public string AppName { get; set; } = "";
        /// <summary>A field at the right of the menu bar (workbench), MenuRightCommand runs on a click</summary>
        public string MenuRight { get; set; } = "";
        /// <summary>The command MenuRight runs on a click.</summary>
        public string MenuRightCommand { get; set; } = "";
        bool _menuRightShown;           // MenuRight was drawn (it gives way to the tool bar on a narrow screen)
        /// <summary>Tabs in the menu bar between the menus and the tool bar; those that do not fit fold into "+N".</summary>
        public readonly List<MenuTab> MenuTabs = new List<MenuTab>();
        /// <summary>The text of the block left of the menus ("": AppName); it is shortened first when the bar gets narrow.</summary>
        public string MenuTitle { get; set; } = "";
        readonly List<MenuTab> _foldedTabs = new List<MenuTab>();    // behind "+N"
        int _moreX = -1, _moreW;        // the "+N" of the last drawing

        /// <summary>Buttons in the menu bar after the titles (workbench)</summary>
        public List<ToolButton> ToolBar { get; } = new List<ToolButton>();
        /// <summary>Where the pointer is (moves without a button)</summary>
        public int PointerX { get; set; } = -1;
        /// <summary>Row of the pointer (-1: unknown).</summary>
        public int PointerY { get; set; } = -1;
        /// <summary>Where the pointer was last pressed</summary>
        public int MouseX { get; set; }
        /// <summary>Row where the pointer was last pressed.</summary>
        public int MouseY { get; set; }
        /// <summary>F1 inside modal views asks for help here (topic name)</summary>
        public Func<string> HelpHook { get; set; }
        /// <summary>Opens the help on a topic</summary>
        public Action<string> ShowHelp { get; set; }
        readonly string _keyLog = Environment.GetEnvironmentVariable("NJTUI_KEYLOG");
        /// <summary>The program's own color (0xRRGGBB) of the name block at the left of the menu bar, with white bold text;
        /// not part of the theme. -1 (and a terminal with 16 colors): the block in the theme's colors.</summary>
        public int TitleRgb { get; set; } = -1;
        /// <summary>Called when no input arrives for a while</summary>
        public Action Idle { get; set; }
        /// <summary>Picks the text icon of a dialog that has none when it opens (Dialog.Icon; null: no icon). Null: dialogs show only their own icons.</summary>
        public Func<Dialog, string> DialogIcon { get; set; }
        /// <summary>Workbench: where a newly added window goes</summary>
        public Func<Window, DockSite> DefaultDock { get; set; }
        /// <summary>Sees every key first (recorder, macros)</summary>
        public Func<KeyEvent, bool> PreviewKey { get; set; }

        /// <summary>The window that gets the keys (topmost on the desktop).</summary>
        public Window ActiveWindow {
            get {
                for (int i = Windows.Count - 1; i >= 0; i--) {
                    DockSite site = Windows[i].Dock;        // a window in a hidden bar gets no keys
                    if (!(site == DockSite.Left && LeftHidden) && !(site == DockSite.Right && RightHidden) && !(site == DockSite.Bottom && BottomHidden)) {
                        return Windows[i];
                    }
                }
                return null;
            }
        }

        /// <summary>The area between menu bar and status line.</summary>
        public Rect DesktopArea {
            get { return Screen == null ? new Rect(0, 1, 80, 22) : new Rect(0, 1, Screen.Width, Screen.Height - 2); }     // before Open: 80x24
        }

        /// <summary>Registers a command.</summary>
        public void Command(string name, Action a) {
            _commands[name] = a;
        }

        /// <summary>True when a command exists.</summary>
        public bool HasCommand(string name) {
            return _commands.ContainsKey(name);
        }

        /// <summary>Runs a command by name (through CommandHook when the program has one).</summary>
        public void Execute(string name) {
            if (name != null && CommandHook != null && _commands.ContainsKey(name) && CommandHook(name)) {
                return;
            }
            RunBuiltin(name);
        }

        /// <summary>Runs a command's own action, past CommandHook.</summary>
        public void RunBuiltin(string name) {
            Action a;
            if (name != null && _commands.TryGetValue(name, out a)) {
                a();
            }
        }

        /// <summary>The names of all commands.</summary>
        public List<string> CommandNames() {
            return new List<string>(_commands.Keys);
        }

        /// <summary>Sees every command before it runs; true when it ran the command itself (a script language, macros).</summary>
        public Func<string, bool> CommandHook { get; set; }

        /// <summary>Binds a key such as "Ctrl+F9", "Alt+X", "F2", "Shift+Ins" to a command; a key bound again takes the new command.</summary>
        public void Bind(string key, string command) {
            _unbound.Remove(key);
            KeyBinding b = ParseKey(key);
            b.Command = command;
            // a key bound again takes the new command (programs rebind the standard keys of the workbench)
            for (int i = _keys.Count - 1; i >= 0; i--) {
                KeyBinding o = _keys[i];
                if (o.Ctrl == b.Ctrl && o.Alt == b.Alt && o.Shift == b.Shift && o.Code == b.Code && o.Ch == b.Ch) {
                    _keys.RemoveAt(i);
                }
            }
            _keys.Add(b);
        }

        /// <summary>Commands that run others: the name, then the commands it may run, joined by '|' (lists of keys show their texts).</summary>
        public readonly Dictionary<string, string> CommandAlias = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Names of commands no menu of the bar holds (in title case), shown in lists of keys.</summary>
        public readonly Dictionary<string, string> CommandTitles = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>A copy of the key bindings (the newest last).</summary>
        public List<KeyBinding> Bindings() {
            return new List<KeyBinding>(_keys);
        }

        /// <summary>The command a key such as "F5" or "Ctrl+F8" runs now (null: none).</summary>
        public string CommandOfKey(string key) {
            KeyBinding b = ParseKey(key);
            for (int i = _keys.Count - 1; i >= 0; i--) {
                KeyBinding o = _keys[i];
                if (o.Ctrl == b.Ctrl && o.Alt == b.Alt && o.Shift == b.Shift && o.Code == b.Code && o.Ch == b.Ch) {
                    return o.Command;
                }
            }
            return null;
        }

        /// <summary>True when a key the program shows for a command still runs it: a key the user never changed, or one bound to the command or to an alias of it.</summary>
        bool Runs(string key, string command) {
            if (!_userKeys.Contains(key)) {
                return true;            // the program's own pairing (it may handle the key in a window)
            }
            string other = CommandOfKey(key);
            if (other == null) {
                return !_unbound.Contains(key);
            }
            if (other == command) {
                return true;
            }
            string alias;
            return CommandAlias.TryGetValue(other, out alias) && Array.IndexOf(alias.Split('|'), command) >= 0;
        }
        readonly HashSet<string> _unbound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // keys taken away by Unbind
        readonly HashSet<string> _userKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);    // keys the user moved (AppKit)

        /// <summary>Marks a key as changed by the user: menus, footer and welcome lines then show the key a command has now.</summary>
        internal void UserKey(string key) {
            _userKeys.Add(key);
        }

        /// <summary>Removes the binding of a key such as "Ctrl+K" (nothing when it has none).</summary>
        public void Unbind(string key) {
            _unbound.Add(key);
            KeyBinding b = ParseKey(key);
            for (int i = _keys.Count - 1; i >= 0; i--) {
                KeyBinding o = _keys[i];
                if (o.Ctrl == b.Ctrl && o.Alt == b.Alt && o.Shift == b.Shift && o.Code == b.Code && o.Ch == b.Ch) {
                    _keys.RemoveAt(i);
                }
            }
        }

        /// <summary>The name of a key event as Bind takes it ("Ctrl+Shift+F", "Alt+F3", "F5"); null for a key that only types or moves (a letter, Enter, an arrow without Ctrl or Alt).</summary>
        public static string KeyName(KeyEvent e) {
            string mods = (e.Ctrl ? "Ctrl+" : "") + (e.Alt ? "Alt+" : "") + (e.Shift ? "Shift+" : "");
            bool fkey = e.Code >= KeyCode.F1 && e.Code <= KeyCode.F12;
            if (e.Code == KeyCode.Char) {
                if (!e.Ctrl && !e.Alt) {
                    return null;
                }
                if (e.Ch == ' ') {
                    return mods + "Space";
                }
                if (e.Ch <= ' ' || char.IsControl(e.Ch)) {
                    return null;
                }
                return mods + char.ToUpperInvariant(e.Ch);
            }
            if (e.Code == KeyCode.None || e.Code == KeyCode.Mouse || e.Code == KeyCode.Paste) {
                return null;
            }
            if (!fkey && !e.Ctrl && !e.Alt && e.Code != KeyCode.Ins && e.Code != KeyCode.Del) {
                return null;            // Enter, Esc, Tab, Backspace, arrows, Home, End, PgUp, PgDn need Ctrl or Alt
            }
            return mods + e.Code;
        }

        /// <summary>A key binding without command from a text such as "Ctrl+F9".</summary>
        static KeyBinding ParseKey(string key) {
            KeyBinding b = new KeyBinding();
            b.Text = key;
            bool plus = key.EndsWith("++", StringComparison.Ordinal) || key == "+";    // the + key itself
            string[] parts = (plus ? key.Substring(0, key.Length - 1) + "Plus" : key).Split('+');
            for (int i = 0; i < parts.Length - 1; i++) {
                if (parts[i] == "Ctrl") {
                    b.Ctrl = true;
                } else if (parts[i] == "Alt") {
                    b.Alt = true;
                } else if (parts[i] == "Shift") {
                    b.Shift = true;
                }
            }
            string k = parts[parts.Length - 1];
            KeyCode code;
            if (plus) {
                b.Code = KeyCode.Char;
                b.Ch = '+';
            } else if (k.Length == 1) {
                b.Code = KeyCode.Char;
                b.Ch = k[0];
            } else if (k == "Space") {
                b.Code = KeyCode.Char;
                b.Ch = ' ';
            } else if (Enum.TryParse(k, out code) && code != KeyCode.Char) {
                b.Code = code;
            } else {
                b.Code = KeyCode.None;  // an unknown key name (a typing error in a key file): it never matches
            }
            return b;
        }

        /// <summary>Switches the color scheme and recolors the open windows.</summary>
        public void SetTheme(Theme t) {
            Theme = t;
            for (int i = 0; i < Windows.Count; i++) {
                Windows[i].UseTheme(t);
            }
            if (Screen != null) {
                Screen.Invalidate();
            }
        }

        /// <summary>Auto, 256 (xterm 256-color palette) or 16 (the terminal's own 16 colors)</summary>
        public string ColorMode { get; set; } = "auto";
        int _detected = -1;

        /// <summary>The program shows colors of its own (Screen.PutRgb, SetFgRgb, SetBgRgb) exactly where the terminal has
        /// 24-bit color, else as the nearest of 256. Off by default: everything is one of 256 colors.</summary>
        public bool TrueColor { get; set; }

        /// <summary>Guesses 24-bit color: ColorMode or NJTUI_COLORS "truecolor" or "24bit", else (when they are "auto")
        /// COLORTERM "truecolor" or "24bit", Windows Terminal, or a TERM name ending in "-direct".</summary>
        public bool HasTrueColor() {
            string mode = Environment.GetEnvironmentVariable("NJTUI_COLORS");
            if (string.IsNullOrEmpty(mode)) {
                mode = ColorMode;
            }
            if (mode == "truecolor" || mode == "24bit") {
                return true;
            }
            if (mode == "256" || mode == "16") {
                return false;
            }
            string colors = Environment.GetEnvironmentVariable("COLORTERM");
            string term = Environment.GetEnvironmentVariable("TERM");
            return colors == "truecolor" || colors == "24bit"
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")) || term != null && term.EndsWith("-direct", StringComparison.Ordinal);
        }

        /// <summary>
        /// True when colors go out as indexes of the 256-color palette (the theme's RGB mapped to the nearest entry);
        /// NJTUI_COLORS=256|16 overrides the setting.
        /// </summary>
        public bool Use256Colors() {
            string mode = Environment.GetEnvironmentVariable("NJTUI_COLORS");
            if (string.IsNullOrEmpty(mode)) {
                mode = ColorMode;
            }
            if (mode == "256" || mode == "truecolor" || mode == "24bit") {
                return true;
            }
            if (mode == "16") {
                return false;
            }
            if (_detected < 0) {
                _detected = Detect256Colors() ? 1 : 0;
            }
            return _detected == 1;
        }

        /// <summary>
        /// Guesses 256-color support: COLORTERM set, Windows Terminal, the Windows console (VT mode, Windows 10 and
        /// later), known terminal programs and TERM names with 256color, direct or truecolor.
        /// </summary>
        public static bool Detect256Colors() {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COLORTERM"))) {
                return true;
            }
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")) || OperatingSystem.IsWindows()) {
                return true;
            }
            string tp = Environment.GetEnvironmentVariable("TERM_PROGRAM");
            if (tp == "iTerm.app" || tp == "vscode" || tp == "WezTerm" || tp == "ghostty" || tp == "Apple_Terminal") {
                return true;
            }
            string term = Environment.GetEnvironmentVariable("TERM");
            return term != null && (term.Contains("256color") || term.EndsWith("-direct", StringComparison.Ordinal) || term.Contains("truecolor"));
        }

        /// <summary>
        /// Guesses whether sextant characters show: not on the Linux console (a font of at most 512 glyphs), dumb and vt
        /// terminals and the classic Windows console; NJTUI_SEXTANTS=on or off says it instead.
        /// </summary>
        public static bool DetectSextants() {
            string set = Environment.GetEnvironmentVariable("NJTUI_SEXTANTS");
            if (set == "on" || set == "off") {
                return set == "on";
            }
            string term = Environment.GetEnvironmentVariable("TERM");
            if (term == "linux" || term == "dumb" || (term != null && term.StartsWith("vt", StringComparison.Ordinal))) {
                return false;
            }
            if (OperatingSystem.IsWindows()) {
                return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION"))
                    || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TERM_PROGRAM"));
            }
            return true;
        }

        /// <summary>Starts the UI on the console.</summary>
        public void Open() {
            Open(null);
        }

        /// <summary>
        /// Asks the terminal for the kitty keyboard protocol: keys such as Ctrl+Shift+letter and Ctrl+Enter arrive with their
        /// modifiers, and a key let go arrives as KeyEvent.Release (given to Window.OnKeyUp and KeyUp). Terminals that do not
        /// know the protocol ignore the request and send the usual keys. Can be set at any time.
        /// </summary>
        public bool EnhancedKeys {
            get { return _enhanced; }
            set {
                if (value == _enhanced) {
                    return;
                }
                _enhanced = value;
                if (Term != null) {
                    Term.Write(value ? Terminal.KeysOn : Terminal.KeysOff);
                }
            }
        }
        bool _enhanced;
        /// <summary>A key was let go (EnhancedKeys; the active window got OnKeyUp first).</summary>
        public event Action<KeyEvent> KeyUp;

        /// <summary>Starts the UI on a terminal (null: the console).</summary>
        public void Open(ITerminal term) {
            Term = term ?? new Terminal();
            Input = new InputDecoder(Term);
            _open = true;
            Term.Enter();
            if (_enhanced) {
                Term.Write(Terminal.KeysOn);
            }
            Screen = new Screen(Term.Width, Term.Height);
            Terminal t = Term as Terminal;
            if (t != null) {
                Screen.Margins = t.HasMargins();
            }
            int cellW, cellH;
            _cellReported = Term.CellPixels(out cellW, out cellH);
            if (_cellReported) {
                CellPixelW = cellW;
                CellPixelH = cellH;
            }
        }

        /// <summary>Leaves the UI and restores the terminal.</summary>
        public void Close() {
            if (!_open) {
                return;
            }
            _open = false;
            if (_enhanced) {
                Term.Write(Terminal.KeysOff);
            }
            Term.Leave();
        }

        bool _open;                     // between Open and Close

        /// <summary>Gives the terminal to another program, waits for it to end and takes the screen back. Returns its exit
        /// code (-1: it could not be started).</summary>
        public int RunOutside(System.Diagnostics.ProcessStartInfo start) {
            if (CommandWindow.NoProcesses) {        // a fuzzer presses the keys: nothing is started
                return -1;
            }
            bool open = _open;
            if (open) {
                Close();
            }
            try {
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(start)) {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            } catch (System.ComponentModel.Win32Exception) {
                return -1;
            } finally {
                if (open) {
                    _open = true;
                    Term.Enter();
                    if (_enhanced) {
                        Term.Write(Terminal.KeysOn);
                    }
                    Term.UpdateSize();
                    Screen.Invalidate();
                }
            }
        }

        /// <summary>Closes the UI (for a using statement).</summary>
        public void Dispose() {
            Close();
        }

        /// <summary>Pixels of one character cell (Sixel pictures are made for this size)</summary>
        public int CellPixelW { get; set; } = 10;
        /// <summary>Pixel height of one character cell.</summary>
        public int CellPixelH { get; set; } = 20;
        int _sixel = -1;                // the terminal has Sixel: -1 not asked yet

        /// <summary>True when the terminal shows Sixel graphics (asked once).</summary>
        public bool HasSixel {
            get {
                if (_sixel < 0) {
                    bool yes = false;
                    try {
                        yes = Term != null && Term.HasSixel();
                    } catch (Exception) {
                    }
                    _sixel = yes ? 1 : 0;
                }
                return _sixel == 1;
            }
            set { _sixel = value ? 1 : 0; }
        }

        /// <summary>The user's graphics raster (Screen.Raster); null is automatic.</summary>
        public PixelRaster? Raster { get; set; }

        /// <summary>The terminal shows sextant characters (detected; a program may say otherwise).</summary>
        public bool HasSextants { get; set; } = DetectSextants();

        /// <summary>The user's choice for big text: grey steps, else black and white (Screen.SmoothHeadings).</summary>
        public bool SmoothHeadings { get; set; } = true;
        /// <summary>The user's choice for text of 2 rows: formed sextant letters, else spaced (Screen.ShapedRows2).</summary>
        public bool ShapedRows2 { get; set; }
        /// <summary>The user's choice for half blocks of 3 rows: formed letters, else spaced (Screen.ShapedHalf3).</summary>
        public bool ShapedHalf3 { get; set; } = true;
        /// <summary>The sizes of 3 to 5 rows the user wants as spaced terminal letters, bit n for n rows (Screen.SpacedRows).
        /// </summary>
        public int SpacedRows { get; set; }
        /// <summary>The user's choice for bold and italic big text without forms of its own: a seal at the end of each run,
        /// on by default (Screen.StyleSeals).</summary>
        public bool StyleSeals { get; set; } = true;

        readonly StyleLook[] _styleLooks = new StyleLook[4];

        /// <summary>How bold and italic big text of a size from 2 to 5 rows shows.</summary>
        public StyleLook StyleLookOf(int rows) {
            return rows >= 2 && rows <= 5 ? _styleLooks[rows - 2] : StyleLook.Default;
        }

        /// <summary>Chooses how bold and italic big text of a size from 2 to 5 rows shows.</summary>
        public void SetStyleLook(int rows, StyleLook look) {
            if (rows >= 2 && rows <= 5) {
                _styleLooks[rows - 2] = look;
            }
        }
        /// <summary>The user's choice for italic big text that is not bold: upright letters with the seal K instead of the
        /// italic ones, off by default (Screen.ItalicSeal).</summary>
        public bool ItalicSeal { get; set; }

        /// <summary>The kinds of Sixel pictures the program shows where the terminal can (a setting of the program; none by
        /// default).</summary>
        public SixelUse SixelUses { get; set; } = SixelUse.BigText | SixelUse.Pictures;
        /// <summary>The time a full redraw with Sixel pictures may take, for Auto detect (100 ms still feels instantaneous,
        /// Nielsen's response time limits).</summary>
        public int SixelBudgetMs { get; set; } = 100;
        /// <summary>Leave kinds of Sixel pictures out while a full redraw of the screen would exceed SixelBudgetMs, and take
        /// them up again when there is room (on by default).</summary>
        public bool SixelAutomatic { get; set; } = true;
        /// <summary>Milliseconds 1024 bytes of Sixel data take on this terminal: measured by Auto detect, and raised while
        /// writing a frame takes longer. A program keeps it in its settings.</summary>
        public double SixelMsPerKB {
            get { return _sixelCost; }
            set {
                _sixelCost = Math.Max(0, value);
                _sixelSlow = _sixelCost;
            }
        }
        /// <summary>The kinds that are left out at the moment to stay within the budget.</summary>
        public SixelUse SixelDropped {
            get { return Screen.SixelDropped; }
        }
        double _sixelCost = 0.2;        // the measured cost (0.2 ms: 5 MB a second, a local terminal)
        double _sixelSlow = 0.2;        // the cost in use: more while the line is slow
        bool _cellReported;

        /// <summary>The terminal can show small pictures: it has Sixel and tells the pixel size of its cells (a picture of
        /// a guessed size would spill over its neighbors).</summary>
        public bool CanShowIcons {
            get { return HasSixel && _cellReported; }
        }

        /// <summary>One step of the main loop (draw, wait for one event, dispatch it): for a host that waits on other work.</summary>
        public void RunStep() {
            Guarded(null);
        }

        /// <summary>The menu bar's tool button at a column, or null.</summary>
        public ToolButton ToolBarButtonAt(int x) {
            return ToolButtonAt(x);
        }

        readonly Queue<KeyEvent> _heldKeys = new Queue<KeyEvent>();
        long _holdKeysEnd;

        /// <summary>Keeps typed keys back for at most so many milliseconds (until ReleaseKeys), so that keys typed ahead reach what the running action opens; a dialog ends the hold.</summary>
        public void HoldKeys(int milliseconds) {
            _holdKeysEnd = Environment.TickCount64 + milliseconds;
        }

        /// <summary>Ends HoldKeys: the kept keys are handled in their order.</summary>
        public void ReleaseKeys() {
            _holdKeysEnd = 0;
            Term?.Wake();
        }

        /// <summary>Main loop until Quit.</summary>
        public void Run() {
            while (!Quit) {
                Guarded(null);
            }
        }

        /// <summary>Where errors of the program are written (a program sets its own name)</summary>
        public string CrashLog { get; set; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ninja-tui-crash.log");

        /// <summary>One step; an error of the program does not end it: the message says what happened, the log has the details.</summary>
        void Guarded(Dialog modal) {
            try {
                Step(modal);
            } catch (Exception ex) {
                ReportError(ex);
            }
        }

        string _lastError = "";
        long _lastErrorAt;

        /// <summary>
        /// An error of the program: into the crash log (the same error again within a second only once, a failing
        /// redraw would fill the disk otherwise), to the ErrorSink and into the status line.
        /// </summary>
        public void ReportError(Exception ex) {
            string text = ex.ToString();
            long now = Environment.TickCount64;
            if (text != _lastError || now - _lastErrorAt > 1000) {
                try {
                    FileGuard.Check(CrashLog);
                    System.IO.File.AppendAllText(CrashLog, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" + text + "\n\n");
                } catch (Exception) {
                }
            }
            _lastError = text;
            _lastErrorAt = now;
            Capture = null;
            if (ErrorSink != null) {
                ErrorSink(ex);
            }
            Message = "Internal error: " + ex.GetType().Name + ": " + ex.Message + " (details: " + CrashLog + ")";
        }

        /// <summary>
        /// Runs a modal view until its Done flag is set. A dialog can be run again (callers loop on invalid input);
        /// when the program quits meanwhile, the dialog ends as cancelled (Result -1).
        /// </summary>
        public void Exec(Dialog d) {
            if (d.Icon == null && DialogIcon != null) {
                d.Icon = DialogIcon(d);
            }
            d.Done = false;
            _holdKeysEnd = 0;           // the dialog asks: typed keys are its answer
            Modal.Add(d);
            d.App = this;
            while (!d.Done && !Quit) {
                Guarded(d);
            }
            Modal.Remove(d);
            if (Capture is Control) {
                Capture = null;         // a control of the closed dialog held the mouse (maybe on a card)
            }
            if (!d.Done) {
                d.Choice = -1;
                d.Result = DialogResult.Cancelled;          // the program ended (terminal closed): as cancelled, never the first button
            }
        }

        DateTime _settle = DateTime.MinValue;

        /// <summary>
        /// Follows a new terminal size. Terminals reflow their buffer while the window is dragged (Windows Terminal),
        /// so for a short time afterwards the size is read on every tick and the screen is painted again in full.
        /// </summary>
        protected void CheckResize() {
            if (!Term.UpdateSize()) {
                return;
            }
            Screen.Resize(Term.Width, Term.Height);
            for (int i = 0; i < Windows.Count; i++) {
                if (Windows[i].Dock != DockSite.Float) {
                    continue;
                }
                if (Windows[i].Zoomed) {
                    Windows[i].Bounds = DesktopArea;
                }
                Windows[i].Place(Windows[i].Bounds);
            }
            for (int i = Modal.Count - 1; i >= 0; i--) {
                Dialog d = Modal[i] as Dialog;
                if (d != null) {
                    d.ScreenResized();
                }
            }
            bool running = _settle > DateTime.UtcNow;
            _settle = DateTime.UtcNow.AddMilliseconds(600);
            if (!running) {
                Animate(delegate() {
                    CheckResize();
                    if (DateTime.UtcNow < _settle) {
                        return true;
                    }
                    Screen.Invalidate();
                    return false;
                });
            }
        }

        /// <summary>Draws, waits for one event and dispatches it.</summary>
        void Step(Dialog modal) {
            try {
                // a timer or drawing that fails must not stop the input: the user can still close or resize
                bool changed = RunTimers();
                ExpireMessage();
                if (!_quietMove || changed || _skipped) {
                    // in a burst of input (a paste, a fast key repeat) the screen is sent at most every 50 ms
                    _skipped = InputWaiting() && Environment.TickCount64 - _drawnAt < 50;
                    if (!_skipped) {
                        Redraw();
                        _drawnAt = Environment.TickCount64;
                    }
                }
            } catch (Exception ex) {
                ReportError(ex);
            }
            if (modal != null && modal.Done) {
                return;                 // a timer closed the dialog: no wait for input before Exec ends
            }
            _quietMove = false;
            bool holding = Environment.TickCount64 < _holdKeysEnd;
            if (!holding && _heldKeys.Count > 0) {
                Dispatch(_heldKeys.Dequeue());
                return;
            }
            KeyEvent e = Input.Read(holding ? Math.Min(InputTimeout, 20) : InputTimeout);
            if (_keyLog != null && e.Code != KeyCode.Timeout) {
                if (FileGuard.Allowed(_keyLog)) {
                    System.IO.File.AppendAllText(_keyLog, e.Code + " ch=" + (int)e.Ch + " c=" + e.Ctrl + " a=" + e.Alt + " s=" + e.Shift + "\n");
                }
            }
            CheckResize();
            if (e.Code == KeyCode.Timeout) {
                if (Idle != null) {
                    Idle();
                }
                return;
            }
            if (e.Code == KeyCode.Closed) {
                Quit = true;
                return;
            }
            if (e.Code != KeyCode.Mouse && Environment.TickCount64 < _holdKeysEnd) {
                _heldKeys.Enqueue(e);
                return;
            }
            if (e.Code == KeyCode.Mouse && e.Mouse == MouseKind.Move) {
                string before = Hover;
                MoveDelivered = false;
                Dispatch(e);
                _quietMove = Hover == before && !MoveDelivered;   // moving the pointer over nothing new needs no repaint
                return;
            }
            Dispatch(e);
        }

        bool _quietMove;
        long _clickAt;                          // the last press: when, where, which button, how many in a row
        int _clickX, _clickY, _clickButton = -1, _clicks;
        bool _skipped;                          // the last step did not redraw (more input was waiting)
        long _drawnAt;                          // when the screen was last sent

        /// <summary>True when more input already waits (read from the terminal but not yet decoded).</summary>
        bool InputWaiting() {
            Terminal t = Term as Terminal;
            if (t != null) {
                return t.Buffered;
            }
            VirtualTerminal v = Term as VirtualTerminal;
            return v != null && v.Buffered;
        }

        /// <summary>Clears the status message once it was shown for MessageMs.</summary>
        void ExpireMessage() {
            if (Message != _shownMessage) {
                _shownMessage = Message;
                _messageSince = Environment.TickCount64;
                return;
            }
            if (Message.Length > 0 && MessageMs > 0 && Environment.TickCount64 - _messageSince >= MessageMs) {
                Message = "";
                _shownMessage = "";
            }
        }

        /// <summary>Repaints everything and sends the changes to the terminal.</summary>
        public void Redraw() {
            if (Term != null) {
                CheckResize();
            }
            Terminal named = Term as Terminal;
            if (named != null) {
                named.Title = MenuTitle.Length > 0 ? MenuTitle : AppName;     // the program, not the path of its file
            }
            Screen s = Screen;
            if (_menu < 0) {
                SyncMenus();
            }
            s.Clip = new Rect(0, 0, s.Width, s.Height);
            s.CursorX = -1;
            bool tc = Use256Colors();
            if (s.Color256 != tc) {
                s.Color256 = tc;
                s.Invalidate();
            }
            bool exact = tc && TrueColor && HasTrueColor();
            if (s.TrueColor != exact) {
                s.TrueColor = exact;
                s.Invalidate();
            }
            if (s.Rgb != Theme.Rgb) {
                s.Rgb = Theme.Rgb;
                s.Invalidate();
            }
            s.SixelUses = SixelUses;
            s.Raster = Raster;
            s.SmoothHeadings = SmoothHeadings;
            s.ShapedRows2 = ShapedRows2;
            s.ShapedHalf3 = ShapedHalf3;
            s.StyleSeals = StyleSeals;
            s.ItalicSeal = ItalicSeal;
            s.StyleLooks = _styleLooks;
            s.SpacedRows = SpacedRows;
            s.ShapedBold = Theme.Rgb[Theme.Heading1 & 15];
            s.ShapedItalic = Theme.Rgb[Theme.HelpLink & 15];
            s.ShapedBoldItalic = Theme.Rgb[Theme.Heading4 & 15];
            SixelUse before = SixelAutomatic ? s.SixelDropped : SixelUse.None;
            s.SixelDropped = SixelUse.None;         // draw with everything wanted first: what was left out may fit now
            s.SmallPictures = CanShowIcons;
            s.Sixel = SixelChoice.Setting;
            s.HasSixel = HasSixel;
            s.HasSextants = HasSextants;
            s.CellPixelW = CellPixelW;
            s.CellPixelH = CellPixelH;
            DrawFrame(s);
            if (SixelAutomatic && (SixelUses != SixelUse.None || s.Raster == PixelRaster.Sixel) && s.HasSixel) {
                KeepSixelBudget(s, before);
            }
            string d = s.Diff();
            if (d.Length > 0) {
                long from = Environment.TickCount64;
                Term.Write(d);
                Pace(d.Length, Environment.TickCount64 - from);
            }
        }

        /// <summary>
        /// Decides which kinds fit the budget with what the frame just drawn holds, and draws it again when that is not
        /// what it was drawn with: nothing over the budget is ever sent.
        /// </summary>
        void KeepSixelBudget(Screen s, SixelUse before) {
            s.CompletePictures();
            int[] bytes = new int[SixelProbe.Order.Length];
            for (int i = 0; i < bytes.Length; i++) {
                bytes[i] = s.SixelBytes(SixelProbe.Order[i]);
            }
            SixelUse drop = SixelProbe.Drop(s.Raster == PixelRaster.Sixel ? SixelUses | SixelUse.BigText | SixelUse.Pictures : SixelUses, before, bytes, _sixelSlow, SixelBudgetMs);
            if (drop != SixelUse.None) {
                if (drop != before) {
                    Message = "Over the redraw budget, no Sixel for: " + drop;
                }
                Again(s, drop);
            }
        }

        /// <summary>Draws the frame once more with these kinds left out.</summary>
        void Again(Screen s, SixelUse dropped) {
            s.DropPictures();
            s.SixelDropped = dropped;
            s.Clip = new Rect(0, 0, s.Width, s.Height);
            s.CursorX = -1;
            DrawFrame(s);
        }

        /// <summary>Takes the time a write of a frame took into the cost of Sixel data: a slow line shows in big writes.</summary>
        void Pace(int bytes, long ms) {
            if (bytes >= 8192 && ms * 1024.0 / bytes > _sixelSlow) {
                _sixelSlow = 0.7 * _sixelSlow + 0.3 * (ms * 1024.0 / bytes);
            } else {
                _sixelSlow = Math.Max(_sixelCost, _sixelSlow * 0.98);
            }
        }

        /// <summary>Draws the whole screen: workbench, floating windows, dialogs, menu, status line.</summary>
        void DrawFrame(Screen s) {
            s.Sixel = SixelChoice.Setting;
            s.GraphicsAllowed = Modal.Count == 0 && _menu < 0;
            DrawWorkbench(s);
            for (int i = 0; i < Windows.Count; i++) {
                if (Windows[i].Dock != DockSite.Float) {
                    continue;
                }
                s.Clip = new Rect(0, 0, s.Width, s.Height);
                s.Sixel = Windows[i].Sixel;
                Windows[i].Draw(s);
                s.Sixel = SixelChoice.Setting;
            }
            s.Clip = new Rect(0, 0, s.Width, s.Height);
            DrawDropGuide(s);
            for (int i = 0; i < Modal.Count; i++) {
                s.CursorX = -1;
                s.GraphicsAllowed = i == Modal.Count - 1 && _menu < 0;
                s.Sixel = Modal[i].Sixel;
                Modal[i].Draw(s);
                s.Sixel = SixelChoice.Setting;
                s.Clip = new Rect(0, 0, s.Width, s.Height);
            }
            DrawMenuBar(s);
            if (_menu >= 0 && _item >= 0) {
                s.CursorX = -1;
                DrawDropDown(s);
            }
            DrawWorkbenchStatus(s);
            DrawTooltip(s);
        }

        /// <summary>Who keys are meant for: the focused control of the modal dialog, else the active window.</summary>
        View KeyTarget {
            get {
                if (Modal.Count == 0) {
                    return ActiveWindow;
                }
                ControlSurface top = Modal[Modal.Count - 1] as ControlSurface;
                return top != null && top.Focus != null ? top.Focus : Modal[Modal.Count - 1];
            }
        }

        /// <summary>Tells the target and KeyUp that a key was let go.</summary>
        void KeyReleased(View target, KeyEvent e) {
            if (target != null) {
                target.OnKeyUp(e);
            }
            if (KeyUp != null) {
                KeyUp(e);
            }
        }

        bool _releasesSeen;             // the terminal reports releases itself (EnhancedKeys)
        readonly Dictionary<string, UiTimer> _releases = new Dictionary<string, UiTimer>();

        /// <summary>A release of the key after the target's ReleaseAfterMs; a repeat of the key starts the time again.</summary>
        void ArmRelease(View target, KeyEvent e) {
            string name = target.GetHashCode() + ":" + (int)e.Code + ":" + (int)char.ToLowerInvariant(e.Ch);
            UiTimer old;
            if (_releases.TryGetValue(name, out old)) {
                old.Stop();
            }
            KeyEvent up = new KeyEvent();
            up.Code = e.Code;
            up.Ch = e.Ch;
            up.Ctrl = e.Ctrl;
            up.Alt = e.Alt;
            up.Shift = e.Shift;
            up.Release = true;
            _releases[name] = After(target.ReleaseAfterMs, delegate() {
                _releases.Remove(name);
                KeyReleased(target, up);
            });
        }

        /// <summary>Sends an event to the menu, the modal view, the key bindings or the active window.</summary>
        public void Dispatch(KeyEvent e) {
            if (e.Release) {
                _releasesSeen = true;
                KeyReleased(KeyTarget, e);
                return;
            }
            if (e.Code != KeyCode.Mouse && e.Code != KeyCode.Paste && !_releasesSeen) {
                View target = KeyTarget;
                if (target != null && target.ReleaseAfterMs > 0) {
                    ArmRelease(target, e);
                }
            }
            if (PreviewKey != null && PreviewKey(e)) {
                return;
            }
            if (e.Code != KeyCode.Mouse) {
                Message = "";
                Hover = "";
                TooltipHide();
            } else if (e.Mouse == MouseKind.Press) {
                Message = "";
            }
            if (e.Code == KeyCode.Mouse) {
                DispatchMouse(e);
                return;
            }
            if (_menu >= 0) {
                MenuKey(e);
                return;
            }
            View top = Modal.Count > 0 ? Modal[Modal.Count - 1] : null;
            if (top != null) {
                if (top.OnKey(e)) {
                    return;
                }
                if (e.Is(KeyCode.F1, false, false, false) && ShowHelp != null) {
                    ShowHelp(top.HelpContext);
                }
                return;
            }
            if (e.Is(KeyCode.F10, false, false, false) && Menus.Count > 0) {
                _menu = 0;
                _item = -1;
                return;
            }
            if (ActiveWindow != null && ActiveWindow.OnKeyFirst(e)) {
                return;
            }
            for (int i = 0; i < _keys.Count; i++) {
                if (_keys[i].Matches(e)) {
                    Execute(_keys[i].Command);
                    return;
                }
            }
            if (e.Code == KeyCode.Char && e.Alt && !e.Ctrl) {
                char c = char.ToUpperInvariant(e.Ch);
                for (int i = 0; i < Menus.Count; i++) {
                    if (Hot.Letter(Menus[i].Title) == c) {
                        _menu = i;
                        _item = FirstItem(i);
                        return;
                    }
                }
                if (c >= '1' && c <= '9') {
                    for (int i = 0; i < Windows.Count; i++) {
                        if (Windows[i].Number == c - '0') {
                            Activate(Windows[i]);
                            return;
                        }
                    }
                }
            }
            Window w = ActiveWindow;
            if (w != null && w.OnKey(e)) {
                return;
            }
            if (e.Is(KeyCode.F1, false, false, false) && ShowHelp != null) {
                ShowHelp(w != null ? w.HelpContext : "");
            }
        }

        /// <summary>Mouse: captured view, menus, modal view, status line, windows.</summary>
        void DispatchMouse(KeyEvent e) {
            if (e.Mouse == MouseKind.Press) {
                long now = Environment.TickCount64;
                bool again = e.Button == _clickButton && e.X == _clickX && e.Y == _clickY && now - _clickAt < 500 && _clicks < 3;
                _clicks = again ? _clicks + 1 : 1;
                _clickButton = e.Button;
                _clickX = e.X;
                _clickY = e.Y;
                _clickAt = now;
                e.Clicks = _clicks;
            }
            if (e.Mouse == MouseKind.Move) {
                Hover = _menu >= 0 || Modal.Count > 0 ? "" : HoverAt(e.X, e.Y);
                PointerX = e.X;
                PointerY = e.Y;
                TooltipMoved();
                if (Capture is Control) {
                    Capture.OnMouse(e);         // a control that holds the mouse gets the moves too
                    return;
                }
                if (_menu < 0 && Modal.Count == 0) {
                    DeliverMove(e);
                }
                return;
            }
            if (e.Mouse == MouseKind.Press) {
                MouseX = e.X;
                MouseY = e.Y;
                Hover = "";
                TooltipHide();
            }
            if (Capture != null) {
                Window cw = Capture as Window;
                if (cw != null) {
                    cw.DispatchMouse(e);
                } else {
                    Capture.OnMouse(e);
                }
                return;
            }
            if (_menu >= 0 && _item >= 0 && e.Mouse == MouseKind.Press) {
                Rect r = DropDownRect();
                if (r.Contains(e.X, e.Y)) {
                    Menu m = CurrentMenu();
                    int idx = e.Y - r.Y - 1 + MenuTop(r, m);
                    // the frame rows choose nothing: a menu that scrolls has entries behind them
                    if (e.Y > r.Y && e.Y < r.Y + r.H - 1 && idx >= 0 && idx < m.Items.Count && m.Items[idx].Text != "-") {
                        _item = idx;
                        Choose();
                    }
                    return;
                }
            }
            if (e.Y == 0 && e.Mouse == MouseKind.Press && e.Button == 0 && Modal.Count == 0 && _menuRightShown && e.X >= Screen.Width - MenuRight.Length - 1 && MenuRightCommand.Length > 0) {
                _menu = -1;
                Execute(MenuRightCommand);
                return;
            }
            if (e.Y == 0 && e.Mouse == MouseKind.Press && e.Button == 0 && Modal.Count == 0 && ToolButtonAt(e.X) != null) {     // only the left button runs commands
                ToolButton b = ToolButtonAt(e.X);
                _menu = -1;
                if (b.Enabled == null || b.Enabled()) {
                    Execute(b.Command);
                }
                return;
            }
            if (e.Y == 0 && e.Mouse == MouseKind.Press && e.Button == 0 && Modal.Count == 0 && ClickMenuTab(e.X)) {
                return;
            }
            if (e.Y == 0 && e.Mouse == MouseKind.Press && Modal.Count == 0) {
                for (int i = 0; i < Menus.Count; i++) {
                    if (e.X >= Menus[i].X && e.X < Menus[i].X + Menus[i].W) {
                        _menu = i;
                        _item = FirstItem(i);
                        return;
                    }
                }
                _menu = -1;
                return;
            }
            if (_menu >= 0) {
                if (e.Mouse == MouseKind.Press) {
                    _menu = -1;
                    _item = -1;
                }
                return;
            }
            if (e.Y == Screen.Height - 1 && e.Mouse == MouseKind.Press && (Modal.Count == 0 || Modal[Modal.Count - 1] is Dialog)) {
                StatusBar bar = Footer(Screen);
                StatusSegment g = bar.SegmentAt(e.X);
                if (g != null) {
                    if (g.Command != null && Modal.Count == 0 && e.Button == 0) {       // a dialog is modal: nothing behind it may open; the right button runs nothing
                        Execute(g.Command);
                    }
                    return;
                }
                StatusItem it = bar.ItemAt(e.X);
                if (it != null && e.Button == 0) {
                    if (it.Command.StartsWith("key:")) {
                        Dispatch(FooterKey(it.Command.Substring(4)));
                    } else if (Modal.Count == 0 && e.Button == 0) {
                        Execute(it.Command);
                    }
                }
                return;
            }
            if (Modal.Count > 0) {
                Modal[Modal.Count - 1].OnMouse(e);
                return;
            }
            WorkbenchMouse(e);
        }

        /// <summary>After a window came to the front (the IDE shows its file in the trees)</summary>
        public event Action<Window> Activated;

        /// <summary>The file in which file trees keep what is open (null: AppName.trees in AppKit.HomeFolder).</summary>
        public string TreeStateFile { get; set; }

        /// <summary>Brings a window to the front.</summary>
        public void Activate(Window w) {
            if (HiddenBySolo(w)) {
                FloatOverSolo(w);
            }
            Windows.Remove(w);
            Windows.Add(w);
            if (!_tabOrder.Contains(w)) {
                _tabOrder.Add(w);
            }
            if (w.Dock == DockSite.Left) {
                LeftHidden = false;
                LeftCollapsed = false;
            } else if (w.Dock == DockSite.Right) {
                RightHidden = false;
                RightCollapsed = false;
            } else if (w.Dock == DockSite.Bottom) {
                BottomHidden = false;
                BottomCollapsed = false;
            }
            if (w.Dock != DockSite.Editor && w.Dock != DockSite.Float) {
                Maximized = false;
            }
            AutoHide(w);
            if (Activated != null) {
                Activated(w);
            }
        }

        /// <summary>Adds a window on top; gives it the lowest free number 1-9.</summary>
        public void AddWindow(Window w) {
            w.App = this;
            if (w.Number == 0) {
                for (int n = 1; n < 10; n++) {
                    bool used = false;
                    for (int i = 0; i < Windows.Count; i++) {
                        if (Windows[i].Number == n) {
                            used = true;
                        }
                    }
                    if (!used) {
                        w.Number = n;
                        break;
                    }
                }
            }
            if (w.Dock == DockSite.Float && DefaultDock != null) {
                w.Dock = DefaultDock(w);
                if (w.Dock == DockSite.Editor) {
                    Window cur = ActiveWindow;
                    w.Group = cur != null && cur.Dock == DockSite.Editor ? cur.Group : 0;
                }
            }
            Windows.Add(w);
            _tabOrder.Add(w);
            if (w.Dock == DockSite.Float) {
                w.Place(w.Bounds);
            } else {
                Activate(w);
            }
        }

        // the backups AppKit has written, by window; one goes when its window is closed or its document saved
        internal readonly Dictionary<IBackedUp, BackupCopy> Backups = new Dictionary<IBackedUp, BackupCopy>();

        /// <summary>Removes the backup of a window: its document is saved or its changes are given up.</summary>
        internal void DropBackup(IBackedUp window) {
            BackupCopy copy;
            if (Backups.TryGetValue(window, out copy)) {
                copy.Delete();
                Backups.Remove(window);
            }
        }

        /// <summary>Closes a window when it agrees.</summary>
        public bool CloseWindow(Window w) {
            if (w == _solo) {
                return true;            // it stays, and a "close all" goes on; set Solo to null to close it
            }
            if (!w.CanClose()) {
                return false;
            }
            Windows.Remove(w);
            _tabOrder.Remove(w);
            if (w is IBackedUp backed) {
                DropBackup(backed);
            }
            if (Capture == w || Capture is Control) {
                Capture = null;         // a window closed while it held the mouse (a drag) gets no more events
            }
            if (_tabDrag == w) {
                _tabDrag = null;        // nor is it dropped somewhere when the button comes up
            }
            if (_floatDrag == w) {
                _floatDrag = null;
            }
            _soloFloats.Remove(w);
            if (_solo != null) {
                ShowSoloFront();
            }
            CompactGroups();
            return true;
        }

        List<Menu> _menuMaster;         // every menu of the bar, also those hidden right now

        /// <summary>An editor or a hex view saved a file (the full path).</summary>
        public event Action<string> FileSaved;
        /// <summary>Raises FileSaved.</summary>
        internal void OnFileSaved(string path) {
            if (FileSaved != null) {
                FileSaved(path);
            }
        }

        /// <summary>Adds a menu to the bar in front of the last one (Help).</summary>
        public void InsertMenu(Menu m) {
            if (_menuMaster != null) {
                _menuMaster.Insert(Math.Max(0, _menuMaster.Count - 1), m);
            }
            Menus.Insert(Math.Max(0, Menus.Count - 1), m);
        }

        /// <summary>Shows the menus and entries that apply right now (Visible conditions); runs while no menu is open.</summary>
        public void SyncMenus() {
            if (_menuMaster == null) {
                _menuMaster = new List<Menu>(Menus);
            }
            for (int i = 0; i < Menus.Count; i++) {
                if (_menuMaster.IndexOf(Menus[i]) < 0) {
                    _menuMaster.Add(Menus[i]);      // added after the first sync
                }
            }
            List<Menu> list = new List<Menu>();
            for (int i = 0; i < _menuMaster.Count; i++) {
                Menu m = _menuMaster[i];
                if ((m.Visible != null && !m.Visible()) || !MenuModules.Has(m.Module)) {
                    continue;
                }
                m.Refresh();
                list.Add(m);
            }
            bool same = list.Count == Menus.Count;
            for (int i = 0; same && i < list.Count; i++) {
                same = list[i] == Menus[i];
            }
            if (!same) {
                Menus.Clear();
                Menus.AddRange(list);
            }
        }

        /// <summary>Index of the first selectable entry of a menu.</summary>
        int FirstItem(int menu) {
            Menu m;
            if (menu == Menus.Count && _popup != null) {
                m = _popup;
            } else if (menu >= 0 && menu < Menus.Count) {
                m = Menus[menu];
            } else {
                return -1;
            }
            IReadOnlyList<MenuItem> items = m.Items;
            for (int i = 0; i < items.Count; i++) {
                if (items[i].Text != "-") {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>Opens a menu of the bar by index (for tests and Alt keys).</summary>
        public void OpenMenu(int index) {
            if (index < 0 || index >= Menus.Count) {
                return;
            }
            _menu = index;
            _item = FirstItem(index);
        }

        // Opens a menu below a point of the screen (a window's menu button); it closes like a drop-down.
        /// <summary>Right click menus the application gives windows</summary>
        public Func<Window, int, int, Menu> ContextMenuFor { get; set; }

        /// <summary>A right click on a window opens its context menu (its own, else the application's); true when one opened.</summary>
        public bool TryContextMenu(Window w, KeyEvent e) {
            if (e.Mouse != MouseKind.Press || e.Button != 2 || Modal.Count > 0) {
                return false;
            }
            if (w.OwnsRightClick(e.X, e.Y)) {
                return false;
            }
            Menu m = w.ContextMenu(e.X, e.Y);
            if (m == null && ContextMenuFor != null) {
                m = ContextMenuFor(w, e.X, e.Y);
            }
            if (m == null || m.Items.Count == 0) {
                return false;
            }
            OpenPopup(m, e.X, e.Y, true);         // a right click: the menu opens to the right of the pointer, like everywhere else
            return true;
        }

        /// <summary>
        /// One command language: an item without a key shows the key bound to its command; an item of a context menu
        /// shows the hint of the same command in the menu bar when it gives none; hints start with a capital letter.
        /// </summary>
        public void Normalize(Menu m) {
            UniqueHotLetters(m);
            for (int i = 0; i < m.Items.Count; i++) {
                MenuItem it = m.Items[i];
                if (it.DefaultKey == null) {
                    it.DefaultKey = it.KeyText ?? "";
                }
                if (it.Command != null && it.Command.Length > 0 && (it.DefaultKey.Length == 0 || !Runs(it.DefaultKey, it.Command))) {
                    it.KeyText = KeyOf(it.Command);         // no key given, or the user moved it: the bound key
                }
                if (it.Command != null && it.Command.Length > 0 && Menus.IndexOf(m) < 0) {
                    MenuItem main = MainItem(it.Command);
                    if (main != null) {
                        if (it.KeyText == null || it.KeyText.Length == 0) {
                            it.KeyText = main.KeyText ?? "";
                        }
                        if (it.Hint == null || it.Hint.Length == 0) {
                            it.Hint = main.Hint;
                        }
                    }
                }
                if (it.Hint != null && it.Hint.Length > 0 && char.IsLower(it.Hint[0])) {
                    it.Hint = char.ToUpperInvariant(it.Hint[0]) + it.Hint.Substring(1);
                }
            }
        }

        /// <summary>The right-click menu of an editor window: the clipboard entries and find and replace (when the program
        /// has those commands); null for another window or a click beside the text.</summary>
        public Menu EditorContextMenu(Window w, int x, int y) {
            EditorWindow e = w as EditorWindow;
            if (e == null) {
                return null;
            }
            int l, c;
            bool margin;
            if (!e.Current.PosAt(x, y, out l, out c, out margin) || margin) {
                return null;
            }
            if (!e.Current.InSelection(l, c)) {
                e.Current.MoveTo(l, c, false);
            }
            Menu m = e.Current.MenuAt(x, y) ?? new Menu("Edit");        // the same menu as in a dialog
            if (HasCommand("search.find")) {
                m.Separator();
                m.Add("~F~ind...", "", "search.find", "Search for text");
                if (HasCommand("search.replace")) {
                    m.Add("~R~eplace...", "", "search.replace", "Search and replace text");
                }
            }
            return m;
        }

        /// <summary>
        /// Every entry of a menu gets its own hot letter: an entry whose letter an earlier one has takes a letter of its
        /// text that no entry marks, so one double letter moves only that entry.
        /// </summary>
        static void UniqueHotLetters(Menu m) {
            HashSet<char> used = new HashSet<char>();
            List<int> again = new List<int>();
            for (int i = 0; i < m.Items.Count; i++) {
                string t = m.Items[i].Text;
                int k = t.IndexOf('~');
                if (k >= 0 && k + 2 < t.Length && t[k + 2] == '~' && !used.Add(char.ToUpperInvariant(t[k + 1]))) {
                    again.Add(i);
                }
            }
            for (int a = 0; a < again.Count; a++) {
                int i = again[a];
                string t = m.Items[i].Text;
                int k = t.IndexOf('~');
                string plain = t.Substring(0, k) + t[k + 1] + t.Substring(k + 3);
                for (int j = 0; j < plain.Length; j++) {
                    char d = char.ToUpperInvariant(plain[j]);
                    if (char.IsLetterOrDigit(d) && used.Add(d)) {
                        m.Items[i].Text = plain.Substring(0, j) + "~" + plain[j] + "~" + plain.Substring(j + 1);
                        break;
                    }
                }
            }
        }

        /// <summary>The first key bound to a command ("" when none).</summary>
        public string KeyOf(string command) {
            for (int i = 0; i < _keys.Count; i++) {
                if (_keys[i].Command == command && _keys[i].Text != null) {
                    return _keys[i].Text.Replace("Backspace", "BkSp");     // the short key names of the menus
                }
            }
            return "";
        }

        /// <summary>The menu bar's item of a command (null when the menu bar has none).</summary>
        public MenuItem MainItem(string command) {
            for (int i = 0; i < Menus.Count; i++) {
                for (int k = 0; k < Menus[i].All.Count; k++) {
                    if (Menus[i].All[k].Command == command) {
                        return Menus[i].All[k];
                    }
                }
            }
            return null;
        }

        /// <summary>The entry of a command in any menu of the bar, also one hidden right now (null: none).</summary>
        internal MenuItem AnyItem(string command) {
            MenuItem found = MainItem(command);
            if (found != null || _menuMaster == null) {
                return found;
            }
            for (int i = 0; i < _menuMaster.Count; i++) {
                for (int k = 0; k < _menuMaster[i].All.Count; k++) {
                    if (_menuMaster[i].All[k].Command == command) {
                        return _menuMaster[i].All[k];
                    }
                }
            }
            return null;
        }

        bool _popupRight;               // the popup opens to the right of its point (a right click), else to its left (a menu button)

        /// <summary>Opens a menu at a screen cell (context menus, the "…" menu of a tab row).</summary>
        public void OpenPopup(Menu m, int x, int y) {
            OpenPopup(m, x, y, false);
        }

        /// <summary>Opens a menu at a screen cell; right: it opens to the right of the cell (a right click, a completion list).</summary>
        public void OpenPopup(Menu m, int x, int y, bool right) {
            m.Refresh();
            if (m.Items.Count == 0) {
                return;
            }
            Normalize(m);
            _popup = m;
            _popupX = x;
            _popupY = y;
            _popupRight = right;
            _menu = Menus.Count;
            _item = 0;
            while (_item < m.Items.Count && m.Items[_item].Text == "-") {
                _item++;
            }
        }

        /// <summary>The open drop-down: a menu of the bar or the popup.</summary>
        Menu CurrentMenu() {
            return _menu == Menus.Count && _popup != null ? _popup : Menus[_menu];
        }

        /// <summary>
        /// What the thing under the pointer does, for the status line ("" for nothing); the workbench knows its
        /// buttons, tabs and activity bar.
        /// </summary>
        string HoverAt(int x, int y) {
            if (y == 0) {
                ToolButton b = ToolButtonAt(x);
                return b != null ? b.Hint + (b.Key.Length > 0 ? " (" + b.Key + ")" : "") : "";
            }
            return WorkbenchHover(x, y);
        }

        /// <summary>True when the menu bar has the keyboard.</summary>
        public bool MenuActive {
            get { return _menu >= 0; }
        }

        /// <summary>Keys while the menu bar or a drop-down is active.</summary>
        void MenuKey(KeyEvent e) {
            Menu m = CurrentMenu();
            if (_menu == Menus.Count && (e.Code == KeyCode.Left || e.Code == KeyCode.Right)) {
                _menu = -1;
                _item = -1;
                return;
            }
            if (e.Code == KeyCode.Esc || e.Is(KeyCode.F10, false, false, false)) {
                if (_item >= 0 && e.Code == KeyCode.Esc && _menu < Menus.Count) {
                    _item = -1;             // a drop-down of the bar closes, the bar stays active (a popup closes all of it)
                } else {
                    _menu = -1;
                    _item = -1;
                }
                return;
            }
            if ((e.Code == KeyCode.Left || e.Code == KeyCode.Right) && Menus.Count > 0) {
                bool open = _item >= 0;
                _menu = (_menu + (e.Code == KeyCode.Left ? Menus.Count - 1 : 1)) % Menus.Count;
                _item = open ? FirstItem(_menu) : -1;
                return;
            }
            if (e.Code == KeyCode.Down || e.Code == KeyCode.Up) {
                if (_item < 0) {
                    _item = FirstItem(_menu);
                    return;
                }
                int n = m.Items.Count;
                int i = _item;
                for (int k = 0; k < n; k++) {
                    i = (i + (e.Code == KeyCode.Down ? 1 : n - 1)) % n;
                    if (m.Items[i].Text != "-") {
                        break;
                    }
                }
                _item = i;
                return;
            }
            if (e.Code == KeyCode.Home && _item >= 0) {
                _item = FirstItem(_menu);
                return;
            }
            if (e.Code == KeyCode.End && _item >= 0) {
                for (int i = m.Items.Count - 1; i >= 0; i--) {
                    if (m.Items[i].Text != "-") {
                        _item = i;
                        break;
                    }
                }
                return;
            }
            if (e.Code == KeyCode.Enter) {
                if (_item < 0) {
                    _item = FirstItem(_menu);
                    return;
                }
                Choose();
                return;
            }
            if (e.Is(KeyCode.F1, false, false, false) && ShowHelp != null) {
                string topic = _item >= 0 ? "menu:" + Hot.Plain(m.Items[_item].Text).Replace("...", "").Trim() : "menubar:" + Hot.Plain(m.Title);
                _menu = -1;
                _item = -1;
                ShowHelp(topic);
                return;
            }
            if (e.Code == KeyCode.Char) {
                char c = char.ToUpperInvariant(e.Ch);
                if (e.Alt || _item < 0) {
                    for (int i = 0; i < Menus.Count; i++) {
                        if (Hot.Letter(Menus[i].Title) == c) {
                            _menu = i;
                            _item = FirstItem(i);
                            return;
                        }
                    }
                    return;
                }
                for (int i = 0; i < m.Items.Count; i++) {
                    if (m.Items[i].Text != "-" && Hot.Letter(m.Items[i].Text) == c) {
                        _item = i;
                        Choose();
                        return;
                    }
                }
            }
        }

        /// <summary>Runs the selected menu entry.</summary>
        void Choose() {
            MenuItem it = CurrentMenu().Items[_item];
            _menu = -1;
            _item = -1;
            if (it.Enabled != null && !it.Enabled()) {
                return;
            }
            if (it.Run != null) {
                it.Run();
                return;
            }
            Execute(it.Command);
        }

        /// <summary>Draws the menu bar.</summary>
        void DrawMenuBar(Screen s) {
            s.Fill(new Rect(0, 0, s.Width, 1), ' ', Theme.Menu);
            // the titles get a space on both sides; on a narrow screen only before them, then the name block goes
            int titles = 0;
            for (int i = 0; i < Menus.Count; i++) {
                titles += Hot.Length(Menus[i].Title) + 1;
            }
            string name = MenuTitle.Length > 0 ? MenuTitle : AppName;
            bool logo = name.Length > 0;
            bool shorten = MenuTitle.Length > 0 || MenuTabs.Count > 0;
            int tabs = TabsWidth();
            int pad = 2;
            // the tool bar needs room: with less than that, the titles move closer together first
            if (ToolBarWidth() > 0 && 1 + (logo ? name.Length + 2 : 0) + titles + Menus.Count + tabs + 2 + ToolBarWidth() > s.Width) {
                pad = 1;
            }
            if (TitleRgb >= 0) {
                // a program with its own color keeps its name at the left: tool bar groups go and tabs fold first
                if (1 + name.Length + 2 + titles + (pad - 1) * Menus.Count > s.Width) {
                    pad = 1;
                    if (1 + name.Length + 2 + titles > s.Width) {
                        logo = false;
                    }
                }
            } else if (shorten) {
                // narrow: the title is cut first, then tool bar groups go, then tabs fold
                int room = s.Width - 1 - titles - (pad - 1) * Menus.Count - tabs - (ToolBarWidth() > 0 ? ToolBarWidth() + 2 : 0) - 2;
                if (logo && name.Length > room) {
                    if (room >= 3) {
                        name = name.Substring(0, room - 1) + (s.Ascii ? "~" : "\u2026");
                    } else {
                        logo = false;
                    }
                }
            } else if (1 + (logo ? name.Length + 2 : 0) + titles + Menus.Count > s.Width) {
                pad = 1;
                if (1 + (logo ? name.Length + 2 : 0) + titles > s.Width) {
                    logo = false;
                }
            }
            int x = 1;
            if (logo) {
                // the program's name as an accent block
                s.Text(0, 0, " " + name + " ", Theme.TabActive);
                if (TitleRgb >= 0 && s.Color256) {
                    // the program's own color, white bold on it, whatever the theme
                    for (int i = 0; i < name.Length + 2; i++) {
                        s.SetFgRgb(i, 0, 0xFFFFFF);
                        s.SetBgRgb(i, 0, TitleRgb);
                        s.SetStyle(i, 0, Screen.StyleBold);
                    }
                }
                x = name.Length + 3;
            }
            int right = s.Width;
            _menuRightShown = false;
            int used = x + titles + (pad - 1) * Menus.Count + 1;
            bool tools = ToolBarWidth() > 0 && used + 2 + ToolBarWidth() <= s.Width;
            if (MenuRight.Length > 0 && s.Width > x + titles + (pad - 1) * Menus.Count + MenuRight.Length + 2
                && (!tools || used + 2 + ToolBarWidth() + MenuRight.Length + 2 <= s.Width)) {
                bool hover = PointerY == 0 && PointerX >= s.Width - MenuRight.Length - 1;
                s.Text(s.Width - MenuRight.Length - 1, 0, MenuRight, hover ? Theme.Hover : Theme.Menu);
                right = s.Width - MenuRight.Length - 2;
                _menuRightShown = true;
            }
            DrawToolBar(s, used + tabs, right);
            int tabsFrom = x + titles + (pad - 1) * Menus.Count;
            int tabsTo = right;
            for (int i = 0; i < ToolBar.Count; i++) {
                if (ToolBar[i].X >= 0) {
                    tabsTo = Math.Min(tabsTo, ToolBar[i].X - 1);
                }
            }
            DrawMenuTabs(s, tabsFrom, tabsTo);
            for (int i = 0; i < Menus.Count; i++) {
                Menu m = Menus[i];
                m.X = x;
                m.W = Hot.Length(m.Title) + pad;
                bool sel = i == _menu;
                byte a = sel ? Theme.MenuSel : Theme.Menu;
                s.Put(x, 0, ' ', a);
                x = s.HotText(x + 1, 0, m.Title, a, sel ? Theme.MenuSelHot : Theme.MenuHot);
                if (pad == 2) {
                    s.Put(x, 0, ' ', a);
                    x++;
                }
            }
        }

        /// <summary>Columns all menu bar tabs need, with the gap before them.</summary>
        int TabsWidth() {
            int w = MenuTabs.Count > 0 ? 1 : 0;
            for (int i = 0; i < MenuTabs.Count; i++) {
                w += MenuTabs[i].Text.Length + 3;
            }
            return w;
        }

        /// <summary>The tabs from column x to before right; those that do not fit go behind "+N", the selected one stays.</summary>
        void DrawMenuTabs(Screen s, int x, int right) {
            _foldedTabs.Clear();
            _moreX = -1;
            int sel = -1;
            for (int i = 0; i < MenuTabs.Count; i++) {
                MenuTabs[i].X = -1;
                if (MenuTabs[i].Selected != null && MenuTabs[i].Selected()) {
                    sel = i;
                }
            }
            if (MenuTabs.Count == 0) {
                return;
            }
            x++;
            int room = right - x;
            int count = MenuTabs.Count;
            if (TabsWidth() - 1 > room) {
                room -= 4 + (MenuTabs.Count > 9 ? 1 : 0);        // "+N" as a tab of its own
                int used = sel >= 0 ? MenuTabs[sel].Text.Length + 3 : 0;
                for (count = 0; count < MenuTabs.Count; count++) {
                    int w = count == sel ? 0 : MenuTabs[count].Text.Length + 3;
                    if (used + w > room) {
                        break;
                    }
                    used += w;
                }
            }
            for (int i = 0; i < MenuTabs.Count; i++) {
                MenuTab t = MenuTabs[i];
                int w = t.Text.Length + 2;
                if (i >= count && i != sel || x + w > right) {
                    _foldedTabs.Add(t);
                    continue;
                }
                bool hover = PointerY == 0 && PointerX >= x && PointerX < x + w;
                s.Text(x, 0, " " + t.Text + " ", i == sel ? Theme.TabActive : hover ? Theme.Hover : Theme.ToolSel);
                s.TabEnd(x, 0, true, x + 1, x - 1, i == sel);       // the blanks of the block round it off
                s.TabEnd(x + w - 1, 0, false, x + 1, x + w, i == sel);
                t.X = x;
                x += w + 1;
            }
            string more = " +" + _foldedTabs.Count + " ";
            if (_foldedTabs.Count > 0 && x + more.Length <= right) {
                s.Text(x, 0, more, Theme.ToolSel);
                _moreX = x;
                _moreW = more.Length;
            }
        }

        /// <summary>A press on a menu bar tab or on "+N"; false when there is none at column x.</summary>
        bool ClickMenuTab(int x) {
            for (int i = 0; i < MenuTabs.Count; i++) {
                MenuTab t = MenuTabs[i];
                if (t.X >= 0 && x >= t.X && x < t.X + t.Text.Length + 2) {
                    _menu = -1;
                    if (t.Run != null) {
                        t.Run();
                    }
                    return true;
                }
            }
            if (_moreX < 0 || x < _moreX || x >= _moreX + _moreW) {
                return false;
            }
            Menu m = new Menu("Tabs");
            for (int i = 0; i < _foldedTabs.Count; i++) {
                MenuTab t = _foldedTabs[i];
                m.Add(t.Text, "", null, "");
                m.All[m.All.Count - 1].Run = t.Run ?? delegate() { };
            }
            OpenPopup(m, _moreX, 0, true);
            return true;
        }

        NjTui.ToolBar _toolBar;     // the control that draws ToolBar in the menu bar

        /// <summary>The menu bar's tool bar control (its buttons are the list ToolBar).</summary>
        NjTui.ToolBar MenuToolBar {
            get {
                if (_toolBar == null) {
                    _toolBar = new NjTui.ToolBar(0, 0, 1);
                    _toolBar.App = this;
                    _toolBar.AlignRight = true;
                    _toolBar.Gap = 2;
                }
                _toolBar.Buttons = ToolBar;
                return _toolBar;
            }
        }

        /// <summary>Draws the tool bar buttons from x on, as many as fit before right; groups are parted by a thin line.</summary>
        void DrawToolBar(Screen s, int x, int right) {
            NjTui.ToolBar tb = MenuToolBar;
            if (ToolBar.Count == 0) {
                for (int i = 0; i < ToolBar.Count; i++) {
                    ToolBar[i].X = -1;
                }
                return;
            }
            tb.Width = Math.Max(0, right - x);
            tb.Bounds = new Rect(x, 0, tb.Width, 1);
            tb.DrawState(s);
        }

        /// <summary>Columns the tool bar needs in the menu bar (0 without buttons).</summary>
        int ToolBarWidth() {
            if (ToolBar.Count == 0) {
                return 0;
            }
            return MenuToolBar.Needed();
        }

        /// <summary>The tool bar button at column x of the menu bar, or null.</summary>
        ToolButton ToolButtonAt(int x) {
            return MenuToolBar.At(x);
        }

        /// <summary>Rectangle of the open drop-down.</summary>
        Rect DropDownRect() {
            Menu m = CurrentMenu();
            int w = 0;
            for (int i = 0; i < m.Items.Count; i++) {
                int len = Hot.Length(m.Items[i].Text) + (m.Items[i].KeyText.Length > 0 ? m.Items[i].KeyText.Length + 3 : 0);
                if (len > w) {
                    w = len;
                }
            }
            w += 4;
            int x = m.X - 1;
            int y = 1;
            if (m == _popup && _menu == Menus.Count) {
                x = _popupRight ? _popupX : _popupX - w + 2;
                y = _popupY + 1;
                if (y + m.Items.Count + 2 > Screen.Height - 1) {
                    y = Math.Max(1, Screen.Height - 1 - m.Items.Count - 2);
                }
            }
            if (x + w > Screen.Width) {
                x = Screen.Width - w;
            }
            if (x < 0) {
                x = 0;
            }
            int h = Math.Max(3, Math.Min(m.Items.Count + 2, Screen.Height - 1 - y));     // taller than the screen: it scrolls
            return new Rect(x, y, w, h);
        }

        /// <summary>Keeps the selected entry of a drop-down in its rows (the first shown entry).</summary>
        int MenuTop(Rect r, Menu m) {
            int rows = r.H - 2;
            if (_item >= 0 && _item < _menuTop) {
                _menuTop = _item;
            }
            if (_item >= _menuTop + rows) {
                _menuTop = _item - rows + 1;
            }
            _menuTop = Math.Max(0, Math.Min(_menuTop, m.Items.Count - rows));
            return _menuTop;
        }

        /// <summary>Draws the open drop-down with its shadow.</summary>
        void DrawDropDown(Screen s) {
            Menu m = CurrentMenu();
            Normalize(m);
            Rect r = DropDownRect();
            s.Fill(r, ' ', Theme.Menu);
            s.RoundFrame(r, Theme.Menu);
            int top = MenuTop(r, m);
            for (int i = top; i < m.Items.Count && i < top + r.H - 2; i++) {
                MenuItem it = m.Items[i];
                int y = r.Y + 1 + i - top;
                if (it.Text == "-") {
                    for (int x = r.X + 1; x < r.X + r.W - 1; x++) {
                        s.Put(x, y, s.Ascii ? '-' : '─', Theme.Menu);
                    }
                    s.Put(r.X, y, s.Ascii ? '+' : '├', Theme.Menu);
                    s.Put(r.X + r.W - 1, y, s.Ascii ? '+' : '┤', Theme.Menu);
                    continue;
                }
                bool sel = i == _item;
                bool en = it.Enabled == null || it.Enabled();
                byte a = !en ? (sel ? Theme.MenuSel : Theme.MenuDisabled) : sel ? Theme.MenuSel : Theme.Menu;
                byte h = !en ? a : sel ? Theme.MenuSelHot : Theme.MenuHot;
                s.Fill(new Rect(r.X + 1, y, r.W - 2, 1), ' ', a);
                s.HotText(r.X + 2, y, it.Text, a, h);
                if (it.Checked != null && it.Checked()) {
                    s.Put(r.X + 1, y, s.Ascii ? '*' : '✓', a);
                    s.Picture(r.X + 1, y, 1, IconPicture.Of('✓'));
                }
                if (it.KeyText.Length > 0) {
                    s.Text(r.X + r.W - 2 - it.KeyText.Length, y, it.KeyText, a);
                }
                if (!en && Theme.DisabledRgb >= 0) {
                    for (int x = r.X + 1; x < r.X + r.W - 1; x++) {
                        s.SetFgRgb(x, y, Theme.DisabledRgb);        // disabled: gray, also under the selection
                    }
                }
            }
            if (top > 0) {
                s.Put(r.X + r.W - 1, r.Y + 1, s.Ascii ? '^' : '▲', Theme.Menu);
                s.Picture(r.X + r.W - 1, r.Y + 1, 1, IconPicture.Of('▲'));
            }
            if (top + r.H - 2 < m.Items.Count) {
                s.Put(r.X + r.W - 1, r.Y + r.H - 2, s.Ascii ? 'v' : '▼', Theme.Menu);
                s.Picture(r.X + r.W - 1, r.Y + r.H - 2, 1, IconPicture.Of('▼'));
            }
        }

        StatusBar _footer;              // the control that draws the status line

        /// <summary>The status line control, placed on the last row of the screen.</summary>
        StatusBar Footer(Screen s) {
            if (_footer == null) {
                _footer = new StatusBar(0, 0, 1);
                _footer.App = this;
            }
            _footer.Width = s.Width;
            _footer.Bounds = new Rect(0, s.Height - 1, s.Width, 1);
            return _footer;
        }

        /// <summary>
        /// The status line text for the selected menu entry: its hint, for a grayed entry first why it is not available;
        /// cut with "…" to the screen width.
        /// </summary>
        string MenuStatusText(Screen s) {
            MenuItem mi = CurrentMenu().Items[_item];
            string h = mi.Hint;
            if (mi.Enabled != null && !mi.Enabled()) {
                h = "Not available now" + (mi.WhyNot.Length > 0 ? ": " + mi.WhyNot : "") + " │ " + h;
            }
            h = "F1 Help │ " + h;
            if (h.Length > s.Width - 2) {
                h = h.Substring(0, Math.Max(0, s.Width - 3)) + (s.Ascii ? "~" : "…");
            }
            return h;
        }

        /// <summary>Asks before something destructive: true only for the action button; Cancel is preselected.</summary>
        public bool Confirm(string title, string text, string action) {
            return Ask(title, text, 1, new string[] { action, "Cancel" }) == 0;
        }

        /// <summary>Shows a message box; returns the index of the chosen button (or -1 for Esc). The first is preselected:
        /// for a destructive question use Confirm.</summary>
        public int MessageBox(string title, string text, params string[] buttons) {
            return Ask(title, text, 0, buttons);
        }

        /// <summary>The message box with one of its buttons preselected.</summary>
        int Ask(string title, string text, int chosen, string[] buttons) {
            Dialog d = new Dialog(title, 0, 0);
            string[] lines = text.Split('\n');
            d.Center(30, lines.Length + 6, this);       // the dialog knows the program before controls come in
            for (int i = 0; i < lines.Length; i++) {
                d.Add(new Label(2, 2 + i, lines[i], null));
            }
            List<Button> all = new List<Button>();
            for (int i = 0; i < buttons.Length; i++) {
                Button b = new Button(1, 0, buttons[i], DialogResult.Ok);
                int index = i;
                b.Click += delegate(object sender, EventArgs args) { d.Choose(index); };
                b.Default = i == chosen;
                d.Add(b);
                all.Add(b);
                if (i == chosen) {
                    d.FocusOn(b);
                }
            }
            d.Rearrange = delegate() {                  // also for another terminal size: the buttons take the rows they need
                int w = 30;
                for (int i = 0; i < lines.Length; i++) {
                    w = Math.Max(w, lines[i].Length + 6);
                }
                int bw = 0;
                for (int i = 0; i < buttons.Length; i++) {
                    bw += Hot.Length(buttons[i]) + 6;
                }
                w = Math.Min(Math.Max(w, bw + 4), Screen.Width - 4);
                List<int> rowOf = new List<int>();
                List<int> rowWidth = new List<int>();
                int row = 0;
                int used = 0;
                for (int i = 0; i < buttons.Length; i++) {
                    int bwi = Hot.Length(buttons[i]) + 6;
                    if (used > 0 && used + bwi > w - 2) {
                        rowWidth.Add(used);
                        row++;
                        used = 0;
                    }
                    rowOf.Add(row);
                    used += bwi;
                }
                rowWidth.Add(used);
                int h = lines.Length + 5 + rowWidth.Count;
                d.Center(w, h, this);
                int bx = 0;
                int lastRow = -1;
                for (int i = 0; i < buttons.Length; i++) {
                    if (rowOf[i] != lastRow) {
                        lastRow = rowOf[i];
                        bx = Math.Max(1, (w - rowWidth[lastRow]) / 2);
                    }
                    all[i].Left = bx;
                    all[i].Top = h - 2 - rowWidth.Count + rowOf[i];
                    bx += Hot.Length(buttons[i]) + 6;
                }
            };
            d.ArrangeForScreen();
            Exec(d);
            return d.Choice;
        }

        /// <summary>Asks for one line of text; null when cancelled.</summary>
        public string InputBox(string title, string label, string value) {
            Dialog d = new Dialog(title, 0, 0);
            d.HelpContext = "dialog:" + title;
            int w = Math.Min(Math.Max(50, label.Length + 8), Screen.Width - 4);
            d.Center(w, 8, this);
            InputLine il = new InputLine(3, 3, w - 6, value);
            d.Add(new Label(2, 2, label, il));
            d.Add(il);
            Button ok = new Button(w / 2 - 12, 5, "O~K~", DialogResult.Ok);
            ok.Default = true;
            d.Add(ok);
            d.Add(new Button(w / 2 + 2, 5, "Cancel", 0));
            d.FocusOn(il);
            Exec(d);
            return d.Result == DialogResult.Ok ? il.Text : null;
        }

        /// <summary>Columns one status item takes, the gap after it included.</summary>
        int StatusStep(StatusItem it) {
            return Hot.Length(it.Text) + 3;
        }

        /// <summary>Footer keys while a dialog is open; a click on one acts like the key ("key:" commands).</summary>
        List<StatusItem> DialogKeys(Dialog d) {
            List<StatusItem> k = new List<StatusItem>();
            if (d.HelpContext.Length > 0 && ShowHelp != null) {
                k.Add(new StatusItem("~F1~ Help", "key:F1"));
            }
            k.Add(new StatusItem("~Tab~ Next Field", "key:Tab"));
            CheckGroup g = d.Focus as CheckGroup;
            if (g != null) {
                k.Add(new StatusItem(g.Radio ? "~Space~ Choose" : "~Space~ Toggle", "key:Space"));  // only where Space does something
            } else if (d.Focus is ListBox || (d.Focus is InputLine && ((InputLine)d.Focus).Steers != null)) {
                k.Add(new StatusItem("~Up/Down~ Choose", "key:Down"));
            }
            if (d.Focus == null || !d.Focus.TakesEnter) {         // in a text of several lines Enter starts a new one
                k.Add(new StatusItem("~Enter~ OK", "key:Enter"));
            }
            k.Add(new StatusItem("~Esc~ Cancel", "key:Esc"));
            return k;
        }

        /// <summary>The key event a "key:" footer command stands for ("Tab", "Space", "Ctrl+C": the names of BindKey).</summary>
        static KeyEvent FooterKey(string name) {
            KeyBinding b = ParseKey(name);
            KeyEvent e = new KeyEvent();
            e.Code = b.Code;
            e.Ch = b.Ch;
            e.Ctrl = b.Ctrl;
            e.Alt = b.Alt;
            e.Shift = b.Shift;
            return e;
        }

        /// <summary>Keys of the moment (a debug session), else null</summary>
        public Func<List<StatusItem>> FooterFor { get; set; }

        /// <summary>
        /// The keys the footer shows now: those of the application's moment, else of the active window, else the
        /// standard ones.
        /// </summary>
        public List<StatusItem> FooterKeys() {
            if (Modal.Count > 0 && Modal[Modal.Count - 1] is Dialog) {
                return DialogKeys((Dialog)Modal[Modal.Count - 1]);
            }
            List<StatusItem> k = FooterFor != null ? FooterFor() : null;
            if (k == null && ActiveWindow != null) {
                k = ActiveWindow.FooterKeys();
            }
            k = k ?? Status;
            for (int i = 0; i < k.Count; i++) {
                LiveKey(k[i]);
            }
            return k;
        }

        /// <summary>An item "~KEY~ label" with a command shows the key the command has now (only the label when it has none).</summary>
        void LiveKey(StatusItem it) {
            if (it.DefaultText == null || (object)it.Text != (object)it.LiveText) {
                it.DefaultText = it.Text ?? "";         // the first time, or the program set another text
            }
            string d = it.DefaultText;
            if (it.Command == null || it.Command.Length == 0 || it.Command.StartsWith("key:", StringComparison.Ordinal) || !d.StartsWith("~", StringComparison.Ordinal)) {
                return;
            }
            int end = d.IndexOf('~', 1);
            if (end < 0) {
                return;
            }
            string key = KeyFor(it.Command, d.Substring(1, end - 1));
            string label = d.Substring(end + 1).TrimStart();
            string made = key.Length > 0 ? "~" + key + "~ " + label : label;
            if (made != it.Text) {
                it.Text = made;
            }
            it.LiveText = it.Text;
        }

        /// <summary>The key to show for a command: the program's key while it still runs the command, else the key bound to it ("" when none).</summary>
        public string KeyFor(string command, string programKey) {
            if (programKey != null && programKey.Length > 0 && Runs(programKey, command)) {
                return programKey;
            }
            return KeyOf(command);
        }
    }
}
