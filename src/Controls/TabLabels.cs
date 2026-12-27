// The names on a row of tabs that has too little room: all stay as long as possible. The longest are cut first, all to
// the same length, the front name last; only when a few letters each no longer fit do the other tabs lose their names.
using System;
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Fits the names of a row of tabs into its room.</summary>
    public static class TabLabels {
        /// <summary>The fewest letters a cut name keeps.</summary>
        public const int Fewest = 3;

        /// <summary>The names to show in room columns: keep (the front tab) whole while the others still get Fewest
        /// letters, the others cut to one common length; then keep is cut too; then only keep has a name. extra is what each shown name
        /// costs beside its letters (a blank before it).</summary>
        public static string[] Fit(IList<string> names, int keep, int room, int extra = 0) {
            int longest = 0;
            for (int i = 0; i < names.Count; i++) {
                longest = Math.Max(longest, names[i].Length);
            }
            string[] shown = new string[names.Count];
            for (int most = longest; most >= Math.Min(Fewest, longest); most--) {
                int used = 0;
                for (int i = 0; i < names.Count; i++) {
                    shown[i] = i == keep ? names[i] : Cut(names[i], most);
                    used += shown[i].Length + extra;
                }
                if (used <= room) {
                    return shown;
                }
            }
            if (keep >= 0 && keep < names.Count) {      // then the front tab gives way too, down to the same few letters
                int rest = room - extra;
                for (int i = 0; i < names.Count; i++) {
                    if (i != keep) {
                        shown[i] = Cut(names[i], Fewest);
                        rest -= shown[i].Length + extra;
                    }
                }
                if (rest >= Math.Min(Fewest, names[keep].Length)) {
                    shown[keep] = Cut(names[keep], rest);
                    return shown;
                }
            }
            for (int i = 0; i < names.Count; i++) {
                shown[i] = "";
            }
            if (keep >= 0 && keep < names.Count) {
                shown[keep] = Cut(names[keep], Math.Max(0, room - extra));
            }
            return shown;
        }

        /// <summary>A name cut to a length, with "..." where enough letters stay beside it.</summary>
        static string Cut(string name, int most) {
            if (name.Length <= most) {
                return name;
            }
            return most >= Fewest + 3 ? Hot.Shorten(name, most) : name.Substring(0, most);
        }
    }
}
