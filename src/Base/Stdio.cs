// The standard streams of the program: the one way the programs built on nj-tui reach them.
using System;
using System.IO;

namespace NjTui {

    /// <summary>Line output, error channel, input and the raw byte streams of the process.</summary>
    public static class Stdio {
        /// <summary>Standard output as text (follows SetOut).</summary>
        public static TextWriter Out {
            get { return Console.Out; }
        }

        /// <summary>Standard error as text (follows SetError).</summary>
        public static TextWriter Error {
            get { return Console.Error; }
        }

        /// <summary>Standard input as text.</summary>
        public static TextReader In {
            get { return Console.In; }
        }

        /// <summary>True when standard input is a file or a pipe.</summary>
        public static bool InputRedirected {
            get { return Console.IsInputRedirected; }
        }

        /// <summary>Sends the text written to standard output elsewhere.</summary>
        public static void SetOut(TextWriter writer) {
            Console.SetOut(writer);
        }

        /// <summary>Sends the text written to standard error elsewhere.</summary>
        public static void SetError(TextWriter writer) {
            Console.SetError(writer);
        }

        /// <summary>Writes text as UTF-8 from here on.</summary>
        public static void UseUtf8() {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }

        /// <summary>The character of a key that waits on the terminal, without waiting for one and without showing it;
        /// -1 when there is none or standard input is a file or pipe.</summary>
        public static int TakeKey() {
            if (Console.IsInputRedirected || !Console.KeyAvailable) {
                return -1;
            }
            ConsoleKeyInfo key = Console.ReadKey(true);
            return key.KeyChar == 0 ? -1 : key.KeyChar;
        }

        /// <summary>The raw bytes of standard input.</summary>
        public static Stream OpenInput() {
            return Console.OpenStandardInput();
        }

        /// <summary>The raw bytes of standard output (the output of a simulated program goes here unchanged).</summary>
        public static Stream OpenOutput() {
            return Console.OpenStandardOutput();
        }

        /// <summary>The raw bytes of standard error.</summary>
        public static Stream OpenError() {
            return Console.OpenStandardError();
        }

        /// <summary>Calls the handler when the user presses Ctrl+C.</summary>
        public static void OnCancel(ConsoleCancelEventHandler handler) {
            Console.CancelKeyPress += handler;
        }
    }
}
