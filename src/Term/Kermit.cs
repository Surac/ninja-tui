// Kermit transfer of files, both ways, as described in Frank da Cruz, "Kermit Protocol Manual"
// (https://www.kermitproject.org/protocol/kproto.pdf): block checks 1 to 3, control, 8th bit and repeat prefixes, long
// packets, attribute packets, sliding windows, and as the client of a Kermit server GET and FINISH.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One Kermit transfer: files sent, files received, a file fetched from a server, or the server ended.</summary>
    public sealed class KermitTransfer : FileTransfer {
        const byte SOH = 1, CR = 13;
        const int OurLong = 1000, OurShort = 94, OurWindow = 16, OurTime = 10;
        const byte LongPackets = 2, Windows = 4, Attributes = 8;

        /// <summary>Where the transfer stands.</summary>
        public enum Stage {
            /// <summary>Send-Init is out.</summary>
            SendWaitInit,
            /// <summary>A file header is out.</summary>
            SendWaitName,
            /// <summary>The attributes are out.</summary>
            SendWaitAttributes,
            /// <summary>Data packets go out.</summary>
            SendData,
            /// <summary>The end of a file is out.</summary>
            SendWaitEof,
            /// <summary>The end of the transaction is out.</summary>
            SendWaitBreak,
            /// <summary>FINISH is out.</summary>
            SendWaitFinish,
            /// <summary>For Send-Init.</summary>
            ReceiveWaitInit,
            /// <summary>For a file header or the end of the transaction.</summary>
            ReceiveWaitFile,
            /// <summary>Attributes and data arrive.</summary>
            ReceiveData,
            /// <summary>Everything went through.</summary>
            Done,
            /// <summary>See Error.</summary>
            Failed
        }

        /// <summary>Where the reading of a packet stands.</summary>
        enum Read { Mark, Length, Body }

        /// <summary>A packet that waits for its answer.</summary>
        sealed class Waiting {
            public int Number;
            public byte[] Wire;
            public int Bytes;
            public bool Answered;
        }

        readonly bool _receiving;
        readonly bool _sevenBit;
        Read _read = Read.Mark;
        readonly List<byte> _packet = new List<byte>();     // from LEN to the check
        int _need;
        // what both sides agreed on
        int _check = 1;
        byte _ebq, _rept;                   // the prefixes for the 8th bit and for runs (0: none)
        byte _theirQuote = (byte)'#';
        int _longest = 80;                  // the longest packet the other side takes
        bool _long;
        int _window = 1;
        bool _attributes;
        byte _eol = CR;
        // sending
        readonly List<Waiting> _out = new List<Waiting>();
        int _next;                          // the number of the next packet to make
        int _index;
        bool _end;                          // the file is read to its end
        bool _discard;                      // the receiver refused the file
        int _pushed = -1;                   // a byte read from the file and not packed yet
        int _size = OurLong;                // bytes of a data field: smaller on a bad line
        // receiving
        int _expected;
        readonly byte[][] _answers = new byte[64][];        // the answer given to each packet number
        readonly Dictionary<int, byte[]> _early = new Dictionary<int, byte[]>();    // data ahead of a gap
        readonly HashSet<int> _refused = new HashSet<int>();
        byte[] _command;                    // GET: the request, repeated until the server starts
        int _tries;

        /// <summary>Where the transfer stands.</summary>
        public Stage State { get; private set; }

        /// <inheritdoc/>
        public override string Phase {
            get {
                if (State == Stage.SendWaitInit && Finished.Count == 0) {
                    return "Waiting: start kermit -r on the other side";
                }
                if (State == Stage.SendWaitFinish) {
                    return "Asking the server to finish";
                }
                if (State == Stage.ReceiveWaitInit) {
                    return _command != null ? "Asking the server for the file" : "Waiting: start kermit -s FILE on the other side";
                }
                return Progress();
            }
        }

        KermitTransfer(Action<byte[]> send, string folder, long nowMs, bool receiving, bool sevenBit) : base(send, folder, nowMs) {
            _receiving = receiving;
            _sevenBit = sevenBit;
        }

        /// <summary>Sends files to a receiving Kermit or a server; sevenBit prefixes the 8th bit for lines that lose it.</summary>
        public static KermitTransfer Sending(IEnumerable<string> files, bool sevenBit, Action<byte[]> send, long nowMs) {
            KermitTransfer t = new KermitTransfer(send, null, nowMs, false, sevenBit);
            t.Files.AddRange(files);
            t.State = Stage.SendWaitInit;
            t.Queue('S', t.Offer(sevenBit ? (byte)'&' : (byte)'Y'), 0);
            return t;
        }

        /// <summary>Receives into a folder what a Kermit sends; a name that exists gets a number.</summary>
        public static KermitTransfer Receiving(string folder, bool sevenBit, Action<byte[]> send, long nowMs) {
            KermitTransfer t = new KermitTransfer(send, folder, nowMs, true, sevenBit);
            t.State = Stage.ReceiveWaitInit;
            t.Deadline = nowMs + Wait;
            t.Send(t.Build('N', 0, new byte[0], 1));         // a sender that already waits answers at once
            return t;
        }

        /// <summary>GET: asks a Kermit server for a file (or a pattern) and receives it into a folder.</summary>
        public static KermitTransfer Getting(string name, string folder, bool sevenBit, Action<byte[]> send, long nowMs) {
            KermitTransfer t = new KermitTransfer(send, folder, nowMs, true, sevenBit);
            t.State = Stage.ReceiveWaitInit;
            t.Deadline = nowMs + Wait;
            List<byte> data = new List<byte>();
            byte[] text = Encoding.UTF8.GetBytes(name);
            for (int i = 0; i < text.Length; i++) {
                t.Encode(data, text[i], 1);
            }
            t._command = t.Build('R', 0, data.ToArray(), 1);
            t.Send(t._command);
            return t;
        }

        /// <summary>FINISH: asks a Kermit server to end its server mode.</summary>
        public static KermitTransfer Finishing(Action<byte[]> send, long nowMs) {
            KermitTransfer t = new KermitTransfer(send, null, nowMs, false, false);
            t.State = Stage.SendWaitFinish;
            t.Queue('G', new byte[] { (byte)'F' }, 0);
            return t;
        }

        /// <summary>A number as a printable character.</summary>
        static byte Char(int n) {
            return (byte)(n + 32);
        }

        /// <summary>The number of a printable character.</summary>
        static int Number(byte b) {
            return (b & 0x7F) - 32;
        }

        /// <summary>The parameters of Send-Init and of its answer.</summary>
        byte[] Offer(byte eighth) {
            return new byte[] {
                Char(OurShort), Char(OurTime), Char(0), (byte)'@', Char(CR), (byte)'#', eighth, (byte)'3', (byte)'~',
                Char(LongPackets | Windows | Attributes), Char(OurWindow), Char(OurLong / 95), Char(OurLong % 95)
            };
        }

        /// <summary>True for a character that may serve as a prefix.</summary>
        static bool Prefix(byte b) {
            return (b >= 33 && b <= 62) || (b >= 96 && b <= 126);
        }

        /// <summary>Takes over what the other side's parameters and ours allow together.</summary>
        void Agree(byte[] p, byte ourEighth) {
            _longest = p.Length > 0 && Number(p[0]) >= 10 ? Math.Min(OurShort, Number(p[0])) : 80;
            _eol = p.Length > 4 && Number(p[4]) > 0 && Number(p[4]) < 32 ? (byte)Number(p[4]) : CR;
            _theirQuote = p.Length > 5 && Prefix(p[5]) ? p[5] : (byte)'#';
            byte theirs = p.Length > 6 ? p[6] : (byte)'N';
            _ebq = 0;
            if (Prefix(theirs) && (ourEighth == 'Y' || ourEighth == theirs)) {
                _ebq = theirs;
            } else if (theirs == 'Y' && Prefix(ourEighth)) {
                _ebq = ourEighth;
            }
            _rept = p.Length > 8 && p[8] == '~' ? (byte)'~' : (byte)0;
            _long = false;
            _window = 1;
            _attributes = false;
            int i = 9;
            if (p.Length > i) {
                int caps = Number(p[i]);
                _long = (caps & LongPackets) != 0;
                bool windows = (caps & Windows) != 0;
                _attributes = (caps & Attributes) != 0;
                while (i < p.Length && (Number(p[i]) & 1) != 0) {
                    i++;                    // more capability bytes follow
                }
                i++;
                if (windows && p.Length > i) {
                    _window = Math.Max(1, Math.Min(OurWindow, Number(p[i])));
                }
                if (_long) {
                    int most = p.Length > i + 2 ? Number(p[i + 1]) * 95 + Number(p[i + 2]) : 500;
                    _longest = Math.Max(80, Math.Min(OurLong, most == 0 ? 500 : most));
                }
            }
        }

        // ---- packets ----

        /// <summary>The block check of the bytes from LEN to the end of the data.</summary>
        static byte[] Check(List<byte> p, int from, int n, int type) {
            if (type == 3) {
                int crc = 0;
                for (int i = from; i < from + n; i++) {
                    int c = p[i];
                    int q = (crc ^ c) & 15;
                    crc = (crc >> 4) ^ (q * 4225);
                    q = (crc ^ (c >> 4)) & 15;
                    crc = (crc >> 4) ^ (q * 4225);
                }
                return new byte[] { Char((crc >> 12) & 15), Char((crc >> 6) & 63), Char(crc & 63) };
            }
            int sum = 0;
            for (int i = from; i < from + n; i++) {
                sum = (sum + p[i]) & 0xFFFF;
            }
            if (type == 2) {
                return new byte[] { Char((sum >> 6) & 63), Char(sum & 63) };
            }
            return new byte[] { Char((sum + ((sum & 192) >> 6)) & 63) };
        }

        /// <summary>A packet on the line: mark, length, number, type, data, check, end of line.</summary>
        byte[] Build(char type, int number, byte[] data, int check) {
            List<byte> p = new List<byte>();
            if (data.Length + 2 + check <= OurShort) {
                p.Add(Char(data.Length + 2 + check));
                p.Add(Char(number));
                p.Add((byte)type);
            } else {
                int rest = data.Length + check;
                p.Add(Char(0));
                p.Add(Char(number));
                p.Add((byte)type);
                p.Add(Char(rest / 95));
                p.Add(Char(rest % 95));
                p.Add(Check(p, 0, 5, 1)[0]);
            }
            p.AddRange(data);
            p.AddRange(Check(p, 0, p.Count, check));
            p.Insert(0, SOH);
            p.Add(_eol);
            return p.ToArray();
        }

        /// <summary>A byte, count times, with the prefixes the sides agreed on.</summary>
        void Encode(List<byte> to, byte b, int count) {
            if (count > 1) {
                to.Add(_rept);
                to.Add(Char(count));
            }
            if (_ebq != 0 && (b & 0x80) != 0) {
                to.Add(_ebq);
                b &= 0x7F;
            }
            int low = b & 0x7F;
            if (low < 32 || low == 127) {
                to.Add((byte)'#');
                to.Add((byte)(b ^ 64));
            } else {
                if (low == '#' || (_ebq != 0 && low == _ebq) || (_rept != 0 && low == _rept)) {
                    to.Add((byte)'#');
                }
                to.Add(b);
            }
        }

        /// <summary>Takes the prefixes out of a data field.</summary>
        byte[] Decode(byte[] data) {
            List<byte> o = new List<byte>();
            int i = 0;
            while (i < data.Length) {
                int count = 1;
                byte c = data[i++];
                if (_rept != 0 && (c & 0x7F) == _rept && i + 1 < data.Length) {
                    count = Number(data[i++]);
                    c = data[i++];
                }
                int high = 0;
                if (_ebq != 0 && (c & 0x7F) == _ebq && i < data.Length) {
                    high = 0x80;
                    c = data[i++];
                }
                if ((c & 0x7F) == _theirQuote && i < data.Length) {
                    c = data[i++];
                    int low = c & 0x7F;
                    if (low >= 63 && low <= 95) {
                        c ^= 64;
                    }
                }
                if (_ebq != 0) {
                    c &= 0x7F;              // the line's 8th bit is parity
                }
                for (int k = 0; k < count; k++) {
                    o.Add((byte)(c | high));
                }
            }
            return o.ToArray();
        }

        /// <inheritdoc/>
        protected override bool Take(byte b) {
            if ((b & 0x7F) == SOH) {
                _packet.Clear();
                _read = Read.Length;
                return true;
            }
            switch (_read) {
                case Read.Mark:
                    break;
                case Read.Length:
                    _packet.Add((byte)(b & 0x7F));
                    int n = Number(b);
                    if (n < 0 || n == 1 || n == 2) {
                        _read = Read.Mark;
                    } else {
                        _need = n == 0 ? 6 : 1 + n;
                        _read = Read.Body;
                    }
                    break;
                case Read.Body:
                    _packet.Add(b);
                    if (_packet.Count == 6 && Number(_packet[0]) == 0) {
                        if (Check(_packet, 0, 5, 1)[0] != (b & 0x7F)) {
                            _read = Read.Mark;
                            Broken();
                            break;
                        }
                        _need = 6 + Number(_packet[3]) * 95 + Number(_packet[4]);
                    }
                    if (_packet.Count >= _need) {
                        _read = Read.Mark;
                        Arrived();
                    }
                    break;
            }
            return true;
        }

        /// <summary>A whole packet: its check, then what it means.</summary>
        void Arrived() {
            bool extended = Number(_packet[0]) == 0;
            int number = Number((byte)_packet[1]);
            char type = (char)(_packet[2] & 0x7F);
            int head = extended ? 6 : 3;
            // Send-Init and its answer, a server command and its answer carry a one byte check; a NAK shows its own
            int check = _check;
            if (type == 'S' || type == 'R' || type == 'G' || (type == 'Y' && State == Stage.SendWaitInit)) {
                check = 1;
            } else if (type == 'N' && !extended) {
                check = Number(_packet[0]) - 2;
            }
            int data = _packet.Count - head - check;
            if (check < 1 || check > 3 || data < 0 || number < 0 || number > 63) {
                Broken();
                return;
            }
            byte[] expected = Check(_packet, 0, _packet.Count - check, check);
            for (int i = 0; i < check; i++) {
                if (expected[i] != (_packet[_packet.Count - check + i] & 0x7F)) {
                    Broken();
                    return;
                }
            }
            byte[] field = _packet.GetRange(head, data).ToArray();
            if (type == 'E') {
                Fail("the other side reports: " + Encoding.UTF8.GetString(Decode(field)));
                return;
            }
            if (_receiving) {
                Incoming(type, number, field);
            } else {
                Answer(type, number, field);
            }
        }

        /// <summary>A damaged packet: a receiver asks again for the one it waits for.</summary>
        void Broken() {
            if (_receiving && State != Stage.ReceiveWaitInit) {
                Send(Build('N', _expected, new byte[0], _check));
            }
        }

        /// <inheritdoc/>
        protected override void SendAbort(string why) {
            byte[] text = Encoding.UTF8.GetBytes(why);
            List<byte> data = new List<byte>();
            for (int i = 0; i < text.Length && data.Count < 60; i++) {
                Encode(data, text[i], 1);
            }
            Send(Build('E', _receiving ? _expected : _next & 63, data.ToArray(), _check));
        }

        /// <inheritdoc/>
        protected override void Ended(bool ok) {
            State = ok ? Stage.Done : Stage.Failed;
        }

        /// <inheritdoc/>
        protected override void OnTime() {
            if (++_tries > Retries) {
                Abort("the other side does not answer");
                return;
            }
            Deadline = Now + Wait;
            _read = Read.Mark;
            if (!_receiving) {
                for (int i = 0; i < _out.Count; i++) {
                    if (!_out[i].Answered) {
                        Send(_out[i].Wire);
                        break;
                    }
                }
            } else if (State == Stage.ReceiveWaitInit) {
                Send(_command ?? Build('N', 0, new byte[0], 1));
            } else {
                Send(Build('N', _expected, new byte[0], _check));
            }
        }

        // ---- receiving ----

        /// <summary>A packet from the sender: in order, ahead of a gap, or one answered before.</summary>
        void Incoming(char type, int number, byte[] data) {
            Deadline = Now + Wait;
            if (State == Stage.ReceiveWaitInit) {
                if (type == 'S') {
                    byte theirs = data.Length > 6 ? data[6] : (byte)'N';
                    byte ours = theirs == 'N' ? (byte)'N' : !Prefix(theirs) && _sevenBit ? (byte)'&' : (byte)'Y';
                    Agree(data, ours);
                    byte[] reply = Offer(ours);
                    reply[7] = data.Length > 7 && data[7] >= '1' && data[7] <= '3' ? data[7] : (byte)'1';
                    reply[8] = _rept != 0 ? _rept : (byte)' ';
                    reply[10] = Char(_window);
                    _expected = number;
                    Reply(Build('Y', number, reply, 1));
                    _check = reply[7] - '0';
                    _command = null;
                    State = Stage.ReceiveWaitFile;
                }
                return;
            }
            int ahead = (number - _expected) & 63;
            if (ahead == 0) {
                _tries = 0;
                Accept(type, number, data);
                while (!Over && _early.ContainsKey(_expected)) {
                    byte[] later = _early[_expected];
                    _early.Remove(_expected);
                    _refused.Remove(_expected);
                    Write(later);
                    _expected = (_expected + 1) & 63;
                }
            } else if (ahead < _window && type == 'D' && State == Stage.ReceiveData) {
                _early[number] = data;
                _answers[number] = Build('Y', number, new byte[0], _check);
                Send(_answers[number]);
                for (int k = _expected; k != number; k = (k + 1) & 63) {
                    if (!_early.ContainsKey(k) && _refused.Add(k)) {
                        Send(Build('N', k, new byte[0], _check));
                    }
                }
            } else if (_answers[number] != null) {
                Send(_answers[number]);     // our answer was lost
            }
        }

        /// <summary>Sends an answer, keeps it for a repeat and waits for the next number.</summary>
        void Reply(byte[] answer) {
            _answers[_expected] = answer;
            Send(answer);
            _expected = (_expected + 1) & 63;
        }

        /// <summary>Writes a data field into the file.</summary>
        void Write(byte[] data) {
            byte[] bytes = Decode(data);
            File.Write(bytes, 0, bytes.Length);
            Count += bytes.Length;
        }

        /// <summary>The packet that was next in order.</summary>
        void Accept(char type, int number, byte[] data) {
            if (State == Stage.ReceiveWaitFile && type == 'F') {
                CreateTarget(FreePath(SafeName(Encoding.UTF8.GetString(Decode(data)))), -1);
                State = Stage.ReceiveData;
                Reply(Build('Y', number, new byte[0], _check));
            } else if (State == Stage.ReceiveWaitFile && type == 'B') {
                Reply(Build('Y', number, new byte[0], _check));
                Succeed();
            } else if (State == Stage.ReceiveData && type == 'A') {
                ReadAttributes(data);
                Reply(Build('Y', number, new byte[0], _check));
            } else if (State == Stage.ReceiveData && type == 'D') {
                Write(data);
                Reply(Build('Y', number, new byte[0], _check));
            } else if (State == Stage.ReceiveData && type == 'Z') {
                if (data.Length > 0 && data[0] == 'D') {
                    string half = Half;
                    CloseFile();
                    FileGuard.Check(half);
                    System.IO.File.Delete(half);    // the sender took the file back
                } else {
                    Finished.Add(Name);
                    CloseFile();
                }
                _early.Clear();
                _refused.Clear();
                State = Stage.ReceiveWaitFile;
                Reply(Build('Y', number, new byte[0], _check));
            } else {
                Abort("a packet out of place: " + type);
            }
        }

        /// <summary>The attributes of a file: only the length is used, for the progress bar.</summary>
        void ReadAttributes(byte[] data) {
            int i = 0;
            while (i + 1 < data.Length) {
                char attribute = (char)data[i];
                int n = Number(data[i + 1]);
                if (n < 0 || i + 2 + n > data.Length) {
                    break;
                }
                if (attribute == '1') {
                    long size;
                    if (long.TryParse(Encoding.ASCII.GetString(data, i + 2, n), NumberStyles.None, CultureInfo.InvariantCulture, out size)) {
                        Size = size;
                    }
                }
                i += 2 + n;
            }
        }

        // ---- sending ----

        /// <summary>Makes a packet with the next number, sends it and waits for its answer.</summary>
        void Queue(char type, byte[] data, int bytes) {
            Waiting w = new Waiting();
            w.Number = _next & 63;
            w.Wire = Build(type, w.Number, data, type == 'S' || type == 'G' ? 1 : _check);
            w.Bytes = bytes;
            _next++;
            _out.Add(w);
            Deadline = Now + Wait;
            Send(w.Wire);
        }

        /// <summary>An acknowledgement or a refusal from the receiver.</summary>
        void Answer(char type, int number, byte[] data) {
            if (type == 'N') {
                for (int i = 0; i < _out.Count; i++) {
                    if (_out[i].Number == number && !_out[i].Answered) {
                        if (++_tries > Retries) {
                            Abort("too many errors");
                        } else {
                            _size = Math.Max(80, _size / 2);
                            Send(_out[i].Wire);
                        }
                        return;
                    }
                }
                if (_out.Count == 0 || number != (_next & 63) || State == Stage.SendWaitInit) {
                    return;
                }
                if (_window > 1) {
                    Send(_out[0].Wire);         // with a window it says nothing about the packets before
                    return;
                }
                for (int i = 0; i < _out.Count; i++) {
                    _out[i].Answered = true;    // a refusal of the next packet: the one before arrived
                }
            } else if (type == 'Y') {
                bool found = false;
                for (int i = 0; i < _out.Count; i++) {
                    if (_out[i].Number == number && !_out[i].Answered) {
                        _out[i].Answered = true;
                        found = true;
                    }
                }
                if (!found) {
                    return;
                }
            } else {
                return;
            }
            _tries = 0;
            Deadline = Now + Wait;
            _size = Math.Min(OurLong, _size + 50);
            while (_out.Count > 0 && _out[0].Answered) {
                Count += _out[0].Bytes;
                _out.RemoveAt(0);
            }
            if (State == Stage.SendData) {
                if (data.Length > 0 && (data[0] == 'X' || data[0] == 'Z')) {
                    _discard = true;        // the receiver interrupts this file
                    _end = true;
                }
                Fill();
            } else if (_out.Count == 0) {
                Advance(data);
            }
        }

        /// <summary>The answer to the packet sent alone: the next step of the transaction.</summary>
        void Advance(byte[] data) {
            switch (State) {
                case Stage.SendWaitInit:
                    Agree(data, _sevenBit ? (byte)'&' : (byte)'Y');
                    _check = data.Length > 7 && data[7] == '3' ? 3 : 1;
                    NextFile();
                    break;
                case Stage.SendWaitName:
                    if (_attributes) {
                        State = Stage.SendWaitAttributes;
                        Queue('A', Describe(), 0);
                    } else {
                        State = Stage.SendData;
                        Fill();
                    }
                    break;
                case Stage.SendWaitAttributes:
                    if (data.Length > 0 && data[0] == 'N') {
                        _discard = true;
                        _end = true;
                    }
                    State = Stage.SendData;
                    Fill();
                    break;
                case Stage.SendWaitEof:
                    if (!_discard) {
                        Count = Size;
                        Finished.Add(Name);
                    }
                    CloseFile();
                    _index++;
                    NextFile();
                    break;
                case Stage.SendWaitBreak:
                case Stage.SendWaitFinish:
                    Succeed();
                    break;
            }
        }

        /// <summary>The header of the next file, or the end of the transaction.</summary>
        void NextFile() {
            if (_index >= Files.Count) {
                State = Stage.SendWaitBreak;
                Queue('B', new byte[0], 0);
                return;
            }
            OpenSource(Files[_index]);
            _end = false;
            _discard = false;
            _pushed = -1;
            byte[] name = Encoding.UTF8.GetBytes(Name);
            List<byte> data = new List<byte>();
            for (int i = 0; i < name.Length; i++) {
                Encode(data, name[i], 1);
            }
            State = Stage.SendWaitName;
            Queue('F', data.ToArray(), 0);
        }

        /// <summary>The attributes of the file: binary, its date and its length.</summary>
        byte[] Describe() {
            List<byte> o = new List<byte>();
            Attribute(o, '"', "B8");
            Attribute(o, '#', System.IO.File.GetLastWriteTime(Files[_index]).ToString("yyyyMMdd HH:mm:ss", CultureInfo.InvariantCulture));
            Attribute(o, '1', Size.ToString(CultureInfo.InvariantCulture));
            return o.ToArray();
        }

        /// <summary>One attribute: its letter, its length and its text.</summary>
        static void Attribute(List<byte> to, char letter, string text) {
            to.Add((byte)letter);
            to.Add(Char(text.Length));
            for (int i = 0; i < text.Length; i++) {
                to.Add((byte)text[i]);
            }
        }

        /// <summary>The next byte of the file, -1 at its end.</summary>
        int Next() {
            int b = _pushed >= 0 ? _pushed : File.ReadByte();
            _pushed = -1;
            return b;
        }

        /// <summary>Sends data packets until the window is full; the end of the file once all are answered.</summary>
        void Fill() {
            int room = Math.Min(_size, _long && _longest > OurShort ? _longest - _check : _longest - 2 - _check);
            while (!_end && _out.Count < _window) {
                List<byte> data = new List<byte>();
                int bytes = 0;
                while (data.Count + 5 <= room) {        // the longest unit: run, count, 8th bit, control, byte
                    int b = Next();
                    if (b < 0) {
                        _end = true;
                        break;
                    }
                    int run = 1;
                    if (_rept != 0) {
                        while (run < 94) {
                            int c = Next();
                            if (c != b) {
                                _pushed = c;
                                break;
                            }
                            run++;
                        }
                    }
                    if (run > 3) {
                        Encode(data, (byte)b, run);
                    } else {
                        for (int k = 0; k < run; k++) {
                            Encode(data, (byte)b, 1);
                        }
                    }
                    bytes += run;
                }
                if (data.Count > 0) {
                    Queue('D', data.ToArray(), bytes);
                }
            }
            if (_end && _out.Count == 0) {
                State = Stage.SendWaitEof;
                Queue('Z', _discard ? new byte[] { (byte)'D' } : new byte[0], 0);
            }
        }
    }
}
