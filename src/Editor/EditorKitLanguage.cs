// EditorKit, language part: completion, Go to definition and Find references through the language service of the
// active text (LanguageServices), with their commands, keys and menu entries.
using System;
using System.Collections.Generic;
using System.IO;

namespace NjTui {

    public sealed partial class EditorKit {

        /// <summary>Registers edit.complete, edit.completelist, edit.snippets, search.definition and search.references (AddCommands calls it).</summary>
        void AddLanguageCommands() {
            App.Command("edit.complete", delegate() { With(delegate(EditorWindow e) { e.Current.CompleteWord(); }); });
            App.Command("edit.completelist", delegate() { With(delegate(EditorWindow e) { e.Current.CompleteList(); }); });
            App.Command("edit.snippets", delegate() { With(ListSnippets); });
            App.Command("search.definition", delegate() { With(GotoDefinition); });
            App.Command("search.references", delegate() { With(FindReferences); });
        }

        /// <summary>Edit > Insert snippet: a list of the snippets of the text's language; the chosen one is expanded at the cursor.</summary>
        public void ListSnippets(EditorWindow e) {
            if (e.Current.ReadOnly) {
                return;
            }
            LanguageService svc = e.Current.Service;
            List<string> names = svc.SnippetNames();
            if (names.Count == 0) {
                App.Message = "No snippets for " + SourceKinds.DisplayName(e.Current.Kind);
                return;
            }
            Menu m = new Menu("Snippets");
            int l = e.Current.CurL;
            int c = e.Current.CurC;
            for (int i = 0; i < names.Count && i < 20; i++) {
                string body = svc.Snippet(names[i]);
                string about = svc.SnippetAbout(names[i]);
                MenuItem it = new MenuItem(names[i].Replace("~", "~~"), "", null, about ?? "Insert the snippet " + names[i]);
                it.Run = delegate() {
                    if (e.Current.CurL == l && e.Current.CurC == c && !e.Current.ReadOnly) {
                        e.Current.ExpandSnippet(e.Current.CurC, body);
                    }
                };
                m.Add(it);
            }
            App.OpenPopup(m, App.Screen.CursorX, App.Screen.CursorY, true);
            App.Message = names.Count > 20 ? names.Count + " snippets, the first 20 listed; type a prefix and Tab" : names.Count + " snippets: type the prefix and Tab";
        }

        /// <summary>F12: jumps to the definition of the word at the cursor in the open texts of its language (a list when there are more).</summary>
        public void GotoDefinition(EditorWindow e) {
            string name = e.Current.NameAtCursor();
            if (name.Length == 0) {
                App.Message = "Put the cursor on a name";
                return;
            }
            List<SourceLocation> l = e.Current.Service.Definitions(e.Current, name);
            if (l.Count == 0) {
                App.Message = "No definition of " + name + " in the open texts";
                return;
            }
            if (l.Count == 1) {
                Jump(l[0]);
                return;
            }
            ShowLocations("Definitions", l, name);
        }

        /// <summary>Shift+F12: lists every use of the word at the cursor in the open texts of its language (not in comments or strings).</summary>
        public void FindReferences(EditorWindow e) {
            string name = e.Current.NameAtCursor();
            if (name.Length == 0) {
                App.Message = "Put the cursor on a name";
                return;
            }
            List<SourceLocation> l = e.Current.Service.References(e.Current, name);
            if (l.Count == 0) {
                App.Message = "No use of " + name + " in the open texts";
                return;
            }
            ShowLocations("References", l, name);
        }

        /// <summary>A popup with places (file:line and the line's text, the first 20); Enter jumps to one.</summary>
        void ShowLocations(string title, List<SourceLocation> l, string name) {
            Menu m = new Menu(title);
            int width = Math.Max(30, Math.Min(70, App.Screen.Width - 10));
            for (int i = 0; i < l.Count && i < 20; i++) {
                SourceLocation at = l[i];
                EditorWindow w = at.View.Host as EditorWindow;
                string tab = w != null ? w.TabTitle : null;
                string where = (at.View.FileName != null ? Path.GetFileName(at.View.FileName) : tab ?? "text") + ":" + (at.Line + 1);
                string text = at.View.Lines[at.Line].Trim();
                if (at.Kind.Length > 0) {
                    text = at.Kind + "  " + text;
                }
                string label = where + "  " + text;
                if (label.Length > width) {
                    label = label.Substring(0, width - 1) + "…";
                }
                MenuItem it = new MenuItem(label.Replace("~", "~~"), "", null, "Go to " + where);
                it.Run = delegate() { Jump(at); };
                m.Add(it);
            }
            App.Message = l.Count + (title == "References" ? " uses of " : " definitions of ") + name + (l.Count > 20 ? ", the first 20 listed" : "");
            App.OpenPopup(m, Math.Max(0, App.Screen.CursorX - 2), App.Screen.CursorY, true);
        }

        /// <summary>Activates the editor of a place and puts the cursor on the name there.</summary>
        void Jump(SourceLocation at) {
            EditorWindow w = at.View.Host as EditorWindow;
            if (w == null || !App.Windows.Contains(w)) {
                return;
            }
            App.Activate(w);
            at.View.GotoLine(at.Line, at.Col);
        }
    }
}
