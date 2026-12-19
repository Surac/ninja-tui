// The built-in languages: TextMate grammars and language settings (comments, brackets, folding markers, file names,
// first lines) taken from VS Code's language extensions and the tm-grammars collection (see THIRD-PARTY-NOTICES.md,
// tools/import-vscode-grammars.cs and tools/import-shiki-grammars.cs), embedded in nj-tui.dll. RegisterBuiltIn makes each one a SourceKind; a grammar
// is read the first time a text of its language is coloured. Guess picks the language of a file from its name and
// its first lines.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>The embedded TextMate languages and the language guess.</summary>
    public static class Languages {
        static readonly object Lock = new object();
        static bool _registered;
        static readonly Dictionary<string, string> GrammarFiles = new Dictionary<string, string>(StringComparer.Ordinal);   // scope to resource file
        static readonly Dictionary<string, TmGrammar> Loaded = new Dictionary<string, TmGrammar>(StringComparer.Ordinal);
        static readonly List<SourceKind> _kinds = new List<SourceKind>();

        /// <summary>The modules RegisterBuiltIn added, in the order of languages.json.</summary>
        public static List<SourceKind> BuiltIn {
            get { return _kinds; }
        }

        /// <summary>
        /// Registers every embedded language as a SourceKind (once; later calls do nothing) and returns how many there
        /// are. Their extensions then win over the hand-written modules (C, Markdown) because they come later.
        /// </summary>
        public static int RegisterBuiltIn() {
            lock (Lock) {
                if (_registered) {
                    return _kinds.Count;
                }
                _registered = true;
                string json = Resource("languages.json");
                if (json == null) {
                    return 0;
                }
                using (JsonDocument d = JsonDocument.Parse(json)) {
                    foreach (JsonElement g in d.RootElement.GetProperty("grammars").EnumerateArray()) {
                        GrammarFiles[g.GetProperty("scope").GetString()] = g.GetProperty("file").GetString();
                    }
                    foreach (JsonElement l in d.RootElement.GetProperty("languages").EnumerateArray()) {
                        SourceKind k = Kind(l);
                        _kinds.Add(k);
                        SourceKinds.Register(k);
                    }
                }
                TextMate.Resolve = Grammar;
                return _kinds.Count;
            }
        }

        /// <summary>Builds the module of one entry of languages.json.</summary>
        static SourceKind Kind(JsonElement l) {
            string id = l.GetProperty("id").GetString();
            string scope = l.GetProperty("scope").GetString();
            string ext = string.Join(" ", Strings(l, "extensions")).ToLowerInvariant();
            LinePainter paint = delegate(string s, byte[] a, Theme t, ref int st) {
                TmGrammar g = Grammar(scope);
                if (g == null) {
                    for (int i = 0; i < s.Length; i++) {
                        a[i] = t.EditText;
                    }
                    return;
                }
                TextMate.Line(g, s, a, t, ref st);
            };
            SourceKind k = new SourceKind(id, Lang.Plain, ext, paint, true, null);
            k.Title = Text(l, "name") ?? id;
            k.Scope = scope;
            k.Stateful = true;
            k.LineComment = Text(l, "lineComment");
            if (k.LineComment != null) {
                k.LineComment = k.LineComment.Trim();
            }
            JsonElement bc;
            if (l.TryGetProperty("blockComment", out bc) && bc.ValueKind == JsonValueKind.Array) {
                k.BlockComment = new string[] { bc[0].GetString(), bc[1].GetString() };
            }
            k.Brackets = Text(l, "brackets") ?? "";
            k.Pairs = "()[]{}\"\"''";
            k.FoldStart = Text(l, "foldStart");
            k.FoldEnd = Text(l, "foldEnd");
            JsonElement off;
            k.OffSide = l.TryGetProperty("offSide", out off) && off.ValueKind == JsonValueKind.True;
            k.FileNames = Strings(l, "filenames").ToArray();
            k.FirstLine = Text(l, "firstLine");
            k.Symbols = delegate(List<string> lines) {
                TmGrammar g = Grammar(scope);
                return g == null ? new List<SourceSymbol>() : TextMate.Symbols(g, lines);
            };
            return k;
        }

        /// <summary>The grammar of a scope, read from the embedded file on first use; null when there is none.</summary>
        public static TmGrammar Grammar(string scope) {
            lock (Lock) {
                TmGrammar g;
                if (Loaded.TryGetValue(scope, out g)) {
                    return g;
                }
                string file;
                g = null;
                if (GrammarFiles.TryGetValue(scope, out file)) {
                    string json = Resource(file);
                    if (json != null) {
                        try {
                            g = TextMate.Parse(json);
                            TextMate.Register(g);
                        } catch (Exception) {
                            g = null;               // a broken grammar: the language stays without colours
                        }
                    }
                }
                Loaded[scope] = g;
                return g;
            }
        }

        /// <summary>
        /// The module for a file: its exact file name, then its longest matching extension, then a #! or other first
        /// line, then a look at the text (XML, HTML, JSON, C, C#, Go, Python ...). Plain when nothing fits. lines may be
        /// null or empty.
        /// </summary>
        public static SourceKind Guess(string fileName, IList<string> lines) {
            string name = fileName == null ? "" : Path.GetFileName(fileName);
            string lower = name.ToLowerInvariant();
            List<SourceKind> all = SourceKinds.All;
            for (int i = all.Count - 1; i >= 0 && name.Length > 0; i--) {
                for (int k = 0; k < all[i].FileNames.Length; k++) {
                    if (string.Equals(all[i].FileNames[k], name, StringComparison.OrdinalIgnoreCase)) {
                        return all[i];
                    }
                }
            }
            SourceKind best = null;
            int bestLen = 0;
            for (int i = all.Count - 1; i >= 0 && lower.Length > 0; i--) {
                for (int k = 0; k < all[i].Extensions.Length; k++) {
                    string e = all[i].Extensions[k];
                    if (e.Length > bestLen && lower.EndsWith(e, StringComparison.Ordinal) && lower.Length > e.Length) {
                        best = all[i];
                        bestLen = e.Length;
                    }
                }
            }
            if (best != null && bestLen == 3 && lower.EndsWith(".fs", StringComparison.Ordinal) && LooksLikeForth(lines)) {
                return Named("forth");      // .fs is F# and Forth alike: the text decides
            }
            if (best != null) {
                return best;
            }
            string first = "";
            int n = lines == null ? 0 : Math.Min(lines.Count, 200);
            for (int i = 0; i < n; i++) {
                if (lines[i].Trim().Length > 0) {
                    first = lines[i];
                    break;
                }
            }
            if (first.Length == 0) {
                return SourceKinds.Plain;
            }
            for (int i = all.Count - 1; i >= 0; i--) {
                if (all[i].FirstLine != null && SafeMatch(all[i].FirstLine, first)) {
                    return all[i];
                }
            }
            return ByContent(first, lines, n);
        }

        /// <summary>True when more lines look like Forth (": name", "\ comment", "( stack )", "... ;") than like F# (let, open, module, type).</summary>
        static bool LooksLikeForth(IList<string> lines) {
            int forth = 0;
            int fs = 0;
            int n = lines == null ? 0 : Math.Min(lines.Count, 200);
            for (int i = 0; i < n; i++) {
                string s = lines[i].Trim();
                if (s.StartsWith(": ") || s.StartsWith("\\ ") || s == "\\" || s.StartsWith("( ") || s.EndsWith(" ;") || s == ";") {
                    forth++;
                } else if (s.StartsWith("let ") || s.StartsWith("open ") || s.StartsWith("module ") || s.StartsWith("type ")
                        || s.StartsWith("namespace ") || s.StartsWith("member ") || s.StartsWith("//") || s.StartsWith("|> ")) {
                    fs++;
                }
            }
            return forth > fs;
        }

        /// <summary>The language of a text without a telling name: a few strong signs of the common languages.</summary>
        static SourceKind ByContent(string first, IList<string> lines, int n) {
            string f = first.TrimStart();
            if (f.StartsWith("#!")) {
                string[] shebang = { "python", "python", "node", "javascript", "bash", "shellscript", "sh", "shellscript", "zsh", "shellscript",
                    "perl", "perl", "ruby", "ruby", "pwsh", "powershell", "lua", "lua", "php", "php" };
                for (int i = 0; i < shebang.Length; i += 2) {
                    if (f.Contains(shebang[i])) {
                        return Named(shebang[i + 1]);
                    }
                }
            }
            if (f.StartsWith("<?xml")) {
                return Named("xml");
            }
            if (f.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) || f.StartsWith("<html", StringComparison.OrdinalIgnoreCase)) {
                return Named("html");
            }
            if (f.StartsWith("<?php")) {
                return Named("php");
            }
            if (f.StartsWith("{") || f.StartsWith("[{") || f.StartsWith("[\"") || f == "[") {
                return Named("json");
            }
            if (f == "---") {
                return Named("yaml");
            }
            string[] signs = {
                "#include", "cpp", "#pragma", "cpp", "using System", "csharp", "namespace ", "csharp", "package main", "go",
                "import java", "java", "package ", "java", "fn main", "rust", "use std", "rust", "def ", "python", "import ", "python",
                "from ", "python", "function ", "javascript", "const ", "javascript", "#region", "csharp", "SELECT ", "sql",
                "CREATE TABLE", "sql", "@echo off", "bat", "# ", "markdown", "## ", "markdown", "[", "ini", "diff --git", "diff",
                "Param(", "powershell", "param(", "powershell"
            };
            for (int i = 0; i < signs.Length; i += 2) {
                if (f.StartsWith(signs[i], StringComparison.Ordinal)) {
                    SourceKind k = Named(signs[i + 1]);
                    if (k != SourceKinds.Plain) {
                        return k;
                    }
                }
            }
            return SourceKinds.Plain;
        }

        /// <summary>The module of a language id ("python"), Plain when it is not registered.</summary>
        static SourceKind Named(string id) {
            List<SourceKind> all = SourceKinds.All;
            for (int i = all.Count - 1; i >= 0; i--) {
                if (all[i].Name == id) {
                    return all[i];
                }
            }
            return SourceKinds.Plain;
        }

        /// <summary>Tests a first-line pattern; a pattern .NET cannot read never matches.</summary>
        static bool SafeMatch(string pattern, string line) {
            try {
                return Regex.IsMatch(line, pattern, RegexOptions.None, TimeSpan.FromMilliseconds(50));
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>The text of an embedded file of Languages/, null when it is missing.</summary>
        static string Resource(string file) {
            Stream s = typeof(Languages).Assembly.GetManifestResourceStream("nj-tui/lang/" + file);
            if (s == null) {
                return null;
            }
            using (StreamReader r = new StreamReader(s)) {
                return r.ReadToEnd();
            }
        }

        /// <summary>A string property or null.</summary>
        static string Text(JsonElement e, string key) {
            JsonElement v;
            if (e.TryGetProperty(key, out v) && v.ValueKind == JsonValueKind.String) {
                return v.GetString();
            }
            return null;
        }

        /// <summary>A string array property (empty when missing).</summary>
        static List<string> Strings(JsonElement e, string key) {
            List<string> l = new List<string>();
            JsonElement v;
            if (e.TryGetProperty(key, out v) && v.ValueKind == JsonValueKind.Array) {
                foreach (JsonElement x in v.EnumerateArray()) {
                    l.Add(x.GetString());
                }
            }
            return l;
        }
    }
}
