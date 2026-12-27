// The outline of a text and the bookmark list, as tree panes for the workbench. SourceOutline builds the tree of a text's
// named things (functions, classes, sections, test cases) from the language module's symbol scanner, each below the thing
// whose block holds it. OutlineList shows the outline of the active editor and follows it; BookmarkList lists the
// bookmarks of all open texts (OutlineWindow and BookmarkWindow are panes around them). Enter jumps to the line.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace NjTui {

    /// <summary>Builds the outline tree of a text from its language module's symbols.</summary>
    public static class SourceOutline {
        /// <summary>A longer text gets no outline (scanning it on every change would take too long).</summary>
        public static int MaxLines = 20000;
        /// <summary>Milliseconds for finding the blocks; past it the remaining entries stay at the level reached.</summary>
        public static int BudgetMs = 400;

        static readonly Regex TestCall = new Regex("^\\s*(describe|context|suite|it|test|specify)(?:\\.\\w+)?\\s*\\(\\s*(['\"`])(.*?)\\2");

        // a line that closes a block: a closing bracket or an end word ("end", "endm", "fi", ...), not a label of that name
        static readonly Regex Closing = new Regex("^\\s*([}\\])]|\\.?(end[a-z]*|fi|done|esac)\\b(?!\\s*:))", RegexOptions.IgnoreCase);

        /// <summary>
        /// The outline of a text: one node per named thing (Tag: its SourceSymbol), below the one whose block holds it; a
        /// single node with a note in parentheses when there is nothing to show.
        /// </summary>
        public static List<TreeNode> Build(EditorWindow e) {
            List<TreeNode> roots = new List<TreeNode>();
            if (e == null) {
                roots.Add(new TreeNode("(no file)"));
                return roots;
            }
            if (e.Current.Lines.Count > MaxLines) {
                roots.Add(new TreeNode("(more than " + MaxLines + " lines: no outline)"));
                return roots;
            }
            List<SourceSymbol> syms;
            try {
                syms = LanguageServices.For(e.Current.Kind).Symbols(e.Current.Lines);
            } catch (Exception) {
                syms = new List<SourceSymbol>();
            }
            FindTests(e.Current.Lines, syms);
            syms.Sort(delegate(SourceSymbol a, SourceSymbol b) { return a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Col.CompareTo(b.Col); });
            List<TreeNode> stack = new List<TreeNode>();
            List<int> ends = new List<int>();
            int lastLine = -1;
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < syms.Count; i++) {
                SourceSymbol s = syms[i];
                if (s.Line == lastLine) {
                    continue;               // one entry per line: the first named thing on it
                }
                lastLine = s.Line;
                while (stack.Count > 0 && s.Line > ends[ends.Count - 1]) {
                    stack.RemoveAt(stack.Count - 1);
                    ends.RemoveAt(ends.Count - 1);
                }
                TreeNode n = new TreeNode(Mark(s.Kind) + " " + s.Name);
                n.Tag = s;
                n.Open = true;
                if (stack.Count > 0) {
                    stack[stack.Count - 1].Add(n);
                } else {
                    roots.Add(n);
                }
                if (watch.ElapsedMilliseconds > BudgetMs) {
                    continue;                           // out of time: the rest stays at this level
                }
                int end = e.Current.BlockEnd(s.Line);
                if (end < 0 && s.Line + 1 < e.Current.Lines.Count && e.Current.Lines[s.Line + 1].Trim().StartsWith("{")) {
                    end = e.Current.BlockEnd(s.Line + 1);       // the brace on the next line (C, C#, Java style)
                }
                if (end > s.Line) {
                    stack.Add(n);
                    // the line that closes the block belongs to it ("} name;"); a sibling after an indented block does not
                    ends.Add(end + 1 < e.Current.Lines.Count && Closing.IsMatch(e.Current.Lines[end + 1]) ? end + 1 : end);
                }
            }
            if (roots.Count == 0) {
                roots.Add(new TreeNode(!e.Current.Service.HasSymbols ? "(no outline for " + SourceKinds.DisplayName(e.Current.Kind) + ")" : "(nothing found)"));
            }
            return roots;
        }

        /// <summary>Adds the test cases a scanner of names does not see: describe/it/test calls (JavaScript, TypeScript), [Test] methods.</summary>
        static void FindTests(List<string> lines, List<SourceSymbol> syms) {
            for (int i = 0; i < lines.Count; i++) {
                Match m = TestCall.Match(lines[i]);
                if (m.Success) {
                    for (int k = syms.Count - 1; k >= 0; k--) {
                        if (syms[k].Line == i) {
                            syms.RemoveAt(k);       // the test call itself, not the function name the grammar saw in it
                        }
                    }
                    SourceSymbol s = new SourceSymbol();
                    s.Line = i;
                    s.Col = m.Groups[1].Index;
                    s.Name = m.Groups[3].Value;
                    s.Kind = m.Groups[1].Value == "it" || m.Groups[1].Value == "test" || m.Groups[1].Value == "specify" ? "test" : "suite";
                    syms.Add(s);
                }
            }
            for (int k = 0; k < syms.Count; k++) {
                SourceSymbol s = syms[k];
                if (s.Kind != "function" && s.Kind != "method") {
                    continue;
                }
                string prev = s.Line > 0 ? lines[s.Line - 1].Trim() : "";
                if (s.Name.StartsWith("test", StringComparison.OrdinalIgnoreCase) ||
                    prev.StartsWith("[Test") || prev.StartsWith("[Fact") || prev.StartsWith("[Theory") || prev.StartsWith("@Test") || prev.StartsWith("#[test]")) {
                    s.Kind = "test";
                }
            }
        }

        /// <summary>
        /// True when a named thing is declared where it stands, not only used: grammars give calls (Assert.Equal(...))
        /// and type uses (using System, [Fact]) the same names as declarations. A function counts when a word (its
        /// type or a keyword) stands before it, or it starts a line that opens a block; a type when a declaring
        /// keyword stands before it.
        /// </summary>
        public static bool Declares(List<string> lines, SourceSymbol s) {
            if (s.Kind == "test" || s.Kind == "suite" || s.Kind == "section" || s.Kind == "label") {
                return true;
            }
            string line = lines[s.Line];
            string before = line.Substring(0, Math.Min(s.Col, line.Length)).TrimEnd();
            string word = before;
            int sp = Math.Max(before.LastIndexOf(' '), before.LastIndexOf('\t'));
            if (sp >= 0) {
                word = before.Substring(sp + 1);
            }
            if (s.Kind == "function" || s.Kind == "method" || s.Kind == "macro") {
                if (before.Length == 0) {
                    string t = line.TrimEnd();
                    return t.EndsWith("{") || t.EndsWith(":") || t.EndsWith(")") || t.EndsWith("=>");
                }
                char last = before[before.Length - 1];
                if (!(char.IsLetterOrDigit(last) || last == '>' || last == ']' || last == '*' || last == '&' || last == '?' || last == '_')) {
                    return false;           // after "." "=" "(" ",": a call
                }
                string[] notDecl = { "return", "new", "await", "yield", "throw", "else", "in", "of", "case", "and", "or", "not", "typeof", "is", "as" };
                return Array.IndexOf(notDecl, word) < 0;
            }
            if (s.Kind == "type") {
                string[] decl = { "class", "struct", "interface", "enum", "record", "type", "union", "trait", "impl", "typedef", "namespace", "module", "object", "protocol", "extension", "actor" };
                return Array.IndexOf(decl, word) >= 0;
            }
            return true;
        }

        /// <summary>The kinds of named things the outline lists (not every tag or type use).</summary>
        public static bool Listed(string kind) {
            switch (kind) {
                case "function": case "method": case "class": case "struct": case "interface": case "enum": case "namespace":
                case "module": case "package": case "section": case "trait": case "impl": case "test": case "suite":
                case "type": case "macro": case "record": case "union": case "label": case "constant":
                    return true;
            }
            return false;
        }

        /// <summary>The sign of a kind of named thing in the outline (ƒ function, ◆ type, ▣ module, § section, ✓ test, ☰ suite, • other).</summary>
        public static string Mark(string kind) {
            switch (kind) {
                case "function": case "method": case "macro": return "ƒ";
                case "class": case "struct": case "record": case "union": case "type": case "interface": case "trait": case "impl": case "enum": return "◆";
                case "namespace": case "module": case "package": return "▣";
                case "section": return "§";
                case "test": return "✓";
                case "suite": return "☰";
            }
            return "•";
        }
    }

    /// <summary>The outline of the active editor in a tree view (a window's or a dialog's); Follow (on idle) keeps it in step with the text.</summary>
    public sealed class OutlineList {
        readonly UiApp App;
        TreeView _tree;
        EditorWindow _of;               // the text the outline shows
        long _sig = -1;                 // and the state of that text it was built from
        DateTime _at;

        /// <summary>The outline for the editors of an app.</summary>
        public OutlineList(UiApp app) {
            App = app;
        }

        /// <summary>Gives a tree view the outline; Enter or a double click puts the cursor on the name in the text.</summary>
        public void Bind(TreeView tree) {
            _tree = tree;
            tree.Build = delegate() { return SourceOutline.Build(_of); };
            tree.Nav.Activate = delegate(int k) {
                TreeNode n = k >= 0 && k < tree.Rows.Count ? tree.Rows[k] : null;
                SourceSymbol s = n == null ? null : n.Tag as SourceSymbol;
                if (s == null || _of == null || !App.Windows.Contains(_of)) {
                    return;
                }
                App.Activate(_of);
                _of.Current.GotoLine(s.Line, s.Col);
            };
        }

        /// <summary>The text the outline shows (null: none).</summary>
        public EditorWindow Of {
            get { return _of; }
        }

        /// <summary>
        /// Builds the outline again when the active editor or its text changed; at most every 600 ms unless now is set
        /// (call it from UiApp.Idle).
        /// </summary>
        public void Follow(bool now) {
            if (!now && DateTime.UtcNow - _at < TimeSpan.FromMilliseconds(600)) {
                return;
            }
            EditorWindow e = App.ActiveEditor();
            if (!(App.ActiveWindow is EditorWindow) && _of != null && App.Windows.Contains(_of)) {
                e = _of;                    // the outline itself has the focus: keep showing its text
            }
            long sig = e == null ? 0 : e.Current.Lines.Count * 31L + e.Current.Kind.GetHashCode();
            if (e != null) {
                for (int i = 0; i < e.Current.Lines.Count; i++) {
                    sig = sig * 17 + e.Current.Lines[i].Length;
                }
            }
            _at = DateTime.UtcNow;
            if (e == _of && sig == _sig) {
                return;
            }
            _of = e;
            _sig = sig;
            _tree.Refresh();
        }
    }

    /// <summary>A tree pane with the outline of the active editor: a shell around an OutlineList.</summary>
    public sealed class OutlineWindow : TreeWindow {
        /// <summary>The outline the pane shows.</summary>
        public readonly OutlineList List;

        /// <summary>Outline pane titled "Outline".</summary>
        public OutlineWindow(UiApp app) : base(app, "Outline", null) {
            List = new OutlineList(app);
            List.Bind(Tree);
        }

        /// <summary>The text the outline shows (null: none).</summary>
        public EditorWindow Of {
            get { return List.Of; }
        }

        /// <summary>Builds the outline again when the active editor or its text changed (see OutlineList.Follow).</summary>
        public void Follow(bool now) {
            List.Follow(now);
        }
    }

    /// <summary>A bookmark in the bookmark list: the view it was set in and its line (0-based).</summary>
    public sealed class BookmarkRef {
        /// <summary>The editor the bookmark belongs to (split views share it).</summary>
        public EditorWindow View { get; set; }
        /// <summary>The bookmarked line, 0-based.</summary>
        public int Line { get; set; }
    }

    /// <summary>
    /// The bookmarks of all open texts in a tree view: a node per text, below it a line per bookmark (number and
    /// text). Enter jumps to the line, Del removes the bookmark; Follow (on idle) keeps the list current.
    /// </summary>
    public sealed class BookmarkList {
        readonly UiApp App;
        TreeView _tree;
        long _sig = -1;

        /// <summary>The bookmarks of the editors of an app.</summary>
        public BookmarkList(UiApp app) {
            App = app;
        }

        /// <summary>Gives a tree view the list; Enter jumps to the line, Del removes the bookmark.</summary>
        public void Bind(TreeView tree) {
            _tree = tree;
            tree.Build = BuildList;
            tree.Nav.Activate = delegate(int k) {
                TreeNode n = Node(k);
                BookmarkRef r = n == null ? null : n.Tag as BookmarkRef;
                if (r == null || !App.Windows.Contains(r.View)) {
                    return;
                }
                App.Activate(r.View);
                r.View.Current.GotoLine(r.Line, 0);
            };
            tree.Nav.Delete = delegate(int k) {
                TreeNode n = Node(k);
                BookmarkRef r = n == null ? null : n.Tag as BookmarkRef;
                if (r == null) {
                    return;
                }
                List<EditorWindow> views = r.View.Views();
                for (int i = 0; i < views.Count; i++) {
                    views[i].Current.Bookmarks.Remove(r.Line);
                }
                Follow();
            };
        }

        /// <summary>Builds the list again when a bookmark, its line or the open texts changed (call it from UiApp.Idle).</summary>
        public void Follow() {
            long sig = 7;
            for (int i = 0; i < App.Windows.Count; i++) {
                EditorWindow e = App.Windows[i] as EditorWindow;
                if (e == null) {
                    continue;
                }
                sig = sig * 31 + e.GetHashCode();
                foreach (int b in e.Current.Bookmarks) {
                    sig = sig * 31 + b * 7 + (b >= 0 && b < e.Current.Lines.Count ? e.Current.Lines[b].GetHashCode() : 0);
                }
            }
            if (sig == _sig) {
                return;
            }
            _sig = sig;
            _tree.Refresh();
        }

        /// <summary>The node of row k (null: none).</summary>
        TreeNode Node(int k) {
            return k >= 0 && k < _tree.Rows.Count ? _tree.Rows[k] : null;
        }

        /// <summary>The bookmarks of a text, from all its views, sorted.</summary>
        static List<int> MarksOf(EditorWindow e) {
            List<EditorWindow> views = e.Views();
            List<int> l = new List<int>();
            for (int i = 0; i < views.Count; i++) {
                foreach (int b in views[i].Current.Bookmarks) {
                    if (b >= 0 && b < e.Current.Lines.Count && l.IndexOf(b) < 0) {
                        l.Add(b);
                    }
                }
            }
            l.Sort();
            return l;
        }

        /// <summary>One node per open text with bookmarks, below it a line per bookmark.</summary>
        List<TreeNode> BuildList() {
            List<TreeNode> roots = new List<TreeNode>();
            List<List<string>> seen = new List<List<string>>();
            for (int i = 0; i < App.Windows.Count; i++) {
                EditorWindow e = App.Windows[i] as EditorWindow;
                if (e == null || seen.Contains(e.Current.Lines)) {
                    continue;
                }
                seen.Add(e.Current.Lines);
                List<int> marks = MarksOf(e);
                if (marks.Count == 0) {
                    continue;
                }
                TreeNode file = new TreeNode(e.Current.FileName != null ? Path.GetFileName(e.Current.FileName) : !string.IsNullOrEmpty(e.TabTitle) ? e.TabTitle : e.Title);
                file.Open = true;
                for (int k = 0; k < marks.Count; k++) {
                    BookmarkRef r = new BookmarkRef();
                    r.View = e;
                    r.Line = marks[k];
                    TreeNode n = new TreeNode((marks[k] + 1).ToString(CultureInfo.InvariantCulture).PadLeft(4) + "  " + e.Current.Lines[marks[k]].Trim());
                    n.Tag = r;
                    file.Add(n);
                }
                roots.Add(file);
            }
            if (roots.Count == 0) {
                roots.Add(new TreeNode("(no bookmarks: Ctrl+F2 sets one)"));
            }
            return roots;
        }
    }

    /// <summary>A tree pane with the bookmarks of all open texts: a shell around a BookmarkList.</summary>
    public sealed class BookmarkWindow : TreeWindow {
        /// <summary>The list the pane shows.</summary>
        public readonly BookmarkList List;

        /// <summary>Bookmark pane titled "Bookmarks".</summary>
        public BookmarkWindow(UiApp app) : base(app, "Bookmarks", null) {
            List = new BookmarkList(app);
            List.Bind(Tree);
        }

        /// <summary>Builds the list again when it changed (see BookmarkList.Follow).</summary>
        public void Follow() {
            List.Follow();
        }
    }
}
