// Where the terminal gets its serial links: the library opens no port itself, a program plugs its ports in
// (ninja-io brings an adapter source, NjTuiSerial).
// XON/XOFF stays here: Connect puts it around a link that does not do it itself.
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>The settings of a serial port.</summary>
    public sealed class SerialSettings {
        /// <summary>The usual bit rates.</summary>
        public static readonly int[] Bauds = { 300, 600, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600, 1000000, 2000000, 3000000 };
        /// <summary>The port: "COM3" on Windows, "/dev/ttyUSB0" on Linux.</summary>
        public string Port { get; set; } = "";
        /// <summary>Bits per second (one of Bauds).</summary>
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

        /// <summary>The ports the library uses; none until a program plugs its own in.</summary>
        public static SerialPorts Current { get; set; } = new NoPorts();

        /// <summary>The names of the ports of this computer.</summary>
        public abstract List<string> Ports();

        /// <summary>Opens a port; throws IOException when it cannot.</summary>
        public abstract ITermSerial Open(SerialSettings settings);

        /// <summary>Opens a port for the terminal: with flow "xonxoff" the link obeys XON and XOFF.</summary>
        public ITermLink Connect(SerialSettings settings) {
            ITermSerial link = Open(settings);
            if (settings.Flow != "xonxoff") {
                return link;
            }
            return new XonXoffSerial(link);
        }

        /// <summary>No ports: what a program has before it plugs its own in.</summary>
        sealed class NoPorts : SerialPorts {
            /// <inheritdoc/>
            public override List<string> Ports() {
                return new List<string>();
            }

            /// <inheritdoc/>
            public override ITermSerial Open(SerialSettings settings) {
                throw new IOException(settings.Port + ": this program has no serial ports plugged in");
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
