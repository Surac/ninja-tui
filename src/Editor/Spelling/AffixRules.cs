// The affix file of a dictionary in the Hunspell format, read after the format description hunspell(5)
// (https://man.archlinux.org/man/hunspell.5.en): prefixes and suffixes with their conditions, the flags of compounds
// and the tables for suggestions. Phonetic tables and morphological fields are passed over.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NjTui {

    /// <summary>One prefix or suffix rule.</summary>
    sealed class Affix {
        public int Flag;                        // the flag a word needs for this rule
        public bool Cross;                      // may be joined with an affix of the other side
        public string Strip = "";               // taken from the root before Add is put on
        public string Add = "";
        public int[] Next = Array.Empty<int>(); // flags of the derived form
        public string[] Condition;              // per character of the root's edge: null any, else the set, "^" first: not these

        /// <summary>True when the flags of the derived form hold flag.</summary>
        public bool Has(int flag) {
            return flag != 0 && Array.BinarySearch(Next, flag) >= 0;
        }

        /// <summary>True when the root meets the condition at its start (prefix) or end (suffix).</summary>
        public bool Fits(string root, bool prefix) {
            if (Condition == null) {
                return true;
            }
            if (root.Length < Condition.Length) {
                return false;
            }
            int start = prefix ? 0 : root.Length - Condition.Length;
            for (int i = 0; i < Condition.Length; i++) {
                string set = Condition[i];
                if (set == null) {
                    continue;
                }
                bool not = set.Length > 1 && set[0] == '^';
                bool inside = set.IndexOf(root[start + i], not ? 1 : 0) >= 0;
                if (inside == not) {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>What an affix file says.</summary>
    sealed class AffixRules {
        /// <summary>How flags are written.</summary>
        enum FlagForm {
            Character,
            Pair,
            Number
        }

        public Encoding Encoding = Encoding.UTF8;
        public readonly Dictionary<string, List<Affix>> Prefixes = new Dictionary<string, List<Affix>>(StringComparer.Ordinal);
        public readonly Dictionary<string, List<Affix>> Suffixes = new Dictionary<string, List<Affix>>(StringComparer.Ordinal);
        public readonly Dictionary<int, List<Affix>> ByFlag = new Dictionary<int, List<Affix>>();
        public readonly HashSet<int> PrefixFlags = new HashSet<int>();
        public int LongestPrefix, LongestSuffix;

        public int Compound, CompoundBegin, CompoundMiddle, CompoundEnd, CompoundPermit, OnlyInCompound;
        public int NeedAffix, Forbidden, KeepCase, NoSuggest, Circumfix;
        public int CompoundMin = 3;
        public bool CheckSharps, NoSplit;
        public string Try = "";
        public readonly List<KeyValuePair<string, string>> Replacements = new List<KeyValuePair<string, string>>();
        public readonly List<KeyValuePair<string, string>> Conversions = new List<KeyValuePair<string, string>>();
        public readonly List<string> Breaks = new List<string>();
        public readonly List<string[]> Related = new List<string[]>();
        public readonly List<string> Keys = new List<string>();
        public readonly List<int[]> CompoundRules = new List<int[]>();  // flags; -1 after a flag: any number, -2: at most one
        readonly List<int[]> _aliases = new List<int[]>();
        FlagForm _form = FlagForm.Character;

        /// <summary>Reads an affix file; the encoding is the one its SET line names.</summary>
        public static AffixRules Read(string path) {
            AffixRules rules = new AffixRules();
            byte[] raw = FileSystem.Of(path).ReadAll(path);
            string[] head = Encoding.Latin1.GetString(raw).Split('\n');
            for (int i = 0; i < head.Length; i++) {
                string[] p = head[i].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length > 1 && p[0] == "SET") {
                    rules.Encoding = Named(p[1]);
                    break;
                }
            }
            string[] lines = rules.Encoding.GetString(raw).TrimStart('\uFEFF').Split('\n');
            bool breaks = false;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);      // tables whose count line was read
            Dictionary<string, bool> cross = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Length; i++) {
                string[] p = lines[i].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0 || p[0][0] == '#') {
                    continue;
                }
                string name = p[0];
                string value = p.Length > 1 ? p[1] : "";
                if (name == "FLAG") {
                    rules._form = value == "long" ? FlagForm.Pair : value == "num" ? FlagForm.Number : FlagForm.Character;
                } else if (name == "TRY") {
                    rules.Try = value;
                } else if (name == "COMPOUNDFLAG") {
                    rules.Compound = rules.Flag(value);
                } else if (name == "COMPOUNDBEGIN") {
                    rules.CompoundBegin = rules.Flag(value);
                } else if (name == "COMPOUNDMIDDLE") {
                    rules.CompoundMiddle = rules.Flag(value);
                } else if (name == "COMPOUNDEND" || name == "COMPOUNDLAST") {
                    rules.CompoundEnd = rules.Flag(value);
                } else if (name == "COMPOUNDPERMITFLAG") {
                    rules.CompoundPermit = rules.Flag(value);
                } else if (name == "ONLYINCOMPOUND") {
                    rules.OnlyInCompound = rules.Flag(value);
                } else if (name == "NEEDAFFIX" || name == "PSEUDOROOT") {
                    rules.NeedAffix = rules.Flag(value);
                } else if (name == "FORBIDDENWORD") {
                    rules.Forbidden = rules.Flag(value);
                } else if (name == "KEEPCASE") {
                    rules.KeepCase = rules.Flag(value);
                } else if (name == "NOSUGGEST") {
                    rules.NoSuggest = rules.Flag(value);
                } else if (name == "CIRCUMFIX") {
                    rules.Circumfix = rules.Flag(value);
                } else if (name == "COMPOUNDMIN") {
                    int n;
                    if (int.TryParse(value, out n)) {
                        rules.CompoundMin = Math.Max(1, n);
                    }
                } else if (name == "CHECKSHARPS") {
                    rules.CheckSharps = true;
                } else if (name == "NOSPLITSUGS") {
                    rules.NoSplit = true;
                } else if (name == "KEY") {
                    rules.Keys.AddRange(value.Split('|'));
                } else if (name == "AF" || name == "REP" || name == "ICONV" || name == "BREAK" || name == "MAP" || name == "COMPOUNDRULE") {
                    if (seen.Add(name)) {
                        breaks = breaks || name == "BREAK";
                        continue;                       // the first line holds the count
                    }
                    if (name == "AF") {
                        rules._aliases.Add(rules.Flags(value));
                    } else if (name == "REP" && p.Length > 2) {
                        rules.Replacements.Add(new KeyValuePair<string, string>(value, p[2].Replace('_', ' ')));
                    } else if (name == "ICONV" && p.Length > 2) {
                        rules.Conversions.Add(new KeyValuePair<string, string>(value, p[2]));
                    } else if (name == "BREAK") {
                        rules.Breaks.Add(value);
                    } else if (name == "MAP") {
                        rules.Related.Add(Group(value));
                    } else if (name == "COMPOUNDRULE") {
                        rules.CompoundRules.Add(rules.Pattern(value));
                    }
                } else if ((name == "PFX" || name == "SFX") && p.Length >= 4) {
                    string table = name + " " + value;
                    if (!cross.ContainsKey(table)) {
                        cross[table] = p[2] == "Y";     // the header: flag, cross product, count
                        continue;
                    }
                    rules.AddAffix(name == "PFX", value, cross[table], p);
                }
            }
            if (!breaks) {
                rules.Breaks.Add("-");
                rules.Breaks.Add("^-");
                rules.Breaks.Add("-$");
            }
            return rules;
        }

        /// <summary>The encoding a SET line names (UTF-8 when it is not known).</summary>
        static Encoding Named(string name) {
            string n = name.ToUpperInvariant();
            if (n == "UTF-8") {
                return Encoding.UTF8;
            }
            if (n == "ISO8859-1") {
                return Encoding.Latin1;
            }
            int code = 0;
            if (n.StartsWith("ISO8859-", StringComparison.Ordinal) && int.TryParse(n.Substring(8), out code)) {
                code += 28590;
            } else if (n.StartsWith("MICROSOFT-CP", StringComparison.Ordinal)) {
                int.TryParse(n.Substring(12), out code);
            } else if (n == "KOI8-R") {
                code = 20866;
            } else if (n == "KOI8-U") {
                code = 21866;
            }
            Encoding found = code > 0 ? CodePagesEncodingProvider.Instance.GetEncoding(code) : null;
            return found ?? Encoding.UTF8;
        }

        /// <summary>One rule line: PFX or SFX, flag, strip, add with its flags, condition.</summary>
        void AddAffix(bool prefix, string flag, bool cross, string[] p) {
            Affix a = new Affix();
            a.Flag = Flag(flag);
            a.Cross = cross;
            a.Strip = p[2] == "0" ? "" : p[2];
            string add = p[3];
            int slash = add.IndexOf('/');
            if (slash >= 0) {
                a.Next = Aliased(add.Substring(slash + 1));
                add = add.Substring(0, slash);
            }
            a.Add = add == "0" ? "" : add;
            a.Condition = p.Length > 4 ? Conditions(p[4]) : null;
            Dictionary<string, List<Affix>> side = prefix ? Prefixes : Suffixes;
            List<Affix> list;
            if (!side.TryGetValue(a.Add, out list)) {
                list = new List<Affix>();
                side[a.Add] = list;
            }
            list.Add(a);
            if (!ByFlag.TryGetValue(a.Flag, out list)) {
                list = new List<Affix>();
                ByFlag[a.Flag] = list;
            }
            list.Add(a);
            if (prefix) {
                PrefixFlags.Add(a.Flag);
                LongestPrefix = Math.Max(LongestPrefix, a.Add.Length);
            } else {
                LongestSuffix = Math.Max(LongestSuffix, a.Add.Length);
            }
        }

        /// <summary>A condition as one set per character (null: "." alone, no condition).</summary>
        static string[] Conditions(string text) {
            if (text == ".") {
                return null;
            }
            List<string> all = new List<string>();
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '[') {
                    int end = text.IndexOf(']', i + 1);
                    if (end < 0) {
                        break;
                    }
                    all.Add(text.Substring(i + 1, end - i - 1));
                    i = end;
                } else {
                    all.Add(text[i] == '.' ? null : text[i].ToString());
                }
            }
            return all.ToArray();
        }

        /// <summary>The characters of a MAP line: single ones, or strings in parentheses.</summary>
        static string[] Group(string text) {
            List<string> all = new List<string>();
            for (int i = 0; i < text.Length; i++) {
                int end = text[i] == '(' ? text.IndexOf(')', i + 1) : -1;
                if (end > 0) {
                    all.Add(text.Substring(i + 1, end - i - 1));
                    i = end;
                } else {
                    all.Add(text[i].ToString());
                }
            }
            return all.ToArray();
        }

        /// <summary>A COMPOUNDRULE: flags, each possibly followed by * or ?; long flags stand in parentheses.</summary>
        int[] Pattern(string text) {
            List<int> all = new List<int>();
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '*') {
                    all.Add(-1);
                } else if (text[i] == '?') {
                    all.Add(-2);
                } else if (text[i] == '(') {
                    int end = text.IndexOf(')', i + 1);
                    if (end < 0) {
                        break;
                    }
                    all.Add(Flag(text.Substring(i + 1, end - i - 1)));
                    i = end;
                } else {
                    all.Add(Flag(text[i].ToString()));
                }
            }
            return all.ToArray();
        }

        /// <summary>The first flag of a text (0: none).</summary>
        int Flag(string text) {
            int[] f = Flags(text);
            return f.Length > 0 ? f[0] : 0;
        }

        /// <summary>The flags of a word or affix: an alias number when the file has AF lines.</summary>
        public int[] Aliased(string text) {
            int n;
            if (_aliases.Count > 0 && int.TryParse(text, out n)) {
                return n > 0 && n <= _aliases.Count ? _aliases[n - 1] : Array.Empty<int>();
            }
            return Flags(text);
        }

        /// <summary>The flags written in text, sorted.</summary>
        int[] Flags(string text) {
            List<int> all = new List<int>();
            if (_form == FlagForm.Number) {
                string[] p = text.Split(',');
                for (int i = 0; i < p.Length; i++) {
                    int n;
                    if (int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) {
                        all.Add(n);
                    }
                }
            } else if (_form == FlagForm.Pair) {
                for (int i = 0; i + 1 < text.Length; i += 2) {
                    all.Add(text[i] << 16 | text[i + 1]);
                }
            } else {
                for (int i = 0; i < text.Length; i++) {
                    all.Add(text[i]);
                }
            }
            all.Sort();
            return all.ToArray();
        }
    }
}
