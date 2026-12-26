// tui-demo --fuzz-readers: mutated files and random bytes into every reader of the library that needs no screen
// (Markdown of rich text, theme files, grammars and highlighting, VCD dumps, snippets, the terminal emulator).
// --mutate of --fuzz uses the same mutations for the files the windows open.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Threading;
using NjTui;

namespace TuiDemo {

    /// <summary>Fuzzer for the readers.</summary>
    static class FuzzReaders {
        static readonly string[] Pieces = {
            "#", "##", "*", "**", "_", "~~", "`", "```", "[", "]", "(", ")", "!", "|", "-", ">", "1.", "a)", "<!--", "-->", "\\", "\t", "\n", "\r\n",
            " ", "  ", "{", "}", ":", ",", "\"", "$", "${1", "${1:", "|a,b|}", "$end", "$var", "$scope", "$upscope", "$dumpvars", "#99999999999999999999",
            "b1010", "r1e999", "x", "z", "0", "1", "-1", "2147483648", "=", "name", "base", "\0", "\x1b", "\x1b[", "\x1b]", "\x1bP", ";", "?", "h", "l", "m",
            "r", "H", "J", "K", "\u00e9", "\u4e2d", "\ud83d\ude00", "\ud800", "<!-- ", "<br>", "&amp;", "<a href=", "http://", "<!-- contents -->"
        };

        /// <summary>A changed copy of text: cuts, doubled and moved pieces, inserted syntax, very long runs, flipped characters.</summary>
        public static string Mutate(Random r, string text) {
            StringBuilder b = new StringBuilder(text);
            int changes = 1 + r.Next(r.Next(10) == 0 ? 200 : 20);
            for (int i = 0; i < changes && b.Length < 200000; i++) {
                int at = r.Next(b.Length + 1);
                int len = Math.Min(b.Length - at, r.Next(1, r.Next(8) == 0 ? 2000 : 40));
                switch (r.Next(8)) {
                    case 0: b.Remove(at, len); break;
                    case 1: b.Insert(at, b.ToString(at, len)); break;
                    case 2: {
                        string cut = b.ToString(at, len);
                        b.Remove(at, len);
                        b.Insert(r.Next(b.Length + 1), cut);
                        break;
                    }
                    case 3: {
                        string piece = Pieces[r.Next(Pieces.Length)];
                        int times = r.Next(20) == 0 ? r.Next(100, 3000) : r.Next(1, 4);
                        for (int k = 0; k < times && b.Length < 200000; k++) {
                            b.Insert(at, piece);
                        }
                        break;
                    }
                    case 4:
                        if (at < b.Length) {
                            b[at] = (char)r.Next(0, r.Next(4) == 0 ? 0x10000 : 128);
                        }
                        break;
                    case 5: b.Length = at; break;
                    default: b.Insert(at, Pieces[r.Next(Pieces.Length)]); break;
                }
            }
            return b.ToString();
        }

