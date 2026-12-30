// XMODEM (checksum, CRC, 1K blocks) and YMODEM batch transfer of files, both ways, as described in Chuck Forsberg,
// "XMODEM/YMODEM Protocol Reference" (https://techheap.packetizer.com/communications/modems/xmodem-ymodem_reference.html).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One XMODEM or YMODEM transfer: files sent to the other side, or received.</summary>
    public sealed class YmodemTransfer : FileTransfer {
        const byte SOH = 0x01, STX = 0x02, EOT = 0x04, ACK = 0x06, NAK = 0x15, CAN = 0x18, BS = 0x08, PAD = 0x1A, CRC = (byte)'C';
        const int ShortBlock = 128, LongBlock = 1024;
        const long AskAgain = 3000;         // ms between the receiver's "C"
        const long LastWait = 2000;         // ms for the answer to the closing header: every file is through by then
        const long Quiet = 500;             // ms of silence that end a damaged block
        const int CrcAsks = 4;              // "C" from an XMODEM receiver before it settles for checksums

        /// <summary>Where the transfer stands.</summary>
        public enum Stage {
            /// <summary>For "C" before a file's header.</summary>
            SendWaitStart,
            /// <summary>The header is out.</summary>
            SendWaitHeaderAck,
            /// <summary>For "C" before the data.</summary>
            SendWaitDataStart,
            /// <summary>A data block is out.</summary>
            SendWaitBlockAck,
            /// <summary>The end of a file is out.</summary>
            SendWaitEotAck,
            /// <summary>XMODEM: for the first block.</summary>
            ReceiveWaitFirst,
            /// <summary>For the next header.</summary>
            ReceiveWaitHeader,
            /// <summary>Data blocks arrive.</summary>
            ReceiveData,
            /// <summary>The first EOT was refused.</summary>
            ReceiveSecondEot,
            /// <summary>Every file went through.</summary>
            Done,
            /// <summary>See Error.</summary>
            Failed
        }

        /// <summary>Which part of a block the receiver reads.</summary>
        enum Part { Lead, Number, Complement, Data, Check }

        readonly bool _receiving;
        readonly bool _x;                   // XMODEM: one file, no header, no length
        readonly bool _oneK;                // XMODEM sending: 1 KB blocks
        int _index;                         // sending: the file of Files
        bool _crc = true;                   // CRC blocks (else a checksum)
        bool _last;                         // sending: the header sent was the empty one
        byte[] _out;                        // the block to repeat
        byte _number;                       // the number of the block sent or expected
        int _length;                        // bytes of file data in the block sent
        bool _short;                        // a bad line: no more 1 KB blocks
        int _tries;
        int _cancels;                       // CAN bytes in a row
        bool _damaged;                      // receiving: waiting for silence, then NAK
        Part _part = Part.Lead;
        byte[] _block = new byte[LongBlock];
        int _at;
        byte _got, _complement, _high;

        /// <summary>Where the transfer stands.</summary>
        public Stage State { get; private set; }

        /// <inheritdoc/>
        public override string Phase {
            get {
                if (State == Stage.SendWaitStart && Count == 0 && Finished.Count == 0) {
                    return _x ? "Waiting: start rx on the other side" : "Waiting: start rb on the other side";
                }
                if (State == Stage.ReceiveWaitFirst) {
                    return "Waiting: start sx FILE on the other side";
                }
                if (State == Stage.ReceiveWaitHeader && Finished.Count == 0) {
                    return "Waiting: start sb FILE on the other side";
                }
                return Progress();
            }
        }

        YmodemTransfer(Action<byte[]> send, string folder, long nowMs, bool receiving, bool x, bool oneK) : base(send, folder, nowMs) {
            _receiving = receiving;
            _x = x;
            _oneK = oneK;
        }

        /// <summary>Sends files with YMODEM, one after the other; nowMs is any millisecond clock, the same as for Tick.</summary>
        public static YmodemTransfer Sending(IEnumerable<string> files, Action<byte[]> send, long nowMs) {
            YmodemTransfer t = new YmodemTransfer(send, null, nowMs, false, false, false);
            t.Files.AddRange(files);
            t.State = Stage.SendWaitStart;
            return t;
        }

        /// <summary>Receives with YMODEM what the other side sends into a folder; a name that exists gets a number.</summary>
        public static YmodemTransfer Receiving(string folder, Action<byte[]> send, long nowMs) {
            YmodemTransfer t = new YmodemTransfer(send, folder, nowMs, true, false, false);
            t.State = Stage.ReceiveWaitHeader;
            t.Ask();
            return t;
        }

        /// <summary>Sends one file with XMODEM; the receiver chooses CRC or checksum, oneK takes 1 KB blocks with CRC.</summary>
        public static YmodemTransfer XmodemSending(string file, bool oneK, Action<byte[]> send, long nowMs) {
            YmodemTransfer t = new YmodemTransfer(send, null, nowMs, false, true, oneK);
            t.Files.Add(file);
            t.State = Stage.SendWaitStart;
            return t;
        }

        /// <summary>
        /// Receives one file with XMODEM into a path (an existing name gets a number). crc asks for CRC blocks and
        /// falls back to checksums. XMODEM sends no length: the file ends with the padding of its last block.
        /// </summary>
        public static YmodemTransfer XmodemReceiving(string path, bool crc, Action<byte[]> send, long nowMs) {
            YmodemTransfer t = new YmodemTransfer(send, Path.GetDirectoryName(Path.GetFullPath(path)), nowMs, true, true, false);
            t._crc = crc;
            t.CreateTarget(t.FreePath(Path.GetFileName(path)), -1);
            t._number = 1;
            t.State = Stage.ReceiveWaitFirst;
            t.Ask();
            return t;
        }

        /// <inheritdoc/>
        protected override bool Take(byte b) {
            if (_receiving) {
                ReceiveByte(b);
            } else {
                SendByte(b);
            }
            return true;
        }

        /// <inheritdoc/>
        protected override void OnTime() {
            if (_damaged) {
                _damaged = false;
                _part = Part.Lead;
                Retry(NakByte());
                return;
            }
            switch (State) {
                case Stage.SendWaitStart:
                case Stage.SendWaitDataStart:
                    Abort("the other side did not start");
                    break;
                case Stage.SendWaitHeaderAck:
                    if (_last) {
                        Succeed();      // every file is through; some receivers leave without this answer
                    } else {
                        Retry(_out);
                    }
                    break;
                case Stage.SendWaitBlockAck:
                case Stage.SendWaitEotAck:
                    Retry(_out);
                    break;
                case Stage.ReceiveWaitFirst:
                case Stage.ReceiveWaitHeader:
                    if (++_tries > StartWait / AskAgain) {
                        Abort("the other side did not send");
                        break;
                    }
                    if (State == Stage.ReceiveWaitFirst && _tries >= CrcAsks) {
                        _crc = false;
                    }
                    _part = Part.Lead;
                    Ask();
                    break;
                case Stage.ReceiveData:
                case Stage.ReceiveSecondEot:
                    _part = Part.Lead;
                    Retry(NakByte());
                    break;
            }
        }

        /// <summary>The single byte NAK.</summary>
        static byte[] NakByte() {
            return new byte[] { NAK };
        }

        /// <summary>Sends again, or gives up after too many times.</summary>
        void Retry(byte[] what) {
            if (++_tries > Retries) {
                Abort("too many errors");
                return;
            }
            Send(what);
            Deadline = Now + Wait;
        }

        /// <summary>Sends a block or byte and waits in a state for its answer.</summary>
        void Put(byte[] what, Stage next) {
            _out = what;
            _tries = 0;
            State = next;
            Deadline = Now + Wait;
            Send(what);
        }

        /// <summary>The receiver asks for the next header or the first block.</summary>
        void Ask() {
            Deadline = Now + AskAgain;
            Send(new byte[] { _crc ? CRC : NAK });
        }

        /// <inheritdoc/>
        protected override void SendAbort(string why) {
            Send(new byte[] { CAN, CAN, CAN, CAN, CAN, CAN, CAN, CAN, BS, BS, BS, BS, BS, BS, BS, BS });
        }

        /// <inheritdoc/>
        protected override void Ended(bool ok) {
            State = ok ? Stage.Done : Stage.Failed;
        }

        /// <summary>True when the second CAN in a row arrived.</summary>
        bool Cancelled(byte b) {
            _cancels = b == CAN ? _cancels + 1 : 0;
            if (_cancels < 2) {
                return false;
            }
            Fail("cancelled by the other side");
            return true;
        }

        /// <summary>One byte of the receiver's answers.</summary>
        void SendByte(byte b) {
            if (Cancelled(b)) {
                return;
            }
            switch (State) {
                case Stage.SendWaitStart:
                    if (b == CRC || b == NAK) {
                        _crc = b == CRC;
                        if (_x) {
                            OpenSource(Files[0]);
                            _number = 1;
                            SendData();
                        } else {
                            SendHeader();
                        }
                    }
                    break;
                case Stage.SendWaitHeaderAck:
                    if (b == ACK) {
                        if (_last) {
                            Succeed();
                        } else {
                            State = Stage.SendWaitDataStart;
                            Deadline = Now + Wait;
                        }
                    } else if (b == NAK) {
                        Retry(_out);
                    }
                    break;
                case Stage.SendWaitDataStart:
                    if (b == CRC || b == NAK) {
                        _number = 1;
                        SendData();
                    }
                    break;
                case Stage.SendWaitBlockAck:
                    if (b == ACK) {
                        Count += _length;
                        _number++;
                        SendData();
                    } else if (b == NAK) {
                        if (!_short && _tries >= 2 && _out[0] == STX) {
                            _short = true;              // the same block number again, as 128 bytes
                            File.Position = Count;
                            SendData();
                        } else {
                            Retry(_out);
                        }
                    }
                    break;
                case Stage.SendWaitEotAck:
                    if (b == ACK) {
                        Finished.Add(Name);
                        CloseFile();
                        _index++;
                        if (_x) {
                            Succeed();
                        } else {
                            State = Stage.SendWaitStart;
                            Deadline = Now + Wait;
                        }
                    } else if (b == NAK) {
                        Retry(_out);
                    }
                    break;
            }
        }

        /// <summary>Block 0: name and length of the next file, or all zero after the last one.</summary>
        void SendHeader() {
            byte[] info = new byte[0];
            _last = _index >= Files.Count;
            if (!_last) {
                OpenSource(Files[_index]);
                info = Encoding.UTF8.GetBytes(Name + "\0" + Size);
                if (info.Length >= LongBlock) {
                    throw new IOException("the file name is too long");
                }
            }
            byte[] data = new byte[info.Length < ShortBlock ? ShortBlock : LongBlock];
            Array.Copy(info, data, info.Length);
            Put(Frame(0, data), Stage.SendWaitHeaderAck);
            if (_last) {
                Deadline = Now + LastWait;
            }
        }

        /// <summary>The next data block, or the end of the file.</summary>
        void SendData() {
            long left = Size - Count;
            if (left <= 0) {
                Put(new byte[] { EOT }, Stage.SendWaitEotAck);
                return;
            }
            // 1 KB blocks came with CRC; a checksum receiver gets short ones; XMODEM sends no length, so it pads
            // no more than one short block
            bool big = _crc && !_short && (_x ? _oneK && left >= LongBlock : left > ShortBlock);
            byte[] data = new byte[big ? LongBlock : ShortBlock];
            _length = (int)Math.Min(data.Length, left);
            ReadFully(data, _length);
            for (int i = _length; i < data.Length; i++) {
                data[i] = PAD;
            }
            Put(Frame(_number, data), Stage.SendWaitBlockAck);
        }

        /// <summary>A block on the wire: lead, number, its complement, data, CRC or checksum.</summary>
        byte[] Frame(byte number, byte[] data) {
            byte[] f = new byte[3 + data.Length + (_crc ? 2 : 1)];
            f[0] = data.Length == LongBlock ? STX : SOH;
            f[1] = number;
            f[2] = (byte)~number;
            Array.Copy(data, 0, f, 3, data.Length);
            if (_crc) {
                int c = BlockCrc(data);
                f[f.Length - 2] = (byte)(c >> 8);
                f[f.Length - 1] = (byte)c;
            } else {
                f[f.Length - 1] = Sum(data);
            }
            return f;
        }

        /// <summary>The CRC-16 of a block.</summary>
        static int BlockCrc(byte[] data) {
            int c = 0;
            for (int i = 0; i < data.Length; i++) {
                c = Crc16(c, data[i]);
            }
            return c;
        }

        /// <summary>The sum of a block's bytes, the check of the first XMODEM.</summary>
        static byte Sum(byte[] data) {
            int sum = 0;
            for (int i = 0; i < data.Length; i++) {
                sum += data[i];
            }
            return (byte)sum;
        }

        /// <summary>One byte from the sender.</summary>
        void ReceiveByte(byte b) {
            if (_damaged) {
                Deadline = Now + Quiet;
                return;
            }
            switch (_part) {
                case Part.Lead:
                    if (Cancelled(b)) {
                        return;
                    }
                    if (b == SOH || b == STX) {
                        _block = new byte[b == STX ? LongBlock : ShortBlock];
                        _part = Part.Number;
                        if (State == Stage.ReceiveWaitFirst) {
                            State = Stage.ReceiveData;
                            _tries = 0;
                        }
                        Deadline = Now + Wait;
                    } else if (b == EOT) {
                        EndOfFile();
                    }
                    break;
                case Part.Number:
                    _got = b;
                    _part = Part.Complement;
                    break;
                case Part.Complement:
                    _complement = b;
                    _at = 0;
                    _part = Part.Data;
                    break;
                case Part.Data:
                    _block[_at++] = b;
                    if (_at == _block.Length) {
                        _at = 0;
                        _part = Part.Check;
                    }
                    break;
                case Part.Check:
                    bool good;
                    if (_crc) {
                        if (_at == 0) {
                            _high = b;
                            _at = 1;
                            return;
                        }
                        good = BlockCrc(_block) == (_high << 8 | b);
                    } else {
                        good = Sum(_block) == b;
                    }
                    _part = Part.Lead;
                    Deadline = Now + Wait;
                    if ((byte)~_got != _complement || !good) {
                        _damaged = true;
                        Deadline = Now + Quiet;
                        return;
                    }
                    Block();
                    break;
            }
        }

        /// <summary>A block that arrived whole.</summary>
        void Block() {
            if (State == Stage.ReceiveWaitHeader) {
                if (_got == 0) {
                    Header();
                }
                return;                 // else a repeated data block of the file before
            }
            if (_got == _number) {
                int n = _block.Length;
                if (Size >= 0) {
                    n = (int)Math.Min(n, Size - Count);
                }
                File.Write(_block, 0, n);
                Count += n;
                _number++;
                _tries = 0;
                Send(new byte[] { ACK });
            } else if (_got == (byte)(_number - 1)) {
                Send(new byte[] { ACK });           // our ACK was lost
                if (_got == 0 && !_x) {
                    Send(new byte[] { CRC });
                }
            } else {
                Abort("a block is missing");
            }
        }

        /// <summary>Block 0: opens the file it names, or ends the transfer when it is empty.</summary>
        void Header() {
            _tries = 0;
            if (_block[0] == 0) {
                Send(new byte[] { ACK });
                Succeed();
                return;
            }
            int end = Array.IndexOf(_block, (byte)0);
            if (end < 0) {
                Abort("a header without a name");
                return;
            }
            string name = SafeName(Encoding.UTF8.GetString(_block, 0, end));
            long length = 0;
            int digits = 0;
            for (int i = end + 1; i < _block.Length && _block[i] >= '0' && _block[i] <= '9' && digits < 18; i++) {
                length = length * 10 + (_block[i] - '0');
                digits++;
            }
            CreateTarget(FreePath(name), digits > 0 ? length : -1);     // -1: no length sent, every byte counts
            _number = 1;
            State = Stage.ReceiveData;
            Send(new byte[] { ACK });
            Send(new byte[] { CRC });
        }

        /// <summary>EOT: the first one is refused, the second one ends the file.</summary>
        void EndOfFile() {
            if (State == Stage.ReceiveData || State == Stage.ReceiveWaitFirst) {
                State = Stage.ReceiveSecondEot;
                Deadline = Now + Wait;
                Send(NakByte());
            } else if (State == Stage.ReceiveSecondEot) {
                if (Size >= 0 && Count < Size) {
                    Abort("the file ended too early");
                    return;
                }
                Finished.Add(Name);
                CloseFile();
                Send(new byte[] { ACK });
                if (_x) {
                    Succeed();
                    return;
                }
                State = Stage.ReceiveWaitHeader;
                _number = 0;
                _tries = 0;
                Ask();
            }
        }
    }
}
