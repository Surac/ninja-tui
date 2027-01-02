// Data links of the terminal window (TermWindow): a link sends bytes to a host and reports the bytes it receives on
// its own thread. Built in: a loopback (what is sent comes back), a raw TCP connection, Telnet (RFC 854 with the
// options ECHO RFC 857, SUPPRESS-GO-AHEAD RFC 858, TERMINAL-TYPE RFC 1091 and NAWS RFC 1073), a program on pipes
// (ProcessLink), a program in a pseudo terminal (PtyLink) and a serial port (SerialPorts: the program plugs one in). A program supplies its own
// (a simulator's UART) by implementing ITermLink; a link that wants the window size implements ITermSize.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace NjTui {

    /// <summary>A byte link to a host for TermWindow.</summary>
    public interface ITermLink : IDisposable {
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

        /// <inheritdoc/>
        void IDisposable.Dispose() {
            Close();
        }
    }

    /// <summary>A link that learns the terminal's size and type (Telnet NAWS and TERMINAL-TYPE, a pseudo terminal).</summary>
    public interface ITermSize {
        /// <summary>The terminal has this many columns and rows; type is the emulation ("xterm", "vt100", ...).</summary>
        void SetSize(int cols, int rows, string type);
    }

    /// <summary>A link that changes bytes on the way (flow control, Telnet) and can be told to pass every byte as it is.</summary>
    public interface ITermBinary {
        /// <summary>On for a file transfer, off again after it.</summary>
        void SetBinary(bool on);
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
        // Sent a little slower than the line: an adapter that is a shade slower than the nominal rate would else pile up
        // bytes behind the port, which XOFF cannot hold back (measured on an ST-LINK; 90 % was just not enough).
        const double Share = 0.85;
        const int Ahead = 64;                   // bytes that may be on their way (the smallest ring of a target is 128)
        readonly Action<byte[]> _write;
        double _bytesPerMs;                     // the line's speed (10 bits per byte)
        readonly Stopwatch _clock = Stopwatch.StartNew();
        double _busyUntil;                      // the time (ms) the line needs for what has been written
        bool _stopped, _closed;

        /// <summary>Starts the writing thread; baud is the line's bit rate.</summary>
        public FlowSender(Action<byte[]> write, int baud) {
            _write = write;
            SetBaud(baud);
            Thread t = new Thread(Run);
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>The line's bit rate.</summary>
        public void SetBaud(int baud) {
            _bytesPerMs = Math.Max(1, baud) / 10000.0 * Share;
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

        /// <summary>True while every byte is data (a file transfer): XON and XOFF are not obeyed.</summary>
        public volatile bool Binary;

        /// <summary>Takes XOFF and XON out of the received bytes and obeys them; returns how many bytes are left.</summary>
        public int Filter(byte[] data, int n) {
            if (Binary) {
                lock (_queue) {
                    _stopped = false;
                    Monitor.PulseAll(_queue);
                }
                return n;
            }
            int kept = 0;
            for (int i = 0; i < n; i++) {
                if (data[i] == 0x11 || data[i] == 0x13) {
                    lock (_queue) {
                        _stopped = data[i] == 0x13;
                        Monitor.PulseAll(_queue);
                    }
                } else {
                    data[kept++] = data[i];
                }
            }
            return kept;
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
                // a driver takes a whole file at once: written at the line's speed, XOFF comes while most of it is still here
                while (_busyUntil - _clock.Elapsed.TotalMilliseconds > Ahead / _bytesPerMs) {
                    Thread.Sleep(1);
                }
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
                _busyUntil = Math.Max(_busyUntil, _clock.Elapsed.TotalMilliseconds) + part.Length / _bytesPerMs;
            }
        }
    }

    /// <summary>A raw TCP connection (no Telnet negotiation).</summary>
    public sealed class TcpLink : ITermLink, ITermBinary {
        /// <inheritdoc/>
        public void SetBinary(bool on) {
            if (_flow != null) {
                _flow.Binary = on;
            }
        }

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
        public TcpLink(string host, int port, int timeoutMs) : this(host, port, timeoutMs, 0) {
        }

        /// <summary>Connects; with xonxoffBaud (the bit rate of the line behind the connection, not 0) the link obeys XOFF
        /// and XON of the host, does not pass them on and sends no faster than that line.</summary>
        public TcpLink(string host, int port, int timeoutMs, int xonxoffBaud) {
            _name = "tcp " + host + ":" + port;
            _client = new TcpClient();
            if (!_client.ConnectAsync(host, port).Wait(timeoutMs)) {
                _client.Dispose();
                throw new IOException("no answer from " + host + ":" + port);
            }
            _client.NoDelay = true;
            // Telnet's Synch sends "IAC DM" with one byte as TCP urgent data (RFC 854): it stays in the stream, else a
            // lone DM shows up on the screen
            _client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.OutOfBandInline, true);
            _stream = _client.GetStream();
            if (xonxoffBaud > 0) {
                _flow = new FlowSender(Write, xonxoffBaud);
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
                        n = _flow.Filter(buf, n);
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
    public sealed class TelnetLink : ITermLink, ITermSize, ITermBinary {
        const byte IAC = 255, DONT = 254, DO = 253, WONT = 252, WILL = 251, SB = 250, SE = 240;
        const byte BINARY = 0, ECHO = 1, SGA = 3, TTYPE = 24, NAWS = 31;
        volatile bool _binary;                  // a file transfer: binary in both directions asked for (RFC 856)
        volatile bool _sendBinary, _receiveBinary;  // the host agreed (DO BINARY, WILL BINARY)
        bool _cr;                               // the last data byte received was a CR
        readonly TcpLink _tcp;
        /// <summary>Where the Telnet filter stands: in the data or inside a command.</summary>
        enum Filtering {
            Data,
            Command,                    // after IAC
            Option,                     // after IAC and a verb
            Subnegotiation,             // after IAC SB
            SubnegotiationCommand       // IAC inside SB
        }

        Filtering _state;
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
                    case Filtering.Data:
                        if (b == IAC) {
                            _state = Filtering.Command;
                        } else {
                            // a host that did not agree to binary still sends a bare CR as CR NUL (RFC 854)
                            if (!(_binary && !_receiveBinary && _cr && b == 0)) {
                                outData.Add(b);
                            }
                            _cr = b == 13;
                        }
                        break;
                    case Filtering.Command:
                        if (b == IAC) {
                            outData.Add(IAC);
                            _state = Filtering.Data;
                        } else if (b == DO || b == DONT || b == WILL || b == WONT) {
                            _verb = b;
                            _state = Filtering.Option;
                        } else if (b == SB) {
                            _sb.Clear();
                            _state = Filtering.Subnegotiation;
                        } else {
                            _state = Filtering.Data;         // NOP, GA, AYT and the like
                        }
                        break;
                    case Filtering.Option:
                        Negotiate(_verb, b, answer);
                        _state = Filtering.Data;
                        break;
                    case Filtering.Subnegotiation:
                        if (b == IAC) {
                            _state = Filtering.SubnegotiationCommand;
                        } else if (_sb.Count < 256) {
                            _sb.Add(b);
                        }
                        break;
                    case Filtering.SubnegotiationCommand:
                        if (b == SE) {
                            Sub(answer);
                            _state = Filtering.Data;
                        } else {
                            _sb.Add(b);
                            _state = Filtering.Subnegotiation;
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
            if (opt == BINARY) {
                if (verb == DO || verb == DONT) {
                    _sendBinary = verb == DO && _binary;
                } else {
                    _receiveBinary = verb == WILL && _binary;
                }
                if (!_binary && (verb == DO || verb == WILL)) {      // else it answers our own request: no reply to that
                    answer.Add(IAC);
                    answer.Add(verb == DO ? WONT : DONT);
                    answer.Add(opt);
                }
                return;
            }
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
        public void SetBinary(bool on) {
            _binary = on;
            if (!on) {
                _sendBinary = false;
                _receiveBinary = false;
            }
            _tcp.Send(new byte[] { IAC, on ? WILL : WONT, BINARY, IAC, on ? DO : DONT, BINARY });
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
            List<byte> o = new List<byte>(data.Length + 8);
            for (int i = 0; i < data.Length; i++) {
                o.Add(data[i]);
                if (data[i] == IAC) {
                    o.Add(IAC);
                } else if (data[i] == 13 && !_sendBinary && (_binary || i + 1 >= data.Length || data[i + 1] != 10)) {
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
