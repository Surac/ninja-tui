// How the library reads and writes texts: a program may put its own store in place of the built-in one, which decodes
// and encodes with TextEncoding over FileSystem.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>Texts behind paths, with their encoding and line end. Failures are IOException or
    /// UnauthorizedAccessException.</summary>
    public abstract class TextStore {

        /// <summary>The store the library uses; a program may replace it.</summary>
        public static TextStore Current { get; set; } = new DiskTextStore();

        /// <summary>The text of a file without its byte order mark; encoding is a name of TextEncoding.Names, lineEnd what
        /// TextEncoding.DetectLineEnd finds.</summary>
        public abstract string Read(string path, out string encoding, out string lineEnd);

        /// <summary>The text of a file read as a named encoding, without its byte order mark.</summary>
        public abstract string ReadAs(string path, string encoding, out string lineEnd);

        /// <summary>Writes exactly this text, with the mark the encoding asks for, in place of the file.</summary>
        public abstract void Write(string path, string text, string encoding);

        /// <summary>The text of a file.</summary>
        public string ReadText(string path) {
            string encoding, lineEnd;
            return Read(path, out encoding, out lineEnd);
        }

        /// <summary>The lines of a file, without their ends.</summary>
        public string[] ReadLines(string path) {
            List<string> lines = new List<string>();
            using (StringReader reader = new StringReader(ReadText(path))) {
                string line;
                while ((line = reader.ReadLine()) != null) {
                    lines.Add(line);
                }
            }
            return lines.ToArray();
        }

        /// <summary>Writes a text as UTF-8.</summary>
        public void WriteText(string path, string text) {
            Write(path, text, "utf-8");
        }

        /// <summary>Writes lines as UTF-8, each with the line end of the system.</summary>
        public void WriteLines(string path, IReadOnlyList<string> lines) {
            StringBuilder all = new StringBuilder();
            for (int i = 0; i < lines.Count; i++) {
                all.Append(lines[i]).Append(Environment.NewLine);
            }
            WriteText(path, all.ToString());
        }

        /// <summary>The built-in store.</summary>
        sealed class DiskTextStore : TextStore {
            /// <inheritdoc/>
            public override string Read(string path, out string encoding, out string lineEnd) {
                string text = TextEncoding.Decode(FileSystem.Of(path).ReadAll(path), out encoding);
                lineEnd = TextEncoding.DetectLineEnd(text);
                return text;
            }

            /// <inheritdoc/>
            public override string ReadAs(string path, string encoding, out string lineEnd) {
                string text = TextEncoding.DecodeAs(FileSystem.Of(path).ReadAll(path), encoding);
                lineEnd = TextEncoding.DetectLineEnd(text);
                return text;
            }

            /// <inheritdoc/>
            public override void Write(string path, string text, string encoding) {
                FileSystem.Of(path).WriteAll(path, TextEncoding.Encode(text, encoding));
            }
        }
    }
}
