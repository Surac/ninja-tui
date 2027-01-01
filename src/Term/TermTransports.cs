// Where the terminal gets its network and program links: a program may put its own in place of the built-in ones
// (TcpLink, TelnetLink, ProcessLink, PtyLink).
namespace NjTui {

    /// <summary>Opens the links that are not serial: TCP, Telnet, a program on pipes and one in a pseudo terminal. Every
    /// method throws IOException when it cannot. XON/XOFF of a TCP line is put around the link by the caller.</summary>
    public abstract class TermTransports {
        static readonly TermTransports _builtIn = new BuiltIn();
        static TermTransports _current = _builtIn;

        /// <summary>The links the library uses; a program may replace them, null brings back the built-in ones.</summary>
        public static TermTransports Current {
            get { return _current; }
            set { _current = value ?? _builtIn; }
        }

        /// <summary>A raw TCP connection that passes every byte on (with ITermBinary).</summary>
        public abstract ITermLink Tcp(string host, int port, int timeoutMs);

        /// <summary>A Telnet connection (with ITermSize and ITermBinary).</summary>
        public abstract ITermLink Telnet(string host, int port, int timeoutMs);

        /// <summary>A program on pipes, started in folder.</summary>
        public abstract ITermLink Program(string command, string folder);

        /// <summary>A program in a pseudo terminal of this size and TERM type (with ITermSize).</summary>
        public abstract ITermLink Terminal(string command, string folder, int cols, int rows, string type);

        /// <summary>The built-in links.</summary>
        sealed class BuiltIn : TermTransports {
            /// <inheritdoc/>
            public override ITermLink Tcp(string host, int port, int timeoutMs) {
                return new TcpLink(host, port, timeoutMs);
            }

            /// <inheritdoc/>
            public override ITermLink Telnet(string host, int port, int timeoutMs) {
                return new TelnetLink(host, port, timeoutMs);
            }

            /// <inheritdoc/>
            public override ITermLink Program(string command, string folder) {
                return new ProcessLink(command, folder);
            }

            /// <inheritdoc/>
            public override ITermLink Terminal(string command, string folder, int cols, int rows, string type) {
                return new PtyLink(command, folder, cols, rows, type);
            }
        }
    }
}
