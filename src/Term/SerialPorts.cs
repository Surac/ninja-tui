// Where the terminal gets its serial links: a program may put its own ports in place of the built-in ones (SerialLink).
// XON/XOFF stays here: Connect puts it around a link that does not do it itself.
using System.Collections.Generic;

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

        /// <summary>XON/XOFF around a serial link that passes every byte on.</summary>
        sealed class XonXoffSerial : XonXoffLink, ITermSerial {
            readonly ITermSerial _serial;

            /// <summary>Wraps the serial link.</summary>
            public XonXoffSerial(ITermSerial link) : base(link, link.Settings.Baud) {
                _serial = link;
            }

            /// <inheritdoc/>
            public SerialSettings Settings { get { return _serial.Settings; } }

            /// <inheritdoc/>
            public void SetDtr(bool on) {
                _serial.SetDtr(on);
            }

            /// <inheritdoc/>
            public void SetRts(bool on) {
                _serial.SetRts(on);
            }

            /// <inheritdoc/>
            public void SetBaud(int baud) {
                _serial.SetBaud(baud);
                Pace(baud);
            }

            /// <inheritdoc/>
            public void SendBreak() {
                _serial.SendBreak();
            }
        }
    }
}
