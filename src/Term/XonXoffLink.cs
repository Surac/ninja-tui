// XON/XOFF around a link of a program's own that passes every byte on.
using System;
using System.IO;

namespace NjTui {

    /// <summary>Takes XOFF and XON out of what a link receives and holds back what is sent.</summary>
    class XonXoffLink : ITermLink, ITermBinary {
        readonly ITermLink _link;
        readonly FlowSender _flow;
        readonly LinkInbox _inbox = new LinkInbox();

        /// <summary>Takes over the link's handlers; baud is the bit rate of the line behind it.</summary>
        public XonXoffLink(ITermLink link, int baud) {
            _link = link;
            _flow = new FlowSender(Write, baud);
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

        /// <summary>The line behind the link has another bit rate.</summary>
        protected void Pace(int baud) {
            _flow.SetBaud(baud);
        }

        /// <inheritdoc/>
        public void Close() {
            _flow.Close();
            _link.Close();
            _inbox.End("closed");
        }
    }
}
