// Data links of the terminal window (TermWindow): a link sends bytes to a host and reports the bytes it receives on
// its own thread. Built in: a loopback (what is sent comes back), a raw TCP connection, Telnet (RFC 854 with the
// options ECHO RFC 857, SUPPRESS-GO-AHEAD RFC 858, TERMINAL-TYPE RFC 1091 and NAWS RFC 1073), a program on pipes
// (ProcessLink), a program in a pseudo terminal (PtyLink) and a serial port (SerialLink). A program supplies its own
// (a simulator's UART) by implementing ITermLink; a link that wants the window size implements ITermSize.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace NjTui {

    /// <summary>A byte link to a host for TermWindow.</summary>
    public interface ITermLink {
        /// <summary>What the link connects to, for the status bar ("loopback", "tcp localhost:23").</summary>
        string Name { get; }
        /// <summary>Sends bytes to the host.</summary>
        void Send(byte[] data);
        /// <summary>Set by the window: called with received bytes (on any thread).</summary>
        Action<byte[]> Received { get; set; }
        /// <summary>Set by the window: called once when the link ends, with the reason (on any thread).</summary>
        Action<string> Closed { get; set; }
        /// <summary>Ends the link.</summary>
        void Close();
    }

    /// <summary>A link that learns the terminal's size and type (Telnet NAWS and TERMINAL-TYPE, a pseudo terminal).</summary>
    public interface ITermSize {
        /// <summary>The terminal has this many columns and rows; type is the emulation ("xterm", "vt100", ...).</summary>
        void SetSize(int cols, int rows, string type);
    }

    /// <summary>Holds what a link receives (and its end) until the window has set its handlers, then passes it on.</summary>
    sealed class LinkInbox {
        readonly object _lock = new object();
        Action<byte[]> _received;
        Action<string> _closed;
        List<byte[]> _early = new List<byte[]>();
        string _endWhy;
        bool _ended;

        /// <summary>The handler of received bytes; setting it delivers what came before.</summary>
        public Action<byte[]> Received {
            get { return _received; }
            set {
                List<byte[]> early;
                lock (_lock) {
                    _received = value;
                    early = value != null ? _early : null;
                    if (early != null) {
                        _early = new List<byte[]>();
                    }
                }
                if (early != null) {
                    for (int i = 0; i < early.Count; i++) {
                        value(early[i]);
                    }
                }
            }
        }

        /// <summary>The handler of the end; setting it reports an end that came before.</summary>
        public Action<string> Closed {
            get { return _closed; }
            set {
                string why = null;
                lock (_lock) {
                    _closed = value;
                    if (value != null && _ended && _endWhy != null) {
                        why = _endWhy;
                        _endWhy = null;
                    }
                }
                if (why != null) {
                    value(why);
                }
            }
        }

        /// <summary>Passes received bytes on, or keeps them (at most 1000 parts) until there is a handler.</summary>
        public void Deliver(byte[] data) {
            Action<byte[]> r;
            lock (_lock) {
                r = _received;
                if (r == null) {
                    if (_early.Count < 1000) {
                        _early.Add(data);
                    }
                    return;
                }
            }
            r(data);
        }

        /// <summary>Reports the end once, or keeps it until there is a handler.</summary>
        public void End(string why) {
            Action<string> c;
            lock (_lock) {
                if (_ended) {
                    return;
                }
                _ended = true;
                c = _closed;
                if (c == null) {
                    _endWhy = why;
                    return;
                }
            }
            c(why);
        }
    }

    /// <summary>A link that sends every byte back (a test, or a modem in local echo).</summary>
    public sealed class LoopbackLink : ITermLink {
        /// <inheritdoc/>
        public string Name { get { return "loopback"; } }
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

        /// <inheritdoc/>
        public void Send(byte[] data) {
            Action<byte[]> r = Received;
            if (r != null) {
                r((byte[])data.Clone());
            }
        }

        /// <inheritdoc/>
        public void Close() {
            Action<string> c = Closed;
            Closed = null;
            if (c != null) {
                c("closed");
            }
        }
    }

    /// <summary>Sends from a thread of its own, in small pieces, so that a host that holds the sender back (XON/XOFF) does not block the window.</summary>
    sealed class FlowSender {
        const int Piece = 16;                   // bytes per write: what is still on the way when the host says stop
        readonly Queue<byte[]> _queue = new Queue<byte[]>();
        readonly Action<byte[]> _write;
        bool _stopped, _closed;

        /// <summary>Starts the writing thread.</summary>
        public FlowSender(Action<byte[]> write) {
            _write = write;
            Thread t = new Thread(Run);
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>Queues bytes to be sent.</summary>
        public void Add(byte[] data) {
            lock (_queue) {
                for (int at = 0; at < data.Length; at += Piece) {
                    byte[] part = new byte[Math.Min(Piece, data.Length - at)];
                    Array.Copy(data, at, part, 0, part.Length);
                    _queue.Enqueue(part);
                }
                Monitor.PulseAll(_queue);
            }
        }

        /// <summary>True: XOFF has come, nothing more is written until it is set to false (XON).</summary>
        public bool Stopped {
            set {
                lock (_queue) {
                    _stopped = value;
                    Monitor.PulseAll(_queue);
                }
            }
        }

        /// <summary>Ends the thread; what still waits is dropped.</summary>
        public void Close() {
            lock (_queue) {
                _closed = true;
                Monitor.PulseAll(_queue);
            }
        }

        /// <summary>The writing thread.</summary>
        void Run() {
            while (true) {
                byte[] part;
                lock (_queue) {
                    while (!_closed && (_stopped || _queue.Count == 0)) {
                        Monitor.Wait(_queue);
                    }
                    if (_closed) {
                        return;
                    }
                    part = _queue.Dequeue();
                }
                _write(part);
            }
        }
    }

    /// <summary>A raw TCP connection (no Telnet negotiation).</summary>
    public sealed class TcpLink : ITermLink {
        readonly TcpClient _client;
        readonly NetworkStream _stream;
        readonly string _name;
        int _closed;
        readonly FlowSender _flow;              // software flow control; null without it

        /// <inheritdoc/>
        public string Name { get { return _name; } }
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

        /// <summary>Connects (throws when the host does not answer within the timeout).</summary>
        public TcpLink(string host, int port, int timeoutMs) : this(host, port, timeoutMs, false) {
        }

        /// <summary>Connects; with xonxoff the link obeys XOFF and XON of the host and does not pass them on.</summary>
        public TcpLink(string host, int port, int timeoutMs, bool xonxoff) {
            _name = "tcp " + host + ":" + port;
            _client = new TcpClient();
            if (!_client.ConnectAsync(host, port).Wait(timeoutMs)) {
                _client.Dispose();
                throw new IOException("no answer from " + host + ":" + port);
            }
            _client.NoDelay = true;
            _stream = _client.GetStream();
            if (xonxoff) {
                _flow = new FlowSender(Write);
            }
            Thread t = new Thread(Read);
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>The reading thread.</summary>
        void Read() {
            byte[] buf = new byte[4096];
            string why = "closed by the host";
            try {
                while (true) {
                    int n = _stream.Read(buf, 0, buf.Length);
                    if (n <= 0) {
                        break;
                    }
                    if (_flow != null) {
                        int kept = 0;
                        for (int i = 0; i < n; i++) {
                            if (buf[i] == 0x11 || buf[i] == 0x13) {
                                _flow.Stopped = buf[i] == 0x13;
                            } else {
                                buf[kept++] = buf[i];
                            }
                        }
                        n = kept;
                        if (n == 0) {
                            continue;
                        }
                    }
                    byte[] got = new byte[n];
                    Array.Copy(buf, got, n);
                    _inbox.Deliver(got);
                }
            } catch (Exception ex) {
                why = ex.Message;
            }
            End(why);
        }

        /// <summary>Reports the end once.</summary>
        void End(string why) {
            if (Interlocked.Exchange(ref _closed, 1) != 0) {
                return;
            }
            if (_flow != null) {
                _flow.Close();
            }
            _client.Dispose();
            _inbox.End(why);
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
            if (_flow != null) {
                _flow.Add(data);
            } else {
                Write(data);
            }
        }

        /// <summary>Writes bytes to the connection now.</summary>
        void Write(byte[] data) {
            try {
                _stream.Write(data, 0, data.Length);
            } catch (Exception ex) {
                End(ex.Message);
            }
        }

        /// <inheritdoc/>
        public void Close() {
            End("closed");
        }
    }

    /// <summary>A program whose standard input is what is sent and whose standard output and error come back (no pseudo terminal).</summary>
    public sealed class ProcessLink : ITermLink {
        readonly Process _proc;
        readonly string _name;
        int _closed;
        int _readers = 2;

        /// <inheritdoc/>
        public string Name { get { return _name; } }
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

        /// <summary>Starts a command line (sh -c on Unix, cmd /c on Windows) in a folder.</summary>
        public ProcessLink(string command, string folder) {
            _name = "program " + command;
            ProcessStartInfo si = new ProcessStartInfo();
            if (OperatingSystem.IsWindows()) {
                si.FileName = "cmd.exe";
                si.ArgumentList.Add("/c");
            } else {
                si.FileName = "/bin/sh";
                si.ArgumentList.Add("-c");
            }
            si.ArgumentList.Add(command);
            si.WorkingDirectory = folder ?? Directory.GetCurrentDirectory();
            si.UseShellExecute = false;
            si.RedirectStandardInput = true;
            si.RedirectStandardOutput = true;
            si.RedirectStandardError = true;
            si.CreateNoWindow = true;
            _proc = Process.Start(si);
            StartReader(_proc.StandardOutput.BaseStream);
            StartReader(_proc.StandardError.BaseStream);
        }

        /// <summary>A thread that passes a stream on until it ends.</summary>
        void StartReader(Stream s) {
            Thread t = new Thread(delegate() {
                byte[] buf = new byte[4096];
                try {
                    while (true) {
                        int n = s.Read(buf, 0, buf.Length);
                        if (n <= 0) {
                            break;
                        }
                        byte[] got = new byte[n];
                        Array.Copy(buf, got, n);
                        _inbox.Deliver(got);
                    }
                } catch (Exception) {
                }
                if (Interlocked.Decrement(ref _readers) == 0) {
                    string why = "program ended";
                    try {
                        _proc.WaitForExit(1000);
                        why = "program ended with exit code " + _proc.ExitCode;
                    } catch (Exception) {
                    }
                    End(why);
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>Reports the end once.</summary>
        void End(string why) {
            if (Interlocked.Exchange(ref _closed, 1) != 0) {
                return;
            }
            _inbox.End(why);
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
            try {
                Stream s = _proc.StandardInput.BaseStream;
                s.Write(data, 0, data.Length);
                s.Flush();
            } catch (Exception ex) {
                End(ex.Message);
            }
        }

        /// <inheritdoc/>
        public void Close() {
            try {
                if (!_proc.HasExited) {
                    _proc.Kill(true);
                }
            } catch (Exception) {
            }
            End("closed");
        }
    }

    /// <summary>
    /// A Telnet connection: commands from the host are answered (we take ECHO and SUPPRESS-GO-AHEAD from it, offer
    /// TERMINAL-TYPE and NAWS, refuse the rest), data bytes 255 are doubled, a lone CR goes out as CR NUL (RFC 854).
    /// </summary>
    public sealed class TelnetLink : ITermLink, ITermSize {
        const byte IAC = 255, DONT = 254, DO = 253, WONT = 252, WILL = 251, SB = 250, SE = 240;
        const byte ECHO = 1, SGA = 3, TTYPE = 24, NAWS = 31;
        readonly TcpLink _tcp;
        int _state;                     // 0 data, 1 after IAC, 2 after IAC verb, 3 in SB, 4 IAC in SB
        byte _verb;
        readonly List<byte> _sb = new List<byte>();
        bool _naws;
        int _cols = 80, _rows = 24;
        string _type = "VT100";

        /// <inheritdoc/>
        public string Name { get { return "telnet" + _tcp.Name.Substring(3); } }
        readonly LinkInbox _inbox = new LinkInbox();
        /// <inheritdoc/>
        public Action<byte[]> Received {
            get { return _inbox.Received; }
            set { _inbox.Received = value; }
        }
        /// <inheritdoc/>
        public Action<string> Closed {
            get { return _tcp.Closed; }
            set { _tcp.Closed = value; }
        }

        /// <summary>Connects to a Telnet server (port 23 as a rule).</summary>
        public TelnetLink(string host, int port, int timeoutMs) {
            _tcp = new TcpLink(host, port, timeoutMs);
            _tcp.Received = Filter;
        }

        /// <summary>Takes the Telnet commands out of what arrives and answers them; passes the data on.</summary>
        void Filter(byte[] data) {
            List<byte> outData = new List<byte>(data.Length);
            List<byte> answer = new List<byte>();
            for (int i = 0; i < data.Length; i++) {
                byte b = data[i];
                switch (_state) {
                    case 0:
                        if (b == IAC) {
                            _state = 1;
                        } else {
                            outData.Add(b);
                        }
                        break;
                    case 1:
                        if (b == IAC) {
                            outData.Add(IAC);
                            _state = 0;
                        } else if (b == DO || b == DONT || b == WILL || b == WONT) {
                            _verb = b;
                            _state = 2;
                        } else if (b == SB) {
                            _sb.Clear();
                            _state = 3;
                        } else {
                            _state = 0;         // NOP, GA, AYT and the like
                        }
                        break;
                    case 2:
                        Negotiate(_verb, b, answer);
                        _state = 0;
                        break;
                    case 3:
                        if (b == IAC) {
                            _state = 4;
                        } else if (_sb.Count < 256) {
                            _sb.Add(b);
                        }
                        break;
                    case 4:
                        if (b == SE) {
                            Sub(answer);
                            _state = 0;
                        } else {
                            _sb.Add(b);
                            _state = 3;
                        }
                        break;
                }
            }
            if (answer.Count > 0) {
                _tcp.Send(answer.ToArray());
            }
            if (outData.Count > 0) {
                _inbox.Deliver(outData.ToArray());
            }
        }

        /// <summary>The answer to DO, DONT, WILL or WONT for an option.</summary>
        void Negotiate(byte verb, byte opt, List<byte> answer) {
            if (verb == DO) {
                bool ok = opt == TTYPE || opt == NAWS;
                answer.Add(IAC);
                answer.Add(ok ? WILL : WONT);
                answer.Add(opt);
                if (opt == NAWS) {
                    _naws = true;
                    AddSize(answer);
                }
            } else if (verb == WILL) {
                answer.Add(IAC);
                answer.Add(opt == ECHO || opt == SGA ? DO : DONT);
                answer.Add(opt);
            } else if (verb == DONT && opt == NAWS) {
                _naws = false;
            }
        }

        /// <summary>A subnegotiation: TERMINAL-TYPE SEND is answered with IS and the type.</summary>
        void Sub(List<byte> answer) {
            if (_sb.Count >= 2 && _sb[0] == TTYPE && _sb[1] == 1) {
                answer.Add(IAC);
                answer.Add(SB);
                answer.Add(TTYPE);
                answer.Add(0);
                for (int i = 0; i < _type.Length; i++) {
                    answer.Add((byte)_type[i]);
                }
                answer.Add(IAC);
                answer.Add(SE);
            }
        }

        /// <summary>IAC SB NAWS width height IAC SE (16-bit values, a 255 byte doubled).</summary>
        void AddSize(List<byte> a) {
            a.Add(IAC);
            a.Add(SB);
            a.Add(NAWS);
            int[] v = { _cols >> 8, _cols & 255, _rows >> 8, _rows & 255 };
            for (int i = 0; i < v.Length; i++) {
                a.Add((byte)v[i]);
                if (v[i] == IAC) {
                    a.Add(IAC);
                }
            }
            a.Add(IAC);
            a.Add(SE);
        }

        /// <inheritdoc/>
        public void SetSize(int cols, int rows, string type) {
            _type = type.ToUpperInvariant();
            if (cols == _cols && rows == _rows) {
                return;
            }
            _cols = cols;
            _rows = rows;
            if (_naws) {
                List<byte> a = new List<byte>();
                AddSize(a);
                _tcp.Send(a.ToArray());
            }
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
            List<byte> o = new List<byte>(data.Length + 8);
            for (int i = 0; i < data.Length; i++) {
                o.Add(data[i]);
                if (data[i] == IAC) {
                    o.Add(IAC);
                } else if (data[i] == 13 && (i + 1 >= data.Length || data[i + 1] != 10)) {
                    o.Add(0);
                }
            }
            _tcp.Send(o.ToArray());
        }

        /// <inheritdoc/>
        public void Close() {
            _tcp.Close();
        }
    }
}
