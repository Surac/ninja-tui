// tui-demo --fuzz-roundtrip: rich text with random characters and attributes, written as Markdown and read back; the
// prediction is that the same characters with the same attributes come back and that saving and loading once more changes nothing either.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NjTui;

namespace TuiDemo {

    /// <summary>Fuzzer for writing and reading rich text.</summary>
    static class FuzzRoundTrip {
        const string Chars = "aaaabZ1. _*~`[](){}<>/\\#-!|+=\"'&:;^$%?,u";
        static readonly string[] Pieces = { "**", "__", "<u>", "</u>", "<b>", "](", "]{c=1}", "- ", "1. ", "## ", "> ", "```", "[TOC]", "![", "{indent=2}", "---", " {-}", "\\", "[ ] " };

        /// <summary>One document of random paragraphs.</summary>
        static RichDocument Make(Random r, bool attributes) {
            RichDocument d = new RichDocument();
            d.Features = (RichFeatures)~0;
            List<List<RichRun>> pars = new List<List<RichRun>>();
            List<bool> bullets = new List<bool>();
            for (int p = r.Next(1, 4); p > 0; p--) {
                List<RichRun> runs = new List<RichRun>();
                bool bold = false, italic = false, under = false, strike = false, code = false;
                int color = -1, back = -1;
                string link = null;
                for (int i = r.Next(14); i > 0; i--) {
                    string text = r.Next(8) == 0 ? Pieces[r.Next(Pieces.Length)] : Chars.Substring(r.Next(Chars.Length), 1);
                    if (attributes && r.Next(3) == 0) {
                        switch (r.Next(12)) {
                            case 0: case 1: case 2: bold = !bold; break;
                            case 3: case 4: case 5: italic = !italic; break;
                            case 6: case 7: under = !under; break;
                            case 8: strike = !strike; break;
                            case 9: code = !code; break;
                            case 10: link = link == null ? (r.Next(2) == 0 ? "a.md" : "x (1).md") : null; break;
                            default:
                                color = color < 0 ? 0xff0000 : -1;
                                back = r.Next(3) == 0 ? 0x0000ff : -1;
                                break;
                        }
                    }
                    RichRun run = new RichRun(text, bold, italic, under, color);
                    run.Strike = strike;
                    run.Code = code;
                    run.Back = code ? -1 : back;
                    run.Link = link;
                    runs.Add(run);
                }
                pars.Add(runs);
                bullets.Add(r.Next(5) == 0);
            }
            d.SetContent(pars, bullets);
            for (int i = 0; i < d.ParagraphCount; i++) {
                if (!bullets[i] && r.Next(4) == 0) {
                    d.SetKind(i, (RichKind)r.Next(1, 10));
                    if (d.KindOf(i) == RichKind.Rule || d.KindOf(i) == RichKind.Page || d.KindOf(i) == RichKind.Contents) {
                        d.SetKind(i, RichKind.Text);
                    }
                }
            }
            return d;
        }

        /// <summary>The document as one line per paragraph: the characters with their attributes (those that a Markdown
        /// text can hold for them).</summary>
        static string Show(RichDocument d) {
            StringBuilder sb = new StringBuilder();
            for (int p = 0; p < d.ParagraphCount; p++) {
                sb.Append(d.KindOf(p)).Append(':');
                List<RichRun> runs = d.Runs(p);
                for (int i = 0; i < runs.Count; i++) {
                    RichRun x = runs[i];
                    for (int c = 0; c < x.Text.Length; c++) {
                        bool blank = char.IsWhiteSpace(x.Text[c]), literal = d.KindOf(p) == RichKind.Code;
                        sb.Append(x.Text[c]);
                        string a = (x.Bold && !blank ? "b" : "") + (x.Italic && !blank ? "i" : "") + (x.Underline ? "u" : "") + (x.Strike && !blank ? "s" : "")
                            + (x.Code ? "c" : "") + (x.Link != null ? "l" : "") + (x.Color >= 0 && !blank ? "f" : "") + (x.Back >= 0 && !blank ? "g" : "");
                        if (a.Length > 0 && !literal) {
                            sb.Append('«').Append(a).Append('»');
                        }
                    }
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>--fuzz-roundtrip [--seconds n] [--seed n]</summary>
        public static int Run(string[] args) {
            int seconds = 30, seed = 1;
            for (int i = 1; i + 1 < args.Length; i += 2) {
                if (args[i] == "--seconds") {
                    seconds = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                } else if (args[i] == "--seed") {
                    seed = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                }
            }
            long end = Environment.TickCount64 + seconds * 1000L;
            int cases = 0, findings = 0;
            HashSet<string> seen = new HashSet<string>();
            while (Environment.TickCount64 < end && findings < 8) {
                Random r = new Random(seed * 100003 + cases);
                bool attributes = r.Next(4) != 0;
                RichDocument d = Make(r, attributes);
                string md = d.ToMarkdown();
                RichDocument e = new RichDocument();
                e.Features = (RichFeatures)~0;
                e.SetMarkdown(md);
                string want = Show(d), have = Show(e), again = e.ToMarkdown();
                RichDocument f = new RichDocument();
                f.Features = (RichFeatures)~0;
                f.SetMarkdown(again);
                string last = Show(f);
                cases++;
                if (want != have || want != last) {
                    string key = want != have ? "content" : "again";
                    if (seen.Add(key + md)) {
                        findings++;
                        Stdio.Out.WriteLine("MISMATCH " + key + " (seed " + seed + " case " + (cases - 1) + ")\n  written: " + md.Replace("\n", "⏎")
                            + "\n  meant: " + want.Replace("\n", "⏎") + "\n  read:  " + have.Replace("\n", "⏎") + (want != last ? "\n  again: " + again.Replace("\n", "⏎") : ""));
                    }
                }
            }
            Stdio.Out.WriteLine("cases " + cases + ", findings " + findings);
            return findings == 0 ? 0 : 1;
        }
    }
}
