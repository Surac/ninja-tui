// What the editor adds to UiApp: finding the editor the user works in.
namespace NjTui {

    /// <summary>The editor's additions to UiApp.</summary>
    public static class EditorApp {
        /// <summary>The editor of the active window, else the editor in front (the last one activated), or null.</summary>
        public static EditorWindow ActiveEditor(this UiApp app) {
            EditorWindow e = app.ActiveWindow as EditorWindow;
            if (e != null) {
                return e;
            }
            for (int i = app.Windows.Count - 1; i >= 0; i--) {
                e = app.Windows[i] as EditorWindow;
                if (e != null) {
                    return e;
                }
            }
            return null;
        }
    }
}
