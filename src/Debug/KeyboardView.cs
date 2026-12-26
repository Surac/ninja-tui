// An on-screen keyboard: rows of keys with widths and gaps in quarter keys, two legends on a key and one above and below,
// colour styles, sticky modifiers and locks, lit keys, folding to one line. The layout file is the .kbd format of the
// family's simulator (katana): [keyboard], [style] and [row] sections.
using System;
using System.Collections.Generic;
using System.Text;

namespace NjTui {

    /// <summary>One key of a keyboard layout.</summary>
    public sealed class LayoutKey {
        /// <summary>The legend on the key, first line.</summary>
        public string Label { get; set; } = "";
        /// <summary>The legend on the key, second line (what SHIFT gives).</summary>
        public string Shifted { get; set; } = "";
        /// <summary>What the program gets for the key.</summary>
        public string Token { get; set; } = "";
        /// <summary>Width in quarter keys.</summary>
        public int Units = 4;
        /// <summary>Space before the key in quarter keys.</summary>
        public int Gap;
        /// <summary>The name of the key's colour style ("": the normal key).</summary>
        public string Style { get; set; } = "";
        /// <summary>The legend above the key.</summary>
        public string Above { get; set; } = "";
        /// <summary>The legend below the key.</summary>
        public string Below { get; set; } = "";
        /// <summary>Another name of the key (where the label is a symbol).</summary>
        public string Name { get; set; } = "";
        /// <summary>The second line of a layout with legends at the left.</summary>
        public string Word { get; set; } = "";
        /// <summary>Stays down for the next key.</summary>
        public bool Modifier { get; set; }
        /// <summary>Stays down until it is pressed again.</summary>
        public bool Lock { get; set; }
    }

    /// <summary>The colours of a key style (xterm 256-colour indices).</summary>
    public sealed class LayoutKeyStyle {
        /// <summary>The key's background.</summary>
        public int Bg = 237;
        /// <summary>The label.</summary>
        public int Fg = 231;
        /// <summary>The second legend.</summary>
        public int Fg2 = 250;
        /// <summary>The legend above the key (-1: the keyboard's).</summary>
        public int AboveFg = -1;
        /// <summary>The legend below the key (-1: the keyboard's).</summary>
        public int BelowFg = -1;
    }

    /// <summary>The keys of a keyboard: read from a .kbd text or built by the program.</summary>
    public sealed class KeyboardLayout {
        /// <summary>The name shown on the fold line.</summary>
        public string Title { get; set; } = "Keyboard";
        /// <summary>The rows, top to bottom.</summary>
        public readonly List<List<LayoutKey>> Rows = new List<List<LayoutKey>>();
        /// <summary>The styles by name; "" is the normal key.</summary>
        public readonly Dictionary<string, LayoutKeyStyle> Styles = new Dictionary<string, LayoutKeyStyle>();
        /// <summary>The colour of the case around the keys.</summary>
        public int CaseColor = 236;
        /// <summary>The colour of the legends above the keys.</summary>
        public int AboveColor = 250;
        /// <summary>The colour of the legends below the keys.</summary>
        public int BelowColor = 250;
        /// <summary>Legends at the left: label and second legend on the first line, Word on the second.</summary>
        public bool AlignLeft { get; set; }
        /// <summary>Columns of a key with its gap where there is room (4 to 16).</summary>
        public int KeyColumns { get; set; } = 6;

        /// <summary>An empty layout with the normal style.</summary>
        public KeyboardLayout() {
            Styles[""] = new LayoutKeyStyle();
        }

