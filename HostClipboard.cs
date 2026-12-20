// The clipboard of the host system, so that text copied in the program can be pasted in other programs and the other way
// round: Windows through the Win32 clipboard (CF_UNICODETEXT), macOS through pbcopy/pbpaste, Linux through
// wl-copy/wl-paste (Wayland) or xclip (X11) when they are installed. Without any of them Get returns null and the
// callers keep to their own clipboard; copies may still reach the terminal through OSC 52 (EditorWindow.ClipboardOut).
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NjTui {

    /// <summary>The clipboard of the host system (Win32, pbcopy/pbpaste, wl-copy/wl-paste or xclip); Get returns null without one.</summary>
    public static class HostClipboard {
        const uint CfUnicodeText = 13;
        const uint GmemMoveable = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool OpenClipboard(IntPtr owner);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetClipboardData(uint format, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr GetClipboardData(uint format);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetConsoleWindow();

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalLock(IntPtr mem);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalUnlock(IntPtr mem);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalFree(IntPtr mem);

        /// <summary>NJTUI_CLIPBOARD=off keeps the program to its own clipboard (tests, or hosts whose clipboard tools hang).</summary>
        static readonly bool Off = Environment.GetEnvironmentVariable("NJTUI_CLIPBOARD") == "off";

        /// <summary>Puts text on the host clipboard; false when there is no host clipboard or it is busy.</summary>
        public static bool Set(string text) {
            if (Off) {
                return false;
            }
            try {
                if (OperatingSystem.IsWindows()) {
                    return WinSet(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
                }
                string[] cmd = Tool(true);
                return cmd != null && Run(cmd[0], cmd[1], text) != null;
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>The text on the host clipboard (lines end in \n), or null when there is none or no host clipboard.</summary>
        public static string Get() {
            if (Off) {
                return null;
            }
            try {
                string s;
                if (OperatingSystem.IsWindows()) {
                    s = WinGet();
                } else {
                    string[] cmd = Tool(false);
                    s = cmd == null ? null : Run(cmd[0], cmd[1], null);
                }
                return s == null ? null : s.Replace("\r\n", "\n");
            } catch (Exception) {
                return null;
            }
        }

        /// <summary>The program and its arguments that copy (set) or paste on this host, or null.</summary>
        static string[] Tool(bool set) {
            if (OperatingSystem.IsMacOS()) {
                return set ? new string[] { "pbcopy", "" } : new string[] { "pbpaste", "" };
            }
            if (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null && OnPath("wl-copy")) {
                return set ? new string[] { "wl-copy", "" } : new string[] { "wl-paste", "--no-newline" };
            }
            if (Environment.GetEnvironmentVariable("DISPLAY") != null && OnPath("xclip")) {
                return set ? new string[] { "xclip", "-selection clipboard" } : new string[] { "xclip", "-selection clipboard -o" };
            }
            return null;
        }

        /// <summary>True when a program of that name is in one of the PATH folders.</summary>
        static bool OnPath(string name) {
            string path = Environment.GetEnvironmentVariable("PATH");
            if (path == null) {
                return false;
            }
            string[] dirs = path.Split(Path.PathSeparator);
            for (int i = 0; i < dirs.Length; i++) {
                if (dirs[i].Length > 0 && File.Exists(Path.Combine(dirs[i], name))) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Runs a clipboard program: writes input to it (set) or reads its output (get); null on failure or after 2 s.</summary>
        static string Run(string file, string args, string input) {
            ProcessStartInfo si = new ProcessStartInfo(file, args);
            si.UseShellExecute = false;
            si.RedirectStandardInput = input != null;
            si.RedirectStandardOutput = input == null;
            si.RedirectStandardError = true;
            si.StandardOutputEncoding = input == null ? Encoding.UTF8 : null;
            using (Process p = Process.Start(si)) {
                string output = "";
                if (input != null) {
                    StreamWriter w = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false));
                    w.Write(input);
                    w.Close();
                } else {
                    output = p.StandardOutput.ReadToEnd();
                }
                if (!p.WaitForExit(2000) || p.ExitCode != 0) {
                    return null;
                }
                return output;
            }
        }

        /// <summary>
        /// Opens the Windows clipboard for the console's window (with no owner EmptyClipboard makes SetClipboardData
        /// fail, see OpenClipboard on learn.microsoft.com), trying again for a moment while another program holds it.
        /// </summary>
        static bool WinOpen() {
            IntPtr owner = GetConsoleWindow();
            for (int i = 0; i < 10; i++) {
                if (OpenClipboard(owner)) {
                    return true;
                }
                System.Threading.Thread.Sleep(20);
            }
            return false;
        }

        /// <summary>Windows: the text as CF_UNICODETEXT (the system owns the memory once SetClipboardData succeeded).</summary>
        static bool WinSet(string text) {
            if (!WinOpen()) {
                return false;
            }
            try {
                EmptyClipboard();
                int bytes = (text.Length + 1) * 2;
                IntPtr mem = GlobalAlloc(GmemMoveable, (UIntPtr)(uint)bytes);
                if (mem == IntPtr.Zero) {
                    return false;
                }
                IntPtr p = GlobalLock(mem);
                if (p == IntPtr.Zero) {
                    GlobalFree(mem);
                    return false;
                }
                char[] chars = (text + "\0").ToCharArray();
                Marshal.Copy(chars, 0, p, chars.Length);
                GlobalUnlock(mem);
                if (SetClipboardData(CfUnicodeText, mem) == IntPtr.Zero) {
                    GlobalFree(mem);
                    return false;
                }
                return true;
            } finally {
                CloseClipboard();
            }
        }

        /// <summary>Windows: the CF_UNICODETEXT on the clipboard, or null.</summary>
        static string WinGet() {
            if (!IsClipboardFormatAvailable(CfUnicodeText) || !WinOpen()) {
                return null;
            }
            try {
                IntPtr mem = GetClipboardData(CfUnicodeText);
                if (mem == IntPtr.Zero) {
                    return null;
                }
                IntPtr p = GlobalLock(mem);
                if (p == IntPtr.Zero) {
                    return null;
                }
                string s = Marshal.PtrToStringUni(p);
                GlobalUnlock(mem);
                return s;
            } finally {
                CloseClipboard();
            }
        }
    }
}
