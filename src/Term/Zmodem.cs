// ZMODEM transfer of files, both ways, as described in Chuck Forsberg, "The ZMODEM Inter Application File Transfer
// Protocol" (https://gallium.inria.fr/~doligez/zmodem/zmodem.txt): CRC-16 and CRC-32, streaming with a window, resume of
// a half received file after its CRC was compared, and no commands from the other side.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One ZMODEM transfer: files sent to the other side, or received into a folder.</summary>
    public sealed class ZmodemTransfer : FileTransfer {
        const byte ZPAD = (byte)'*', ZDLE = 0x18, ZBIN = (byte)'A', ZHEX = (byte)'B', ZBIN32 = (byte)'C';
        const byte ZRQINIT = 0, ZRINIT = 1, ZSINIT = 2, ZACK = 3, ZFILE = 4, ZSKIP = 5, ZNAK = 6, ZABORT = 7, ZFIN = 8,
            ZRPOS = 9, ZDATA = 10, ZEOF = 11, ZFERR = 12, ZCRC = 13, ZCHALLENGE = 14, ZCAN = 16, ZFREECNT = 17, ZCOMMAND = 18;
        const byte ZCRCE = (byte)'h', ZCRCG = (byte)'i', ZCRCQ = (byte)'j', ZCRCW = (byte)'k';
        const byte CANFDX = 0x01, CANOVIO = 0x02, CANFC32 = 0x20, ESCCTL = 0x40;
        const byte ZCBIN = 1;
        const int Block = 1024, Window = 16384, AskEvery = 4096, LongestPacket = 32768;
        const long Again = 5000;            // ms before the opening header is repeated

        /// <summary>Where the transfer stands.</summary>
        public enum Stage {
            /// <summary>For the receiver's ZRINIT.</summary>
            SendWaitInit,
            /// <summary>A ZFILE is out; for ZRPOS or ZSKIP.</summary>
            SendWaitPosition,
            /// <summary>Data goes out.</summary>
            SendData,
            /// <summary>A ZEOF is out.</summary>
            SendWaitEofAnswer,
            /// <summary>A ZFIN is out.</summary>
            SendWaitFin,
            /// <summary>For a ZFILE or the end of the session.</summary>
            ReceiveWaitFile,
            /// <summary>The text after ZFILE or ZSINIT arrives.</summary>
            ReceiveInfo,
            /// <summary>The CRC of a half file was asked for.</summary>
            ReceiveWaitCrc,
            /// <summary>For ZDATA or ZEOF.</summary>
            ReceiveWaitData,
            /// <summary>Data packets arrive.</summary>
            ReceiveData,
            /// <summary>ZFIN was answered; for the sender's "OO".</summary>
            ReceiveWaitOver,
            /// <summary>Every file went through.</summary>
            Done,
            /// <summary>See Error.</summary>
            Failed
        }

        /// <summary>Where the reading of the received bytes stands.</summary>
        enum Wire { Hunt, Pad, Format, Hex, Binary, Data, Check }

        readonly bool _receiving;
        Wire _wire = Wire.Hunt;
        bool _escape;                       // the next byte follows a ZDLE
        bool _wide;                         // the frame read now has CRC-32
        bool _hexTail;                      // CR and LF of a hex header still come before its data
        readonly byte[] _head = new byte[14];
        int _headAt;
        readonly MemoryStream _packet = new MemoryStream();
        byte _end;                          // how the packet read now ends
        readonly byte[] _check = new byte[4];
        int _checkAt;
        int _cancels;                       // CAN bytes in a row
        int _tries;
        byte _info;                         // ZFILE or ZSINIT: whose text arrives
        string _offered;                    // receiving: the name of the file a half file may be
        long _offeredSize;
        int _overs;                         // receiving: the "O" of "OO" seen
        // sending
        int _index;
        bool _crc32;                        // the receiver checks CRC-32
        bool _escapeAll;                    // the receiver wants every control character escaped
        int _buffer;                        // the receiver's buffer (0: it takes a stream)
        bool _duplex = true;
        long _at, _acked, _asked, _frame;   // position sent, confirmed, of the last ZCRCQ, of the frame's start
        bool _paused;                       // a ZCRCW is out: nothing until its ZACK
        long _restarted = -1;               // the position a ZRPOS of this piece of input sent again
        bool _careful;                      // data was lost: one packet, then stream again after its ZACK
        byte _previous;                     // the last byte put out, for CR after "@"
        int _size = Block;                  // bytes per data packet: smaller on a bad line

        /// <summary>Where the transfer stands.</summary>
        public Stage State { get; private set; }

        /// <inheritdoc/>
        public override string Phase {
            get {
                if (State == Stage.SendWaitInit) {
                    return "Waiting: start rz on the other side";
                }
                if (State == Stage.ReceiveWaitFile && Finished.Count == 0) {
                    return "Waiting: start sz FILE on the other side";
                }
                return Progress();
            }
        }

        /// <inheritdoc/>
        protected override bool KeepHalf { get { return true; } }

        ZmodemTransfer(Action<byte[]> send, string folder, long nowMs, bool receiving) : base(send, folder, nowMs) {
            _receiving = receiving;
        }

        /// <summary>Sends files, one after the other; "rz" goes out first and starts a receiver at a shell prompt.</summary>
        public static ZmodemTransfer Sending(IEnumerable<string> files, Action<byte[]> send, long nowMs) {
            ZmodemTransfer t = new ZmodemTransfer(send, null, nowMs, false);
            t.Files.AddRange(files);
            t.State = Stage.SendWaitInit;
            t.Send(Encoding.ASCII.GetBytes("rz\r"));
            t.SendHex(ZRQINIT, 0);
            t.Deadline = nowMs + Again;
            return t;
        }

        /// <summary>Receives into a folder; a half file from an aborted transfer is resumed when its bytes match.</summary>
        public static ZmodemTransfer Receiving(string folder, Action<byte[]> send, long nowMs) {
            ZmodemTransfer t = new ZmodemTransfer(send, folder, nowMs, true);
            t.State = Stage.ReceiveWaitFile;
            t.SendInit();
            return t;
        }

        /// <summary>Says what this receiver can do.</summary>
        void SendInit() {
            SendHex(ZRINIT, (uint)(CANFDX | CANOVIO | CANFC32) << 24);
            Deadline = Now + Wait;
        }

        /// <inheritdoc/>
        protected override void SendAbort(string why) {
            Send(new byte[] { ZDLE, ZDLE, ZDLE, ZDLE, ZDLE, ZDLE, ZDLE, ZDLE, 8, 8, 8, 8, 8, 8, 8, 8 });
        }

        /// <inheritdoc/>
        protected override void NewInput() {
            _restarted = -1;
        }

        /// <inheritdoc/>
        protected override void Ended(bool ok) {
            State = ok ? Stage.Done : Stage.Failed;
        }

        /// <inheritdoc/>
        protected override void OnTime() {
            if (State == Stage.ReceiveWaitOver) {
                Succeed();                  // the sender left without "OO"
                return;
            }
            if (++_tries > Retries) {
                Abort("the other side does not answer");
                return;
            }
            Deadline = Now + Wait;
            switch (State) {
                case Stage.SendWaitInit:
                    SendHex(ZRQINIT, 0);
                    Deadline = Now + Again;
                    break;
                case Stage.SendWaitPosition:
                    SendFileHeader();
                    break;
                case Stage.SendData:
                    StartData(_acked);
                    break;
                case Stage.SendWaitEofAnswer:
                    SendHex(ZEOF, (uint)_at);
                    break;
                case Stage.SendWaitFin:
                    if (_tries > 2) {
                        Succeed();          // every file is through
                    } else {
                        SendHex(ZFIN, 0);
                    }
                    break;
                case Stage.ReceiveWaitFile:
                case Stage.ReceiveInfo:
                    State = Stage.ReceiveWaitFile;
                    _wire = Wire.Hunt;
                    SendInit();
                    break;
                case Stage.ReceiveWaitCrc:
                    Fresh();
                    break;
                case Stage.ReceiveWaitData:
                case Stage.ReceiveData:
                    Reposition();
                    break;
            }
        }

        /// <inheritdoc/>
        protected override bool Take(byte b) {
            if (State == Stage.ReceiveWaitOver) {
                if (b != (byte)'O') {
                    Succeed();
                    return b == '\r' || b == '\n' || b == 0x8A || b == 0x11;
                }
                if (++_overs == 2) {
                    Succeed();
                }
                return true;
            }
            _cancels = b == ZDLE ? _cancels + 1 : 0;
            if (_cancels >= 5) {
                Fail("cancelled by the other side");
                return true;
            }
            switch (_wire) {
                case Wire.Hunt:
                    if (b == ZPAD) {
                        _wire = Wire.Pad;
                    }
                    break;
                case Wire.Pad:
                    _wire = b == ZPAD ? Wire.Pad : b == ZDLE ? Wire.Format : Wire.Hunt;
                    break;
                case Wire.Format:
                    _headAt = 0;
                    _escape = false;
                    _wide = b == ZBIN32;
                    _wire = b == ZHEX ? Wire.Hex : b == ZBIN || b == ZBIN32 ? Wire.Binary : Wire.Hunt;
                    break;
                case Wire.Hex:
                    _head[_headAt++] = (byte)(b & 0x7F);
                    if (_headAt == 14) {
                        _wire = Wire.Hunt;
                        HexHeader();
                    }
                    break;
                case Wire.Binary:
                    int c = Unescape(b);
                    if (c < 0) {
                        break;
                    }
                    _head[_headAt++] = (byte)c;
                    if (_headAt == (_wide ? 9 : 7)) {
                        _wire = Wire.Hunt;
                        if (CheckOk(_head, 5, _head, 5)) {
                            Header(_head[0], Number(_head, 1));
                        } else {
                            Damaged();
                        }
                    }
                    break;
                case Wire.Data:
                    Data(b);
                    break;
                case Wire.Check:
                    int d = Unescape(b);
                    if (d < 0) {
                        break;
                    }
                    _check[_checkAt++] = (byte)d;
                    if (_checkAt == (_wide ? 4 : 2)) {
                        _wire = Wire.Hunt;
                        byte[] data = _packet.ToArray();
                        byte[] all = new byte[data.Length + 1];
                        Array.Copy(data, all, data.Length);
                        all[data.Length] = _end;
                        Packet(data, _end, CheckOk(all, all.Length, _check, 0));
                    }
                    break;
            }
            return true;
        }

        /// <summary>A byte behind the line's escaping; -1 when it gave none.</summary>
        int Unescape(byte b) {
            if ((b & 0x7F) == 0x11 || (b & 0x7F) == 0x13) {
                return -1;                  // flow control on the line
            }
            if (_escape) {
                _escape = false;
                if (b == 'l') {
                    return 0x7F;
                }
                if (b == 'm') {
                    return 0xFF;
                }
                return b == ZDLE ? -1 : b ^ 0x40;
            }
            if (b == ZDLE) {
                _escape = true;
                return -1;
            }
            return b;
        }

        /// <summary>One byte of a data packet: an escaped end letter closes it.</summary>
        void Data(byte b) {
            if (_escape && (b == ZCRCE || b == ZCRCG || b == ZCRCQ || b == ZCRCW)) {
                _escape = false;
                _end = b;
                _checkAt = 0;
                _wire = Wire.Check;
                return;
            }
            if (_hexTail && ((b & 0x7F) == '\r' || (b & 0x7F) == '\n')) {
                return;
            }
            int c = Unescape(b);
            if (c >= 0) {
                _hexTail = false;
                if (_packet.Length >= LongestPacket) {
                    _wire = Wire.Hunt;
                    Damaged();
                    return;
                }
                _packet.WriteByte((byte)c);
            }
        }

        /// <summary>Reads a data packet next.</summary>
        void ExpectData() {
            _packet.SetLength(0);
            _hexTail = !_wide && _headAt == 14;
            _escape = false;
            _wire = Wire.Data;
        }

        /// <summary>True when the check bytes fit the first n bytes of data, CRC-32 or CRC-16.</summary>
        bool CheckOk(byte[] data, int n, byte[] check, int at) {
            if (_wide) {
                uint c = 0xFFFFFFFFu;
                for (int i = 0; i < n; i++) {
                    c = Crc32(c, data[i]);
                }
                return ~c == (uint)Number(check, at);
            }
            int crc = 0;
            for (int i = 0; i < n; i++) {
                crc = Crc16(crc, data[i]);
            }
            return crc == (check[at] << 8 | check[at + 1]);
        }

        /// <summary>Four bytes, low byte first.</summary>
        static long Number(byte[] data, int at) {
            return (uint)(data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24);
        }

        /// <summary>A header in hex digits: type, four bytes, CRC-16.</summary>
        void HexHeader() {
            byte[] h = new byte[7];
            for (int i = 0; i < 7; i++) {
                int hi = Digit(_head[2 * i]), lo = Digit(_head[2 * i + 1]);
                if (hi < 0 || lo < 0) {
                    Damaged();
                    return;
                }
                h[i] = (byte)(hi << 4 | lo);
            }
            _wide = false;
            if (CheckOk(h, 5, h, 5)) {
                Header(h[0], Number(h, 1));
            } else {
                Damaged();
            }
        }

        /// <summary>The value of a hex digit, -1 for another byte.</summary>
        static int Digit(byte b) {
            return b >= '0' && b <= '9' ? b - '0' : b >= 'a' && b <= 'f' ? b - 'a' + 10 : -1;
        }

        /// <summary>A header or packet arrived broken: asks again where that helps.</summary>
        void Damaged() {
            if (!_receiving) {
                return;
            }
            if (State == Stage.ReceiveData || State == Stage.ReceiveWaitData) {
                Reposition();
            } else {
                SendHex(ZNAK, 0);
            }
        }

        /// <summary>Asks the sender to go on at the position this side has.</summary>
        void Reposition() {
            State = Stage.ReceiveWaitData;
            _wire = Wire.Hunt;
            Deadline = Now + Wait;
            SendHex(ZRPOS, (uint)Count);
        }

        /// <summary>A header with a good check.</summary>
        void Header(byte type, long value) {
            if (type == ZABORT || type == ZFERR || type == ZCAN) {
                Fail("stopped by the other side");
                return;
            }
            if (_receiving) {
                ReceiverHeader(type, value);
            } else {
                SenderHeader(type, value);
            }
        }

        // ---- receiving ----

        /// <summary>A header from the sender.</summary>
        void ReceiverHeader(byte type, long value) {
            Deadline = Now + Wait;
            switch (type) {
                case ZRQINIT:
                    if (State == Stage.ReceiveWaitFile) {
                        SendInit();
                    }
                    break;
                case ZSINIT:
                case ZFILE:
                    if (type == ZFILE && Half != null) {
                        Reposition();       // the offer came twice: the file is open already
                        break;
                    }
                    _info = type;
                    State = Stage.ReceiveInfo;
                    ExpectData();
                    break;
                case ZFREECNT:
                    SendHex(ZACK, 0);
                    break;
                case ZCOMMAND:
                    Abort("the other side asked to run a command");
                    break;
                case ZCRC:
                    if (State == Stage.ReceiveWaitCrc) {
                        Compare((uint)value);
                    }
                    break;
                case ZDATA:
                    if (Half == null) {
                        break;
                    }
                    if (value != Count) {
                        Reposition();
                    } else {
                        State = Stage.ReceiveData;
                        ExpectData();
                    }
                    break;
                case ZEOF:
                    if (Half != null && value == Count) {
                        Finished.Add(Name);
                        CloseFile();
                        _tries = 0;
                        State = Stage.ReceiveWaitFile;
                        SendInit();
                    }
                    break;
                case ZFIN:
                    SendHex(ZFIN, 0);
                    CloseFile();
                    State = Stage.ReceiveWaitOver;
                    Deadline = Now + 1000;
                    break;
            }
        }

        /// <summary>A data packet from the sender.</summary>
        void Packet(byte[] data, byte end, bool good) {
            Deadline = Now + Wait;
            if (State == Stage.ReceiveInfo) {
                if (!good) {
                    State = Stage.ReceiveWaitFile;
                    SendHex(ZNAK, 0);
                } else if (_info == ZSINIT) {
                    State = Stage.ReceiveWaitFile;
                    SendHex(ZACK, 1);
                } else {
                    Offer(data);
                }
                return;
            }
            if (State != Stage.ReceiveData) {
                return;
            }
            if (!good) {
                if (++_tries > Retries) {
                    Abort("too many errors");
                } else {
                    Reposition();
                }
                return;
            }
            _tries = 0;
            File.Write(data, 0, data.Length);
            Count += data.Length;
            if (end == ZCRCQ || end == ZCRCW) {
                SendHex(ZACK, (uint)Count);
            }
            if (end == ZCRCG || end == ZCRCQ) {
                ExpectData();
            } else {
                State = Stage.ReceiveWaitData;
            }
        }

        /// <summary>A file is offered: resumes a shorter file of that name after comparing, else takes a free name.</summary>
        void Offer(byte[] info) {
            int end = Array.IndexOf(info, (byte)0);
            if (end < 0) {
                Abort("a file offer without a name");
                return;
            }
            _offered = SafeName(Encoding.UTF8.GetString(info, 0, end));
            long length = 0;
            int digits = 0;
            for (int i = end + 1; i < info.Length && info[i] >= '0' && info[i] <= '9' && digits < 18; i++) {
                length = length * 10 + (info[i] - '0');
                digits++;
            }
            _offeredSize = digits > 0 ? length : -1;
            string path = Path.Combine(Folder, _offered);
            FileInfo there = new FileInfo(path);
            if (there.Exists && there.Length > 0 && there.Length < _offeredSize) {
                State = Stage.ReceiveWaitCrc;
                SendHex(ZCRC, (uint)there.Length);
                return;
            }
            Fresh();
        }

        /// <summary>Receives the offered file from its start, under a free name.</summary>
        void Fresh() {
            CreateTarget(FreePath(_offered), _offeredSize);
            Reposition();
        }

        /// <summary>The sender's CRC of as many bytes as the half file has: equal means resume.</summary>
        void Compare(uint theirs) {
            string path = Path.Combine(Folder, _offered);
            uint c = 0xFFFFFFFFu;
            long length = 0;
            using (FileStream f = System.IO.File.OpenRead(path)) {
                byte[] buffer = new byte[65536];
                int n;
                while ((n = f.Read(buffer, 0, buffer.Length)) > 0) {
                    for (int i = 0; i < n; i++) {
                        c = Crc32(c, buffer[i]);
                    }
                    length += n;
                }
            }
            if (~c != theirs) {
                Fresh();
                return;
            }
            FileGuard.Check(path);
            File = new FileStream(path, FileMode.Append, FileAccess.Write);
            Half = path;
            Name = _offered;
            Size = _offeredSize;
            Count = length;
            Reposition();
        }

        // ---- sending ----

        /// <summary>A header from the receiver.</summary>
        void SenderHeader(byte type, long value) {
            if (type == ZCHALLENGE) {
                SendHex(ZACK, (uint)value);
                return;
            }
            switch (State) {
                case Stage.SendWaitInit:
                    if (type == ZRINIT) {
                        int flags = (int)(value >> 24);
                        _crc32 = (flags & CANFC32) != 0;
                        _escapeAll = (flags & ESCCTL) != 0;
                        _duplex = (flags & CANFDX) != 0 && (flags & CANOVIO) != 0;
                        _buffer = (int)(value & 0xFFFF);
                        NextFile();
                    }
                    break;
                case Stage.SendWaitPosition:
                    if (type == ZRPOS) {
                        _tries = 0;
                        StartData(value);
                    } else if (type == ZSKIP) {
                        Skip();
                    } else if (type == ZCRC) {
                        SendCrc(value);
                    }
                    break;
                case Stage.SendData:
                    if (type == ZACK && value <= _at && value >= _acked) {
                        _tries = 0;
                        _acked = value;
                        _size = Math.Min(Block, _size * 2);
                        _careful = false;
                        Count = value;
                        Deadline = Now + Wait;
                        if (_paused) {
                            _paused = false;
                            StartData(value);
                        } else {
                            Pump(new MemoryStream());
                        }
                    } else if (type == ZRPOS) {
                        Back(value);
                    } else if (type == ZSKIP) {
                        Skip();
                    }
                    break;
                case Stage.SendWaitEofAnswer:
                    if (type == ZRINIT) {
                        _tries = 0;
                        Count = Size;
                        Finished.Add(Name);
                        CloseFile();
                        _index++;
                        NextFile();
                    } else if (type == ZRPOS) {
                        Back(value);
                    } else if (type == ZSKIP) {
                        Skip();
                    }
                    break;
                case Stage.SendWaitFin:
                    if (type == ZFIN) {
                        Send(new byte[] { (byte)'O', (byte)'O' });
                        Succeed();
                    }
                    break;
            }
        }

        /// <summary>The receiver lost data: goes on at its position, giving up after too many times at one place.</summary>
        void Back(long position) {
            if (position == _restarted) {       // the same cry again, queued before the first was answered
                return;
            }
            _restarted = position;
            if (position > _acked) {
                _tries = 0;
            } else if (++_tries > Retries) {
                Abort("too many errors");
                return;
            }
            _size = Math.Max(128, _size / 2);
            _careful = true;            // else every repeated ZRPOS piles a whole window on the line
            StartData(position);
        }

        /// <summary>The receiver does not want this file.</summary>
        void Skip() {
            CloseFile();
            _index++;
            NextFile();
        }

        /// <summary>Offers the next file, or ends the session.</summary>
        void NextFile() {
            Deadline = Now + Wait;
            if (_index >= Files.Count) {
                State = Stage.SendWaitFin;
                SendHex(ZFIN, 0);
                return;
            }
            OpenSource(Files[_index]);
            State = Stage.SendWaitPosition;
            SendFileHeader();
        }

        /// <summary>ZFILE with the name, the length and the time of the file.</summary>
        void SendFileHeader() {
            long time = new DateTimeOffset(System.IO.File.GetLastWriteTimeUtc(Files[_index]), TimeSpan.Zero).ToUnixTimeSeconds();
            string info = Name + "\0" + Size + " " + Convert.ToString(Math.Max(0, time), 8) + " 100644 0 " + (Files.Count - _index) + " " + Size + "\0";
            byte[] text = Encoding.UTF8.GetBytes(info);
            MemoryStream o = new MemoryStream();
            PutHeader(o, ZFILE, (uint)ZCBIN << 24);
            PutPacket(o, text, text.Length, ZCRCW);
            Send(o.ToArray());
        }

        /// <summary>The CRC of the first bytes of the file, for a receiver that has a half file (0: the whole file).</summary>
        void SendCrc(long count) {
            long left = count <= 0 || count > Size ? Size : count;
            uint c = 0xFFFFFFFFu;
            byte[] buffer = new byte[65536];
            File.Position = 0;
            while (left > 0) {
                int n = (int)Math.Min(buffer.Length, left);
                ReadFully(buffer, n);
                for (int i = 0; i < n; i++) {
                    c = Crc32(c, buffer[i]);
                }
                left -= n;
            }
            SendHex(ZCRC, ~c);
            Deadline = Now + Wait;
        }

        /// <summary>A new data frame at a position.</summary>
        void StartData(long position) {
            if (position > Size) {
                Abort("the other side asked for a position behind the end of the file");
                return;
            }
            State = Stage.SendData;
            File.Position = position;
            _at = position;
            _acked = position;
            _asked = position;
            _frame = position;
            _paused = false;
            Count = position;
            Deadline = Now + Wait;
            MemoryStream o = new MemoryStream();
            PutHeader(o, ZDATA, (uint)position);
            Pump(o);
        }

        /// <summary>Sends packets until the window is full or the file is out.</summary>
        void Pump(MemoryStream o) {
            byte[] data = new byte[Block];
            while (!_paused && State == Stage.SendData && (_at - _acked < Window || _at >= Size)) {
                int n = (int)Math.Min(_size, Size - _at);
                if (_buffer > 0) {
                    n = (int)Math.Min(n, _buffer - (_at - _frame));
                }
                ReadFully(data, n);
                _at += n;
                byte end = ZCRCG;
                if (_at >= Size) {
                    end = ZCRCE;
                } else if (!_duplex || _careful || (_buffer > 0 && _at - _frame >= _buffer)) {
                    end = ZCRCW;
                } else if (_at - _asked >= AskEvery) {
                    end = ZCRCQ;
                    _asked = _at;
                }
                PutPacket(o, data, n, end);
                if (end == ZCRCW) {
                    _paused = true;
                } else if (end == ZCRCE) {
                    State = Stage.SendWaitEofAnswer;
                    Deadline = Now + Wait;
                    PutHex(o, ZEOF, (uint)_at);
                }
            }
            if (o.Length > 0) {
                Send(o.ToArray());
            }
        }

        // ---- frames out ----

        /// <summary>Sends a hex header.</summary>
        void SendHex(byte type, uint value) {
            MemoryStream o = new MemoryStream();
            PutHex(o, type, value);
            Send(o.ToArray());
        }

        /// <summary>A header as the receiver reads it best: hex digits.</summary>
        void PutHex(MemoryStream o, byte type, uint value) {
            byte[] h = { type, (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) };
            int crc = 0;
            StringBuilder s = new StringBuilder("**\u0018B");
            for (int i = 0; i < h.Length; i++) {
                crc = Crc16(crc, h[i]);
                s.Append(h[i].ToString("x2"));
            }
            s.Append(crc.ToString("x4"));
            s.Append("\r\u008A");
            if (type != ZACK && type != ZFIN) {
                s.Append('\u0011');
            }
            for (int i = 0; i < s.Length; i++) {
                o.WriteByte((byte)s[i]);
            }
        }

        /// <summary>A binary header, with CRC-32 where the receiver takes it.</summary>
        void PutHeader(MemoryStream o, byte type, uint value) {
            o.WriteByte(ZPAD);
            o.WriteByte(ZDLE);
            o.WriteByte(_crc32 ? ZBIN32 : ZBIN);
            byte[] h = { type, (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) };
            for (int i = 0; i < h.Length; i++) {
                PutEscaped(o, h[i]);
            }
            PutCheck(o, h, h.Length, null);
        }

        /// <summary>A data packet and its end letter.</summary>
        void PutPacket(MemoryStream o, byte[] data, int n, byte end) {
            for (int i = 0; i < n; i++) {
                PutEscaped(o, data[i]);
            }
            o.WriteByte(ZDLE);
            o.WriteByte(end);
            PutCheck(o, data, n, end);
            if (end == ZCRCW) {
                o.WriteByte(0x11);
            }
        }

        /// <summary>The CRC of n bytes and, after a packet, its end letter.</summary>
        void PutCheck(MemoryStream o, byte[] data, int n, byte? end) {
            if (_crc32) {
                uint c = 0xFFFFFFFFu;
                for (int i = 0; i < n; i++) {
                    c = Crc32(c, data[i]);
                }
                if (end.HasValue) {
                    c = Crc32(c, end.Value);
                }
                c = ~c;
                for (int i = 0; i < 4; i++) {
                    PutEscaped(o, (byte)(c >> (8 * i)));
                }
                return;
            }
            int crc = 0;
            for (int i = 0; i < n; i++) {
                crc = Crc16(crc, data[i]);
            }
            if (end.HasValue) {
                crc = Crc16(crc, end.Value);
            }
            PutEscaped(o, (byte)(crc >> 8));
            PutEscaped(o, (byte)crc);
        }

        /// <summary>A byte, escaped when the line could take it for something else.</summary>
        void PutEscaped(MemoryStream o, byte b) {
            int low = b & 0x7F;
            bool escape = b == ZDLE || low == 0x10 || low == 0x11 || low == 0x13 || (low == 0x0D && (_previous & 0x7F) == '@')
                || (_escapeAll && (b & 0x60) == 0);
            if (escape) {
                o.WriteByte(ZDLE);
                o.WriteByte((byte)(b ^ 0x40));
            } else {
                o.WriteByte(b);
            }
            _previous = b;
        }
    }
}
