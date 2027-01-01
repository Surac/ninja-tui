// A spelling checker on a dictionary in the Hunspell format (.dic and .aff), written after the format description
// hunspell(5) (https://man.archlinux.org/man/hunspell.5.en). The word lists are files of the program that uses it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>A spelling checker on a dictionary in the Hunspell format, with the words the user added to it.</summary>
    public sealed partial class SpellDictionary : ISpellChecker {
        /// <summary>One root of the word list; words written the same hang behind each other.</summary>
        sealed class Entry {
            public int[] Flags;
            public Entry Same;
        }

        /// <summary>Where a part stands in a word.</summary>
        enum Place {
            Alone,
            Begin,
            Middle,
            End,
            Forbidden                   // not a place: asks whether a form of the word is listed as wrong
        }

        /// <summary>What was asked of the dictionary so far.</summary>
        enum LoadState {
            NotRead,
            Read,
            Failed
        }

        const int MaxParts = 8;                                 // parts of one compound word
        const int MaxKept = 200000;                             // answers about parts kept before they are dropped
        readonly string _dictionary;                            // the path without .dic and .aff
        readonly string _added;                                 // the file of the user's words, one a line (null: none)
        readonly Dictionary<string, Entry> _words = new Dictionary<string, Entry>(StringComparer.Ordinal);
        readonly Dictionary<string, bool> _known = new Dictionary<string, bool>(StringComparer.Ordinal);  // answers given
        readonly Dictionary<(string, Place, bool, bool), bool> _parts = new Dictionary<(string, Place, bool, bool), bool>();
        AffixRules _rules;
        LoadState _state;

        /// <summary>A checker on dictionary.dic and dictionary.aff that keeps added words in the file added (null: nowhere).
        /// The files are read at the first question.</summary>
        public SpellDictionary(string dictionary, string added = null) {
            _dictionary = dictionary;
            _added = added;
        }

        /// <summary>Why the dictionary could not be read (empty: it could, or it was not asked yet). Nothing is marked then.</summary>
        public string Error { get; private set; } = "";

        /// <summary>Reads the dictionary and the user's words once; false when it cannot be read.</summary>
        public bool Load() {
            if (_state != LoadState.NotRead) {
                return _state == LoadState.Read;
            }
            try {
                _rules = AffixRules.Read(_dictionary + ".aff");
                string[] lines = _rules.Encoding.GetString(FileSystem.Of(_dictionary + ".dic").ReadAll(_dictionary + ".dic")).TrimStart('\uFEFF').Split('\n');
                int first = lines.Length > 0 && int.TryParse(lines[0].Trim(), out _) ? 1 : 0;   // the number of words
                for (int i = first; i < lines.Length; i++) {
                    ReadEntry(lines[i]);
                }
                if (_added != null && FileSystem.Of(_added).Exists(_added)) {
                    string[] own = TextStore.Current.ReadLines(_added);
                    for (int i = 0; i < own.Length; i++) {
                        Put(own[i].Trim(), Array.Empty<int>());
                    }
                }
                _state = LoadState.Read;
            } catch (IOException ex) {
                Error = ex.Message;
                _state = LoadState.Failed;
            } catch (UnauthorizedAccessException ex) {
                Error = ex.Message;
                _state = LoadState.Failed;
            }
            return _state == LoadState.Read;
        }

        /// <summary>One line of the word list: the word, "/" and its flags, then morphological fields that are passed over.</summary>
        void ReadEntry(string line) {
            int end = line.IndexOf('\t');
            if (end >= 0) {
                line = line.Substring(0, end);
            }
            line = line.TrimEnd();
            for (int i = 1; i + 3 < line.Length; i++) {             // " xx:" starts a morphological field
                if (line[i] == ' ' && line[i + 3] == ':') {
                    line = line.Substring(0, i).TrimEnd();
                    break;
                }
            }
            if (line.Length == 0 || line[0] == '#' && line.Length > 1 && line[1] == ' ') {
                return;
            }
            int slash = line.IndexOf('/', 1);
            while (slash > 0 && line[slash - 1] == '\\') {
                slash = line.IndexOf('/', slash + 1);
            }
            int[] flags = Array.Empty<int>();
            if (slash > 0) {
                flags = _rules.Aliased(line.Substring(slash + 1).Trim());
                line = line.Substring(0, slash);
            }
            Put(line.Replace("\\/", "/"), flags);
        }

        /// <summary>Puts a root into the list.</summary>
        void Put(string word, int[] flags) {
            if (word.Length == 0) {
                return;
            }
            Entry e = new Entry();
            e.Flags = flags;
            _words.TryGetValue(word, out e.Same);
            _words[word] = e;
        }

        /// <inheritdoc/>
        public bool IsMisspelled(string word) {
            bool wrong;
            if (!_known.TryGetValue(word, out wrong)) {
                wrong = Load() && !Check(word);
                _known[word] = wrong;
            }
            return wrong;
        }

        /// <summary>True when the word is right; also when the dictionary cannot be read.</summary>
        public bool Check(string word) {
            if (!Load()) {
                return true;
            }
            string w = Prepared(word);
            return w.Length == 0 || IsNumber(w) || Broken(w, 0, false);
        }

        /// <inheritdoc/>
        public void Add(string word) {
            if (!Load()) {
                return;
            }
            string w = Prepared(word);
            Put(w, Array.Empty<int>());
            _known.Clear();
            _parts.Clear();
            if (_added == null) {
                return;
            }
            try {
                FileGuard.Check(_added);
                string folder = Path.GetDirectoryName(Path.GetFullPath(_added));
                FileSystem.Of(folder).MakeFolder(folder);
                byte[] line = TextEncoding.Encode(w + Environment.NewLine, "utf-8");
                using (Stream s = FileSystem.Of(_added).OpenWrite(_added, true)) {
                    s.Write(line, 0, line.Length);
                }
            } catch (IOException) {
                // the word counts until the program ends
            } catch (UnauthorizedAccessException) {
                // as above
            }
        }

        /// <summary>The word as it is looked up: trimmed, the typographic apostrophe plain, the conversions of the file done.</summary>
        string Prepared(string word) {
            string w = (word ?? "").Trim().Replace('\u2019', '\'');
            if (_rules.Conversions.Count == 0) {
                return w;
            }
            StringBuilder sb = new StringBuilder(w.Length);
            for (int i = 0; i < w.Length; i++) {
                int best = -1;
                for (int k = 0; k < _rules.Conversions.Count; k++) {
                    string from = _rules.Conversions[k].Key;
                    if (string.CompareOrdinal(w, i, from, 0, from.Length) == 0 && i + from.Length <= w.Length
                        && (best < 0 || from.Length > _rules.Conversions[best].Key.Length)) {
                        best = k;
                    }
                }
                if (best < 0) {
                    sb.Append(w[i]);
                } else {
                    sb.Append(_rules.Conversions[best].Value);
                    i += _rules.Conversions[best].Key.Length - 1;
                }
            }
            return sb.ToString();
        }

        /// <summary>True for digits with single points, commas and hyphens between them.</summary>
        static bool IsNumber(string w) {
            for (int i = 0; i < w.Length; i++) {
                if (!char.IsAsciiDigit(w[i]) && !((w[i] == '.' || w[i] == ',' || w[i] == '-') && i > 0 && i + 1 < w.Length && char.IsAsciiDigit(w[i - 1]))) {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The word as a whole, or cut at the break patterns into parts that are right.</summary>
        bool Broken(string w, int depth, bool suggestable) {
            if (Cased(w, suggestable)) {
                return true;
            }
            if (depth >= 3 || IsForbidden(w)) {
                return false;
            }
            for (int i = 0; i < _rules.Breaks.Count; i++) {
                string b = _rules.Breaks[i];
                if (b.Length > 1 && b[0] == '^') {
                    if (w.Length >= b.Length && w.StartsWith(b.Substring(1), StringComparison.Ordinal) && Broken(w.Substring(b.Length - 1), depth + 1, suggestable)) {
                        return true;
                    }
                } else if (b.Length > 1 && b[b.Length - 1] == '$') {
                    if (w.Length >= b.Length && w.EndsWith(b.Substring(0, b.Length - 1), StringComparison.Ordinal)
                        && Broken(w.Substring(0, w.Length - b.Length + 1), depth + 1, suggestable)) {
                        return true;
                    }
                } else {
                    int at = w.IndexOf(b, 1, StringComparison.Ordinal);
                    while (at > 0 && at + b.Length < w.Length) {
                        if (Broken(w.Substring(0, at), depth + 1, suggestable) && Broken(w.Substring(at + b.Length), depth + 1, suggestable)) {
                            return true;
                        }
                        at = w.IndexOf(b, at + 1, StringComparison.Ordinal);
                    }
                }
            }
            return false;
        }

        /// <summary>The word as written, or in the lower case forms its capitals may stand for.</summary>
        bool Cased(string w, bool suggestable) {
            if (Word(w, false, suggestable)) {
                return true;
            }
            if (IsForbidden(w) || !char.IsUpper(w[0])) {
                return false;
            }
            bool all = true, lowerRest = true;
            for (int i = 0; i < w.Length; i++) {
                if (char.IsLower(w[i])) {
                    all = false;
                }
                if (i > 0 && char.IsUpper(w[i])) {
                    lowerRest = false;
                }
            }
            if (lowerRest) {
                return Word(w.ToLowerInvariant(), true, suggestable);
            }
            if (!all) {
                return Word(char.ToLowerInvariant(w[0]) + w.Substring(1), true, suggestable);
            }
            string low = w.ToLowerInvariant();
            if (Word(low, true, suggestable) || Word(Capital(low), true, suggestable)) {
                return true;
            }
            if (_rules.CheckSharps) {                               // SS in capitals may stand for ß
                for (int at = low.IndexOf("ss", StringComparison.Ordinal); at >= 0; at = low.IndexOf("ss", at + 1, StringComparison.Ordinal)) {
                    string sharp = low.Substring(0, at) + "ß" + low.Substring(at + 2);
                    if (Word(sharp, false, suggestable) || Word(Capital(sharp), false, suggestable)) {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>The word with a capital first letter.</summary>
        static string Capital(string w) {
            return w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1);
        }

        /// <summary>True when the list says the word, or the root it is a form of, is wrong.</summary>
        bool IsForbidden(string w) {
            if (_rules.Forbidden == 0) {
                return false;
            }
            Entry e;
            _words.TryGetValue(w, out e);
            for (; e != null; e = e.Same) {
                if (Has(e.Flags, _rules.Forbidden)) {
                    return true;
                }
            }
            return Part(w, Place.Forbidden, false, false);
        }

        /// <summary>One word in this spelling: a root, a derived form or a compound. otherCase: the capitals were changed, so
        /// roots that keep theirs do not count.</summary>
        bool Word(string w, bool otherCase, bool suggestable) {
            if (IsForbidden(w)) {
                return false;
            }
            return Part(w, Place.Alone, otherCase, suggestable) || Compound(w, 0, 0, otherCase, suggestable) || ByRule(w, suggestable);
        }

        /// <summary>True when flags hold flag.</summary>
        static bool Has(int[] flags, int flag) {
            return flag != 0 && Array.BinarySearch(flags, flag) >= 0;
        }

        /// <summary>True when a root (or the affixes on it) may stand in this place of a word.</summary>
        bool Allowed(Entry e, Affix a, Affix b, Place place, bool otherCase, bool suggestable) {
            if (place == Place.Forbidden) {
                return Has(e.Flags, _rules.Forbidden);
            }
            if (Has(e.Flags, _rules.Forbidden) || otherCase && Has(e.Flags, _rules.KeepCase) && !_rules.CheckSharps) {
                return false;
            }
            if (suggestable && (Has(e.Flags, _rules.NoSuggest) || a != null && a.Has(_rules.NoSuggest))) {
                return false;
            }
            if (place == Place.Alone) {
                return !Has(e.Flags, _rules.OnlyInCompound) && !(a != null && a.Has(_rules.OnlyInCompound)) && !(b != null && b.Has(_rules.OnlyInCompound));
            }
            int flag = place == Place.Begin ? _rules.CompoundBegin : place == Place.Middle ? _rules.CompoundMiddle : _rules.CompoundEnd;
            return Has(e.Flags, flag) || Has(e.Flags, _rules.Compound)
                || a != null && (a.Has(flag) || a.Has(_rules.Compound)) || b != null && (b.Has(flag) || b.Has(_rules.Compound));
        }

        /// <summary>True when w is a root or a root with a prefix, up to two suffixes or both, that may stand in this place.
        /// The answers are kept: the words tried for a suggestion share most of their parts.</summary>
        bool Part(string w, Place place, bool otherCase, bool suggestable) {
            bool fits;
            if (!_parts.TryGetValue((w, place, otherCase, suggestable), out fits)) {
                fits = Formed(w, place, otherCase, suggestable);
                if (_parts.Count >= MaxKept) {
                    _parts.Clear();
                }
                _parts[(w, place, otherCase, suggestable)] = fits;
            }
            return fits;
        }

        /// <summary>Looks w up as a part (see Part).</summary>
        bool Formed(string w, Place place, bool otherCase, bool suggestable) {
            Entry e;
            if (_words.TryGetValue(w, out e)) {
                for (; e != null; e = e.Same) {
                    if (place != Place.Forbidden && !Has(e.Flags, _rules.NeedAffix) && Allowed(e, null, null, place, otherCase, suggestable)) {
                        return true;
                    }
                }
            }
            if (Suffixed(w, null, place, otherCase, suggestable)) {
                return true;
            }
            for (int n = 0; n <= Math.Min(_rules.LongestPrefix, w.Length); n++) {
                List<Affix> list;
                if (!_rules.Prefixes.TryGetValue(w.Substring(0, n), out list)) {
                    continue;
                }
                for (int i = 0; i < list.Count; i++) {
                    Affix p = list[i];
                    string root = p.Strip + w.Substring(n);
                    if (root.Length == 0 || !p.Fits(root, true)) {
                        continue;
                    }
                    bool inside = place == Place.Middle || place == Place.End;      // a prefix inside a compound needs a permit
                    if (inside && !p.Has(_rules.CompoundPermit)) {
                        continue;
                    }
                    if (!p.Has(_rules.NeedAffix) && !p.Has(_rules.Circumfix) && _words.TryGetValue(root, out e)) {
                        for (; e != null; e = e.Same) {
                            if (Has(e.Flags, p.Flag) && Allowed(e, p, null, place, otherCase, suggestable)) {
                                return true;
                            }
                        }
                    }
                    if (p.Cross && Suffixed(root, p, place, otherCase, suggestable)) {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>True when w is a root with one or two suffixes; prefix: the prefix already taken off (null: none).</summary>
        bool Suffixed(string w, Affix prefix, Place place, bool otherCase, bool suggestable) {
            for (int n = 0; n <= Math.Min(_rules.LongestSuffix, w.Length); n++) {
                List<Affix> list;
                if (!_rules.Suffixes.TryGetValue(w.Substring(w.Length - n), out list)) {
                    continue;
                }
                for (int i = 0; i < list.Count; i++) {
                    Affix s = list[i];
                    if (prefix != null && !s.Cross) {
                        continue;
                    }
                    string root = w.Substring(0, w.Length - n) + s.Strip;
                    if (root.Length == 0 || !s.Fits(root, false)) {
                        continue;
                    }
                    bool inside = place == Place.Begin || place == Place.Middle;    // a suffix inside a compound needs a permit
                    if (inside && !s.Has(_rules.CompoundPermit)) {
                        continue;
                    }
                    bool circumfix = prefix != null && prefix.Has(_rules.Circumfix);
                    bool whole = circumfix == s.Has(_rules.Circumfix) && !(s.Has(_rules.NeedAffix) && (prefix == null || prefix.Has(_rules.NeedAffix)));
                    Entry e;
                    if (whole && _words.TryGetValue(root, out e)) {
                        for (; e != null; e = e.Same) {
                            bool fits = Has(e.Flags, s.Flag) || prefix != null && prefix.Has(s.Flag);
                            bool before = prefix == null || Has(e.Flags, prefix.Flag) || s.Has(prefix.Flag);
                            if (fits && before && Allowed(e, s, prefix, place, otherCase, suggestable)) {
                                return true;
                            }
                        }
                    }
                    if (Twice(root, s, prefix, place, otherCase, suggestable)) {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>True when w, left after the suffix outer, holds a second suffix that allows outer.</summary>
        bool Twice(string w, Affix outer, Affix prefix, Place place, bool otherCase, bool suggestable) {
            for (int n = 0; n <= Math.Min(_rules.LongestSuffix, w.Length); n++) {
                List<Affix> list;
                if (!_rules.Suffixes.TryGetValue(w.Substring(w.Length - n), out list)) {
                    continue;
                }
                for (int i = 0; i < list.Count; i++) {
                    Affix s = list[i];
                    if (!s.Has(outer.Flag)) {
                        continue;
                    }
                    string root = w.Substring(0, w.Length - n) + s.Strip;
                    Entry e;
                    if (root.Length == 0 || !s.Fits(root, false) || !_words.TryGetValue(root, out e)) {
                        continue;
                    }
                    for (; e != null; e = e.Same) {
                        bool before = prefix == null || Has(e.Flags, prefix.Flag) || s.Has(prefix.Flag) || outer.Has(prefix.Flag);
                        if (Has(e.Flags, s.Flag) && before && Allowed(e, outer, s, place, otherCase, suggestable)) {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>True when the rest of w from character from is made of compound parts; parts: how many stand before.</summary>
        bool Compound(string w, int from, int parts, bool otherCase, bool suggestable) {
            if (_rules.Compound == 0 && _rules.CompoundBegin == 0) {
                return false;
            }
            int min = _rules.CompoundMin;
            if (parts > 0 && Part(w.Substring(from), Place.End, otherCase, suggestable)) {
                return true;
            }
            if (parts >= MaxParts - 1) {
                return false;
            }
            for (int end = from + min; end <= w.Length - min; end++) {
                if (Part(w.Substring(from, end - from), parts == 0 ? Place.Begin : Place.Middle, otherCase && parts == 0, suggestable)
                    && Compound(w, end, parts + 1, otherCase, suggestable)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True when w is made of roots whose flags match one of the COMPOUNDRULE lines.</summary>
        bool ByRule(string w, bool suggestable) {
            for (int i = 0; i < _rules.CompoundRules.Count; i++) {
                if (Matches(w, 0, _rules.CompoundRules[i], 0, 0, suggestable)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True when w from character from matches the rule from its element at; parts: how many are matched.</summary>
        bool Matches(string w, int from, int[] rule, int at, int parts, bool suggestable) {
            if (at >= rule.Length) {
                return from == w.Length && parts > 1;
            }
            int repeat = at + 1 < rule.Length && rule[at + 1] < 0 ? rule[at + 1] : 0;
            int next = at + (repeat == 0 ? 1 : 2);
            if (repeat != 0 && Matches(w, from, rule, next, parts, suggestable)) {
                return true;                                        // the element left out
            }
            for (int end = from + _rules.CompoundMin; end <= w.Length; end++) {
                Entry e;
                if (!_words.TryGetValue(w.Substring(from, end - from), out e)) {
                    continue;
                }
                for (; e != null; e = e.Same) {
                    if (!Has(e.Flags, rule[at]) || suggestable && Has(e.Flags, _rules.NoSuggest)) {
                        continue;
                    }
                    if (Matches(w, end, rule, repeat == -1 ? at : next, parts + 1, suggestable)) {
                        return true;
                    }
                    break;
                }
            }
            return false;
        }
    }
}
