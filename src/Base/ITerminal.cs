// The terminal as the text UI sees it: size, byte input with timeout, text output and the mode switches. The real
// console (Terminal) and an in-memory terminal for tests and fuzzing (VirtualTerminal) implement it, so a program built
// on the text UI can run without a console.
namespace NjTui {

    /// <summary>What the text UI needs from a terminal.</summary>
    public interface ITerminal {
        /// <summary>Columns.</summary>
        int Width { get; }
        /// <summary>Rows.</summary>
        int Height { get; }
        /// <summary>Report mouse events (set before Enter).</summary>
        bool Mouse { get; set; }
        /// <summary>Windows key records instead of bytes (no terminal queries possible).</summary>
        bool HasKeyRecords { get; }
        /// <summary>Ask for Windows key records (presses and releases; set before Enter).</summary>
        bool KeyRecords { get; set; }
        /// <summary>With key records: the column of the last mouse press (vk -1), 1-based.</summary>
        int MouseX { get; }
        /// <summary>With key records: the row of the last mouse press (vk -1), 1-based.</summary>
        int MouseY { get; }

        /// <summary>With key records: the next key press or release within ms milliseconds (false: none); see Terminal.</summary>
        bool ReadKeyRecord(int ms, out int vk, out bool down, out char ch, out uint ctrl);

        /// <summary>Raw input, alternate screen, mouse and bracketed paste on.</summary>
        void Enter();

        /// <summary>Everything back as it was.</summary>
        void Leave();

        /// <summary>Switches raw input on or off (for running another program on the normal screen).</summary>
        void SetRaw(bool on);

        /// <summary>Reads the size again; true when it changed.</summary>
        bool UpdateSize();

        /// <summary>Writes text (VT sequences included).</summary>
        void Write(string s);

        /// <summary>Ends a running WaitInput early; may be called from any thread.</summary>
        void Wake();

        /// <summary>Waits up to ms milliseconds (negative: forever) for input; true when a byte can be read.</summary>
        bool WaitInput(int ms);

        /// <summary>Next input byte; -1 when none arrives within ms milliseconds, -2 when the input ended.</summary>
        int ReadByte(int ms);

        /// <summary>The pixel size of a character cell; false when the terminal does not tell it.</summary>
        bool CellPixels(out int w, out int h);

        /// <summary>True when the terminal can show Sixel graphics.</summary>
        bool HasSixel();

        /// <summary>
        /// Ctrl+C while raw input is off (another program or the debugger runs): the running work should stop. Raised
        /// on another thread, like a signal.
        /// </summary>
        event System.Action Interrupt;

        /// <summary>
        /// Called by the input decoder before it reads the first byte of the next event (a test terminal then knows
        /// the program waits for new input and is not in the middle of an escape sequence).
        /// </summary>
        void EventStart();
    }
}