        /// <summary>
        /// Reads a layout text; null and "line N: ..." when it is not valid. A key is
        /// "key = LABEL | SHIFTED | TOKEN | WIDTH | GAP | STYLE | ABOVE | BELOW | NAME | WORD" (\| is a bar in a legend).
        /// </summary>
        public static KeyboardLayout Parse(string text, out string error) {
            error = null;
            KeyboardLayout kb = new KeyboardLayout();
            List<LayoutKey> row = null;
            string section = "";
            HashSet<string> modifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> locks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int n = 0; n < lines.Length; n++) {
                string line = lines[n].Trim();
                if (line.Length == 0 || line[0] == '#') {
                    continue;
                }
                string where = "line " + (n + 1) + ": ";
                if (line[0] == '[') {
                    section = line.Trim('[', ']').Trim().ToLowerInvariant();
                    if (section == "row") {
                        row = new List<LayoutKey>();
                        kb.Rows.Add(row);
                    } else if (section != "keyboard" && section != "style") {
                        error = where + "unknown section [" + section + "] (keyboard, style, row)";
                        return null;
                    }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) {
                    error = where + "expected KEY = VALUE";
                    return null;
                }
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string value = line.Substring(eq + 1).Trim();
                string[] parts = value.Split(new char[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                bool ok = true;
                if (section == "keyboard") {
                    if (key == "title") {
                        kb.Title = value;
                    } else if (key == "case") {
                        ok = Colour(value, out kb.CaseColor);
                    } else if (key == "above") {
                        ok = Colour(value, out kb.AboveColor);
                    } else if (key == "below") {
                        ok = Colour(value, out kb.BelowColor);
                    } else if (key == "align") {
                        ok = value == "left" || value == "centre";
                        kb.AlignLeft = value == "left";
                    } else if (key == "small" || key == "widest") {
                        int w;
                        ok = int.TryParse(value, out w) && w >= 4 && w <= 16;
                        if (ok && key == "small") {
                            kb.KeyColumns = w;
                        }
                    } else if (key == "modifiers" || key == "locks") {
                        for (int i = 0; i < parts.Length; i++) {
                            (key == "locks" ? locks : modifiers).Add(parts[i]);
                        }
                    } else {
                        ok = false;
                    }
                } else if (section == "style") {
                    LayoutKeyStyle s = new LayoutKeyStyle();
                    ok = parts.Length >= 2 && parts.Length <= 5 && Colour(parts[0], out s.Bg) && Colour(parts[1], out s.Fg);
                    s.Fg2 = s.Fg;
                    if (ok && parts.Length >= 3) {
                        ok = Colour(parts[2], out s.Fg2);
                    }
                    if (ok && parts.Length >= 4) {
                        ok = Colour(parts[3], out s.AboveFg);
                    }
                    if (ok && parts.Length >= 5) {
                        ok = Colour(parts[4], out s.BelowFg);
                    }
                    kb.Styles[key == "normal" ? "" : key] = s;
                } else if (section == "row" && key == "key") {
                    LayoutKey k = ParseKey(value);
                    ok = k != null;
                    if (ok) {
                        row.Add(k);
                    }
                } else {
                    ok = false;
                }
                if (!ok) {
                    error = where + "bad '" + key + "' in [" + section + "]";
                    return null;
                }
            }
            for (int r = 0; r < kb.Rows.Count; r++) {
                for (int i = 0; i < kb.Rows[r].Count; i++) {
                    LayoutKey k = kb.Rows[r][i];
                    k.Modifier = modifiers.Contains(k.Token);
                    k.Lock = locks.Contains(k.Token);
                    if (!kb.Styles.ContainsKey(k.Style)) {
                        error = "key " + k.Label + ": style '" + k.Style + "' is not in [style]";
                        return null;
                    }
                }
                if (kb.Rows[r].Count == 0) {
                    error = "row " + (r + 1) + " has no keys";
                    return null;
                }
            }
            if (kb.Rows.Count == 0) {
                error = "no [row]";
                return null;
            }
            return kb;
        }

        /// <summary>A colour number 0 to 255.</summary>
        static bool Colour(string s, out int v) {
            return int.TryParse(s.Trim(), out v) && v >= 0 && v <= 255;
        }

        /// <summary>One key line; null when it is not valid (an empty TOKEN is the label in lower case).</summary>
        static LayoutKey ParseKey(string value) {
            List<string> f = new List<string>();
            StringBuilder cur = new StringBuilder();
            for (int i = 0; i < value.Length; i++) {
                if (value[i] == '\\' && i + 1 < value.Length) {
                    cur.Append(value[++i]);
                } else if (value[i] == '|') {
                    f.Add(cur.ToString().Trim());
                    cur.Length = 0;
                } else {
                    cur.Append(value[i]);
                }
            }
            f.Add(cur.ToString().Trim());
            while (f.Count < 10) {
                f.Add("");
            }
            LayoutKey k = new LayoutKey();
            k.Label = f[0];
            k.Shifted = f[1];
            k.Token = f[2].Length > 0 ? f[2] : k.Label.ToLowerInvariant();
            if (f.Count > 10 || k.Token.Length == 0
                    || f[3].Length > 0 && (!int.TryParse(f[3], out k.Units) || k.Units < 1 || k.Units > 64)
                    || f[4].Length > 0 && (!int.TryParse(f[4], out k.Gap) || k.Gap < 0 || k.Gap > 64)) {
                return null;
            }
            k.Style = f[5].ToLowerInvariant() == "normal" ? "" : f[5].ToLowerInvariant();
            k.Above = f[6];
            k.Below = f[7];
            k.Name = f[8];
            k.Word = f[9];
            return k;
        }

        /// <summary>The key with this token, else with this name or label (case ignored); null: none.</summary>
        public LayoutKey Find(string text) {
            for (int pass = 0; pass < 3; pass++) {
                for (int r = 0; r < Rows.Count; r++) {
                    for (int i = 0; i < Rows[r].Count; i++) {
                        LayoutKey k = Rows[r][i];
                        string s = pass == 0 ? k.Token : pass == 1 ? k.Name : k.Label;
                        if (string.Equals(s, text, StringComparison.OrdinalIgnoreCase)) {
                            return k;
                        }
                    }
                }
            }
            return null;
        }
    }

