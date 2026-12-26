// What a .NET pattern tells before it runs: the characters a match can start with, characters every match needs
// somewhere at or after its start, and whether it matches only at the start of a text. TextMate skips a pattern that
// cannot match a line. Every answer is on the safe side: a construct that is not understood gives no restriction.
using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>A set of characters: one bit per ASCII character, one flag for "some character above ASCII".</summary>
    struct AsciiSet {
        public ulong Low;
        public ulong High;
        public bool Wide;

        /// <summary>Adds one character.</summary>
        public void Add(int c) {
            if (c >= 128) {
                Wide = true;
            } else if (c >= 64) {
                High |= 1UL << (c - 64);
            } else {
                Low |= 1UL << c;
            }
        }

        /// <summary>Adds every character of another set.</summary>
        public void Add(AsciiSet o) {
            Low |= o.Low;
            High |= o.High;
            Wide |= o.Wide;
        }

        /// <summary>True when the ASCII character is in the set.</summary>
        public bool Has(int c) {
            return c >= 64 ? (High & (1UL << (c - 64))) != 0 : (Low & (1UL << c)) != 0;
        }
    }

    /// <summary>What a part of a pattern says about its matches.</summary>
    struct PartFacts {
        /// <summary>The part puts no limit on the character at the start of a match (it can be empty).</summary>
        public bool Open;
        /// <summary>Any character can start a match.</summary>
        public bool Any;
        public AsciiSet First;
        /// <summary>Every match has one of Need at or after its start.</summary>
        public bool HasNeed;
        public AsciiSet Need;
        public bool Bol;
    }

    /// <summary>Reads a converted pattern and finds what can be skipped without running it.</summary>
    sealed class RegexFacts {
        readonly string _p;
        int _i;
        bool _failed;
        static readonly ConcurrentDictionary<string, AsciiSet> Classes = new ConcurrentDictionary<string, AsciiSet>(StringComparer.Ordinal);

        /// <summary>A reader of one pattern.</summary>
        RegexFacts(string p) {
            _p = p;
        }

        /// <summary>
        /// The start characters (first; firstExcept: the ASCII ones that cannot start a match), the needed characters and
        /// the line start flag of a pattern; null sets where the pattern sets no limit.
        /// </summary>
        public static void Of(string pattern, out SearchValues<char> first, out bool firstExcept, out SearchValues<char> need, out bool bol) {
            first = null;
            firstExcept = false;
            need = null;
            bol = false;
            RegexFacts r = new RegexFacts(pattern);
            bool ignoreCase = false;
            bool extended = false;
            PartFacts f = r.Alternation(ref ignoreCase, ref extended);
            if (r._failed || r._i < r._p.Length) {
                return;
            }
            bol = f.Bol;
            if (!f.Open && !f.Any) {
                StringBuilder b = new StringBuilder();
                for (int c = 0; c < 128; c++) {
                    if (f.First.Has(c) != f.First.Wide) {
                        b.Append((char)c);
                    }
                }
                firstExcept = f.First.Wide;
                first = SearchValues.Create(b.ToString());
            }
            if (f.HasNeed && Selective(f.Need)) {
                StringBuilder b = new StringBuilder();
                for (int c = 0; c < 128; c++) {
                    if (f.Need.Has(c)) {
                        b.Append((char)c);
                    }
                }
                need = SearchValues.Create(b.ToString());
            }
        }

        /// <summary>True when a needed set is rare enough in program text to be worth a look: no blank, few letters and digits.</summary>
        static bool Selective(AsciiSet s) {
            return !s.Wide && !s.Has(' ') && !s.Has('\n') && Weight(s) < 40;
        }

        /// <summary>A guess of how common the characters of a set are: letters and digits count more than signs.</summary>
        static int Weight(AsciiSet s) {
            if (s.Wide || s.Has(' ') || s.Has('\n') || s.Has('\t')) {
                return 1000;
            }
            int n = BitOperations.PopCount(s.Low) + BitOperations.PopCount(s.High);
            for (int c = 'a'; c <= 'z'; c++) {
                if (s.Has(c)) {
                    n += 6;
                }
            }
            return n;
        }

        /// <summary>Alternatives up to the closing parenthesis or the end.</summary>
        PartFacts Alternation(ref bool ignoreCase, ref bool extended) {
            PartFacts all = Sequence(ref ignoreCase, ref extended);
            while (!_failed && _i < _p.Length && _p[_i] == '|') {
                _i++;
                PartFacts f = Sequence(ref ignoreCase, ref extended);
                all.Open |= f.Open;
                all.Any |= f.Any;
                all.First.Add(f.First);
                all.HasNeed &= f.HasNeed;
                all.Need.Add(f.Need);
                all.Bol &= f.Bol;
            }
            return all;
        }

        /// <summary>One alternative: items one after the other.</summary>
        PartFacts Sequence(ref bool ignoreCase, ref bool extended) {
            PartFacts all = new PartFacts();
            all.Open = true;
            bool consumed = false;      // something before may have taken characters: ^ then says nothing
            while (!_failed) {
                Blanks(extended);
                if (_i >= _p.Length || _p[_i] == '|' || _p[_i] == ')') {
                    break;
                }
                bool zeroWidth;
                PartFacts f = Item(ref ignoreCase, ref extended, out zeroWidth);
                Blanks(extended);
                if (Quantifier()) {
                    f.Open = true;
                    f.HasNeed = false;
                    f.Bol = false;
                }
                if (all.Open) {
                    all.First.Add(f.First);
                    all.Any |= f.Any;
                    all.Open = f.Open;
                }
                if (f.HasNeed && (!all.HasNeed || Weight(f.Need) < Weight(all.Need))) {
                    all.HasNeed = true;
                    all.Need = f.Need;
                }
                if (f.Bol && !consumed) {
                    all.Bol = true;
                }
                if (!zeroWidth) {
                    consumed = true;
                }
            }
            return all;
        }

        /// <summary>Skips blanks and comments of an extended pattern.</summary>
        void Blanks(bool extended) {
            while (extended && _i < _p.Length) {
                if (char.IsWhiteSpace(_p[_i])) {
                    _i++;
                } else if (_p[_i] == '#') {
                    while (_i < _p.Length && _p[_i] != '\n') {
                        _i++;
                    }
                } else {
                    break;
                }
            }
        }

        /// <summary>Reads a quantifier; true when the item before it may be left out.</summary>
        bool Quantifier() {
            if (_i >= _p.Length) {
                return false;
            }
            bool optional = false;
            char c = _p[_i];
            if (c == '*' || c == '?') {
                optional = true;
                _i++;
            } else if (c == '+') {
                _i++;
            } else if (c == '{') {
                Match m = Regex.Match(_p.Substring(_i, Math.Min(24, _p.Length - _i)), "^\\{(\\d+)(,\\d*)?\\}");
                if (!m.Success) {
                    return false;
                }
                optional = m.Groups[1].Value.TrimStart('0').Length == 0;
                _i += m.Length;
            } else {
                return false;
            }
            if (_i < _p.Length && (_p[_i] == '?' || _p[_i] == '+')) {
                _i++;
            }
            return optional;
        }

        /// <summary>A part that matches the empty string and says nothing.</summary>
        static PartFacts Nothing() {
            PartFacts f = new PartFacts();
            f.Open = true;
            return f;
        }

        /// <summary>A part that takes one character of a set.</summary>
        static PartFacts One(AsciiSet s) {
            PartFacts f = new PartFacts();
            f.First = s;
            f.HasNeed = true;
            f.Need = s;
            return f;
        }

        /// <summary>A part that takes one literal character.</summary>
        static PartFacts Literal(char c, bool ignoreCase) {
            AsciiSet s = new AsciiSet();
            s.Add(c);
            if (ignoreCase && char.IsLetter(c)) {
                s.Add(char.ToUpperInvariant(c));
                s.Add(char.ToLowerInvariant(c));
                s.Wide = true;          // the Kelvin sign and the like fold to ASCII letters
            }
            return One(s);
        }

        /// <summary>One character, escape, class or group.</summary>
        PartFacts Item(ref bool ignoreCase, ref bool extended, out bool zeroWidth) {
            zeroWidth = false;
            char c = _p[_i++];
            if (c == '(') {
                return Group(ref ignoreCase, ref extended, out zeroWidth);
            }
            if (c == '[') {
                int start = _i - 1;
                int end = ClassEnd(start);
                if (end < 0) {
                    _failed = true;
                    return Nothing();
                }
                _i = end + 1;
                return One(OfClass(_p.Substring(start, end - start + 1), ignoreCase));
            }
            if (c == '\\') {
                return Escape(ignoreCase, out zeroWidth);
            }
            if (c == '^') {
                zeroWidth = true;
                PartFacts f = Nothing();
                f.Bol = true;
                return f;
            }
            if (c == '$') {
                zeroWidth = true;
                return Nothing();
            }
            if (c == '.') {
                PartFacts f = new PartFacts();
                f.Any = true;
                return f;
            }
            return Literal(c, ignoreCase);
        }

        /// <summary>The character after a backslash.</summary>
        PartFacts Escape(bool ignoreCase, out bool zeroWidth) {
            zeroWidth = false;
            if (_i >= _p.Length) {
                _failed = true;
                return Nothing();
            }
            char c = _p[_i++];
            switch (c) {
                case 'b':
                case 'B':
                case 'z':
                case 'Z':
                case 'G':
                    zeroWidth = true;
                    return Nothing();
                case 'A': {
                    zeroWidth = true;
                    PartFacts f = Nothing();
                    f.Bol = true;
                    return f;
                }
                case 's':
                case 'S':
                case 'w':
                case 'W':
                case 'd':
                case 'D':
                    return One(OfClass("\\" + c, ignoreCase));
                case 'p':
                case 'P': {
                    int end = _i < _p.Length && _p[_i] == '{' ? _p.IndexOf('}', _i) : -1;
                    if (end < 0) {
                        _failed = true;
                        return Nothing();
                    }
                    string atom = "\\" + c + _p.Substring(_i, end - _i + 1);
                    _i = end + 1;
                    return One(OfClass(atom, ignoreCase));
                }
                case 'n': return Literal('\n', false);
                case 't': return Literal('\t', false);
                case 'r': return Literal('\r', false);
                case 'f': return Literal('\f', false);
                case 'v': return Literal('\v', false);
                case 'a': return Literal('\a', false);
                case 'e': return Literal('\u001b', false);
                case 'u':
                case 'x': {
                    int digits = c == 'u' ? 4 : 2;
                    int v;
                    if (_i + digits > _p.Length || !int.TryParse(_p.AsSpan(_i, digits), System.Globalization.NumberStyles.HexNumber, null, out v)) {
                        _failed = true;
                        return Nothing();
                    }
                    _i += digits;
                    return Literal((char)v, ignoreCase);
                }
            }
            if (char.IsDigit(c) || c == 'k') {
                // a back reference repeats a group, which may be empty
                if (c == 'k') {
                    int end = _p.IndexOfAny(new char[] { '>', '\'' }, _i + 1);
                    _i = end < 0 ? _p.Length : end + 1;
                }
                while (_i < _p.Length && char.IsDigit(_p[_i])) {
                    _i++;
                }
                PartFacts f = Nothing();
                f.Any = true;
                return f;
            }
            if (char.IsLetter(c)) {
                _failed = true;
                return Nothing();
            }
            return Literal(c, false);
        }

        /// <summary>A group, look-around or option setting; the opening parenthesis is read.</summary>
        PartFacts Group(ref bool ignoreCase, ref bool extended, out bool zeroWidth) {
            zeroWidth = false;
            bool i = ignoreCase;
            bool x = extended;
            int look = 0;       // 1: positive look-ahead, 2: any other look-around
            if (_i < _p.Length && _p[_i] == '?') {
                _i++;
                char k = _i < _p.Length ? _p[_i] : ')';
                if (k == ':' || k == '>') {
                    _i++;
                } else if (k == '=') {
                    look = 1;
                    _i++;
                } else if (k == '!') {
                    look = 2;
                    _i++;
                } else if (k == '<' && _i + 1 < _p.Length && (_p[_i + 1] == '=' || _p[_i + 1] == '!')) {
                    look = 2;
                    _i += 2;
                } else if (k == '<' || k == '\'') {
                    int end = _p.IndexOf(k == '<' ? '>' : '\'', _i + 1);
                    _i = end < 0 ? _p.Length : end + 1;
                } else if (k == '#') {
                    int end = _p.IndexOf(')', _i);
                    _i = end < 0 ? _p.Length : end + 1;
                    zeroWidth = true;
                    return Nothing();
                } else {
                    bool on = true;
                    while (_i < _p.Length && "imnsx-".IndexOf(_p[_i]) >= 0) {
                        if (_p[_i] == '-') {
                            on = false;
                        } else if (_p[_i] == 'i') {
                            i = on;
                        } else if (_p[_i] == 'x') {
                            x = on;
                        } else if (_p[_i] == 'm') {
                            _failed = true;
                        }
                        _i++;
                    }
                    if (_i < _p.Length && _p[_i] == ')') {      // options for the rest of the enclosing group
                        _i++;
                        ignoreCase = i;
                        extended = x;
                        zeroWidth = true;
                        return Nothing();
                    }
                    if (_i >= _p.Length || _p[_i] != ':') {
                        _failed = true;
                        return Nothing();
                    }
                    _i++;
                }
            }
            PartFacts f = Alternation(ref i, ref x);
            if (_i >= _p.Length || _p[_i] != ')') {
                _failed = true;
                return Nothing();
            }
            _i++;
            if (look == 2) {
                zeroWidth = true;
                return Nothing();
            }
            if (look == 1) {
                zeroWidth = true;
                f.Bol = false;
            }
            return f;
        }

        /// <summary>Index of the ']' of the class opened at open (a subtracted class counted); -1 when none.</summary>
        int ClassEnd(int open) {
            int depth = 0;
            for (int k = open; k < _p.Length; k++) {
                char c = _p[k];
                if (c == '\\') {
                    k++;
                } else if (c == '[' && (k == open || _p[k - 1] == '-')) {
                    depth++;
                    if (k + 1 < _p.Length && _p[k + 1] == '^') {
                        k++;
                    }
                    if (k + 1 < _p.Length && _p[k + 1] == ']') {
                        k++;
                    }
                } else if (c == ']') {
                    depth--;
                    if (depth == 0) {
                        return k;
                    }
                }
            }
            return -1;
        }

        /// <summary>The characters a class or a class escape matches, found by trying them.</summary>
        AsciiSet OfClass(string atom, bool ignoreCase) {
            string key = ignoreCase ? "i" + atom : atom;
            AsciiSet s;
            if (Classes.TryGetValue(key, out s)) {
                return s;
            }
            s = new AsciiSet();
            try {
                Regex rx = new Regex(atom, ignoreCase ? RegexOptions.IgnoreCase | RegexOptions.CultureInvariant : RegexOptions.CultureInvariant);
                char[] one = new char[1];
                for (int c = 0; c < 128; c++) {
                    one[0] = (char)c;
                    if (rx.IsMatch(one)) {
                        s.Add(c);
                    }
                }
                s.Wide = true;
                // a plain class of listed ASCII characters holds nothing above them
                if (atom.Length > 1 && atom[0] == '[' && atom[1] != '^' && !ignoreCase && Plain(atom)) {
                    s.Wide = false;
                }
            } catch (ArgumentException) {
                _failed = true;
            }
            Classes[key] = s;
            return s;
        }

        /// <summary>True for a class of ASCII characters, ranges and escaped signs only.</summary>
        static bool Plain(string atom) {
            for (int k = 1; k < atom.Length - 1; k++) {
                char c = atom[k];
                if (c >= 128 || c == '[') {
                    return false;
                }
                if (c == '\\') {
                    char n = atom[k + 1];
                    if (char.IsLetterOrDigit(n) && n != 'n' && n != 't' && n != 'r') {
                        return false;
                    }
                    k++;
                }
            }
            return true;
        }
    }
}
