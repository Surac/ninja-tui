// The demo's semantic provider, to show the second colour layer: in C and C# texts it names the types a struct, class
// or enum line declares and the words that are called, as a compiler or an index of a program would.
using System;
using System.Collections.Generic;
using NjTui;

namespace TuiDemo {

    /// <summary>Names types and functions by a look at the words; a real program asks its compiler or index.</summary>
    public sealed class DemoNames : SemanticProvider {
        static readonly HashSet<string> Control = new HashSet<string>(StringComparer.Ordinal) { "if", "for", "while", "switch", "return", "foreach", "catch", "using", "lock", "sizeof", "typeof", "new" };

        /// <inheritdoc/>
        public override int Delay {
            get { return 100; }
        }

        /// <inheritdoc/>
        public override List<SemanticToken> Provide(SemanticRequest request) {
            HashSet<string> types = new HashSet<string>(StringComparer.Ordinal);
            List<SemanticToken> found = new List<SemanticToken>();
            for (int pass = 0; pass < 2; pass++) {
                for (int l = 0; l < request.Lines.Count && !request.Cancel.IsCancellationRequested; l++) {
                    string s = request.Lines[l];
                    string before = "";
                    int i = 0;
                    while (i < s.Length) {
                        if (s[i] == '/' && i + 1 < s.Length && (s[i + 1] == '/' || s[i + 1] == '*')) {
                            break;                  // the rest is a comment, which keeps the syntax colour
                        }
                        if (!char.IsLetter(s[i]) && s[i] != '_') {
                            i++;
                            continue;
                        }
                        int j = i;
                        while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) {
                            j++;
                        }
                        string w = s.Substring(i, j - i);
                        if (pass == 0 && (before == "struct" || before == "class" || before == "enum")) {
                            types.Add(w);
                        } else if (pass == 1 && types.Contains(w)) {
                            found.Add(new SemanticToken(l, i, j - i, SemanticType.Type));
                        } else if (pass == 1 && j < s.Length && s[j] == '(' && !Control.Contains(w)) {
                            found.Add(new SemanticToken(l, i, j - i, SemanticType.Function));
                        }
                        before = w;
                        i = j;
                    }
                }
            }
            return found;
        }
    }
}