    /// <summary>
    /// A keyboard on the screen. A click (or Enter on the key chosen with the arrows) presses a key together with the
    /// latched modifiers and locks; its first line folds it.
    /// </summary>
    public sealed class KeyboardView : Control {
        /// <summary>The keys.</summary>
        public KeyboardLayout Keys { get; set; }
        /// <summary>A key was pressed: the tokens of the latched modifiers and locks, then the key's.</summary>
        public Action<string[]> Pressed { get; set; }
        /// <summary>The keys shown lit (tokens): what the program holds down.</summary>
        public readonly HashSet<string> Held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Only the title line shows.</summary>
        public bool Folded { get; set; }
        /// <summary>Folded or unfolded by the user.</summary>
        public Action FoldChanged { get; set; }
        readonly List<LayoutKey> _latched = new List<LayoutKey>();
        readonly List<KeyValuePair<Rect, LayoutKey>> _places = new List<KeyValuePair<Rect, LayoutKey>>();
        int _row, _col;                 // the key the arrows chose

        /// <summary>A keyboard at a position with a size in cells.</summary>
        public KeyboardView(int x, int y, int w, int h, KeyboardLayout layout) {
            Left = x;
            Top = y;
            Width = w;
            Height = h;
            Keys = layout;
        }

        /// <summary>True while a modifier or lock key is down.</summary>
        public bool IsLatched(string token) {
            for (int i = 0; i < _latched.Count; i++) {
                if (string.Equals(_latched[i].Token, token, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Lets all modifiers and locks go.</summary>
        public void ReleaseAll() {
            _latched.Clear();
        }

        /// <summary>Presses a key as a click does: a modifier or lock toggles, another key is reported.</summary>
        public void Press(LayoutKey k) {
            if (k == null) {
                return;
            }
            if (k.Modifier || k.Lock) {
                if (!_latched.Remove(k)) {
                    _latched.Add(k);
                }
                return;
            }
            List<string> t = new List<string>();
            for (int i = 0; i < _latched.Count; i++) {
                t.Add(_latched[i].Token);
            }
            t.Add(k.Token);
            for (int i = _latched.Count - 1; i >= 0; i--) {
                if (!_latched[i].Lock) {
                    _latched.RemoveAt(i);
                }
            }
            if (Pressed != null) {
                Pressed(t.ToArray());
            }
        }

        /// <summary>The rows of the control (title line included) for a width, at most lines.</summary>
        public int LinesFor(int width, int lines) {
            if (Folded) {
                return 1;
            }
            return 1 + Keys.Rows.Count * RowLines(lines - 1);
        }

        /// <summary>Lines of one key row: the cap (2) and the legends above and below where they fit.</summary>
        int RowLines(int lines) {
            bool above = false, below = false;
            for (int r = 0; r < Keys.Rows.Count; r++) {
                for (int i = 0; i < Keys.Rows[r].Count; i++) {
                    above |= Keys.Rows[r][i].Above.Length > 0;
                    below |= Keys.Rows[r][i].Below.Length > 0;
                }
            }
            for (int n = 2 + (above ? 1 : 0) + (below ? 1 : 0); n > 2; n--) {
                if (Keys.Rows.Count * n <= lines) {
                    return n;
                }
            }
            return 2;
        }

        /// <summary>A text in w columns, centred or (AlignLeft) at the left.</summary>
        string Fit(string s, int w) {
            if (s.Length > w) {
                return s.Substring(0, Math.Max(0, w));
            }
            int pad = Keys.AlignLeft ? 0 : (w - s.Length) / 2;
            return (new string(' ', pad) + s).PadRight(w);
        }

        /// <summary>Draws a text in xterm colours.</summary>
        static void Caption(Screen s, int x, int y, string text, int fg, int bg, byte fallback, bool bold) {
            for (int i = 0; i < text.Length; i++) {
                s.PutRgb(x + i, y, text[i], ColorModels.Xterm(fg), ColorModels.Xterm(bg), fallback);
                if (bold) {
                    s.SetStyle(x + i, y, Screen.StyleBold);
                }
            }
        }

        /// <summary>Draws the title line and the keys.</summary>
        public override void Draw(Screen s) {
            Rect b = Bounds;
            _places.Clear();
            if (b.W < 1 || b.H < 1) {
                return;
            }
            Theme t = App.Theme;
            string title = (s.Ascii ? (Folded ? "> " : "v ") : (Folded ? "▲ " : "▼ ")) + Keys.Title;
            s.Fill(new Rect(b.X, b.Y, b.W, 1), ' ', t.Tool);
            s.Text(b.X, b.Y, title.Length > b.W ? title.Substring(0, b.W) : title, t.Tool);
            if (Folded) {
                return;
            }
            int most = 1;               // quarter keys of the widest row
            for (int r = 0; r < Keys.Rows.Count; r++) {
                int q = 0;
                for (int i = 0; i < Keys.Rows[r].Count; i++) {
                    q += Keys.Rows[r][i].Gap + Keys.Rows[r][i].Units;
                }
                most = Math.Max(most, q);
            }
            int cell = Math.Min(Keys.KeyColumns, b.W * 4 / most);
            if (cell < 4) {
                s.Text(b.X, b.Y + 1, "Too narrow", t.Tool);
                return;
            }
            int lines = RowLines(b.H - 1);
            int above = lines >= 3 && HasAbove() ? 1 : 0;
            int width = most * cell / 4;
            int left = b.X + Math.Max(0, (b.W - width) / 2);
            byte fallback = t.Dialog, down = t.Button;
            for (int r = 0; r < Keys.Rows.Count; r++) {
                int y = b.Y + 1 + r * lines;
                if (y + above + 2 > b.Y + b.H) {
                    break;
                }
                for (int l = 0; l < lines && y + l < b.Y + b.H; l++) {
                    Caption(s, left, y + l, new string(' ', width), Keys.AboveColor, Keys.CaseColor, fallback, false);
                }
                int q = 0;
                for (int i = 0; i < Keys.Rows[r].Count; i++) {
                    LayoutKey k = Keys.Rows[r][i];
                    q += k.Gap;
                    int x = left + q * cell / 4;
                    int w = (q + k.Units) * cell / 4 - q * cell / 4 - 1;       // the last column is the gap
                    q += k.Units;
                    LayoutKeyStyle st = Keys.Styles[k.Style];
                    bool lit = _latched.Contains(k) || Held.Contains(k.Token) || Focused && r == _row && i == _col;
                    int bg = lit ? st.Fg : st.Bg, fg = lit ? st.Bg : st.Fg, fg2 = lit ? st.Bg : st.Fg2;
                    string first = k.Label, second = k.Shifted;
                    if (Keys.AlignLeft) {
                        first = k.Shifted.Length > 0 ? k.Label + new string(' ', Math.Max(1, w - k.Label.Length - k.Shifted.Length)) + k.Shifted : k.Label;
                        second = k.Word;
                    }
                    Caption(s, x, y + above, Fit(first, w), fg, bg, lit ? down : fallback, true);
                    Caption(s, x, y + above + 1, Fit(second, w), fg2, bg, lit ? down : fallback, false);
                    if (above == 1) {
                        Caption(s, x, y, Fit(k.Above, w), st.AboveFg >= 0 ? st.AboveFg : Keys.AboveColor, Keys.CaseColor, fallback, false);
                    }
                    if (above + 2 < lines && y + above + 2 < b.Y + b.H) {
                        Caption(s, x, y + above + 2, Fit(k.Below, w), st.BelowFg >= 0 ? st.BelowFg : Keys.BelowColor, Keys.CaseColor, fallback, false);
                    }
                    _places.Add(new KeyValuePair<Rect, LayoutKey>(new Rect(x, y + above, w, 2), k));
                }
            }
        }

        /// <summary>True when some key has a legend above it.</summary>
        bool HasAbove() {
            for (int r = 0; r < Keys.Rows.Count; r++) {
                for (int i = 0; i < Keys.Rows[r].Count; i++) {
                    if (Keys.Rows[r][i].Above.Length > 0) {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Folds or unfolds.</summary>
        void Fold() {
            Folded = !Folded;
            if (FoldChanged != null) {
                FoldChanged();
            }
        }

        /// <inheritdoc/>
        public override bool OnMouse(KeyEvent e) {
            if (e.Mouse != MouseKind.Press || e.Button != 0 || !Bounds.Contains(e.X, e.Y)) {
                return false;
            }
            if (e.Y == Bounds.Y) {
                Fold();
                return true;
            }
            for (int i = 0; i < _places.Count; i++) {
                if (_places[i].Key.Contains(e.X, e.Y)) {
                    Press(_places[i].Value);
                    break;
                }
            }
            return true;
        }

        /// <summary>The arrows choose a key, Enter or Space presses it, F folds.</summary>
        public override bool OnKey(KeyEvent e) {
            if (e.Code == KeyCode.Char && (e.Ch == 'f' || e.Ch == 'F')) {
                Fold();
                return true;
            }
            if (Folded || Keys.Rows.Count == 0) {
                return false;
            }
            if (e.Code == KeyCode.Up || e.Code == KeyCode.Down) {
                _row = Math.Max(0, Math.Min(Keys.Rows.Count - 1, _row + (e.Code == KeyCode.Up ? -1 : 1)));
            } else if (e.Code == KeyCode.Left) {
                _col--;
            } else if (e.Code == KeyCode.Right) {
                _col++;
            } else if (e.Code == KeyCode.Enter || e.Code == KeyCode.Char && e.Ch == ' ') {
                _col = Math.Max(0, Math.Min(Keys.Rows[_row].Count - 1, _col));
                Press(Keys.Rows[_row][_col]);
                return true;
            } else {
                return false;
            }
            _col = Math.Max(0, Math.Min(Keys.Rows[_row].Count - 1, _col));
            return true;
        }
    }
}
