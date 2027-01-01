// A serial port as a terminal link, without packages: on Windows through the Win32 communications functions
// (CreateFile on \\.\COMn, SetCommState with a DCB, SetCommTimeouts, EscapeCommFunction; Microsoft Learn, "DCB
// structure", "COMMTIMEOUTS structure", "EscapeCommFunction"), on Linux through termios and the modem ioctls of the C
// library (open, tcgetattr/tcsetattr, cfmakeraw, cfsetispeed/cfsetospeed, TIOCMBIS/TIOCMBIC, tcsendbreak; the
// constants of asm-generic/termbits.h and ioctls.h, struct termios of glibc: 60 bytes). Other systems are not supported.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace NjTui {

    /// <summary>The settings of a serial port.</summary>
    public sealed class SerialSettings {
        /// <summary>The port: "COM3" on Windows, "/dev/ttyUSB0" on Linux.</summary>
        public string Port { get; set; } = "";
        /// <summary>Bits per second (one of SerialLink.Bauds).</summary>
        public int Baud { get; set; } = 115200;
        /// <summary>Data bits: 5 to 8.</summary>
        public int DataBits { get; set; } = 8;
        /// <summary>Parity: 'N' none, 'O' odd, 'E' even, 'M' mark, 'S' space.</summary>
        public char Parity { get; set; } = 'N';
        /// <summary>Stop bits: 1, 15 (one and a half, Windows only) or 2.</summary>
        public int StopBits { get; set; } = 1;
        /// <summary>Flow control: "none", "rtscts" (hardware) or "xonxoff" (software).</summary>
        public string Flow { get; set; } = "none";
        /// <summary>DTR on after opening.</summary>
        public bool Dtr { get; set; } = true;
        /// <summary>RTS on after opening (not with rtscts flow, which drives RTS itself).</summary>
        public bool Rts { get; set; } = true;

        /// <summary>The settings in the usual short form: "COM3 115200 8N1".</summary>
        public override string ToString() {
            return Port + " " + Baud + " " + DataBits + Parity + (StopBits == 15 ? "1.5" : StopBits.ToString()) + (Flow == "none" ? "" : " " + Flow);
        }
    }

    /// <summary>A serial port link: Send writes, a thread reads; DTR, RTS and break can be set while it is open.</summary>
    public sealed class SerialLink : ITermSerial, ITermBinary {
        /// <inheritdoc/>
        public void SetBinary(bool on) {
            if (_flow != null) {
                _flow.Binary = on;
            }
        }

        /// <summary>The usual bit rates.</summary>
        public static readonly int[] Bauds = { 300, 600, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600, 1000000, 2000000, 3000000 };

        readonly SerialSettings _s;
        IntPtr _handle = new IntPtr(-1);        // Windows
        int _fd = -1;                           // Linux
        int _closed;
        readonly object _writeLock = new object();
        FlowSender _flow;                       // with xonxoff: writes in the background

        /// <inheritdoc/>
        public string Name { get { return "serial " + _s; } }
        readonly LinkInbox _inbox = new LinkInbox();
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
        /// <summary>The settings the port was opened with.</summary>
        public SerialSettings Settings { get { return _s; } }

        /// <summary>Opens the port with the settings (throws IOException when it cannot).</summary>
        public SerialLink(SerialSettings s) {
            _s = s;
            if (OperatingSystem.IsWindows()) {
                OpenWindows();
            } else if (OperatingSystem.IsLinux()) {
                OpenLinux();
            } else {
                throw new PlatformNotSupportedException("serial ports work on Windows and Linux");
            }
            if (s.Flow == "xonxoff") {
                _flow = new FlowSender(Write, s.Baud);
            }
            Thread t = new Thread(Read);
            t.IsBackground = true;
            t.Name = "serial " + s.Port;
            t.Start();
        }

        /// <summary>The serial ports of this computer (Windows: the registry's SERIALCOMM list; Linux: /dev/ttyS*, ttyUSB*, ttyACM*, ttyAMA*, rfcomm*).</summary>
        public static List<string> Ports() {
            List<string> l = new List<string>();
            try {
                if (OperatingSystem.IsWindows()) {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey("HARDWARE\\DEVICEMAP\\SERIALCOMM")) {
                        if (k != null) {
                            string[] names = k.GetValueNames();
                            for (int i = 0; i < names.Length; i++) {
                                string v = k.GetValue(names[i]) as string;
                                if (v != null && !l.Contains(v)) {
                                    l.Add(v);
                                }
                            }
                        }
                    }
                } else if (Directory.Exists("/dev")) {
                    string[] pats = { "ttyUSB*", "ttyACM*", "ttyAMA*", "rfcomm*", "ttyS*" };
                    for (int p = 0; p < pats.Length; p++) {
                        string[] f = Directory.GetFiles("/dev", pats[p]);
                        Array.Sort(f, NaturalCompare);
                        for (int i = 0; i < f.Length; i++) {
                            l.Add(f[i]);
                        }
                    }
                }
            } catch (Exception) {
            }
            if (OperatingSystem.IsWindows()) {
                l.Sort(NaturalCompare);
            }
            return l;
        }

        /// <summary>Compares names with their numbers as numbers (COM2 before COM10).</summary>
        static int NaturalCompare(string a, string b) {
            int i = 0;
            while (i < a.Length && i < b.Length && !char.IsDigit(a[i]) && a[i] == b[i]) {
                i++;
            }
            int na, nb;
            if (int.TryParse(a.Substring(i), out na) && int.TryParse(b.Substring(i), out nb)) {
                return na.CompareTo(nb);
            }
            return string.CompareOrdinal(a, b);
        }

        // ---- Windows ----

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetCommState(IntPtr h, byte[] dcb);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetCommState(IntPtr h, byte[] dcb);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetCommTimeouts(IntPtr h, uint[] timeouts);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool EscapeCommFunction(IntPtr h, uint func);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, byte[] buf, int n, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, byte[] buf, int n, out int done, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        // Windows wakes a sleeping thread only every 15.6 ms unless a finer timer period is asked for (Microsoft Learn,
        // "timeBeginPeriod function"; since Windows 10 2004 for the asking process alone). Every wait for an answer of a
        // serial device sleeps a millisecond or two, so an open port asks for 1 ms.
        [DllImport("winmm.dll")]
        static extern uint timeBeginPeriod(uint milliseconds);
        [DllImport("winmm.dll")]
        static extern uint timeEndPeriod(uint milliseconds);

        /// <summary>Opens \\.\COMn and sets the DCB and the read timeouts (a read returns at once with what has come).</summary>
        void OpenWindows() {
            string name = _s.Port.StartsWith("\\\\", StringComparison.Ordinal) ? _s.Port : "\\\\.\\" + _s.Port;
            _handle = CreateFileW(name, 0xC0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (_handle == new IntPtr(-1)) {
                throw new IOException(_s.Port + ": cannot open (error " + Marshal.GetLastWin32Error() + ")");
            }
            byte[] dcb = new byte[28];
            BitConverter.GetBytes(28u).CopyTo(dcb, 0);
            if (!GetCommState(_handle, dcb)) {
                Fail("GetCommState");
            }
            BitConverter.GetBytes((uint)_s.Baud).CopyTo(dcb, 4);
            uint flags = 1;                                     // fBinary
            if (_s.Parity != 'N') {
                flags |= 2;                                     // fParity
            }
            if (_s.Flow == "rtscts") {
                flags |= 4;                                     // fOutxCtsFlow
                flags |= 2u << 12;                              // fRtsControl = RTS_CONTROL_HANDSHAKE
            } else if (_s.Rts) {
                flags |= 1u << 12;                              // RTS_CONTROL_ENABLE
            }
            if (_s.Dtr) {
                flags |= 1u << 4;                               // DTR_CONTROL_ENABLE
            }
            BitConverter.GetBytes(flags).CopyTo(dcb, 8);
            BitConverter.GetBytes((ushort)2048).CopyTo(dcb, 14);    // XonLim
            BitConverter.GetBytes((ushort)512).CopyTo(dcb, 16);     // XoffLim
            dcb[18] = (byte)_s.DataBits;
            dcb[19] = (byte)("NOEMS".IndexOf(_s.Parity) < 0 ? 0 : "NOEMS".IndexOf(_s.Parity));
            dcb[20] = (byte)(_s.StopBits == 2 ? 2 : _s.StopBits == 15 ? 1 : 0);
            dcb[21] = 0x11;                                     // XonChar
            dcb[22] = 0x13;                                     // XoffChar
            if (!SetCommState(_handle, dcb)) {
                Fail("SetCommState (" + _s + ")");
            }
            // The handle is synchronous, so Windows runs its calls one after the other (Microsoft Learn, "Synchronous and Overlapped
            // Input and Output"): a read that waits for data would hold back every write, so reads do not wait.
            uint[] to = { 0xFFFFFFFF, 0, 0, 0, 2000 };
            if (!SetCommTimeouts(_handle, to)) {
                Fail("SetCommTimeouts");
            }
            timeBeginPeriod(1);
        }

        /// <summary>Closes the handle and throws with the last error.</summary>
        void Fail(string what) {
            int err = Marshal.GetLastWin32Error();
            CloseHandle(_handle);
            _handle = new IntPtr(-1);
            throw new IOException(_s.Port + ": " + what + " failed (error " + err + ")");
        }

        // ---- Linux ----

        [DllImport("libc", SetLastError = true)]
        static extern int open(string path, int flags);
        [DllImport("libc", SetLastError = true)]
        static extern int close(int fd);
        [DllImport("libc", SetLastError = true)]
        static extern IntPtr read(int fd, byte[] buf, IntPtr n);
        [DllImport("libc", SetLastError = true)]
        static extern IntPtr write(int fd, byte[] buf, IntPtr n);
        [DllImport("libc", SetLastError = true)]
        static extern int tcgetattr(int fd, byte[] termios);
        [DllImport("libc", SetLastError = true)]
        static extern int tcsetattr(int fd, int when, byte[] termios);
        [DllImport("libc")]
        static extern void cfmakeraw(byte[] termios);
        [DllImport("libc")]
        static extern int cfsetispeed(byte[] termios, uint speed);
        [DllImport("libc")]
        static extern int cfsetospeed(byte[] termios, uint speed);
        [DllImport("libc", SetLastError = true)]
        static extern int ioctl(int fd, uint request, ref int arg);
        [DllImport("libc", SetLastError = true)]
        static extern int tcsendbreak(int fd, int duration);
        [DllImport("libc", SetLastError = true)]
        static extern int tcflush(int fd, int queue);

        /// <summary>The termios speed code of a bit rate (asm-generic/termbits.h); 0 when there is none.</summary>
        static uint SpeedCode(int baud) {
            int[] rates = { 50, 75, 110, 134, 150, 200, 300, 600, 1200, 1800, 2400, 4800, 9600, 19200, 38400 };
            for (int i = 0; i < rates.Length; i++) {
                if (rates[i] == baud) {
                    return (uint)(i + 1);
                }
            }
            int[] high = { 57600, 115200, 230400, 460800, 500000, 576000, 921600, 1000000, 1152000, 1500000, 2000000, 2500000, 3000000, 3500000, 4000000 };
            for (int i = 0; i < high.Length; i++) {
                if (high[i] == baud) {
                    return (uint)(0x1001 + i);          // B57600 is 0010001 octal, the rest follow
                }
            }
            return 0;
        }

        /// <summary>Opens the device, makes it raw and sets speed, frame, flow and a 100 ms read timeout.</summary>
        void OpenLinux() {
            uint speed = SpeedCode(_s.Baud);
            if (speed == 0) {
                throw new IOException(_s.Baud + " bit/s is not a termios speed");
            }
            _fd = open(_s.Port, 0x2 | 0x100);           // O_RDWR | O_NOCTTY
            if (_fd < 0) {
                throw new IOException(_s.Port + ": cannot open (errno " + Marshal.GetLastWin32Error() + ")");
            }
            byte[] t = new byte[60];
            if (tcgetattr(_fd, t) != 0) {
                LinuxFail("tcgetattr");
            }
            cfmakeraw(t);
            uint iflag = BitConverter.ToUInt32(t, 0);
            uint cflag = BitConverter.ToUInt32(t, 8);
            cflag &= ~(0x30u | 0x40u | 0x100u | 0x200u | 0x40000000u | 0x80000000u);     // CSIZE CSTOPB PARENB PARODD CMSPAR CRTSCTS
            cflag |= 0x80u | 0x800u;                                                    // CREAD CLOCAL
            cflag |= _s.DataBits == 5 ? 0u : _s.DataBits == 6 ? 0x10u : _s.DataBits == 7 ? 0x20u : 0x30u;
            if (_s.StopBits == 2) {
                cflag |= 0x40u;
            }
            if (_s.Parity != 'N') {
                cflag |= 0x100u;
                if (_s.Parity == 'O' || _s.Parity == 'M') {
                    cflag |= 0x200u;
                }
                if (_s.Parity == 'M' || _s.Parity == 'S') {
                    cflag |= 0x40000000u;
                }
                iflag |= 0x10u;                                                         // INPCK
            }
            iflag &= ~(0x400u | 0x800u | 0x1000u);                                      // IXON IXANY IXOFF
            if (_s.Flow == "rtscts") {
                cflag |= 0x80000000u;
            }
            BitConverter.GetBytes(iflag).CopyTo(t, 0);
            BitConverter.GetBytes(cflag).CopyTo(t, 8);
            t[17 + 6] = 0;                              // VMIN
            t[17 + 5] = 1;                              // VTIME: 0.1 s
            cfsetispeed(t, speed);
            cfsetospeed(t, speed);
            if (tcsetattr(_fd, 0, t) != 0) {
                LinuxFail("tcsetattr (" + _s + ")");
            }
            tcflush(_fd, 2);
            SetLine(0x002, _s.Dtr);                     // TIOCM_DTR
            if (_s.Flow != "rtscts") {
                SetLine(0x004, _s.Rts);                 // TIOCM_RTS
            }
        }

        /// <summary>Closes the descriptor and throws with errno.</summary>
        void LinuxFail(string what) {
            int err = Marshal.GetLastWin32Error();
            close(_fd);
            _fd = -1;
            throw new IOException(_s.Port + ": " + what + " failed (errno " + err + ")");
        }

        /// <summary>Linux: sets or clears a modem line with TIOCMBIS/TIOCMBIC (a pseudo terminal has none: ignored).</summary>
        void SetLine(int bit, bool on) {
            int b = bit;
            ioctl(_fd, on ? 0x5416u : 0x5417u, ref b);
        }

        // ---- both ----

        /// <summary>The reading thread: passes on what arrives until the port is closed or fails.</summary>
        void Read() {
            byte[] buf = new byte[4096];
            string why = "closed";
            while (Volatile.Read(ref _closed) == 0) {
                int n;
                if (OperatingSystem.IsWindows()) {
                    if (!ReadFile(_handle, buf, buf.Length, out n, IntPtr.Zero)) {
                        why = "read failed (error " + Marshal.GetLastWin32Error() + ")";
                        break;
                    }
                    if (n == 0) {
                        Thread.Sleep(1);
                    }
                } else {
                    n = (int)read(_fd, buf, new IntPtr(buf.Length));
                    if (n < 0) {
                        int err = Marshal.GetLastWin32Error();
                        if (err == 4 || err == 11) {    // EINTR, EAGAIN
                            continue;
                        }
                        why = "read failed (errno " + err + ")";
                        break;
                    }
                }
                if (_flow != null && n > 0) {
                    n = _flow.Filter(buf, n);           // XON/XOFF here: not every driver does it (ST-LINK on usbser)
                }
                if (n > 0) {
                    byte[] got = new byte[n];
                    Array.Copy(buf, got, n);
                    _inbox.Deliver(got);
                }
            }
            End(why);
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
            if (_flow != null) {
                _flow.Add(data);
            } else {
                Write(data);
            }
        }

        /// <summary>Writes bytes to the port now.</summary>
        void Write(byte[] data) {
            lock (_writeLock) {
                int off = 0;
                while (off < data.Length && Volatile.Read(ref _closed) == 0) {
                    byte[] part = off == 0 ? data : new byte[data.Length - off];
                    if (off > 0) {
                        Array.Copy(data, off, part, 0, part.Length);
                    }
                    int done;
                    if (OperatingSystem.IsWindows()) {
                        if (!WriteFile(_handle, part, part.Length, out done, IntPtr.Zero)) {
                            End("write failed (error " + Marshal.GetLastWin32Error() + ")");
                            return;
                        }
                    } else {
                        done = (int)write(_fd, part, new IntPtr(part.Length));
                        if (done < 0) {
                            int err = Marshal.GetLastWin32Error();
                            if (err == 4 || err == 11) {
                                Thread.Sleep(1);
                                continue;
                            }
                            End("write failed (errno " + err + ")");
                            return;
                        }
                    }
                    off += done;
                }
            }
        }

        /// <summary>Sets the DTR line.</summary>
        public void SetDtr(bool on) {
            _s.Dtr = on;
            if (OperatingSystem.IsWindows()) {
                EscapeCommFunction(_handle, on ? 5u : 6u);      // SETDTR, CLRDTR
            } else {
                SetLine(0x002, on);
            }
        }

        /// <summary>Sets the RTS line (has no effect with rtscts flow control).</summary>
        public void SetRts(bool on) {
            _s.Rts = on;
            if (_s.Flow == "rtscts") {
                return;
            }
            if (OperatingSystem.IsWindows()) {
                EscapeCommFunction(_handle, on ? 3u : 4u);      // SETRTS, CLRRTS
            } else {
                SetLine(0x004, on);
            }
        }

        /// <summary>Changes the bit rate of the open port; DTR and RTS stay as they are.</summary>
        public void SetBaud(int baud) {
            if (OperatingSystem.IsWindows()) {
                byte[] dcb = new byte[28];
                BitConverter.GetBytes(28u).CopyTo(dcb, 0);
                if (!GetCommState(_handle, dcb)) {
                    throw new IOException(_s.Port + ": GetCommState failed (error " + Marshal.GetLastWin32Error() + ")");
                }
                BitConverter.GetBytes((uint)baud).CopyTo(dcb, 4);
                // EscapeCommFunction does not change the DCB: its DTR and RTS fields say what the lines were at the open
                uint flags = BitConverter.ToUInt32(dcb, 8) & ~((3u << 4) | (3u << 12));
                if (_s.Flow == "rtscts") {
                    flags |= 2u << 12;
                } else if (_s.Rts) {
                    flags |= 1u << 12;
                }
                if (_s.Dtr) {
                    flags |= 1u << 4;
                }
                BitConverter.GetBytes(flags).CopyTo(dcb, 8);
                if (!SetCommState(_handle, dcb)) {
                    throw new IOException(_s.Port + ": " + baud + " bit/s not set (error " + Marshal.GetLastWin32Error() + ")");
                }
            } else {
                uint speed = SpeedCode(baud);
                byte[] t = new byte[60];
                if (speed == 0 || tcgetattr(_fd, t) != 0) {
                    throw new IOException(_s.Port + ": " + baud + " bit/s not set");
                }
                cfsetispeed(t, speed);
                cfsetospeed(t, speed);
                if (tcsetattr(_fd, 1, t) != 0) {        // TCSADRAIN: what is queued goes out at the old speed
                    throw new IOException(_s.Port + ": " + baud + " bit/s not set (errno " + Marshal.GetLastWin32Error() + ")");
                }
            }
            _s.Baud = baud;
            _flow?.SetBaud(baud);
        }

        /// <summary>Sends a break (the line held at space for about a quarter second).</summary>
        public void SendBreak() {
            if (OperatingSystem.IsWindows()) {
                EscapeCommFunction(_handle, 8u);                // SETBREAK
                Thread.Sleep(250);
                EscapeCommFunction(_handle, 9u);                // CLRBREAK
            } else {
                tcsendbreak(_fd, 0);
            }
        }

        /// <summary>Closes the port once and reports the reason.</summary>
        void End(string why) {
            if (Interlocked.Exchange(ref _closed, 1) != 0) {
                return;
            }
            if (_flow != null) {
                _flow.Close();
                if (!OperatingSystem.IsWindows()) {
                    tcflush(_fd, 1);                    // TCOFLUSH: a write that XOFF holds back returns
                }
            }
            lock (_writeLock) {
                if (OperatingSystem.IsWindows()) {
                    CloseHandle(_handle);
                    timeEndPeriod(1);
                } else if (_fd >= 0) {
                    close(_fd);
                }
            }
            _inbox.End(why);
        }

        /// <inheritdoc/>
        public void Close() {
            End("closed");
        }
    }
}
