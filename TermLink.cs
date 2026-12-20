// Data links of the terminal window (TermWindow): a link sends bytes to a host and reports the bytes it receives on
// its own thread. Built in: a loopback (what is sent comes back), a TCP connection and a program whose standard input
// and output are the link. A program supplies its own (a serial port, a simulator's UART) by implementing ITermLink.
using System;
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

    /// <summary>A link that sends every byte back (a test, or a modem in local echo).</summary>
    public sealed class LoopbackLink : ITermLink {
        /// <inheritdoc/>
        public string Name { get { return "loopback"; } }
        /// <inheritdoc/>
        public Action<byte[]> Received { get; set; }
        /// <inheritdoc/>
        public Action<string> Closed { get; set; }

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

    /// <summary>A raw TCP connection (no Telnet negotiation).</summary>
    public sealed class TcpLink : ITermLink {
        readonly TcpClient _client;
        readonly NetworkStream _stream;
        readonly string _name;
        int _closed;

        /// <inheritdoc/>
        public string Name { get { return _name; } }
        /// <inheritdoc/>
        public Action<byte[]> Received { get; set; }
        /// <inheritdoc/>
        public Action<string> Closed { get; set; }

        /// <summary>Connects (throws when the host does not answer within the timeout).</summary>
        public TcpLink(string host, int port, int timeoutMs) {
            _name = "tcp " + host + ":" + port;
            _client = new TcpClient();
            if (!_client.ConnectAsync(host, port).Wait(timeoutMs)) {
                _client.Dispose();
                throw new IOException("no answer from " + host + ":" + port);
            }
            _client.NoDelay = true;
            _stream = _client.GetStream();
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
                    byte[] got = new byte[n];
                    Array.Copy(buf, got, n);
                    Action<byte[]> r = Received;
                    if (r != null) {
                        r(got);
                    }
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
            _client.Dispose();
            Action<string> c = Closed;
            if (c != null) {
                c(why);
            }
        }

        /// <inheritdoc/>
        public void Send(byte[] data) {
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
        /// <inheritdoc/>
        public Action<byte[]> Received { get; set; }
        /// <inheritdoc/>
        public Action<string> Closed { get; set; }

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
                        Action<byte[]> r = Received;
                        if (r != null) {
                            r(got);
                        }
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
            Action<string> c = Closed;
            if (c != null) {
                c(why);
            }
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
}
