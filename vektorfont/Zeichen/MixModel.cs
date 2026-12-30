using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FontMischer {
    // One character with its place in the font
    internal sealed class GlyphEntry {
        internal int Place;
        internal int CodePoint;

        // Index of the option, or one of the constants of MixModel
        internal int Source;
    }

    // The selection of characters and their places in the font
    internal sealed class MixModel {
        internal const int Fixed = -1;
        internal const int Single = -2;

        // Place 0 is the glyph for everything that is not in the font
        internal const int Unprintable = 0;
        internal const int UnprintableCode = 0xfffd;

        // Place 128 is the second replacement glyph, a box with a cross; a font with 128 places does not have it
        internal const int Substitute = 128;
        internal const int SubstituteCode = 0x2327;

        internal static readonly int[] Sizes = { 128, 256, 384, 512 };

        internal int Size = 256;
        internal readonly bool[] Selected = new bool[Catalog.Options.GetLength(0)];
        internal readonly List<int> Added = new List<int>();
        internal readonly HashSet<int> Removed = new HashSet<int>();

        // Place that shows missing characters: 0 or 128
        internal int MissingPlace = Unprintable;

        // Result of Build: occupied places, characters without a place and the table from code point to place
        internal readonly List<GlyphEntry> Entries = new List<GlyphEntry>();
        internal readonly List<GlyphEntry> Overflow = new List<GlyphEntry>();
        internal readonly SortedDictionary<int, int> Places = new SortedDictionary<int, int>();
        private readonly Dictionary<int, GlyphEntry> known = new Dictionary<int, GlyphEntry>();

        // Splits a text into code points
        internal static List<int> Split(string text) {
            List<int> result = new List<int>();
            for (int i = 0; i < text.Length; i++) {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) {
                    result.Add(char.ConvertToUtf32(text[i], text[i + 1]));
                    i++;
                } else if (!char.IsSurrogate(text[i])) {
                    result.Add(text[i]);
                }
            }
            return result;
        }

        // Returns the Unicode name, or an empty text for characters outside the catalog
        internal static string FindName(int codePoint) {
            int index = Array.BinarySearch(Catalog.CodePoints, codePoint);
            return index < 0 ? "" : Catalog.Names[index];
        }

        // Number of characters with and without a place
        internal int Used {
            get { return Entries.Count + Overflow.Count; }
        }

        // True if the character belongs to the selection
        internal bool Contains(int codePoint) {
            return known.ContainsKey(codePoint);
        }

        // True if the character is in every font
        internal bool IsFixed(int codePoint) {
            GlyphEntry entry;
            return known.TryGetValue(codePoint, out entry) && entry.Source == Fixed;
        }

        // Finds the place of a character; everything that is not in the font has the place for missing characters
        internal int FindPlace(int codePoint) {
            int place;
            return Places.TryGetValue(codePoint, out place) ? place : MissingPlace;
        }

        // Gives every selected character its place
        internal void Build() {
            Entries.Clear();
            Overflow.Clear();
            Places.Clear();
            known.Clear();
            if (Size <= Substitute) {
                MissingPlace = Unprintable;
            }
            bool[] taken = new bool[Size];
            Put(UnprintableCode, Fixed, Unprintable, taken);
            for (int code = 32; code < 127; code++) {
                Put(code, Fixed, code, taken);
            }
            if (Size > Substitute) {
                Put(SubstituteCode, Fixed, Substitute, taken);
            }
            int next = 1;
            foreach (int code in Split(Catalog.German)) {
                next = PutNext(code, Fixed, next, taken);
            }
            for (int i = 0; i < Selected.Length; i++) {
                if (!Selected[i]) {
                    continue;
                }
                foreach (int code in Split(Catalog.Options[i, 2])) {
                    if (!Removed.Contains(code)) {
                        next = PutNext(code, i, next, taken);
                    }
                }
            }
            foreach (int code in Added) {
                next = PutNext(code, Single, next, taken);
            }
            Entries.Sort(delegate(GlyphEntry a, GlyphEntry b) { return a.Place.CompareTo(b.Place); });
            // The no-break space and the soft hyphen look like the space and the hyphen
            if (!Places.ContainsKey(0xa0)) {
                Places[0xa0] = 32;
            }
            if (!Places.ContainsKey(0xad)) {
                Places[0xad] = 45;
            }
        }

        // Puts a character on the next free place and returns the place to continue with
        private int PutNext(int codePoint, int source, int next, bool[] taken) {
            if (known.ContainsKey(codePoint)) {
                return next;
            }
            while (next < Size && taken[next]) {
                next++;
            }
            Put(codePoint, source, next, taken);
            return next;
        }

        // Puts a character on a place, or into the overflow if the font is full
        private void Put(int codePoint, int source, int place, bool[] taken) {
            GlyphEntry entry = new GlyphEntry();
            entry.CodePoint = codePoint;
            entry.Source = source;
            entry.Place = place < Size ? place : -1;
            known.Add(codePoint, entry);
            if (place < Size) {
                taken[place] = true;
                Entries.Add(entry);
                Places.Add(codePoint, place);
            } else {
                Overflow.Add(entry);
            }
        }

        // Selects or clears an option; characters that were taken out one by one come back
        internal void SelectOption(int index, bool value) {
            Selected[index] = value;
            foreach (int code in Split(Catalog.Options[index, 2])) {
                Removed.Remove(code);
            }
            Build();
        }

        // Adds one character
        internal void Add(int codePoint) {
            if (codePoint < 32 || (codePoint >= 127 && codePoint <= 0xa0) || codePoint == 0xad) {
                return;
            }
            Removed.Remove(codePoint);
            Build();
            if (!known.ContainsKey(codePoint)) {
                Added.Add(codePoint);
                Build();
            }
        }

        // Takes one character out; the fixed characters stay
        internal void Remove(int codePoint) {
            if (IsFixed(codePoint)) {
                return;
            }
            Added.Remove(codePoint);
            Build();
            if (known.ContainsKey(codePoint)) {
                Removed.Add(codePoint);
                Build();
            }
        }

        // Fills the free places: Propeller characters first, then ninja symbols
        internal int FillFreePlaces() {
            int count = 0;
            foreach (int code in Split(Catalog.Fill)) {
                if (Used >= Size) {
                    break;
                }
                if (!known.ContainsKey(code)) {
                    Add(code);
                    count++;
                }
            }
            return count;
        }

        // Counts the characters for filling that are not in the font, for the Propeller font or for ninja
        internal int CountMissing(bool propeller) {
            int count = 0;
            List<int> codes = Split(Catalog.Fill);
            for (int i = 0; i < codes.Count; i++) {
                count += i < Catalog.PropellerCount == propeller && !Places.ContainsKey(codes[i]) ? 1 : 0;
            }
            return count;
        }

        // Writes the recipe; it is the same text format as in the plan
        internal string WriteRecipe() {
            StringBuilder text = new StringBuilder();
            text.Append("plaetze ").Append(Size).Append("\r\nimmer   ascii, deutsch\r\nersatz  ").Append(MissingPlace).Append("\r\n");
            for (int i = 0; i < Selected.Length; i++) {
                if (Selected[i]) {
                    text.Append("option  ").Append(Catalog.Options[i, 0]).Append(": ").Append(Catalog.Options[i, 1]).Append("\r\n");
                }
            }
            if (Added.Count > 0) {
                text.Append("dazu    ");
                foreach (int code in Added) {
                    text.Append(char.ConvertFromUtf32(code));
                }
                text.Append("\r\n");
            }
            if (Removed.Count > 0) {
                text.Append("ohne    ");
                foreach (int code in Removed) {
                    text.Append(char.ConvertFromUtf32(code));
                }
                text.Append("\r\n");
            }
            return text.ToString();
        }

        // Reads a recipe; nothing changes if a line has an error
        internal void ReadRecipe(string recipe) {
            MixModel fresh = new MixModel();
            string[] lines = recipe.Replace("\r", "").Split('\n');
            for (int n = 0; n < lines.Length; n++) {
                string line = lines[n].Trim();
                if (line.Length == 0 || line[0] == '#') {
                    continue;
                }
                int gap = line.IndexOf(' ');
                string key = gap < 0 ? line : line.Substring(0, gap);
                string value = gap < 0 ? "" : line.Substring(gap).Trim();
                int number;
                switch (key) {
                    case "plaetze":
                        if (!int.TryParse(value, out number) || Array.IndexOf(Sizes, number) < 0) {
                            throw new InvalidDataException("Zeile " + (n + 1) + ": Erlaubt sind 128, 256, 384 oder 512 Plätze.");
                        }
                        fresh.Size = number;
                        break;
                    case "immer":
                        break;
                    case "ersatz":
                        if (value != "0" && value != "128") {
                            throw new InvalidDataException("Zeile " + (n + 1) + ": Als Ersatz sind nur Platz 0 oder 128 möglich.");
                        }
                        fresh.MissingPlace = int.Parse(value);
                        break;
                    case "option":
                        int index = -1;
                        for (int i = 0; i < fresh.Selected.Length; i++) {
                            if (value == Catalog.Options[i, 0] + ": " + Catalog.Options[i, 1]) {
                                index = i;
                            }
                        }
                        if (index < 0) {
                            throw new InvalidDataException("Zeile " + (n + 1) + ": Die Option \"" + value + "\" gibt es nicht.");
                        }
                        fresh.Selected[index] = true;
                        break;
                    case "dazu":
                    case "zeichen":
                        foreach (int code in Split(value)) {
                            if (!fresh.Added.Contains(code)) {
                                fresh.Added.Add(code);
                            }
                        }
                        break;
                    case "ohne":
                        fresh.Removed.UnionWith(Split(value));
                        break;
                    default:
                        throw new InvalidDataException("Zeile " + (n + 1) + ": \"" + key + "\" ist unbekannt.");
                }
            }
            CopyFrom(fresh);
        }

        // Takes over the selection of another model
        internal void CopyFrom(MixModel other) {
            Size = other.Size;
            MissingPlace = other.MissingPlace;
            Array.Copy(other.Selected, Selected, Selected.Length);
            Added.Clear();
            Added.AddRange(other.Added);
            Removed.Clear();
            Removed.UnionWith(other.Removed);
            Build();
        }
    }
}
