// The wiki links and tags of notes: [[Name]], [[Name#Heading]], [[Name|Text]] and #tag. The text stays as written; a
// control that has them switched on shows them as links.
using System;

namespace NjTui {

    /// <summary>One wiki link or tag in a text.</summary>
    struct WikiSpan {
        public int Start, Length;               // the whole of it, brackets and # included
        public int LabelStart, LabelLength;     // what a rendered page shows
        public string Target;                   // "wiki:Name#Heading" or "tag:name"
    }

    /// <summary>Finds wiki links and tags.</summary>
    static class WikiText {
        /// <summary>The next wiki link or tag at or behind from, which moves behind it; false when there is none.</summary>
        public static bool Next(string text, ref int from, out WikiSpan span) {
            span = new WikiSpan();
            for (int i = from; i < text.Length; i++) {
                if (text[i] == '[' && i + 1 < text.Length && text[i + 1] == '[') {
                    int close = text.IndexOf("]]", i + 2, StringComparison.Ordinal);
                    if (close < 0) {
                        continue;
                    }
                    string inner = text.Substring(i + 2, close - i - 2);
                    int bar = inner.IndexOf('|');
                    string name = (bar < 0 ? inner : inner.Substring(0, bar)).Trim();
                    if (name.Length == 0 || inner.IndexOf('[') >= 0 || inner.IndexOf('\n') >= 0) {
                        continue;
                    }
                    span.Start = i;
                    span.Length = close + 2 - i;
                    span.LabelStart = bar < 0 ? i + 2 : i + 3 + bar;
                    span.LabelLength = close - span.LabelStart;
                    if (span.LabelLength == 0) {
                        span.LabelStart = i + 2;
                        span.LabelLength = bar;
                    }
                    span.Target = "wiki:" + name;
                    from = close + 2;
                    return true;
                }
                if (text[i] == '#' && (i == 0 || char.IsWhiteSpace(text[i - 1]) || text[i - 1] == '(')) {
                    int end = i + 1;
                    bool letter = false;
                    while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_' || text[end] == '-' || text[end] == '/')) {
                        letter = letter || !char.IsDigit(text[end]);
                        end++;
                    }
                    if (!letter) {
                        continue;               // "#12" is a number, "# " starts a heading
                    }
                    span.Start = i;
                    span.Length = end - i;
                    span.LabelStart = i;
                    span.LabelLength = end - i;
                    span.Target = "tag:" + text.Substring(i + 1, end - i - 1);
                    from = end;
                    return true;
                }
            }
            from = text.Length;
            return false;
        }

        /// <summary>The wiki link or tag that holds character at (atEnd: or ends just before it); false when there is none.</summary>
        public static bool At(string text, int at, bool atEnd, out WikiSpan span) {
            int from = 0;
            while (Next(text, ref from, out span)) {
                if (at >= span.Start && (at < span.Start + span.Length || (atEnd && at == span.Start + span.Length))) {
                    return true;
                }
            }
            return false;
        }
    }
}
