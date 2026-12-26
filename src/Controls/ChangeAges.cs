// How long ago each shown value changed: a view marks a changed value and lets the mark fade over the next ticks (in the
// debugger a tick is a stop, or a sample of the running program).
using System.Collections.Generic;

namespace NjTui {

    /// <summary>Remembers the values a view showed and gives each one a heat: 100 just changed, 0 faded.</summary>
    public sealed class ChangeAges<TKey, TValue> {
        /// <summary>One remembered value.</summary>
        sealed class Entry {
            public TValue Value;
            public int Seen;            // the tick it was last shown at
            public int Changed;         // the tick of its last change (when Hot)
            public bool Hot;            // it changed at least once while shown
        }

        readonly Dictionary<TKey, Entry> _entries = new Dictionary<TKey, Entry>();
        /// <summary>More remembered values than this and all are forgotten (scrolling for long stays small)</summary>
        public int Limit { get; set; } = 65536;

        /// <summary>Notes the value shown now and returns its heat (0..100) for a mark that lasts steps ticks.</summary>
        public int Note(TKey key, TValue value, int tick, int steps) {
            if (steps < 1) {
                steps = 1;
            }
            Entry e;
            if (!_entries.TryGetValue(key, out e)) {
                if (_entries.Count >= Limit) {
                    _entries.Clear();
                }
                e = new Entry();
                e.Value = value;
                _entries[key] = e;
            } else if (tick - e.Seen > steps) {
                e.Value = value;            // not shown for longer than a mark lasts: nothing to compare with
                e.Hot = false;
            } else if (!EqualityComparer<TValue>.Default.Equals(e.Value, value)) {
                e.Value = value;
                e.Changed = tick;
                e.Hot = true;
            }
            e.Seen = tick;
            int age = tick - e.Changed;
            if (!e.Hot || age >= steps) {
                return 0;
            }
            return (steps - age) * 100 / steps;
        }

        /// <summary>Forgets every value (a new session).</summary>
        public void Clear() {
            _entries.Clear();
        }
    }
}
