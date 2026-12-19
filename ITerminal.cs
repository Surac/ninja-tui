// The terminal as the text UI sees it: size, byte input with timeout, text output and the mode switches. The real
// console (Terminal) and an in-memory terminal for tests and fuzzing (VirtualTerminal) implement it, so a program built
// on the text UI can run without a console.
namespace NjTui {

    // What the text UI needs from a terminal.
    public interface ITerminal {
        int Width { get; }              // columns
        int Height { get; }             // rows
        bool Mouse { get; set; }        // report mouse events (set before Enter)
        bool HasKeyRecords { get; }     // Windows key records instead of bytes (no terminal queries possible)
        bool KeyRecords { get; set; }   // ask for Windows key records (presses and releases; set before Enter)
        int MouseX { get; }             // with key records: the cell of the last mouse press (vk -1), 1-based
        int MouseY { get; }

        // With key records: the next key press or release within ms milliseconds (false: none); see Terminal.
        bool ReadKeyRecord(int ms, out int vk, out bool down, out char ch, out uint ctrl);

        // Raw input, alternate screen, mouse and bracketed paste on.
        void Enter();

        // Everything back as it was.
        void Leave();

        // Switches raw input on or off (for running another program on the normal screen).
        void SetRaw(bool on);

        // Reads the size again; true when it changed.
        bool UpdateSize();

        // Writes text (VT sequences included).
        void Write(string s);

        // Ends a running WaitInput early; may be called from any thread.
        void Wake();

        // Waits up to ms milliseconds (negative: forever) for input; true when a byte can be read.
        bool WaitInput(int ms);

        // Next input byte; -1 when none arrives within ms milliseconds, -2 when the input ended.
        int ReadByte(int ms);

        // True when the terminal can show Sixel graphics.
        bool HasSixel();

        // Ctrl+C while raw input is off (another program or the debugger runs): the running work should stop. Raised
        // on another thread, like a signal.
        event System.Action Interrupt;

        // Called by the input decoder before it reads the first byte of the next event (a test terminal then knows
        // the program waits for new input and is not in the middle of an escape sequence).
        void EventStart();
    }
}
