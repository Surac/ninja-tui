// The clipboard of the program: its own text and history, the host clipboard and the terminal's (OSC 52).
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    /// <summary>The clipboard all windows share.</summary>
    public static class TextClipboard {
        /// <summary>The program's own clipboard, shared by all windows.</summary>
        public static string Text = "";
        /// <summary>A file every copy is also written to, shared by the programs that name the same one: it carries the
        /// clipboard where the system has none (console, SSH) and texts a terminal does not pass on. Null: none.</summary>
        public static string FilePath;
        /// <summary>Copies to the terminal clipboard (OSC 52)</summary>
        public static Action<string> Out;
        /// <summary>Earlier clipboard texts, newest first</summary>
        public static List<string> Ring = new List<string>();
        /// <summary>How many Ring keeps (setting cliphistory)</summary>
        public static int RingSize = 20;

        /// <summary>
        /// Puts text on the clipboard: it is remembered in the clipboard history (newest first, once) and sent to the
        /// terminal's clipboard.
        /// </summary>
        public static void Set(string text) {
            Text = text;
            if (text.Length > 0) {
                Ring.Remove(text);
                Ring.Insert(0, text);
                while (Ring.Count > Math.Max(1, RingSize)) {
                    Ring.RemoveAt(Ring.Count - 1);
                }
            }
            Save(text);
            if (!HostClipboard.Set(text) && Out != null) {
                Out(text);             // no host clipboard: the terminal's (OSC 52) when it is switched on
            }
        }

        /// <summary>Writes the shared file, whole or not at all; a folder that cannot be written only loses the sharing.</summary>
        static void Save(string text) {
            if (FilePath == null) {
                return;
            }
            try {
                string part = FilePath + "." + Environment.ProcessId + ".tmp";
                FileGuard.Check(part);
                FileGuard.Check(FilePath);
                File.WriteAllText(part, text);
                File.Move(part, FilePath, true);
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
            }
        }

        /// <summary>The text to paste: the host clipboard (so text copied in other programs comes in), else what the shared
        /// file holds (another program's last copy), else the program's own.</summary>
        public static string Get() {
            string host = HostClipboard.Get();
            if (host != null && host.Length > 0) {
                if (host != Text) {
                    Text = host;
                    Ring.Remove(host);
                    Ring.Insert(0, host);
                    while (Ring.Count > Math.Max(1, RingSize)) {
                        Ring.RemoveAt(Ring.Count - 1);
                    }
                }
                return host;
            }
            try {
                if (FilePath != null && File.Exists(FilePath)) {
                    Text = File.ReadAllText(FilePath);
                }
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
            }
            return Text;
        }
    }
}
