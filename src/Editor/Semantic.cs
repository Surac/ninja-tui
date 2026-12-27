// The second colour layer of the editor: semantic tokens a program computes (what a name means: type, parameter,
// member ...) laid over the syntax colours, after VS Code's semantic highlighting. A program derives a
// SemanticProvider and sets it on a language module (SourceKind.Semantics). The provider runs on a worker thread on a
// copy of the lines; until new tokens arrive the old ones move with the edits.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace NjTui {

    /// <summary>What a semantic token names (VS Code's standard token types).</summary>
    public enum SemanticType {
        /// <summary>A namespace or module.</summary>
        Namespace,
        /// <summary>A class.</summary>
        Class,
        /// <summary>An enumeration type.</summary>
        Enum,
        /// <summary>An interface.</summary>
        Interface,
        /// <summary>A structure.</summary>
        Struct,
        /// <summary>A type parameter.</summary>
        TypeParameter,
        /// <summary>Any other type.</summary>
        Type,
        /// <summary>A parameter.</summary>
        Parameter,
        /// <summary>A variable.</summary>
        Variable,
        /// <summary>A field or property.</summary>
        Property,
        /// <summary>A value of an enumeration.</summary>
        EnumMember,
        /// <summary>A decorator or attribute.</summary>
        Decorator,
        /// <summary>An event.</summary>
        Event,
        /// <summary>A function.</summary>
        Function,
        /// <summary>A method.</summary>
        Method,
        /// <summary>A macro.</summary>
        Macro,
        /// <summary>A label.</summary>
        Label,
        /// <summary>A comment.</summary>
        Comment,
        /// <summary>A string.</summary>
        String,
        /// <summary>A keyword.</summary>
        Keyword,
        /// <summary>A number.</summary>
        Number,
        /// <summary>A regular expression.</summary>
        Regexp,
        /// <summary>An operator.</summary>
        Operator
    }

    /// <summary>Further traits of a semantic token (VS Code's standard token modifiers).</summary>
    [Flags]
    public enum SemanticModifiers {
        /// <summary>No modifier.</summary>
        None = 0,
        /// <summary>The place that declares the name.</summary>
        Declaration = 1,
        /// <summary>The place that defines it.</summary>
        Definition = 2,
        /// <summary>A constant.</summary>
        Readonly = 4,
        /// <summary>A static member.</summary>
        Static = 8,
        /// <summary>Marked as no longer to be used.</summary>
        Deprecated = 16,
        /// <summary>Abstract.</summary>
        Abstract = 32,
        /// <summary>Asynchronous.</summary>
        Async = 64,
        /// <summary>The place that writes the value.</summary>
        Modification = 128,
        /// <summary>Part of documentation.</summary>
        Documentation = 256,
        /// <summary>From the language's standard library.</summary>
        DefaultLibrary = 512
    }

    /// <summary>One name in one line and what it means.</summary>
    public struct SemanticToken {
        /// <summary>Line (0-based).</summary>
        public int Line;
        /// <summary>Column in characters (0-based).</summary>
        public int Col;
        /// <summary>Length in characters.</summary>
        public int Length;
        /// <summary>What it names.</summary>
        public SemanticType Type;
        /// <summary>Its traits.</summary>
        public SemanticModifiers Modifiers;

        /// <summary>A token.</summary>
        public SemanticToken(int line, int col, int length, SemanticType type, SemanticModifiers modifiers = SemanticModifiers.None) {
            Line = line;
            Col = col;
            Length = length;
            Type = type;
            Modifiers = modifiers;
        }
    }

    /// <summary>What a provider is asked for: a copy of one text.</summary>
    public sealed class SemanticRequest {
        /// <summary>The text's file, null while it has none.</summary>
        public string FileName { get; internal set; }
        /// <summary>The language module of the text.</summary>
        public SourceKind Kind { get; internal set; }
        /// <summary>All lines as they were when asked.</summary>
        public IReadOnlyList<string> Lines { get; internal set; }
        /// <summary>First line wanted: 0, or near the view for a provider with RangeOnly.</summary>
        public int FirstLine { get; internal set; }
        /// <summary>Last line wanted.</summary>
        public int LastLine { get; internal set; }
        /// <summary>Set when the answer is no longer needed.</summary>
        public CancellationToken Cancel { get; internal set; }
    }

    /// <summary>Computes the semantic tokens of texts; a program derives it and sets it as SourceKind.Semantics.</summary>
    public abstract class SemanticProvider {
        /// <summary>The tokens of a text, in any order. Runs on a worker thread: use only the request and data of your own.</summary>
        public abstract List<SemanticToken> Provide(SemanticRequest request);

        /// <summary>True when the provider works on a part of a text: it is then asked for the lines around the view, again after scrolling.</summary>
        public virtual bool RangeOnly {
            get { return false; }
        }

        /// <summary>Milliseconds the text has to stay unchanged before it is asked again.</summary>
        public virtual int Delay {
            get { return 300; }
        }

        /// <summary>The attribute of a token; syntax is what the grammar gave, returned to leave it.</summary>
        public virtual byte Attribute(SemanticToken token, byte syntax, Theme t) {
            switch (token.Type) {
                case SemanticType.Namespace:
                case SemanticType.Class:
                case SemanticType.Enum:
                case SemanticType.Interface:
                case SemanticType.Struct:
                case SemanticType.TypeParameter:
                case SemanticType.Type: return t.EditType;
                case SemanticType.Function:
                case SemanticType.Method: return t.EditFunction;
                case SemanticType.Parameter: return t.EditParameter;
                case SemanticType.Property:
                case SemanticType.Event: return t.EditProperty;
                case SemanticType.Variable: return (token.Modifiers & SemanticModifiers.Readonly) != 0 ? t.EditNumber : t.EditVariable;
                case SemanticType.EnumMember:
                case SemanticType.Number: return t.EditNumber;
                case SemanticType.Macro:
                case SemanticType.Decorator:
                case SemanticType.Label: return t.EditDirective;
                case SemanticType.Comment: return t.EditComment;
                case SemanticType.String:
                case SemanticType.Regexp: return t.EditString;
                case SemanticType.Keyword: return t.EditKeyword;
            }
            return syntax;
        }

        /// <summary>Raised by Invalidate.</summary>
        public event Action Changed;

        /// <summary>Says that the answers would differ now (an index finished, another file changed); safe from any thread.</summary>
        public void Invalidate() {
            Action a = Changed;
            if (a != null) {
                a();
            }
        }
    }

    /// <summary>The tokens of one text (shared by its views), how they follow edits and when they are asked for again.</summary>
    sealed class SemanticLayer {
        /// <summary>The tokens of a line and the text of the line they were made for.</summary>
        sealed class Entry {
            public string Text;
            public List<SemanticToken> Tokens;
        }

        static readonly ConditionalWeakTable<List<string>, SemanticLayer> Layers = new ConditionalWeakTable<List<string>, SemanticLayer>();

        const int RangeMargin = 200;    // lines around the view a RangeOnly provider is asked for

        List<Entry> _entries = new List<Entry>();       // by line; null: no tokens
        string[] _asked;                                // the lines of the last request (compared by reference)
        int _first;                                     // the lines of the last request
        int _last;
        SemanticProvider _provider;
        Action _changed;
        UiTimer _wait;                                  // runs while the text has not been still long enough
        CancellationTokenSource _running;               // the request on its way
        List<int[]> _moves = new List<int[]>();         // lines moved since that request: at, delta
        bool _stale = true;                             // the text or the provider's knowledge changed since _asked
        string[] _seen;                                 // the lines at the last look: a further edit starts the wait anew

        /// <summary>The layer of a text.</summary>
        public static SemanticLayer Of(List<string> lines) {
            return Layers.GetOrCreateValue(lines);
        }

        /// <summary>The layer of a text if it has one, else null.</summary>
        public static SemanticLayer Find(List<string> lines) {
            SemanticLayer l;
            return Layers.TryGetValue(lines, out l) ? l : null;
        }

        /// <summary>True when the lines are not the ones kept in copy.</summary>
        static bool Differs(string[] copy, List<string> lines) {
            if (copy == null || copy.Length != lines.Count) {
                return true;
            }
            for (int i = 0; i < copy.Length; i++) {
                if ((object)copy[i] != (object)lines[i]) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Called when a view draws: asks the provider when the text, the view or the provider changed.</summary>
        public void Look(EditorBox e, SemanticProvider provider, int firstShown, int lastShown) {
            UiApp app = e.App;
            if (_provider != provider) {
                Drop();
                _provider = provider;
                _changed = delegate() {
                    app.Post(delegate() {
                        _stale = true;
                        _asked = null;
                        app.Redraw();
                    });
                };
                provider.Changed += _changed;
            }
            bool edited = Differs(_asked, e.Lines);
            bool scrolled = provider.RangeOnly && (firstShown < _first || Math.Min(lastShown, e.Lines.Count - 1) > _last);
            if (!_stale && !edited && !scrolled) {
                return;
            }
            _stale = true;
            if (_asked == null) {
                Ask(e, app, firstShown, lastShown);           // the first look, or the provider knows more: at once
                return;
            }
            if (_wait == null || edited && Differs(_seen, e.Lines)) {
                _wait?.Stop();
                _seen = e.Lines.ToArray();
                _wait = app.After(provider.Delay, delegate() {
                    _wait = null;
                    Ask(e, app, firstShown, lastShown);
                    app.Redraw();
                });
            }
        }

        /// <summary>Starts a request on a worker thread; an earlier one is cancelled.</summary>
        void Ask(EditorBox e, UiApp app, int firstShown, int lastShown) {
            _wait?.Stop();
            _wait = null;
            _running?.Cancel();
            _running = new CancellationTokenSource();
            _moves.Clear();
            _asked = e.Lines.ToArray();
            _seen = _asked;
            _stale = false;
            SemanticProvider provider = _provider;
            SemanticRequest r = new SemanticRequest();
            r.FileName = e.FileName;
            r.Kind = e.Kind;
            r.Lines = _asked;
            r.FirstLine = provider.RangeOnly ? Math.Max(0, firstShown - RangeMargin) : 0;
            r.LastLine = provider.RangeOnly ? Math.Min(_asked.Length - 1, lastShown + RangeMargin) : _asked.Length - 1;
            r.Cancel = _running.Token;
            _first = r.FirstLine;
            _last = r.LastLine;
            CancellationTokenSource mine = _running;
            Task.Run(delegate() {
                List<Entry> made;
                try {
                    made = Sort(provider.Provide(r), (string[])r.Lines);
                } catch (Exception) {
                    return;             // as VS Code: a failed request leaves the tokens there are
                }
                app.Post(delegate() {
                    if (mine != _running || mine.IsCancellationRequested) {
                        return;
                    }
                    _entries = made;
                    for (int i = 0; i < _moves.Count; i++) {
                        Shift(_entries, _moves[i][0], _moves[i][1]);
                    }
                    _moves.Clear();
                    _running = null;
                    app.Redraw();
                });
            });
        }

        /// <summary>The tokens of an answer by line.</summary>
        static List<Entry> Sort(List<SemanticToken> tokens, string[] lines) {
            List<Entry> made = new List<Entry>(lines.Length);
            for (int i = 0; i < lines.Length; i++) {
                made.Add(null);
            }
            for (int i = 0; tokens != null && i < tokens.Count; i++) {
                SemanticToken k = tokens[i];
                if (k.Line < 0 || k.Line >= lines.Length || k.Col < 0 || k.Length <= 0) {
                    continue;
                }
                if (made[k.Line] == null) {
                    made[k.Line] = new Entry();
                    made[k.Line].Text = lines[k.Line];
                    made[k.Line].Tokens = new List<SemanticToken>();
                }
                made[k.Line].Tokens.Add(k);
            }
            return made;
        }

        /// <summary>Forgets the tokens and the provider.</summary>
        public void Drop() {
            if (_provider != null) {
                _provider.Changed -= _changed;
                _provider = null;
            }
            _wait?.Stop();
            _wait = null;
            _running?.Cancel();
            _running = null;
            _entries = new List<Entry>();
            _asked = null;
            _stale = true;
        }

        /// <summary>Lines after line at moved by delta (lines is the text after that): the tokens move with them.</summary>
        public void Moved(int at, int delta, List<string> lines) {
            // Enter at the start of a line, or taking away an empty one, moves line at itself
            int from = delta > 0 ? at : at - delta;
            int to = delta > 0 ? at + delta : at;
            if (from >= 0 && from < _entries.Count && _entries[from] != null && to >= 0 && to < lines.Count && at >= 0 && at < lines.Count
                && lines[to] == _entries[from].Text && (delta < 0 || lines[at] != _entries[from].Text)) {
                at--;
            }
            Shift(_entries, at, delta);
            if (_running != null) {
                _moves.Add(new int[] { at, delta });
            }
        }

        /// <summary>Puts empty lines after line at, or takes lines away there.</summary>
        static void Shift(List<Entry> entries, int at, int delta) {
            if (at + 1 > entries.Count || at < -1) {
                return;
            }
            if (delta > 0) {
                entries.InsertRange(at + 1, new Entry[delta]);
            } else if (delta < 0) {
                entries.RemoveRange(at + 1, Math.Min(-delta, entries.Count - at - 1));
            }
        }

        /// <summary>
        /// Lays the tokens of a line over its attributes. When the line was edited since they were made, tokens before
        /// the change stay, those behind it move and one around it grows or shrinks.
        /// </summary>
        public void Paint(int line, string text, byte[] attrs, Theme t) {
            if (_provider == null || line >= _entries.Count || _entries[line] == null) {
                return;
            }
            Entry entry = _entries[line];
            string old = entry.Text;
            int head = old.Length;      // characters unchanged at the start
            int tail = 0;               // and at the end
            if ((object)old != (object)text) {
                int most = Math.Min(old.Length, text.Length);
                head = 0;
                while (head < most && old[head] == text[head]) {
                    head++;
                }
                while (tail < most - head && old[old.Length - 1 - tail] == text[text.Length - 1 - tail]) {
                    tail++;
                }
            }
            for (int i = 0; i < entry.Tokens.Count; i++) {
                SemanticToken k = entry.Tokens[i];
                int from = k.Col;
                int to = k.Col + k.Length;
                if ((object)old != (object)text && to > head) {
                    if (from >= old.Length - tail) {
                        from += text.Length - old.Length;
                        to += text.Length - old.Length;
                    } else if (from <= head && to >= old.Length - tail) {
                        to += text.Length - old.Length;
                    } else {
                        continue;
                    }
                }
                to = Math.Min(to, text.Length);
                if (from < to) {
                    attrs.AsSpan(from, to - from).Fill(_provider.Attribute(k, attrs[from], t));
                }
            }
        }
    }
}
