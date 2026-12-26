// A terminal for programs that write their own frames (not through Screen): a frame equal to the last one is not sent
// again, and each frame goes out as one synchronized update (DEC private mode 2026; a terminal without it ignores the
// mode), so it never shows half drawn.
using System;

namespace NjTui {

    /// <summary>Wraps a terminal so that whole frames are sent sparingly and without flicker.</summary>
    public sealed class QuietTerminal : ITerminal {
        readonly ITerminal _inner;
        string _last;                       // the last frame sent (null: the screen may hold anything)

        /// <summary>Wraps the console.</summary>
        public QuietTerminal(ITerminal inner) {
            _inner = inner;
        }

        /// <summary>Sends a frame once; anything else (no escape sequence at the start, or a bell in it) goes out as it is.</summary>
        public void Write(string s) {
            if (s.Length == 0) {
                return;
            }
            if (s[0] != VtSeq.Escape[0] || s.IndexOf('\a') >= 0) {
                _last = null;
                _inner.Write(s);
                return;
            }
            if (string.Equals(s, _last, StringComparison.Ordinal)) {
                return;
            }
            _last = s;
            _inner.Write(VtSeq.Csi + "?2026h" + s + VtSeq.Csi + "?2026l");
        }

        /// <summary>Takes the screen over: nothing of an earlier frame is there.</summary>
        public void Enter() {
            _last = null;
            _inner.Enter();
        }

        /// <summary>Gives the screen back.</summary>
        public void Leave() {
            _last = null;
            _inner.Leave();
        }

        /// <summary>True when the size changed; the screen is then drawn anew.</summary>
        public bool UpdateSize() {
            bool changed = _inner.UpdateSize();
            if (changed) {
                _last = null;
            }
            return changed;
        }

        /// <summary>The rest is the console's.</summary>
        public int Width {
            get { return _inner.Width; }
        }

        /// <summary>Rows of the console.</summary>
        public int Height {
            get { return _inner.Height; }
        }

        /// <summary>Mouse reports on or off.</summary>
        public bool Mouse {
            get { return _inner.Mouse; }
            set { _inner.Mouse = value; }
        }

        /// <summary>True when keys come as console records.</summary>
        public bool HasKeyRecords {
            get { return _inner.HasKeyRecords; }
        }

        /// <summary>Keys as console records.</summary>
        public bool KeyRecords {
            get { return _inner.KeyRecords; }
            set { _inner.KeyRecords = value; }
        }

        /// <summary>The column of the mouse.</summary>
        public int MouseX {
            get { return _inner.MouseX; }
        }

        /// <summary>The row of the mouse.</summary>
        public int MouseY {
            get { return _inner.MouseY; }
        }

        /// <summary>The next key record.</summary>
        public bool ReadKeyRecord(int ms, out int vk, out bool down, out char ch, out uint ctrl) {
            return _inner.ReadKeyRecord(ms, out vk, out down, out ch, out ctrl);
        }

        /// <summary>Raw input on or off.</summary>
        public void SetRaw(bool on) {
            _inner.SetRaw(on);
        }

        /// <summary>Wakes a waiting read.</summary>
        public void Wake() {
            _inner.Wake();
        }

        /// <summary>Waits for input.</summary>
        public bool WaitInput(int ms) {
            return _inner.WaitInput(ms);
        }

        /// <summary>The next input byte.</summary>
        public int ReadByte(int ms) {
            return _inner.ReadByte(ms);
        }

        /// <summary>The size of a character cell in pixels, when the terminal tells it.</summary>
        public bool CellPixels(out int w, out int h) {
            return _inner.CellPixels(out w, out h);
        }

        /// <summary>True when the terminal draws Sixel graphics.</summary>
        public bool HasSixel() {
            return _inner.HasSixel();
        }

        /// <summary>Ctrl+C while raw input is off.</summary>
        public event Action Interrupt {
            add { _inner.Interrupt += value; }
            remove { _inner.Interrupt -= value; }
        }

        /// <summary>Starts reporting input as events.</summary>
        public void EventStart() {
            _inner.EventStart();
        }
    }
}
