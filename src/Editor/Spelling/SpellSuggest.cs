// The suggestions of SpellDictionary: first the words one typing mistake away (and those the REP, MAP and KEY tables of
// the dictionary name), then, when few were found, the words of the list that look most alike.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>The suggestions for a misspelled word.</summary>
    public sealed partial class SpellDictionary {
        const int MaxSuggestions = 10;
        const int Enough = 3;               // fewer than this many near words: similar words are searched as well
        const int Roots = 60;               // the most alike roots whose forms are compared

        /// <inheritdoc/>
        public IList<string> Suggest(string word) {
            List<string> found = new List<string>();
            if (!Load()) {
                return found;
            }
            string w = Prepared(word);
            if (w.Length == 0 || w.Length > 60) {
                return found;
            }
            bool capital = char.IsUpper(w[0]);
            bool all = capital && w.Length > 1 && w == w.ToUpperInvariant();
            string typed = all ? w.ToLowerInvariant() : w;
            List<string> near = new List<string>();
            Near(typed, near);
            if (capital && !all) {
                Near(w.ToLowerInvariant(), near);
            }
            for (int i = 0; i < near.Count && found.Count < MaxSuggestions; i++) {
                Offer(found, w, near[i], capital, all);
            }
            if (found.Count < Enough) {
                List<string> alike = Alike(w.ToLowerInvariant());
                for (int i = 0; i < alike.Count && found.Count < MaxSuggestions; i++) {
                    Offer(found, w, alike[i], capital, all);
                }
            }
            return found;
        }

        /// <summary>Takes a right word into the suggestions, in the capitals of the word typed.</summary>
        static void Offer(List<string> found, string typed, string word, bool capital, bool all) {
            string w = all ? word.ToUpperInvariant() : capital ? Capital(word) : word;
            // the forms a dictionary keeps for the inside of hyphenated words ("-hose") are not words to put in
            bool hyphen = w.StartsWith('-') && !typed.StartsWith('-') || w.EndsWith('-') && !typed.EndsWith('-');
            if (w != typed && !hyphen && !found.Contains(w)) {
                found.Add(w);
            }
        }

        /// <summary>Takes a candidate when it is a right word that may be suggested.</summary>
        void Try(List<string> found, string candidate) {
            if (candidate.Length > 0 && !found.Contains(candidate) && Broken(candidate, 2, true)) {
                found.Add(candidate);
            }
        }

        /// <summary>The right words one mistake away from w, the likeliest kinds of mistake first.</summary>
        void Near(string w, List<string> found) {
            // other capitals
            Try(found, Capital(w));
            Try(found, w.ToUpperInvariant());

            // the replacements and related characters the dictionary names
            for (int r = 0; r < _rules.Replacements.Count; r++) {
                string from = _rules.Replacements[r].Key, to = _rules.Replacements[r].Value;
                bool start = from.Length > 1 && from[0] == '^';
                bool end = from.Length > 1 && from[from.Length - 1] == '$';
                from = from.Substring(start ? 1 : 0, from.Length - (start ? 1 : 0) - (end ? 1 : 0));
                for (int at = w.IndexOf(from, StringComparison.Ordinal); at >= 0; at = w.IndexOf(from, at + 1, StringComparison.Ordinal)) {
                    if (start && at != 0 || end && at + from.Length != w.Length) {
                        continue;
                    }
                    string made = w.Substring(0, at) + to + w.Substring(at + from.Length);
                    if (made.IndexOf(' ') >= 0) {
                        Words(found, made);
                    } else {
                        Try(found, made);
                    }
                }
            }
            for (int m = 0; m < _rules.Related.Count; m++) {
                string[] group = _rules.Related[m];
                for (int a = 0; a < group.Length; a++) {
                    for (int at = w.IndexOf(group[a], StringComparison.Ordinal); at >= 0; at = w.IndexOf(group[a], at + 1, StringComparison.Ordinal)) {
                        for (int b = 0; b < group.Length; b++) {
                            if (b != a) {
                                Try(found, w.Substring(0, at) + group[b] + w.Substring(at + group[a].Length));
                            }
                        }
                    }
                }
            }

            char[] c = w.ToCharArray();
            // two characters swapped, neighbours first
            for (int gap = 1; gap <= 2; gap++) {
                for (int i = 0; i + gap < c.Length; i++) {
                    (c[i], c[i + gap]) = (c[i + gap], c[i]);
                    Try(found, new string(c));
                    (c[i], c[i + gap]) = (c[i + gap], c[i]);
                }
            }
            // a neighbouring key
            for (int i = 0; i < c.Length; i++) {
                char old = c[i];
                for (int k = 0; k < _rules.Keys.Count; k++) {
                    string row = _rules.Keys[k];
                    int at = row.IndexOf(old);
                    if (at > 0) {
                        c[i] = row[at - 1];
                        Try(found, new string(c));
                    }
                    if (at >= 0 && at + 1 < row.Length) {
                        c[i] = row[at + 1];
                        Try(found, new string(c));
                    }
                }
                c[i] = old;
            }
            // a character too many, one missing, a wrong one, one in the wrong place
            for (int i = 0; i < w.Length; i++) {
                Try(found, w.Remove(i, 1));
            }
            for (int t = 0; t < _rules.Try.Length; t++) {
                for (int i = 0; i <= w.Length; i++) {
                    Try(found, w.Insert(i, _rules.Try[t].ToString()));
                }
            }
            for (int t = 0; t < _rules.Try.Length; t++) {
                for (int i = 0; i < c.Length; i++) {
                    char old = c[i];
                    if (old != _rules.Try[t]) {
                        c[i] = _rules.Try[t];
                        Try(found, new string(c));
                        c[i] = old;
                    }
                }
            }
            for (int i = 0; i < w.Length; i++) {
                string rest = w.Remove(i, 1);
                for (int to = 0; to <= rest.Length; to++) {
                    if (Math.Abs(to - i) > 1) {
                        Try(found, rest.Insert(to, w[i].ToString()));
                    }
                }
            }
            // two words written as one
            if (!_rules.NoSplit) {
                for (int i = 1; i < w.Length; i++) {
                    Words(found, w.Substring(0, i) + " " + w.Substring(i));
                }
            }
        }

        /// <summary>Takes a text of several words when each of them is right (single letters do not count).</summary>
        void Words(List<string> found, string text) {
            string[] parts = text.Split(' ');
            for (int i = 0; i < parts.Length; i++) {
                if (parts[i].Length < 2 || !Broken(parts[i], 2, true)) {
                    return;
                }
            }
            if (!found.Contains(text)) {
                found.Add(text);
            }
        }

        /// <summary>The words of the list, with their endings, that look most like w, the most alike first.</summary>
        List<string> Alike(string w) {
            // the roots that share most pairs of neighbouring characters with the word
            Dictionary<int, int> pairs = new Dictionary<int, int>();
            string marked = "^" + w + "$";
            for (int i = 0; i + 1 < marked.Length; i++) {
                int key = marked[i] << 16 | marked[i + 1];
                int n;
                pairs.TryGetValue(key, out n);
                pairs[key] = n + 1;
            }
            PriorityQueue<string, double> best = new PriorityQueue<string, double>();
            Dictionary<int, int> used = new Dictionary<int, int>();
            foreach (KeyValuePair<string, Entry> root in _words) {
                string r = root.Key;
                if (Math.Abs(r.Length - w.Length) > Math.Max(4, w.Length / 2)) {
                    continue;
                }
                used.Clear();
                int shared = 0;
                char before = '^';
                for (int i = 0; i <= r.Length; i++) {
                    char here = i < r.Length ? char.ToLowerInvariant(r[i]) : '$';
                    int key = before << 16 | here;
                    int have, took;
                    if (pairs.TryGetValue(key, out have)) {
                        used.TryGetValue(key, out took);
                        if (took < have) {
                            used[key] = took + 1;
                            shared++;
                        }
                    }
                    before = here;
                }
                double score = 2.0 * shared / (marked.Length - 1 + r.Length + 1);
                if (score < 0.3) {
                    continue;
                }
                best.Enqueue(r, score);
                if (best.Count > Roots) {
                    best.Dequeue();
                }
            }

            // their forms, compared by the number of typing mistakes between them and the word
            int limit = Math.Max(2, (w.Length + 1) / 3);
            List<(int, double, string)> near = new List<(int, double, string)>();
            string form;
            double s;
            while (best.TryDequeue(out form, out s)) {
                List<string> forms = new List<string>();
                Forms(form, forms);
                for (int i = 0; i < forms.Count; i++) {
                    string low = forms[i].ToLowerInvariant();
                    if (Math.Abs(low.Length - w.Length) > limit) {
                        continue;
                    }
                    int d = Distance(w, low);
                    if (d <= limit && Broken(forms[i], 2, true)) {
                        near.Add((d, -s, forms[i]));
                    }
                }
            }
            near.Sort();
            List<string> found = new List<string>();
            for (int i = 0; i < near.Count && found.Count < 5; i++) {
                if (!found.Contains(near[i].Item3)) {
                    found.Add(near[i].Item3);
                }
            }
            return found;
        }

        /// <summary>A root and the forms its suffixes and prefixes make of it.</summary>
        void Forms(string root, List<string> forms) {
            forms.Add(root);
            Entry e;
            if (!_words.TryGetValue(root, out e)) {
                return;
            }
            for (; e != null; e = e.Same) {
                for (int f = 0; f < e.Flags.Length; f++) {
                    List<Affix> list;
                    if (!_rules.ByFlag.TryGetValue(e.Flags[f], out list)) {
                        continue;
                    }
                    bool prefix = _rules.PrefixFlags.Contains(e.Flags[f]);
                    for (int i = 0; i < list.Count; i++) {
                        Affix a = list[i];
                        if (root.Length < a.Strip.Length || !a.Fits(root, prefix)) {
                            continue;
                        }
                        if (prefix && root.StartsWith(a.Strip, StringComparison.Ordinal)) {
                            forms.Add(a.Add + root.Substring(a.Strip.Length));
                        } else if (!prefix && root.EndsWith(a.Strip, StringComparison.Ordinal)) {
                            forms.Add(root.Substring(0, root.Length - a.Strip.Length) + a.Add);
                        }
                    }
                }
            }
        }

        /// <summary>The number of characters to add, drop, change or swap to make b out of a.</summary>
        static int Distance(string a, string b) {
            int[] two = new int[b.Length + 1], one = new int[b.Length + 1], now = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) {
                one[j] = j;
            }
            for (int i = 1; i <= a.Length; i++) {
                now[0] = i;
                for (int j = 1; j <= b.Length; j++) {
                    int d = Math.Min(one[j] + 1, now[j - 1] + 1);
                    d = Math.Min(d, one[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) {
                        d = Math.Min(d, two[j - 2] + 1);
                    }
                    now[j] = d;
                }
                int[] t = two;
                two = one;
                one = now;
                now = t;
            }
            return one[b.Length];
        }
    }
}
