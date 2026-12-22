// The terminal control sequences the programs built on nj-tui write (ECMA-48; xterm Control Sequences).
namespace NjTui {

    /// <summary>Building blocks of terminal output: a program writes these instead of escape characters of its own.</summary>
    public static class VtSeq {
        /// <summary>The escape character, for sequences without a name here.</summary>
        public const string Escape = "\u001b";
        /// <summary>Control sequence introducer: parameters and the final letter follow.</summary>
        public const string Csi = "\u001b[";
        /// <summary>Operating system command: the command and its end follow.</summary>
        public const string Osc = "\u001b]";
        /// <summary>Device control string: its content and StringEnd follow.</summary>
        public const string Dcs = "\u001bP";
        /// <summary>Ends a device control or operating system string.</summary>
        public const string StringEnd = "\u001b\\";
        /// <summary>Default colours and attributes (SGR 0).</summary>
        public const string Reset = "\u001b[0m";
        /// <summary>Erases the whole screen.</summary>
        public const string ClearScreen = "\u001b[2J";
        /// <summary>Cursor to the top left corner.</summary>
        public const string Home = "\u001b[H";
        /// <summary>Erases from the cursor to the end of the line.</summary>
        public const string EraseToEnd = "\u001b[K";
        /// <summary>Erases the whole line of the cursor.</summary>
        public const string ClearLine = "\u001b[2K";
        /// <summary>Hides the cursor.</summary>
        public const string HideCursor = "\u001b[?25l";
        /// <summary>Shows the cursor.</summary>
        public const string ShowCursor = "\u001b[?25h";
        /// <summary>Saves the cursor position (DEC).</summary>
        public const string SaveCursor = "\u001b7";
        /// <summary>Restores the saved cursor position (DEC).</summary>
        public const string RestoreCursor = "\u001b8";
    }
}