        /// <summary>The text as a file would give it back: unpaired surrogates become replacement characters.</summary>
        static string Clean(string text) {
            return Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text));
        }

        static string _last = "";     // what the reader at work was given last, printed for a hang

        /// <summary>Reads one mutated input with the reader of that number.</summary>
        static void Read(int kind, Random r, List<string> seeds, List<TmGrammar> grammars, List<string> grammarTexts, string work) {
            string text = Clean(Mutate(r, seeds[r.Next(seeds.Count)]));
            switch (kind) {
                case 0: {
                    RichDocument d = new RichDocument();
                    d.Features = (RichFeatures)(r.Next(3) == 0 ? r.Next() : -1);
                    d.SetMarkdown(text);
                    string once = d.ToMarkdown();
                    d.SetMarkdown(once);
                    for (int i = 0; i < d.ParagraphCount && i < 500; i++) {
                        d.Runs(i);
                        d.ContentsDepthOf(i);
                    }
                    d.ToMarkdown();
                    break;
                }
                case 1: {
                    Theme t = ThemeFile.FromText(text, "fuzz");
                    ThemeFile.FromText(ThemeFile.ToText(t, "dark"), "again");
                    break;
                }
                case 2:
                    try {
                        VcdReader.Parse(text);
                    } catch (FormatException) {
                    }
                    break;
                case 3:
                    try {
                        TextMate.Parse(Clean(Mutate(r, grammarTexts[r.Next(grammarTexts.Count)])));
                    } catch (JsonException) {
                    } catch (FormatException) {
                    }
                    break;
                case 4: {
                    TmGrammar g = grammars[r.Next(grammars.Count)];
                    Theme t = Theme.Dark();
                    int state = 0;
                    string[] lines = text.Split('\n');
                    for (int i = 0; i < lines.Length && i < 100; i++) {
                        _last = g.ScopeName + " line " + i + ": " + JsonSerializer.Serialize(lines[i]);
                        TextMate.Line(g, lines[i], new byte[lines[i].Length], t, ref state);
                    }
                    break;
                }
                case 5: {
                    List<SnipStop> stops = new List<SnipStop>();
                    Snippets.Expand(text.Length > 2000 ? text.Substring(0, 2000) : text, "    ", "\t", stops);
                    break;
                }
                case 6: {
                    string file = Path.Combine(work, ".editorconfig");
                    File.WriteAllText(file, text);
                    EditorConfig.For(Path.Combine(work, "a.cs"));
                    break;
                }
                default: {
                    TermEmulator term = new TermEmulator(r.Next(1, 160), r.Next(1, 50));
                    term.Emulation = TermEmulator.Emulations[r.Next(TermEmulator.Emulations.Length)];
                    for (int k = 0; k < 40; k++) {
                        StringBuilder s = new StringBuilder();
                        for (int i = r.Next(1, 30); i > 0; i--) {
                            switch (r.Next(6)) {
                                case 0: s.Append('\x1b').Append("[]()#%P^_cDEHMNOZ78=>"[r.Next(21)]); break;
                                case 1: s.Append(r.Next(3) == 0 ? "?" : "").Append(r.Next(5) == 0 ? "999999999" : r.Next(-1, 300).ToString(CultureInfo.InvariantCulture)).Append(';'); break;
                                case 2: s.Append((char)r.Next(0x40, 0x7F)); break;
                                case 3: s.Append((char)r.Next(0, 32)); break;
                                case 4: s.Append((char)r.Next(0, r.Next(3) == 0 ? 0x10000 : 256)); break;
                                default: s.Append(Pieces[r.Next(Pieces.Length)]); break;
                            }
                        }
                        term.Feed(s.ToString());
                        if (r.Next(5) == 0) {
                            term.Resize(r.Next(1, 160), r.Next(1, 50));
                        }
                        if (r.Next(5) == 0) {
                            term.ScreenText();
                            term.MouseReport(r.Next(3), r.Next(-5, 300), r.Next(-5, 100), MouseKind.Press, false, false, false);
                        }
                    }
                    break;
                }
            }
        }

        /// <summary>Runs --fuzz-readers [--seconds N] [--seed N]; every error is printed once with its case number; exit
        /// status 1 when there was one.</summary>
        public static int Run(string[] args) {
            double seconds = 60;
            int seed = 1;
            for (int i = 1; i + 1 < args.Length; i += 2) {
                if (args[i] == "--seconds") {
                    seconds = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
                } else if (args[i] == "--seed") {
                    seed = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                }
            }
            string data = Path.Combine(AppContext.BaseDirectory, "data", "syntax");
            List<string> grammarTexts = new List<string>();
            List<TmGrammar> grammars = new List<TmGrammar>();
            using (ZipArchive archive = ZipFile.OpenRead(Path.Combine(data, "grammars.zip"))) {
                foreach (ZipArchiveEntry entry in archive.Entries) {
                    if (entry.Name.EndsWith(".json", StringComparison.Ordinal)) {
                        using (StreamReader reader = new StreamReader(entry.Open())) {
                            grammarTexts.Add(reader.ReadToEnd());
                        }
                        grammars.Add(TextMate.Parse(grammarTexts[grammarTexts.Count - 1]));
                    }
                }
            }
            List<string> seeds = new List<string>();
            string[] samples = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "samples"));
            for (int i = 0; i < samples.Length; i++) {
                seeds.Add(File.ReadAllText(samples[i]));
            }
            seeds.Add(ThemeFile.ToText(Theme.Dark(), "dark"));
            seeds.Add("root = true\n[*.{cs,md}]\nindent_size = 4\nindent_style = tab\n[a/**/b?.[!c]]\ntab_width=8\n");
            seeds.Add("for (${1:i} = 0; $1 < ${2|n,m|}; $1++) {\n\t$0\n}");
            string work = Directory.CreateTempSubdirectory("tui-fuzz").FullName;
            HashSet<string> seen = new HashSet<string>();
            long end = Environment.TickCount64 + (long)(seconds * 1000);
            int cases = 0;
            while (Environment.TickCount64 < end) {
                int number = cases++;
                Exception got = null;
                Random r = new Random(unchecked(seed * 1000003 + number));
                Thread t = new Thread(delegate() {
                    try {
                        Read(number % 8, r, seeds, grammars, grammarTexts, work);
                    } catch (Exception ex) {
                        got = ex;
                    }
                }, 16 << 20);
                t.IsBackground = true;
                t.Start();
                if (!t.Join(15000)) {
                    Stdio.Out.WriteLine("HANG seed " + seed + " case " + number + " reader " + number % 8 + " " + _last);
                    return 1;
                }
                if (got != null) {
                    string[] stack = (got.StackTrace ?? "").Split('\n');
                    string key = got.GetType().Name + " " + string.Join(" | ", stack, 0, Math.Min(4, stack.Length));
                    if (seen.Add(key)) {
                        Stdio.Out.WriteLine("FINDING seed " + seed + " case " + number + " reader " + number % 8 + ": " + got.Message + "\n" + key);
                    }
                }
            }
            Directory.Delete(work, true);
            Stdio.Out.WriteLine("cases " + cases + ", findings " + seen.Count);
            return seen.Count > 0 ? 1 : 0;
        }
    }
}
