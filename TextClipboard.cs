// The clipboard of the program: its own text and history, the host clipboard and the terminal's (OSC 52).
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The clipboard all windows share.</summary>
    public static class TextClipboard {
        /// <summary>The program's own clipboard, shared by all windows.</summary>
        public static string Text = "";
        /// <summary>copies to the terminal clipboard (OSC 52)</summary>
        public static Action<string> Out;
        /// <summary>earlier clipboard texts, newest first</summary>
        public static List<string> Ring = new List<string>();
        /// <summary>how many Ring keeps (setting cliphistory)</summary>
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
            if (!HostClipboard.Set(text) && Out != null) {
                Out(text);             // no host clipboard: the terminal's (OSC 52) when it is switched on
            }
        }

        /// <summary>The text to paste: the host clipboard (so text copied in other programs comes in), else the program's own.</summary>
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
            return Text;
        }
    }
}
