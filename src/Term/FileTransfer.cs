// What every file transfer protocol of the terminal shares (XMODEM, YMODEM, ZMODEM, Kermit): a transfer knows no link
// and no screen. Received bytes go in by Input, time passes by Tick, bytes to send come out of the Send handler.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>One transfer of files over a byte link, in either direction.</summary>
    public abstract class FileTransfer : IJobProgress {
        /// <summary>ms until the other side has to have started.</summary>
        protected const long StartWait = 60000;
        /// <summary>ms for an answer, a block or a packet.</summary>
        protected const long Wait = 10000;
        /// <summary>Attempts before a transfer gives up.</summary>
        protected const int Retries = 10;

        readonly Action<byte[]> _send;
        bool _over, _ok, _cancel;

        /// <summary>The files to send.</summary>
        protected readonly List<string> Files = new List<string>();
        /// <summary>The folder received files go into (null: sending).</summary>
        protected readonly string Folder;
        /// <summary>The open file (null: none).</summary>
        protected FileStream File;
        /// <summary>The path of the file being received (null: none open).</summary>
        protected string Half;
        /// <summary>The name of the file of the transfer.</summary>
        protected string Name = "";
        /// <summary>Bytes of the file that went through.</summary>
        protected long Count;
        /// <summary>Bytes of the file (-1: unknown).</summary>
        protected long Size;
        /// <summary>The time of the last Input or Tick.</summary>
        protected long Now;
        /// <summary>When OnTime runs next.</summary>
        protected long Deadline;

        /// <summary>A transfer that sends by send; folder: where received files go.</summary>
        protected FileTransfer(Action<byte[]> send, string folder, long nowMs) {
            _send = send;
            Folder = folder;
            Now = nowMs;
            Deadline = nowMs + StartWait;
        }

        /// <summary>Why it failed ("" else).</summary>
        public string Error { get; private set; } = "";
        /// <summary>The names of the files that went through.</summary>
        public List<string> Finished { get; } = new List<string>();
        /// <summary>True when the transfer is over, well or not.</summary>
        public bool Over { get { return _over; } }
        /// <summary>True when the transfer ended well.</summary>
        public bool Succeeded { get { return _ok; } }

        /// <inheritdoc/>
        public abstract string Phase { get; }
        /// <inheritdoc/>
        public long Done { get { return Count; } }
        /// <inheritdoc/>
        public long Total { get { return Size > 0 ? Size : 0; } }
        /// <inheritdoc/>
        public bool CancelRequested { get { return _cancel; } }

        /// <summary>The name, the bytes and the size, as a progress line.</summary>
        protected string Progress() {
            return Name + "  " + Count + (Size > 0 ? " of " + Size : "") + " bytes";
        }

        /// <summary>Stops the transfer and tells the other side.</summary>
        public void Cancel() {
            if (_over) {
                return;
            }
            _cancel = true;
            Abort("cancelled");
        }

        /// <summary>Takes received bytes; returns how many belong to the transfer (the rest came after its end).</summary>
        public int Input(byte[] data, long nowMs) {
            Now = nowMs;
            NewInput();
            int i = 0;
            try {
                while (i < data.Length && !_over) {
                    if (!Take(data[i])) {
                        break;
                    }
                    i++;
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
            Now = nowMs;
            if (_over || nowMs < Deadline) {
                return;
            }
            try {
                OnTime();
            } catch (IOException ex) {
                Abort(ex.Message);
            } catch (UnauthorizedAccessException ex) {
                Abort(ex.Message);
            } catch (InvalidOperationException ex) {
                Abort(ex.Message);
            }
        }

        /// <summary>A new piece of received bytes starts.</summary>
        protected virtual void NewInput() {
        }

        /// <summary>One received byte; false when it does not belong to the transfer any more.</summary>
        protected abstract bool Take(byte b);
        /// <summary>The deadline passed.</summary>
        protected abstract void OnTime();
        /// <summary>Tells the other side that the transfer stops.</summary>
        protected abstract void SendAbort(string why);
        /// <summary>The transfer is over: the protocol sets its last state.</summary>
        protected abstract void Ended(bool ok);

        /// <summary>True when a half received file stays for a later resume.</summary>
        protected virtual bool KeepHalf { get { return false; } }

        /// <summary>Sends bytes to the other side.</summary>
        protected void Send(byte[] data) {
            _send(data);
        }

        /// <summary>The end of a good transfer.</summary>
        protected void Succeed() {
            CloseFile();
            _over = true;
            _ok = true;
            Ended(true);
        }

        /// <summary>Gives up: tells the other side, removes a half received file.</summary>
        protected void Abort(string why) {
            if (_over) {
                return;
            }
            SendAbort(why);
            Fail(why);
        }

        /// <summary>Ends without telling the other side.</summary>
        protected void Fail(string why) {
            string half = Half;
            CloseFile();
            if (half != null && !KeepHalf) {
                try {
                    FileGuard.Check(half);
                    System.IO.File.Delete(half);
                } catch (IOException) {
                } catch (UnauthorizedAccessException) {
                } catch (InvalidOperationException) {
                }
            }
            Error = why;
            _over = true;
            Ended(false);
        }

        /// <summary>Closes the file of the transfer.</summary>
        protected void CloseFile() {
            if (File != null) {
                File.Dispose();
                File = null;
            }
            Half = null;
        }

        /// <summary>Opens a file to send and takes its name and size.</summary>
        protected void OpenSource(string path) {
            File = System.IO.File.OpenRead(path);
            Name = Path.GetFileName(path);
            Size = File.Length;
            Count = 0;
        }

        /// <summary>Reads exactly n bytes of the file sent.</summary>
        protected void ReadFully(byte[] data, int n) {
            int have = 0;
            while (have < n) {
                int got = File.Read(data, have, n - have);
                if (got <= 0) {
                    throw new IOException("the file became shorter while it was sent");
                }
                have += got;
            }
        }

        /// <summary>The bare file name of what the other side sent: never a path, so nothing lands outside the folder.</summary>
        protected static string SafeName(string sent) {
            sent = sent.Replace('\\', '/');
            string name = sent.Substring(sent.LastIndexOf('/') + 1);
            if (name.Length == 0 || name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) {
                throw new IOException("the file name \"" + name + "\" cannot be used here");
            }
            return name;
        }

        /// <summary>A path in the folder that nothing uses yet: a name that exists gets a number.</summary>
        protected string FreePath(string name) {
            string path = Path.Combine(Folder, name);
            for (int k = 1; System.IO.File.Exists(path) || Directory.Exists(path); k++) {
                path = Path.Combine(Folder, Path.GetFileNameWithoutExtension(name) + " (" + k + ")" + Path.GetExtension(name));
            }
            return path;
        }

        /// <summary>Opens a new file to receive into.</summary>
        protected void CreateTarget(string path, long size) {
            FileGuard.Check(path);
            File = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            Half = path;
            Name = Path.GetFileName(path);
            Size = size;
            Count = 0;
        }

        /// <summary>CRC-16 with polynomial 0x1021, most significant bit first, as XMODEM and ZMODEM use it.</summary>
        protected static int Crc16(int crc, byte b) {
            crc ^= b << 8;
            for (int k = 0; k < 8; k++) {
                crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
            }
            return crc & 0xFFFF;
        }

        /// <summary>The CRC-32 of ZMODEM (the one of Ethernet and ZIP), one byte on; start with all ones, invert at the end.</summary>
        protected internal static uint Crc32(uint crc, byte b) {
            crc ^= b;
            for (int k = 0; k < 8; k++) {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return crc;
        }
    }
}
