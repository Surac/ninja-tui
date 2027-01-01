// Where the terminal gets its serial links: a program may put its own ports in place of the built-in ones (SerialLink).
// XON/XOFF stays here: Connect puts it around a link that does not do it itself.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>A serial link: its settings, the modem lines, the bit rate and break.</summary>
    public interface ITermSerial : ITermLink {
        /// <summary>The settings the port was opened with.</summary>
        SerialSettings Settings { get; }
        /// <summary>Sets the DTR line.</summary>
        void SetDtr(bool on);
        /// <summary>Sets the RTS line (has no effect with rtscts flow control).</summary>
        void SetRts(bool on);
        /// <summary>Changes the bit rate of the open port.</summary>
        void SetBaud(int baud);
        /// <summary>Sends a break.</summary>
        void SendBreak();
    }

    /// <summary>The serial ports the terminal offers and opens. A link of a program's own ports passes the bytes on as they
    /// are: it opens a port with flow "xonxoff" as one without flow control, may call Received and Closed on a thread of
    /// its own, keeps what arrives until Received is set, and its Close ends a Send that hangs.</summary>
    public abstract class SerialPorts {

        /// <summary>The ports the library uses; a program may replace them.</summary>
        public static SerialPorts Current { get; set; } = new BuiltIn();

        /// <summary>The names of the ports of this computer.</summary>
        public abstract List<string> Ports();

        /// <summary>Opens a port; throws IOException when it cannot.</summary>
        public abstract ITermSerial Open(SerialSettings settings);

        /// <summary>Opens a port for the terminal: with flow "xonxoff" the link obeys XON and XOFF.</summary>
        public ITermLink Connect(SerialSettings settings) {
            ITermSerial link = Open(settings);
            if (settings.Flow != "xonxoff" || link is SerialLink) {
                return link;                        // SerialLink does it itself
            }
            return new XonXoffSerial(link);
        }

        /// <summary>The built-in ports.</summary>
        sealed class BuiltIn : SerialPorts {
            /// <inheritdoc/>
            public override List<string> Ports() {
                return SerialLink.Ports();
            }

            /// <inheritdoc/>
            public override ITermSerial Open(SerialSettings settings) {
                return new SerialLink(settings);
            }
        }

        /// <summary>XON/XOFF around a link that passes every byte on.</summary>
        sealed class XonXoffSerial : ITermSerial, ITermBinary {
            readonly ITermSerial _link;
            readonly FlowSender _flow;
            readonly LinkInbox _inbox = new LinkInbox();

            /// <summary>Takes over the link's handlers.</summary>
            public XonXoffSerial(ITermSerial link) {
                _link = link;
                _flow = new FlowSender(Write, link.Settings.Baud);
                link.Closed = delegate(string why) {
                    _flow.Close();
                    _inbox.End(why);
                };
                link.Received = delegate(byte[] data) {
                    byte[] got = (byte[])data.Clone();
                    int n = _flow.Filter(got, got.Length);
                    if (n > 0) {
                        Array.Resize(ref got, n);
                        _inbox.Deliver(got);
                    }
                };
            }

            /// <summary>Writes to the link; a failure ends it.</summary>
            void Write(byte[] data) {
                try {
                    _link.Send(data);
                } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ObjectDisposedException) {
                    _flow.Close();
                    _link.Close();
                    _inbox.End(e.Message);
                }
            }

            /// <inheritdoc/>
            public string Name { get { return _link.Name; } }
            /// <inheritdoc/>
            public SerialSettings Settings { get { return _link.Settings; } }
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
                _flow.Add(data);
            }

            /// <inheritdoc/>
            public void SetBinary(bool on) {
                _flow.Binary = on;
                ITermBinary b = _link as ITermBinary;
                if (b != null) {
                    b.SetBinary(on);
                }
            }

            /// <inheritdoc/>
            public void SetDtr(bool on) {
                _link.SetDtr(on);
            }

            /// <inheritdoc/>
            public void SetRts(bool on) {
                _link.SetRts(on);
            }

            /// <inheritdoc/>
            public void SetBaud(int baud) {
                _link.SetBaud(baud);
                _flow.SetBaud(baud);
            }

            /// <inheritdoc/>
            public void SendBreak() {
                _link.SendBreak();
            }

            /// <inheritdoc/>
            public void Close() {
                _flow.Close();
                _link.Close();
                _inbox.End("closed");
            }
        }
    }
}
