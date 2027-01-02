// The hex view's commands: view.hex (the active text's bytes in its place, and back), hex.unit1/2/4/8 and hex.endian,
// opening a file in a hex view and saving it. EditorKit uses them; a program without a kit makes its own.
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NjTui {

    /// <summary>The hex view's commands of a program.</summary>
    public sealed class HexCommands {
        readonly UiApp _app;
        readonly Func<EditorWindow> _newEditor;

        /// <summary>Registers view.hex, hex.unit1/2/4/8 and hex.endian; newEditor makes the editor that takes a hex view's place
        /// when a file goes back to text.</summary>
        public HexCommands(UiApp app, Func<EditorWindow> newEditor) {
            _app = app;
            _newEditor = newEditor;
            app.Command("view.hex", Toggle);
            int[] units = { 1, 2, 4, 8 };
            for (int i = 0; i < units.Length; i++) {
                int u = units[i];
                app.Command("hex.unit" + u, delegate() {
                    HexWindow h = _app.ActiveWindow as HexWindow;
                    if (h != null) {
                        h.Current.SetUnit(u, h.Current.BigEndian);
                    }
                });
            }
            app.Command("hex.endian", delegate() {
                HexWindow h = _app.ActiveWindow as HexWindow;
                if (h != null) {
                    h.Current.SetUnit(h.Current.Unit, !h.Current.BigEndian);
                }
            });
        }

        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        static extern int UnixOpen(string path, int flags);

        /// <summary>True for a file that is no regular one on Unix (a FIFO, a socket, a device): reading it can block or never
        /// end. Such a file has the length 0; opened without blocking it cannot seek, or it lies below /dev, /proc or /sys.</summary>
        public static bool IsSpecialFile(string path) {
            if (OperatingSystem.IsWindows()) {
                return false;
            }
            try {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length > 0) {
                    return false;
                }
                string full = fi.FullName;
                if (full.StartsWith("/dev/", StringComparison.Ordinal) || full.StartsWith("/proc/", StringComparison.Ordinal)
                    || full.StartsWith("/sys/", StringComparison.Ordinal)) {
                    return true;
                }
                int fd = UnixOpen(full, OperatingSystem.IsLinux() ? 0x800 : 0x4);     // O_RDONLY | O_NONBLOCK
                if (fd < 0) {
                    return true;                                                    // a socket cannot be opened
                }
                using (FileStream f = new FileStream(new SafeFileHandle((IntPtr)fd, true), FileAccess.Read, 1)) {
                    return !f.CanSeek;
                }
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>True when a file looks binary (BinaryBytes of its first 8 KiB) or is a special one: programs open such
        /// files in a hex view.</summary>
        public static bool LooksBinary(string path) {
            if (IsSpecialFile(path)) {
                return true;
            }
            try {
                using (Stream f = FileSystem.Of(path).OpenRead(path)) {
                    byte[] b = new byte[8192];
                    return BinaryBytes(b, f.ReadAtLeast(b, b.Length, false));
                }
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>True when bytes look binary: a zero byte, or many control characters, among the first n (at most 8 KiB).</summary>
        public static bool BinaryBytes(byte[] b, int n) {
            int ctl = 0;
            n = Math.Min(n, 8192);
            for (int i = 0; i < n; i++) {
                if (b[i] == 0) {
                    return true;
                }
                if (b[i] < 32 && b[i] != 9 && b[i] != 10 && b[i] != 13 && b[i] != 12 && b[i] != 26 && b[i] != 27) {
                    ctl++;
                }
            }
            return n > 0 && ctl * 10 > n;
        }

        /// <summary>Opens a file: a binary one (LooksBinary) in a hex view, else nothing happens and the result is null.</summary>
        public HexWindow OpenBinary(string path) {
            string full = Path.GetFullPath(path);
            return FileSystem.Of(full).Exists(full) && LooksBinary(full) ? Open(full) : null;
        }

        /// <summary>Opens a file in a hex view tab (or brings its hex view to the front); null with a message box when it cannot be read.</summary>
        public HexWindow Open(string path) {
            string full = Path.GetFullPath(path);
            if (IsSpecialFile(full)) {
                _app.MessageBox("Hex View", full + " is no regular file (a pipe, a socket or a device).", "O~K~");
                return null;
            }
            for (int i = 0; i < _app.Windows.Count; i++) {
                HexWindow h = _app.Windows[i] as HexWindow;
                if (h != null && h.Box.FileName != null && string.Equals(h.Box.FileName, full, StringComparison.Ordinal)) {
                    _app.Activate(h);
                    return h;
                }
            }
            HexWindow w = new HexWindow(_app);
            try {
                w.Load(full);
            } catch (IOException ex) {
                _app.MessageBox("Hex View", "Cannot read " + full + ":\n" + ex.Message, "O~K~");
                return null;
            } catch (UnauthorizedAccessException ex) {
                _app.MessageBox("Hex View", "Cannot read " + full + ":\n" + ex.Message, "O~K~");
                return null;
            }
            w.TabTitle = Path.GetFileName(full);
            _app.AddWindow(w);
            _app.DockWindow(w, DockSite.Editor, _app.ActiveWindow != null && _app.ActiveWindow.Dock == DockSite.Editor ? _app.EditorGroupOf(_app.ActiveWindow) : 0);
            _app.Activate(w);
            return w;
        }

        /// <summary>
        /// Saves the active hex view (asks for a name when it has none or ask is set); true when the active window is
        /// a hex view, so the program's Save does not save a text instead.
        /// </summary>
        public bool Save(bool ask) {
            HexWindow h = _app.ActiveWindow as HexWindow;
            if (h == null) {
                return false;
            }
            if (ask || h.Box.FileName == null) {
                FileDialogOptions o = new FileDialogOptions();
                o.Mask = "*";
                o.Save = true;
                o.Preset = h.Box.FileName ?? "untitled.bin";
                string f = FileDialog.Ask(_app, "Save Bytes As", o);
                if (f == null) {
                    return true;
                }
                h.Box.FileName = Path.GetFullPath(f);
                h.UpdateTitle();
                h.TabTitle = Path.GetFileName(h.Box.FileName);
            }
            if (h.Current.Save()) {
                _app.Message = "Saved " + h.Box.Data.Count + " bytes to " + h.Box.FileName;
                if (h.Source != null && _app.Windows.Contains(h.Source) && h.Box.FileName == h.Source.Current.FileName) {
                    // the text under the view now has the file's bytes
                    h.Source.Current.SetText(h.Current.BytesText());
                    h.Source.Current.Modified = false;
                }
            }
            return true;
        }

        /// <summary>View &gt; Hex view: the active text as bytes in a hex view in its place; in a hex view back to the text.</summary>
        public void Toggle() {
            HexWindow h = _app.ActiveWindow as HexWindow;
            if (h != null) {
                Back(h);
                return;
            }
            EditorWindow e = _app.ActiveWindow as EditorWindow;
            if (e == null) {
                _app.Message = "Hex view: activate an editor first";
                return;
            }
            if (!_hexWatched) {
                _hexWatched = true;
                _app.Activated += HexGivesWay;
            }
            HexWindow w = new HexWindow(_app);
            w.LoadText(e);
            w.TabTitle = e.TabTitle ?? e.Title;
            // the editor stays open as the tab behind the hex view
            w.Bounds = e.Bounds;
            _app.AddWindow(w);
            if (e.Dock == DockSite.Editor) {
                _app.DockWindow(w, DockSite.Editor, _app.EditorGroupOf(e));
            }
            _app.Activate(w);
        }

        bool _hexWatched;               // HexGivesWay is listening

        /// <summary>The editor behind a hex view was activated: the view goes, so the two never differ.</summary>
        void HexGivesWay(Window front) {
            if (front is not EditorWindow e) {
                return;
            }
            for (int i = _app.Windows.Count - 1; i >= 0; i--) {
                if (i < _app.Windows.Count && _app.Windows[i] is HexWindow h && h.Source == e) {
                    Back(h);
                }
            }
        }

        /// <summary>From a hex view back to text: its editor again (with the changed bytes), or the file opened as text.</summary>
        public void Back(HexWindow h) {
            EditorWindow e = h.Source;
            if (e != null && _app.Windows.Contains(e)) {
                if (h.Box.Modified) {
                    if (h.Box.LosesBytes() && _app.MessageBox("Hex View", "Some bytes are no " + h.Box.SourceEncoding
                            + " text: saving the text would lose them.", "~S~how as Text", "Cancel") != 0) {
                        _app.Activate(h);
                        return;
                    }
                    e.Current.SetText(h.Current.BytesText());
                    e.Current.Modified = true;
                }
                h.Box.Modified = false;
                _app.CloseWindow(h);
                _app.Activate(e);
                return;
            }
            if (h.Box.FileName == null) {
                _app.Message = "These bytes have no file: save them first (Save as)";
                return;
            }
            if (h.Box.Modified) {
                int r = _app.MessageBox("Unsaved Changes", "Save the changes to " + Path.GetFileName(h.Box.FileName) + " before showing it as text?", "~S~ave", "~D~on't Save", "Cancel");
                if (r == 2 || r < 0 || r == 0 && !h.Current.Save()) {
                    return;
                }
                h.Box.Modified = false;
            }
            string f = h.Box.FileName;
            Rect b = h.Bounds;
            DockSite dock = h.Dock;
            int g = dock == DockSite.Editor ? _app.EditorGroupOf(h) : 0;
            EditorWindow t = _newEditor();
            try {
                t.Current.Load(f);
            } catch (IOException ex) {
                _app.MessageBox("Open", "Cannot read " + f + ":\n" + ex.Message, "O~K~");
                return;
            } catch (UnauthorizedAccessException ex) {
                _app.MessageBox("Open", "Cannot read " + f + ":\n" + ex.Message, "O~K~");
                return;
            }
            _app.CloseWindow(h);
            t.TabTitle = Path.GetFileName(f);
            t.Current.Kind = Languages.Guess(f, t.Current.Lines);
            t.Bounds = b;
            _app.AddWindow(t);
            if (dock == DockSite.Editor) {
                _app.DockWindow(t, DockSite.Editor, g);
            }
            _app.Activate(t);
        }
    }
}
