// An in-memory terminal: input bytes are queued by a test or fuzzer from another thread, output is counted (and kept
// when asked), the size changes on request. The UI runs on it exactly as on a console, without one.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace NjTui {

    // Terminal without a console, driven by code.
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
        public bool KeepOutput;         // keep the written text in Output (tests); otherwise only counted
        public long OutputBytes;        // characters written so far
        public bool Sixel;              // what HasSixel answers

        // Terminal of the given size.
        public VirtualTerminal(int width, int height) {
            _width = Math.Max(20, width);
            _height = Math.Max(6, height);
            _newWidth = _width;
            _newHeight = _height;
        }

        public int Width {
            get { return _width; }
        }

        public int Height {
            get { return _height; }
        }

        public bool Mouse { get; set; } = true;

        public bool HasKeyRecords {
            get { return false; }
        }

        public bool KeyRecords { get; set; }    // asked for, never in effect: the input stays bytes

        public int MouseX {
            get { return 0; }
        }

        public int MouseY {
            get { return 0; }
        }

        // No key records: the input is bytes.
        public bool ReadKeyRecord(int ms, out int vk, out bool down, out char ch, out uint ctrl) {
            vk = 0;
            down = false;
            ch = '\0';
            ctrl = 0;
            return false;
        }

        // Raw input on.
        public void Enter() {
            _raw = true;
        }

        // Raw input off.
        public void Leave() {
            _raw = false;
        }

        // Raw input on or off: while it is off, a Ctrl+C sent raises Interrupt as a console would.
        public void SetRaw(bool on) {
            _raw = on;
        }

        public event Action Interrupt;

        // Takes over a size set by Resize; true when it changed.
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

        // Counts (and keeps) the output.
        public void Write(string s) {
            lock (_lock) {
                OutputBytes += s.Length;
                if (KeepOutput) {
                    _output.Append(s);
                }
            }
        }

        // Ends a running wait.
        public void Wake() {
            lock (_lock) {
                _wake = true;
                Monitor.PulseAll(_lock);
            }
        }

        // Waits for queued input, a wake or the end of the input.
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

        // Next queued byte; -1 after ms milliseconds without one, -2 once closed and empty.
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

        // The decoder starts a new event.
        public void EventStart() {
            lock (_lock) {
                _boundary = true;
            }
        }

        // What Sixel says.
        public bool HasSixel() {
            return Sixel;
        }

        // Queues input bytes (from any thread); a Ctrl+C while raw input is off raises Interrupt instead.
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

        // Queues text as UTF-8.
        public void Send(string text) {
            Send(Encoding.UTF8.GetBytes(text));
        }

        // Sets a new size; the UI takes it on its next UpdateSize. Like the console (Terminal.UpdateSize) the UI never
        // sees less than 20 columns and 6 rows.
        public void Resize(int width, int height) {
            lock (_lock) {
                _newWidth = Math.Max(20, width);
                _newHeight = Math.Max(6, height);
                _wake = true;
                Monitor.PulseAll(_lock);
            }
        }

        // Ends the input: reads return -2 once the queue is empty.
        public void Close() {
            lock (_lock) {
                _closed = true;
                Monitor.PulseAll(_lock);
            }
        }

        // Bytes still waiting to be read.
        public int Pending {
            get {
                lock (_lock) {
                    return _input.Count;
                }
            }
        }

        // Waits until the program has read all input and waits for more at an event boundary, or the terminal was closed; false after ms.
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

        // The text written so far (KeepOutput) and clears it.
        public string TakeOutput() {
            lock (_lock) {
                string s = _output.ToString();
                _output.Clear();
                return s;
            }
        }
    }
}
