// A program in a pseudo terminal, as a terminal link: it sees a real terminal (line editing, colours, full-screen
// programs, ssh asking for a password) of the window's size. Windows: a pseudoconsole (CreatePseudoConsole,
// ResizePseudoConsole, ClosePseudoConsole; Microsoft Learn, "Creating a Pseudoconsole session", Windows 10 1809 and
// later). Linux: posix_openpt, grantpt, unlockpt, ptsname_r, TIOCSWINSZ (0x5414), and the program started by
// "setsid -c" (util-linux) on the pseudo terminal so that it is its controlling terminal.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NjTui {

    /// <summary>A program in a pseudo terminal (a shell, ssh, a full-screen program).</summary>
    public sealed class PtyLink : ITermLink, ITermSize {
        readonly string _name;
        readonly LinkInbox _inbox = new LinkInbox();
        int _closed;
        int _cols, _rows;
        // Windows
        IntPtr _hpc = IntPtr.Zero;
        IntPtr _process = IntPtr.Zero;
        FileStream _toConsole;
        FileStream _fromConsole;
        // Linux
        int _master = -1;
        Process _proc;

        /// <inheritdoc/>
        public string Name { get { return _name; } }
        /// <inheritdoc/>
        public Action<byte[]> Received {
            get { return _inbox.Received; }
            set { _inbox.Received = value; }
        }
        /// <inheritdoc/>
        public Action<string> Closed {
            get { return _inbox.Closed; }
            set { _inbox.Closed = value; }
        }

        /// <summary>The shell of the system: %COMSPEC% (cmd.exe) on Windows, $SHELL (/bin/sh) elsewhere.</summary>
        public static string DefaultShell() {
            if (OperatingSystem.IsWindows()) {
                return Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe";
            }
            return Environment.GetEnvironmentVariable("SHELL") ?? "/bin/sh";
        }

        /// <summary>
        /// The command line of a Linux shell: on Windows wsl.exe (with -d DISTRIBUTION unless it is empty; WSL must be
        /// installed), elsewhere DefaultShell().
        /// </summary>
        public static string LinuxShell(string distribution) {
            if (!OperatingSystem.IsWindows()) {
                return DefaultShell();
            }
            string d = (distribution ?? "").Trim();
            return d.Length == 0 ? "wsl.exe" : "wsl.exe -d \"" + d.Replace("\"", "") + "\"";
        }

        /// <summary>The WSL distributions of this computer (wsl.exe -l -q; UTF-16 output); empty elsewhere or without WSL.</summary>
        public static List<string> WslDistributions() {
            List<string> l = new List<string>();
            if (!OperatingSystem.IsWindows() || CommandWindow.NoProcesses) {
                return l;
            }
            try {
                ProcessStartInfo si = new ProcessStartInfo("wsl.exe", "-l -q");
                si.UseShellExecute = false;
                si.RedirectStandardOutput = true;
                si.RedirectStandardError = true;
                si.CreateNoWindow = true;
                si.StandardOutputEncoding = System.Text.Encoding.Unicode;
                using (Process p = Process.Start(si)) {
                    string text = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    string[] lines = text.Replace("\r", "").Split('\n');
                    for (int i = 0; i < lines.Length; i++) {
                        string n = lines[i].Trim('\0', ' ');
                        if (n.Length > 0) {
                            l.Add(n);
                        }
                    }
                }
            } catch (Exception) {
            }
            return l;
        }

        /// <summary>Starts a command line in a pseudo terminal of a size, in a folder; type sets TERM on Linux.</summary>
        public PtyLink(string command, string folder, int cols, int rows, string type) {
            _name = "pty " + command;
            _cols = Math.Max(2, cols);
            _rows = Math.Max(1, rows);
            folder = folder ?? Directory.GetCurrentDirectory();
            if (OperatingSystem.IsWindows()) {
                StartWindows(command, folder);
            } else if (OperatingSystem.IsLinux()) {
                StartLinux(command, folder, type);
            } else {
                throw new PlatformNotSupportedException("pseudo terminals work on Windows and Linux");
            }
        }

        // ---- Windows ----

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct StartupInfoEx {
            public int cb;
            public IntPtr lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
            public IntPtr lpAttributeList;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInformation {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr sa, int size);
        [DllImport("kernel32.dll")]
        static extern int CreatePseudoConsole(int size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr hpc);
        [DllImport("kernel32.dll")]
        static extern int ResizePseudoConsole(IntPtr hpc, int size);
        [DllImport("kernel32.dll")]
        static extern void ClosePseudoConsole(IntPtr hpc);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returnSize);
        [DllImport("kernel32.dll")]
        static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref StartupInfoEx si, out ProcessInformation pi);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetExitCodeProcess(IntPtr h, out uint code);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        /// <summary>A COORD packed in an int: columns low, rows high.</summary>
        static int Coord(int cols, int rows) {
            return (cols & 0xFFFF) | (rows << 16);
        }

        /// <summary>Creates the pseudoconsole and starts the command in it.</summary>
        void StartWindows(string command, string folder) {
            SafeFileHandle inRead, inWrite, outRead, outWrite;
            if (!CreatePipe(out inRead, out inWrite, IntPtr.Zero, 0) || !CreatePipe(out outRead, out outWrite, IntPtr.Zero, 0)) {
                throw new IOException("CreatePipe failed (error " + Marshal.GetLastWin32Error() + ")");
            }
            int hr = CreatePseudoConsole(Coord(_cols, _rows), inRead, outWrite, 0, out _hpc);
            inRead.Dispose();
            outWrite.Dispose();
            if (hr != 0) {
                throw new IOException("CreatePseudoConsole failed (0x" + hr.ToString("X8") + "; Windows 10 1809 or later is needed)");
            }
            IntPtr size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            IntPtr list = Marshal.AllocHGlobal(size);
            try {
                if (!InitializeProcThreadAttributeList(list, 1, 0, ref size)) {
                    throw new IOException("InitializeProcThreadAttributeList failed");
                }
                if (!UpdateProcThreadAttribute(list, 0, new IntPtr(0x00020016), _hpc, new IntPtr(IntPtr.Size), IntPtr.Zero, IntPtr.Zero)) {
                    throw new IOException("UpdateProcThreadAttribute failed (error " + Marshal.GetLastWin32Error() + ")");
                }
                StartupInfoEx si = new StartupInfoEx();
                si.cb = Marshal.SizeOf(typeof(StartupInfoEx));
                si.dwFlags = 0x100;                     // STARTF_USESTDHANDLES with none: the program takes the pseudoconsole, not our handles
                si.lpAttributeList = list;
                ProcessInformation pi;
                if (!CreateProcessW(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0x00080000, IntPtr.Zero, folder, ref si, out pi)) {
                    int err = Marshal.GetLastWin32Error();
                    ClosePseudoConsole(_hpc);
                    _hpc = IntPtr.Zero;
                    throw new IOException("cannot start " + command + " (error " + err + ")");
                }
                CloseHandle(pi.hThread);
                _process = pi.hProcess;
            } finally {
                DeleteProcThreadAttributeList(list);
                Marshal.FreeHGlobal(list);
            }
            _toConsole = new FileStream(inWrite, FileAccess.Write);
            _fromConsole = new FileStream(outRead, FileAccess.Read);
            Thread reader = new Thread(delegate() {
                byte[] buf = new byte[4096];
                try {
                    while (true) {
                        int n = _fromConsole.Read(buf, 0, buf.Length);
                        if (n <= 0) {
                            break;
                        }
                        byte[] got = new byte[n];
                        Array.Copy(buf, got, n);
                        _inbox.Deliver(got);
                    }
                } catch (Exception) {
                }
            });
            reader.IsBackground = true;
            reader.Start();
            Thread waiter = new Thread(delegate() {
                WaitForSingleObject(_process, 0xFFFFFFFF);
                uint code;
                string why = GetExitCodeProcess(_process, out code) ? "program ended with exit code " + code : "program ended";
                Thread.Sleep(100);                      // the last output is still on its way through the pseudoconsole
                End(why);
            });
            waiter.IsBackground = true;
            waiter.Start();
        }

        // ---- Linux ----

        [DllImport("libc", SetLastError = true)]
        static extern int posix_openpt(int flags);
        [DllImport("libc", SetLastError = true)]
        static extern int grantpt(int fd);
        [DllImport("libc", SetLastError = true)]
        static extern int unlockpt(int fd);
        [DllImport("libc", SetLastError = true)]
        static extern int ptsname_r(int fd, byte[] buf, IntPtr len);
        [DllImport("libc", SetLastError = true)]
        static extern int ioctl(int fd, uint request, byte[] arg);
        [DllImport("libc", SetLastError = true)]
        static extern int poll(byte[] fds, uint n, int timeout);
        [DllImport("libc", SetLastError = true)]
        static extern IntPtr read(int fd, byte[] buf, IntPtr n);
        [DllImport("libc", SetLastError = true)]
        static extern IntPtr write(int fd, byte[] buf, IntPtr n);
        [DllImport("libc", SetLastError = true)]
        static extern int close(int fd);
        [DllImport("libc", SetLastError = true)]
        static extern int kill(int pid, int sig);

        /// <summary>TIOCSWINSZ: the size the program sees (and SIGWINCH to it).</summary>
        void SetWinSize() {
            byte[] ws = new byte[8];
            BitConverter.GetBytes((ushort)_rows).CopyTo(ws, 0);
            BitConverter.GetBytes((ushort)_cols).CopyTo(ws, 2);
            ioctl(_master, 0x5414, ws);
        }

        /// <summary>Opens a pseudo terminal and starts the command on its other side as the session's terminal.</summary>
        void StartLinux(string command, string folder, string type) {
            _master = posix_openpt(0x2 | 0x100);        // O_RDWR | O_NOCTTY
            if (_master < 0 || grantpt(_master) != 0 || unlockpt(_master) != 0) {
                throw new IOException("posix_openpt failed (errno " + Marshal.GetLastWin32Error() + ")");
            }
            byte[] nb = new byte[128];
            if (ptsname_r(_master, nb, new IntPtr(nb.Length)) != 0) {
                throw new IOException("ptsname_r failed");
            }
            int len = Array.IndexOf(nb, (byte)0);
            string slave = Encoding.ASCII.GetString(nb, 0, len < 0 ? nb.Length : len);
            SetWinSize();
            ProcessStartInfo si = new ProcessStartInfo("/bin/sh");
            si.ArgumentList.Add("-c");
            bool setsid = File.Exists("/usr/bin/setsid") || File.Exists("/bin/setsid");
            si.ArgumentList.Add((setsid ? "exec setsid -c /bin/sh -c \"$1\"" : "exec /bin/sh -c \"$1\"") + " <\"$0\" >\"$0\" 2>&1");
            si.ArgumentList.Add(slave);
            si.ArgumentList.Add(command);
            si.WorkingDirectory = folder;
            si.UseShellExecute = false;
            si.RedirectStandardInput = true;            // the program's own handles stay away from our terminal
            si.RedirectStandardOutput = true;
            si.RedirectStandardError = true;
            si.Environment["TERM"] = string.IsNullOrEmpty(type) ? "vt100" : type;
            si.Environment["COLUMNS"] = _cols.ToString();
            si.Environment["LINES"] = _rows.ToString();
            _proc = Process.Start(si);
            Thread reader = new Thread(ReadLinux);
            reader.IsBackground = true;
            reader.Start();
        }

        /// <summary>Reads the master side (poll with a timeout, so that Close ends it) until the program closes its side.</summary>
        void ReadLinux() {
            byte[] buf = new byte[4096];
            byte[] pfd = new byte[8];
            string why = "program ended";
            while (Volatile.Read(ref _closed) == 0) {
                BitConverter.GetBytes(_master).CopyTo(pfd, 0);
                BitConverter.GetBytes((short)1).CopyTo(pfd, 4);    // POLLIN
                pfd[6] = 0;
                pfd[7] = 0;
                int r = poll(pfd, 1, 100);
                if (r == 0) {
                    continue;
                }
                if (r < 0) {
                    if (Marshal.GetLastWin32Error() == 4) {
                        continue;
                    }
                    break;
                }
                int n = (int)read(_master, buf, new IntPtr(buf.Length));
                if (n <= 0) {
                    break;                              // EIO: no program holds the other side any more
                }
                byte[] got = new byte[n];
                Array.Copy(buf, got, n);
                _inbox.Deliver(got);
            }
            try {
                if (_proc != null && _proc.WaitForExit(1000)) {
                    why = "program ended with exit code " + _proc.ExitCode;
                }
            } catch (Exception) {
            }
            End(why);
        }

        // ---- both ----

        /// <inheritdoc/>
        public void SetSize(int cols, int rows, string type) {
            cols = Math.Max(2, cols);
            rows = Math.Max(1, rows);
            if (cols == _cols && rows == _rows || Volatile.Read(ref _closed) != 0) {
                return;
            }
            _cols = cols;
            _rows = rows;
            if (OperatingSystem.IsWindows()) {
                if (_hpc != IntPtr.Zero) {
                    ResizePseudoConsole(_hpc, Coord(cols, rows));
                }
            } else if (_master >= 0) {
                SetWinSize();
            }
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
            if (Volatile.Read(ref _closed) != 0) {
                return;
            }
            try {
                if (OperatingSystem.IsWindows()) {
                    _toConsole.Write(data, 0, data.Length);
                    _toConsole.Flush();
                } else {
                    int off = 0;
                    while (off < data.Length) {
                        byte[] part = new byte[data.Length - off];
                        Array.Copy(data, off, part, 0, part.Length);
                        int n = (int)write(_master, part, new IntPtr(part.Length));
                        if (n <= 0) {
                            break;
                        }
                        off += n;
                    }
                }
            } catch (Exception ex) {
                End(ex.Message);
            }
        }

        /// <summary>Ends the program and frees the pseudo terminal once; reports the reason.</summary>
        void End(string why) {
            if (Interlocked.Exchange(ref _closed, 1) != 0) {
                return;
            }
            if (OperatingSystem.IsWindows()) {
                if (_hpc != IntPtr.Zero) {
                    ClosePseudoConsole(_hpc);
                    _hpc = IntPtr.Zero;
                }
                if (_process != IntPtr.Zero) {
                    TerminateProcess(_process, 1);
                    CloseHandle(_process);
                    _process = IntPtr.Zero;
                }
                try {
                    _toConsole.Dispose();
                    _fromConsole.Dispose();
                } catch (Exception) {
                }
            } else {
                try {
                    if (_proc != null && !_proc.HasExited) {
                        kill(-_proc.Id, 1);             // SIGHUP to the program's session
                        kill(_proc.Id, 1);
                    }
                } catch (Exception) {
                }
                Thread.Sleep(150);                      // the reader leaves its poll before the descriptor goes
                close(_master);
                _master = -1;
            }
            _inbox.End(why);
        }

        /// <inheritdoc/>
        public void Close() {
            End("closed");
        }
    }
}
