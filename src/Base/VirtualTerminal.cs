// An in-memory terminal: input bytes are queued by a test or fuzzer from another thread, output is counted (and kept
// when asked), the size changes on request. The UI runs on it exactly as on a console, without one.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace NjTui {

    /// <summary>Terminal without a console, driven by code.</summary>
    public sealed class VirtualTerminal : ITerminal {
        readonly object _lock = new object();
        readonly Queue<byte> _input = new Queue<byte>();
        int _width;
        int _height;
        int _newWidth;
        int _newHeight;
        bool _wake;
        bool _closed;
        long _waiting;                  // number of waits for a new event with an empty queue (the UI is idle)
        bool _boundary;                 // the decoder waits for the first byte of an event
        bool _raw;                      // raw input on (between Enter and Leave, or SetRaw)
        readonly StringBuilder _output = new StringBuilder();
        /// <summary>keep the written text in Output (tests); otherwise only counted</summary>
        public bool KeepOutput { get; set; }
        /// <summary>characters written so far</summary>
        public long OutputBytes { get; set; }
        /// <summary>what HasSixel answers</summary>
        public bool Sixel { get; set; }

        /// <summary>Terminal of the given size.</summary>
        public VirtualTerminal(int width, int height) {
            _width = Math.Max(20, width);
            _height = Math.Max(6, height);
            _newWidth = _width;
            _newHeight = _height;
        }

        /// <summary>Columns.</summary>
        public int Width {
            get { return _width; }
        }

        /// <summary>Rows.</summary>
        public int Height {
            get { return _height; }
        }

        /// <summary>Report mouse events.</summary>
        public bool Mouse { get; set; } = true;

        /// <summary>Always false: the virtual terminal sends bytes.</summary>
        public bool HasKeyRecords {
            get { return false; }
        }

        /// <summary>asked for, never in effect: the input stays bytes</summary>
        public bool KeyRecords { get; set; }

        /// <summary>Always 0 (no key records).</summary>
        public int MouseX {
            get { return 0; }
        }

        /// <summary>Always 0 (no key records).</summary>
        public int MouseY {
            get { return 0; }
        }

        /// <summary>No key records: the input is bytes.</summary>
        public bool ReadKeyRecord(int ms, out int vk, out bool down, out char ch, out uint ctrl) {
            vk = 0;
            down = false;
            ch = '\0';
            ctrl = 0;
            return false;
        }

        /// <summary>Raw input on.</summary>
        public void Enter() {
            _raw = true;
        }

        /// <summary>Raw input off.</summary>
        public void Leave() {
            _raw = false;
        }

        /// <summary>Raw input on or off: while it is off, a Ctrl+C sent raises Interrupt as a console would.</summary>
        public void SetRaw(bool on) {
            _raw = on;
        }

        /// <summary>Raised by a Ctrl+C while raw input is off, as a console would.</summary>
        public event Action Interrupt;

        /// <summary>Takes over a size set by Resize; true when it changed.</summary>
        public bool UpdateSize() {
            lock (_lock) {
                if (_newWidth == _width && _newHeight == _height) {
                    return false;
                }
                _width = _newWidth;
                _height = _newHeight;
                return true;
            }
        }

        /// <summary>Counts (and keeps) the output.</summary>
        public void Write(string s) {
            lock (_lock) {
                OutputBytes += s.Length;
                if (KeepOutput) {
                    _output.Append(s);
                }
            }
        }

        /// <summary>Ends a running wait.</summary>
        public void Wake() {
            lock (_lock) {
                _wake = true;
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>True when input is queued.</summary>
        internal bool Buffered {
            get {
                lock (_lock) {
                    return _input.Count > 0;
                }
            }
        }

        /// <summary>Waits for queued input, a wake or the end of the input.</summary>
        public bool WaitInput(int ms) {
            long end = ms < 0 ? long.MaxValue : Environment.TickCount64 + ms;
            lock (_lock) {
                while (true) {
                    if (_input.Count > 0) {
                        return true;
                    }
                    if (_wake) {
                        _wake = false;
                        return false;
                    }
                    if (_closed) {
                        return false;
                    }
                    if (_boundary) {
                        _waiting++;
                        Monitor.PulseAll(_lock);
                    }
                    long left = end - Environment.TickCount64;
                    if (left <= 0) {
                        return false;
                    }
                    Monitor.Wait(_lock, (int)Math.Min(left, 1000));
                }
            }
        }

        /// <summary>Next queued byte; -1 after ms milliseconds without one, -2 once closed and empty.</summary>
        public int ReadByte(int ms) {
            if (!WaitInput(ms)) {
                lock (_lock) {
                    return _closed && _input.Count == 0 ? -2 : -1;
                }
            }
            lock (_lock) {
                _boundary = false;
                return _input.Dequeue();
            }
        }

        /// <summary>The decoder starts a new event.</summary>
        public void EventStart() {
            lock (_lock) {
                _boundary = true;
            }
        }

        /// <summary>A virtual terminal has no pixels: false.</summary>
        public bool CellPixels(out int w, out int h) {
            w = 0;
            h = 0;
            return false;
        }

        /// <summary>What Sixel says.</summary>
        public bool HasSixel() {
            return Sixel;
        }

        /// <summary>Queues input bytes (from any thread); a Ctrl+C while raw input is off raises Interrupt instead.</summary>
        public void Send(byte[] data) {
            if (!_raw && Array.IndexOf(data, (byte)3) >= 0) {
                Action a = Interrupt;
                if (a != null) {
                    a();
                    return;
                }
            }
            lock (_lock) {
                for (int i = 0; i < data.Length; i++) {
                    _input.Enqueue(data[i]);
                }
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>Queues text as UTF-8.</summary>
        public void Send(string text) {
            Send(Encoding.UTF8.GetBytes(text));
        }

        /// <summary>
        /// Sets a new size; the UI takes it on its next UpdateSize. Like the console (Terminal.UpdateSize) the UI never
        /// sees less than 20 columns and 6 rows.
        /// </summary>
        public void Resize(int width, int height) {
            lock (_lock) {
                _newWidth = Math.Max(20, width);
                _newHeight = Math.Max(6, height);
                _wake = true;
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>Ends the input: reads return -2 once the queue is empty.</summary>
        public void Close() {
            lock (_lock) {
                _closed = true;
                Monitor.PulseAll(_lock);
            }
        }

        /// <summary>Bytes still waiting to be read.</summary>
        public int Pending {
            get {
                lock (_lock) {
                    return _input.Count;
                }
            }
        }

        /// <summary>Waits until the program has read all input and waits for more at an event boundary, or the terminal was closed; false after ms.</summary>
        public bool WaitIdle(int ms) {
            long end = Environment.TickCount64 + ms;
            lock (_lock) {
                long seen = _waiting;
                while (true) {
                    if (_input.Count == 0 && _waiting > seen || _closed) {
                        return true;
                    }
                    long left = end - Environment.TickCount64;
                    if (left <= 0) {
                        return false;
                    }
                    Monitor.Wait(_lock, (int)Math.Min(left, 100));
                }
            }
        }

        /// <summary>The text written so far (KeepOutput) and clears it.</summary>
        public string TakeOutput() {
            lock (_lock) {
                string s = _output.ToString();
                _output.Clear();
                return s;
            }
        }
    }
}
