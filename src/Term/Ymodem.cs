// YMODEM batch transfer of files, both ways, as described in Chuck Forsberg, "XMODEM/YMODEM Protocol Reference"
// (https://techheap.packetizer.com/communications/modems/xmodem-ymodem_reference.html). The transfer knows no link and
// no screen: received bytes go in by Input, time passes by Tick, bytes to send come out of the Send handler.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One YMODEM transfer: files sent to the other side, or received into a folder.</summary>
    public sealed class YmodemTransfer : IJobProgress {
        const byte SOH = 0x01, STX = 0x02, EOT = 0x04, ACK = 0x06, NAK = 0x15, CAN = 0x18, BS = 0x08, PAD = 0x1A, CRC = (byte)'C';
        const int ShortBlock = 128, LongBlock = 1024;
        const long StartWait = 60000;       // ms until the other side has to have started
        const long Wait = 10000;            // ms for an answer or a block
        const long AskAgain = 3000;         // ms between the receiver's "C"
        const long LastWait = 2000;         // ms for the answer to the closing header: every file is through by then
        const long Quiet = 500;             // ms of silence that end a damaged block
        const int Retries = 10;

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

        readonly Action<byte[]> _send;
        readonly List<string> _files = new List<string>();
        readonly string _folder;
        readonly bool _receiving;
        FileStream _file;
        string _path;                       // the file being received (null: none open)
        string _name = "";
        long _done, _total;
        int _index;                         // sending: the file of _files
        bool _crc = true;                   // sending: the receiver asked for CRC (else checksum)
        bool _last;                         // sending: the header sent was the empty one
        byte[] _out;                        // the block to repeat
        byte _number;                       // the number of the block sent or expected
        int _length;                        // bytes of file data in the block sent
        int _tries;
        long _now, _deadline;
        int _cancels;                       // CAN bytes in a row
        bool _damaged;                      // receiving: waiting for silence, then NAK
        Part _part = Part.Lead;
        byte[] _block = new byte[LongBlock];
        int _at;
        byte _got, _complement, _high;
        bool _cancel;

        /// <summary>Where the transfer stands.</summary>
        public Stage State { get; private set; }
        /// <summary>Why it failed ("" else).</summary>
        public string Error { get; private set; } = "";
        /// <summary>The names of the files that went through.</summary>
        public List<string> Finished { get; } = new List<string>();
        /// <summary>True when the transfer is over, well or not.</summary>
        public bool Over { get { return State == Stage.Done || State == Stage.Failed; } }

        /// <inheritdoc/>
        public string Phase {
            get {
                if (State == Stage.SendWaitStart && _done == 0 && Finished.Count == 0) {
                    return "Waiting: start rb on the other side";
                }
                if (State == Stage.ReceiveWaitHeader && Finished.Count == 0) {
                    return "Waiting: start sb FILE on the other side";
                }
                return _name + "  " + _done + (_total > 0 ? " of " + _total : "") + " bytes";
            }
        }
        /// <inheritdoc/>
        public long Done { get { return _done; } }
        /// <inheritdoc/>
        public long Total { get { return _total; } }
        /// <inheritdoc/>
        public bool CancelRequested { get { return _cancel; } }

        YmodemTransfer(Action<byte[]> send, string folder, bool receiving) {
            _send = send;
            _folder = folder;
            _receiving = receiving;
        }

        /// <summary>Sends files, one after the other; nowMs is any millisecond clock, the same as for Tick.</summary>
        public static YmodemTransfer Sending(IEnumerable<string> files, Action<byte[]> send, long nowMs) {
            YmodemTransfer t = new YmodemTransfer(send, null, false);
            t._files.AddRange(files);
            t._now = nowMs;
            t.State = Stage.SendWaitStart;
            t._deadline = nowMs + StartWait;
            return t;
        }

        /// <summary>Receives the files the other side sends into a folder; a name that exists gets a number.</summary>
        public static YmodemTransfer Receiving(string folder, Action<byte[]> send, long nowMs) {
            YmodemTransfer t = new YmodemTransfer(send, folder, true);
            t._now = nowMs;
            t.State = Stage.ReceiveWaitHeader;
            t.Ask();
            return t;
        }

        /// <summary>Stops the transfer and tells the other side.</summary>
        public void Cancel() {
            if (Over) {
                return;
            }
            _cancel = true;
            Abort("cancelled");
        }

        /// <summary>Takes received bytes; returns how many belong to the transfer (the rest came after its end).</summary>
        public int Input(byte[] data, long nowMs) {
            _now = nowMs;
            int i = 0;
            try {
                while (i < data.Length && !Over) {
                    byte b = data[i++];
                    if (_receiving) {
                        ReceiveByte(b);
                    } else {
                        SendByte(b);
                    }
                }
            } catch (IOException ex) {
                Abort(ex.Message);
            } catch (UnauthorizedAccessException ex) {
                Abort(ex.Message);
            } catch (InvalidOperationException ex) {
                Abort(ex.Message);
            }
            return i;
        }

        /// <summary>Lets time pass: repeats what was not answered and gives up in the end.</summary>
        public void Tick(long nowMs) {
            _now = nowMs;
            if (Over || nowMs < _deadline) {
                return;
            }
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
                        Finish();       // every file is through; some receivers leave without this answer
                    } else {
                        Retry(_out);
                    }
                    break;
                case Stage.SendWaitBlockAck:
                case Stage.SendWaitEotAck:
                    Retry(_out);
                    break;
                case Stage.ReceiveWaitHeader:
                    if (++_tries > StartWait / AskAgain) {
                        Abort("the other side did not send");
                    } else {
                        Ask();
                    }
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
            _send(what);
            _deadline = _now + Wait;
        }

        /// <summary>Sends a block or byte and waits in a state for its answer.</summary>
        void Put(byte[] what, Stage next) {
            _out = what;
            _tries = 0;
            State = next;
            _deadline = _now + Wait;
            _send(what);
        }

        /// <summary>The receiver asks for the next header with CRC.</summary>
        void Ask() {
            _deadline = _now + AskAgain;
            _send(new byte[] { CRC });
        }

        /// <summary>The end of a good transfer.</summary>
        void Finish() {
            CloseFile();
            State = Stage.Done;
        }

        /// <summary>Gives up: tells the other side, removes a half received file.</summary>
        void Abort(string why) {
            _send(new byte[] { CAN, CAN, CAN, CAN, CAN, CAN, CAN, CAN, BS, BS, BS, BS, BS, BS, BS, BS });
            Fail(why);
        }

        /// <summary>Ends without telling the other side.</summary>
        void Fail(string why) {
            string half = _path;
            CloseFile();
            if (half != null) {
                try {
                    FileGuard.Check(half);
                    File.Delete(half);
                } catch (IOException) {
                } catch (UnauthorizedAccessException) {
                } catch (InvalidOperationException) {
                }
            }
            Error = why;
            State = Stage.Failed;
        }

        /// <summary>Closes the file of the transfer.</summary>
        void CloseFile() {
            if (_file != null) {
                _file.Dispose();
                _file = null;
            }
            _path = null;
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
                        SendHeader();
                    }
                    break;
                case Stage.SendWaitHeaderAck:
                    if (b == ACK) {
                        if (_last) {
                            Finish();
                        } else {
                            State = Stage.SendWaitDataStart;
                            _deadline = _now + Wait;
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
                        _done += _length;
                        _number++;
                        SendData();
                    } else if (b == NAK) {
                        Retry(_out);
                    }
                    break;
                case Stage.SendWaitEotAck:
                    if (b == ACK) {
                        Finished.Add(_name);
                        CloseFile();
                        _index++;
                        State = Stage.SendWaitStart;
                        _deadline = _now + Wait;
                    } else if (b == NAK) {
                        Retry(_out);
                    }
                    break;
            }
        }

        /// <summary>Block 0: name and length of the next file, or all zero after the last one.</summary>
        void SendHeader() {
            byte[] info = new byte[0];
            _last = _index >= _files.Count;
            if (!_last) {
                _file = File.OpenRead(_files[_index]);
                _name = Path.GetFileName(_files[_index]);
                _total = _file.Length;
                _done = 0;
                info = Encoding.UTF8.GetBytes(_name + "\0" + _total);
                if (info.Length >= LongBlock) {
                    throw new IOException("the file name is too long");
                }
            }
            byte[] data = new byte[info.Length < ShortBlock ? ShortBlock : LongBlock];
            Array.Copy(info, data, info.Length);
            Put(Frame(0, data), Stage.SendWaitHeaderAck);
            if (_last) {
                _deadline = _now + LastWait;
            }
        }

        /// <summary>The next data block, or the end of the file.</summary>
        void SendData() {
            long left = _total - _done;
            if (left <= 0) {
                Put(new byte[] { EOT }, Stage.SendWaitEotAck);
                return;
            }
            // 1 KB blocks came with CRC; a checksum receiver gets short ones
            byte[] data = new byte[_crc && left > ShortBlock ? LongBlock : ShortBlock];
            _length = (int)Math.Min(data.Length, left);
            int have = 0;
            while (have < _length) {
                int n = _file.Read(data, have, _length - have);
                if (n <= 0) {
                    throw new IOException("the file became shorter while it was sent");
                }
                have += n;
            }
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
                int c = Crc16(data, data.Length);
                f[f.Length - 2] = (byte)(c >> 8);
                f[f.Length - 1] = (byte)c;
            } else {
                int sum = 0;
                for (int i = 0; i < data.Length; i++) {
                    sum += data[i];
                }
                f[f.Length - 1] = (byte)sum;
            }
            return f;
        }

        /// <summary>CRC-16 with polynomial 0x1021 and start value 0, as XMODEM uses it.</summary>
        static int Crc16(byte[] data, int n) {
            int c = 0;
            for (int i = 0; i < n; i++) {
                c ^= data[i] << 8;
                for (int k = 0; k < 8; k++) {
                    c = (c & 0x8000) != 0 ? (c << 1) ^ 0x1021 : c << 1;
                }
                c &= 0xFFFF;
            }
            return c;
        }

        /// <summary>One byte from the sender.</summary>
        void ReceiveByte(byte b) {
            if (_damaged) {
                _deadline = _now + Quiet;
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
                        _deadline = _now + Wait;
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
                    if (_at == 0) {
                        _high = b;
                        _at = 1;
                        return;
                    }
                    _part = Part.Lead;
                    _deadline = _now + Wait;
                    if ((byte)~_got != _complement || Crc16(_block, _block.Length) != (_high << 8 | b)) {
                        _damaged = true;
                        _deadline = _now + Quiet;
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
                if (_total >= 0) {
                    n = (int)Math.Min(n, _total - _done);
                }
                _file.Write(_block, 0, n);
                _done += n;
                _number++;
                _tries = 0;
                _send(new byte[] { ACK });
            } else if (_got == (byte)(_number - 1)) {
                _send(new byte[] { ACK });          // our ACK was lost
                if (_got == 0) {
                    _send(new byte[] { CRC });
                }
            } else {
                Abort("a block is missing");
            }
        }

        /// <summary>Block 0: opens the file it names, or ends the transfer when it is empty.</summary>
        void Header() {
            _tries = 0;
            if (_block[0] == 0) {
                _send(new byte[] { ACK });
                Finish();
                return;
            }
            int end = Array.IndexOf(_block, (byte)0);
            if (end < 0) {
                Abort("a header without a name");
                return;
            }
            string sent = Encoding.UTF8.GetString(_block, 0, end).Replace('\\', '/');
            string name = sent.Substring(sent.LastIndexOf('/') + 1);     // never outside the chosen folder
            if (name.Length == 0 || name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) {
                Abort("the file name \"" + name + "\" cannot be used here");
                return;
            }
            long length = 0;
            int digits = 0;
            for (int i = end + 1; i < _block.Length && _block[i] >= '0' && _block[i] <= '9' && digits < 18; i++) {
                length = length * 10 + (_block[i] - '0');
                digits++;
            }
            string path = Path.Combine(_folder, name);
            for (int k = 1; File.Exists(path) || Directory.Exists(path); k++) {
                path = Path.Combine(_folder, Path.GetFileNameWithoutExtension(name) + " (" + k + ")" + Path.GetExtension(name));
            }
            FileGuard.Check(path);
            _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            _path = path;
            _name = Path.GetFileName(path);
            _total = digits > 0 ? length : -1;          // -1: no length sent, every byte counts
            _done = 0;
            _number = 1;
            State = Stage.ReceiveData;
            _send(new byte[] { ACK });
            _send(new byte[] { CRC });
        }

        /// <summary>EOT: the first one is refused, the second one ends the file.</summary>
        void EndOfFile() {
            if (State == Stage.ReceiveData) {
                State = Stage.ReceiveSecondEot;
                _deadline = _now + Wait;
                _send(NakByte());
            } else if (State == Stage.ReceiveSecondEot) {
                if (_total >= 0 && _done < _total) {
                    Abort("the file ended too early");
                    return;
                }
                Finished.Add(_name);
                CloseFile();
                _send(new byte[] { ACK });
                State = Stage.ReceiveWaitHeader;
                _number = 0;
                _tries = 0;
                Ask();
            }
        }
    }
}
