// Reads a formula written in a line (x^2, a_1, (a+b)/2, sqrt(x), sum_(i=1)^n, alpha; LaTeX's \frac, \sqrt and braces
// work too) into a tree that the two layouts (character cells, pixels) set like a book does.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>What a node of a formula is.</summary>
    enum MathKind {
        /// <summary>Items side by side</summary>
        Row,
        /// <summary>A letter, number, sign or word</summary>
        Text,
        /// <summary>A fraction: items 0 over 1</summary>
        Fraction,
        /// <summary>A root of item 0; Index is its degree</summary>
        Root,
        /// <summary>Item 0 with a subscript (Low) and a superscript (High)</summary>
        Scripts,
        /// <summary>A sum, product, integral or limit with what stands under (Low) and over (High) it</summary>
        Operator,
        /// <summary>Item 0 between brackets (Open, Close)</summary>
        Fence,
        /// <summary>Rows of items</summary>
        Matrix,
        /// <summary>Item 0 with a mark over it (Value: bar, vec, hat)</summary>
        Accent
    }

    /// <summary>One node of a formula.</summary>
    sealed class MathNode {
        public MathKind Kind;
        public string Value = "";
        public char Open, Close;
        public bool Spaced;                     // a relation or a binary sign: with room on both sides
        public List<MathNode> Items = new List<MathNode>();
        public List<List<MathNode>> Cells;       // of a matrix
        public MathNode Low, High, Index;

        /// <summary>A node of a kind with its items.</summary>
        public MathNode(MathKind kind, params MathNode[] items) {
            Kind = kind;
            Items.AddRange(items);
        }
    }

    /// <summary>Parses the one-line notation of a formula.</summary>
    sealed class MathParser {
        const int Deepest = 40;                 // brackets inside brackets
        static readonly Dictionary<string, string> Names = new Dictionary<string, string> {
            { "alpha", "α" }, { "beta", "β" }, { "gamma", "γ" }, { "delta", "δ" }, { "epsilon", "ε" }, { "zeta", "ζ" }, { "eta", "η" },
            { "theta", "θ" }, { "iota", "ι" }, { "kappa", "κ" }, { "lambda", "λ" }, { "mu", "μ" }, { "nu", "ν" }, { "xi", "ξ" }, { "pi", "π" },
            { "rho", "ρ" }, { "sigma", "σ" }, { "tau", "τ" }, { "upsilon", "υ" }, { "phi", "φ" }, { "chi", "χ" }, { "psi", "ψ" }, { "omega", "ω" },
            { "Gamma", "Γ" }, { "Delta", "Δ" }, { "Theta", "Θ" }, { "Lambda", "Λ" }, { "Xi", "Ξ" }, { "Pi", "Π" }, { "Sigma", "Σ" },
            { "Phi", "Φ" }, { "Psi", "Ψ" }, { "Omega", "Ω" },
            { "inf", "∞" }, { "infty", "∞" }, { "partial", "∂" }, { "nabla", "∇" }, { "cdot", "·" }, { "times", "×" }, { "div", "÷" },
            { "pm", "±" }, { "le", "≤" }, { "leq", "≤" }, { "ge", "≥" }, { "geq", "≥" }, { "ne", "≠" }, { "neq", "≠" }, { "approx", "≈" },
            { "to", "→" }, { "rightarrow", "→" }, { "leftarrow", "←" }, { "Rightarrow", "⇒" }, { "in", "∈" }, { "forall", "∀" },
            { "exists", "∃" }, { "cup", "∪" }, { "cap", "∩" }, { "subset", "⊂" }
        };
        static readonly string[] Functions = { "sin", "cos", "tan", "cot", "sinh", "cosh", "tanh", "arcsin", "arccos", "arctan", "log", "ln", "exp", "det", "mod", "gcd" };
        static readonly string[] Limits = { "lim", "max", "min", "sup" };
        const string SpacedSigns = "=<>≤≥≠≈→←⇒∈⊂+−±×÷·∪∩";

        readonly string _s;
        int _i, _depth;

        /// <summary>A parser of a source.</summary>
        MathParser(string source) {
            _s = source ?? "";
        }

        /// <summary>The tree of a source; what cannot be read stands as it is.</summary>
        public static MathNode Parse(string source) {
            List<List<string>> lines = Split(source ?? "");
            if (lines.Count == 1 && lines[0].Count == 1) {
                return ParseOne(lines[0][0]);
            }
            MathNode align = new MathNode(MathKind.Matrix);         // lines under each other, lined up at "&"
            align.Value = "align";
            align.Cells = new List<List<MathNode>>();
            for (int r = 0; r < lines.Count; r++) {
                List<MathNode> cells = new List<MathNode>();
                for (int c = 0; c < lines[r].Count; c++) {
                    MathNode cell = ParseOne(lines[r][c]);
                    if (c % 2 == 1 && cell.Items.Count > 0 && cell.Items[0].Spaced) {
                        cell.Items.Insert(0, Word(""));             // a relation behind "&" keeps its room on both sides
                    }
                    cells.Add(cell);
                }
                align.Cells.Add(cells);
            }
            return align;
        }

        /// <summary>The lines of a source (at "\\" or a line end) and their parts (at "&amp;"), outside brackets and quotes.</summary>
        static List<List<string>> Split(string s) {
            List<List<string>> lines = new List<List<string>>();
            List<string> cells = new List<string>();
            int depth = 0, from = 0;
            bool quoted = false;
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (c == '"') {
                    quoted = !quoted;
                }
                if (quoted) {
                    continue;
                }
                if (c == '(' || c == '[' || c == '{') {
                    depth++;
                } else if (c == ')' || c == ']' || c == '}') {
                    depth = Math.Max(0, depth - 1);
                } else if (c == '\\' && i + 1 < s.Length && s[i + 1] != '\\') {
                    i++;                                            // an escaped sign or a command
                } else if (depth == 0 && (c == '&' || c == '\n' || c == '\\' && i + 1 < s.Length)) {
                    cells.Add(s.Substring(from, i - from));
                    if (c != '&') {
                        lines.Add(cells);
                        cells = new List<string>();
                    }
                    if (c == '\\') {
                        i++;
                    }
                    from = i + 1;
                }
            }
            cells.Add(s.Substring(from));
            if (cells.Count > 1 || cells[0].Trim().Length > 0 || lines.Count == 0) {
                lines.Add(cells);
            }
            return lines;
        }

        /// <summary>The tree of one line.</summary>
        static MathNode ParseOne(string source) {
            MathParser p = new MathParser(source);
            MathNode row = p.Row("");
            while (p._i < p._s.Length) {                        // a closing bracket without its opening one
                row.Items.Add(Word(p._s[p._i].ToString()));
                p._i++;
                row.Items.AddRange(p.Row("").Items);
            }
            return row;
        }

        /// <summary>A text node.</summary>
        static MathNode Word(string s) {
            MathNode n = new MathNode(MathKind.Text);
            n.Value = s;
            return n;
        }

        /// <summary>Items up to the end, a closing bracket or one of the stop characters.</summary>
        MathNode Row(string stops) {
            MathNode row = new MathNode(MathKind.Row);
            while (true) {
                Blanks();
                if (_i >= _s.Length || _s[_i] == ')' || _s[_i] == ']' || _s[_i] == '}' || stops.IndexOf(_s[_i]) >= 0) {
                    return row;
                }
                if (_s[_i] == '/' && row.Items.Count > 0) {
                    _i++;
                    Blanks();
                    MathNode top = Bare(row.Items[row.Items.Count - 1]);
                    MathNode under = _i < _s.Length ? Bare(Scripted()) : new MathNode(MathKind.Row);
                    row.Items[row.Items.Count - 1] = new MathNode(MathKind.Fraction, top, under);
                    continue;
                }
                row.Items.Add(Scripted());
            }
        }

        /// <summary>Skips blanks.</summary>
        void Blanks() {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) {
                _i++;
            }
        }

        /// <summary>A group without the brackets that only held it together.</summary>
        static MathNode Bare(MathNode n) {
            return n.Kind == MathKind.Fence && n.Open == '(' ? n.Items[0] : n;
        }

        /// <summary>One item with the subscript and superscript behind it.</summary>
        MathNode Scripted() {
            MathNode item = Item();
            while (true) {
                int at = _i;
                Blanks();
                if (_i < _s.Length && (_s[_i] == '^' || _s[_i] == '_')) {
                    bool high = _s[_i] == '^';
                    _i++;
                    Blanks();
                    MathNode script = _i < _s.Length ? Bare(Item()) : new MathNode(MathKind.Row);
                    if (item.Kind != MathKind.Operator && (item.Kind != MathKind.Scripts || (high ? item.High : item.Low) != null)) {
                        item = new MathNode(MathKind.Scripts, item);
                    }
                    if (high) {
                        item.High = script;
                    } else {
                        item.Low = script;
                    }
                    continue;
                }
                _i = at;
                return item;
            }
        }

        /// <summary>One item: number, name, sign, group or command.</summary>
        MathNode Item() {
            Blanks();
            if (_i >= _s.Length) {
                return new MathNode(MathKind.Row);
            }
            char c = _s[_i];
            if (char.IsDigit(c)) {
                int from = _i;
                while (_i < _s.Length && (char.IsDigit(_s[_i]) || (_s[_i] == '.' || _s[_i] == ',') && _i + 1 < _s.Length && char.IsDigit(_s[_i + 1]) && _depth == 0)) {
                    _i++;
                }
                return Word(_s.Substring(from, _i - from));
            }
            if (c == '\\') {
                _i++;
                int from = _i;
                while (_i < _s.Length && char.IsAsciiLetter(_s[_i])) {
                    _i++;
                }
                if (_i == from) {                                   // \, \{ \\ and the like
                    char sign = _i < _s.Length ? _s[_i++] : '\\';
                    return Word(sign == ',' || sign == ';' || sign == ' ' ? " " : sign.ToString());
                }
                return Named(_s.Substring(from, _i - from), true);
            }
            if (char.IsAsciiLetter(c)) {
                int from = _i;
                while (_i < _s.Length && char.IsAsciiLetter(_s[_i])) {
                    _i++;
                }
                // the longest known name the run of letters starts with; else its first letter
                for (int to = _i; to > from + 1; to--) {
                    string name = _s.Substring(from, to - from);
                    if (Known(name)) {
                        _i = to;
                        return Named(name, false);
                    }
                }
                _i = from + 1;
                return Word(c.ToString());
            }
            if (c == '"') {
                int close = _s.IndexOf('"', _i + 1);
                if (close > 0) {
                    MathNode quoted = Word(_s.Substring(_i + 1, close - _i - 1));
                    _i = close + 1;
                    return quoted;
                }
            }
            if (c == '{') {
                return Group('}');
            }
            if (c == '(' || c == '[') {
                if (_depth >= Deepest) {
                    _i++;
                    return Word(c.ToString());
                }
                if (c == '[' && _i + 1 < _s.Length && _s[_i + 1] == '[') {
                    return Matrix();
                }
                char close = c == '(' ? ')' : ']';
                MathNode fence = new MathNode(MathKind.Fence, Group(close));
                fence.Open = c;
                fence.Close = close;
                return fence;
            }
            string two = _i + 1 < _s.Length ? _s.Substring(_i, 2) : "";
            string sign2 = two == "<=" ? "≤" : two == ">=" ? "≥" : two == "!=" ? "≠" : two == "->" ? "→" : two == "<-" ? "←" : two == "=>" ? "⇒" : two == "+-" ? "±" : two == "~=" ? "≈" : null;
            if (sign2 != null) {
                _i += 2;
            } else {
                _i++;
                sign2 = c == '-' ? "−" : c == '*' ? "·" : c.ToString();
            }
            MathNode n = Word(sign2);
            n.Spaced = SpacedSigns.Contains(sign2);
            return n;
        }

        /// <summary>True when a run of letters is a name with a meaning.</summary>
        static bool Known(string name) {
            return Names.ContainsKey(name) && name != "in" && name != "to" && name != "le" && name != "ge" && name != "ne" && name != "pm"
                || Array.IndexOf(Functions, name) >= 0 || Array.IndexOf(Limits, name) >= 0
                || name == "sqrt" || name == "root" || name == "sum" || name == "prod" || name == "int" || name == "vec" || name == "bar" || name == "hat" || name == "cases";
        }

        /// <summary>What a name (with or without a backslash) stands for.</summary>
        MathNode Named(string name, bool command) {
            string sign;
            if (Names.TryGetValue(name, out sign)) {
                MathNode n = Word(sign);
                n.Spaced = SpacedSigns.Contains(sign);
                return n;
            }
            if (name == "sum" || name == "prod" || name == "int" || Array.IndexOf(Limits, name) >= 0) {
                MathNode n = new MathNode(MathKind.Operator);
                n.Value = name == "sum" ? "∑" : name == "prod" ? "∏" : name == "int" ? "∫" : name;
                return n;
            }
            if (name == "cases") {
                Blanks();
                if (_i < _s.Length && _s[_i] == '(' && _depth < Deepest) {
                    return Cases();
                }
            }
            if (name == "frac") {
                MathNode top = Bare(Item());
                return new MathNode(MathKind.Fraction, top, Bare(Item()));
            }
            if (name == "sqrt" || name == "root") {
                MathNode index = null;
                Blanks();
                if (name == "sqrt" && command && _i < _s.Length && _s[_i] == '[') {
                    index = Group(']');
                }
                if (name == "root") {                               // root(n, x)
                    if (_i < _s.Length && _s[_i] == '(') {
                        _i++;
                        _depth++;
                        index = Row(",");
                        if (_i < _s.Length && _s[_i] == ',') {
                            _i++;
                        }
                        MathNode under = Row("");
                        _depth--;
                        if (_i < _s.Length) {
                            _i++;
                        }
                        MathNode degree = new MathNode(MathKind.Root, under);
                        degree.Index = index;
                        return degree;
                    }
                }
                MathNode root = new MathNode(MathKind.Root, Bare(Item()));
                root.Index = index;
                return root;
            }
            if (name == "vec" || name == "bar" || name == "hat" || name == "overline") {
                MathNode n = new MathNode(MathKind.Accent, Bare(Item()));
                n.Value = name == "overline" ? "bar" : name;
                return n;
            }
            if (name == "left" || name == "right") {
                return new MathNode(MathKind.Row);
            }
            if (name == "quad" || name == "qquad") {
                return Word("  ");
            }
            return Word(name);                                      // a function like sin, or a word nobody knows
        }

        /// <summary>The items behind an opening bracket up to its closing one.</summary>
        MathNode Group(char close) {
            _i++;
            _depth++;
            MathNode row = _depth <= Deepest ? Row("") : new MathNode(MathKind.Row);
            _depth--;
            if (_i < _s.Length && (_s[_i] == close || _s[_i] == ')' || _s[_i] == ']' || _s[_i] == '}')) {
                _i++;
            }
            return row;
        }

        /// <summary>cases(value, condition; value, condition) behind a left brace.</summary>
        MathNode Cases() {
            MathNode m = new MathNode(MathKind.Matrix);
            m.Value = "cases";
            m.Cells = new List<List<MathNode>>();
            List<MathNode> line = new List<MathNode>();
            _i++;
            _depth++;
            while (true) {
                line.Add(Row(",;"));
                if (_i < _s.Length && _s[_i] == ',') {
                    _i++;
                    continue;
                }
                m.Cells.Add(line);
                if (_i < _s.Length && _s[_i] == ';') {
                    _i++;
                    line = new List<MathNode>();
                    continue;
                }
                break;
            }
            _depth--;
            if (_i < _s.Length) {
                _i++;
            }
            MathNode fence = new MathNode(MathKind.Fence, m);
            fence.Open = '{';
            fence.Close = '\0';
            return fence;
        }

        /// <summary>[[a,b],[c,d]]</summary>
        MathNode Matrix() {
            MathNode m = new MathNode(MathKind.Matrix);
            m.Cells = new List<List<MathNode>>();
            _i++;
            _depth++;
            while (_i < _s.Length && _s[_i] == '[') {
                _i++;
                List<MathNode> line = new List<MathNode>();
                while (true) {
                    line.Add(Row(","));
                    if (_i < _s.Length && _s[_i] == ',') {
                        _i++;
                        continue;
                    }
                    break;
                }
                if (_i < _s.Length) {
                    _i++;
                }
                m.Cells.Add(line);
                Blanks();
                if (_i < _s.Length && _s[_i] == ',') {
                    _i++;
                    Blanks();
                }
            }
            _depth--;
            if (_i < _s.Length && _s[_i] == ']') {
                _i++;
            }
            return m;
        }
    }
}
