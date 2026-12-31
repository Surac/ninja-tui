using System;
using System.Collections.Generic;
using System.Threading;

namespace BlockFont {
    // Improves symmetric characters in small fields: flips pixels in mirrored pairs and keeps what fits the vectors better
    // The work runs in the background; until a form is ready the rules of the raster layer give the picture
    internal static class SymmetryOptimizer {
        // Rounds for each search; the first wrong steps are allowed, the last ones are not
        public const int Rounds = 10000;

        // Searches for each form, all with other random numbers; the best one wins
        public const int Searches = 4;
        private const double StartHeat = 1.5;
        private const double CoolingRest = 0.02;

        // A new form must be better than the form of the rules by this amount
        private const double SmallestGain = 0.4;

        // Wider fields are left to the rules
        private const int WidestField = 14;

        private static readonly object gate = new object();
        private static readonly Dictionary<string, GlyphBitmap> ready = new Dictionary<string, GlyphBitmap>();
        private static readonly Dictionary<string, bool> waiting = new Dictionary<string, bool>();
        private static readonly Queue<KeyValuePair<string, SymmetryTask>> queue = new Queue<KeyValuePair<string, SymmetryTask>>();
        private static int open;
        private static int workers;

        // True if fields without a stored form shall be computed
        public static bool Enabled = false;

        // Raised on a worker thread when the last open form is ready
        public static event EventHandler Finished;

        // Number of forms that are still being computed
        public static int Open {
            get {
                lock (gate) {
                    return open;
                }
            }
        }

        // Waits until all open forms are ready
        public static void Wait() {
            lock (gate) {
                while (open > 0) {
                    Monitor.Wait(gate);
                }
            }
        }

        // Returns the finished form, or null and starts the work on it
        internal static GlyphBitmap Find(string key, StrokeSet set, AnchorMap mapX, AnchorMap mapY, GlyphBitmap start) {
            if (!Enabled || set.Axes == 0 || start.Columns > WidestField) {
                return null;
            }
            lock (gate) {
                GlyphBitmap form;
                if (ready.TryGetValue(key, out form)) {
                    return form;
                }
                if (waiting.ContainsKey(key)) {
                    return null;
                }
                waiting.Add(key, true);
                open++;
                queue.Enqueue(new KeyValuePair<string, SymmetryTask>(key, new SymmetryTask(set, mapX, mapY, start)));
                // One core stays free for the window
                if (workers < Math.Max(1, Environment.ProcessorCount - 1)) {
                    workers++;
                    Thread thread = new Thread(Work);
                    thread.IsBackground = true;
                    thread.Priority = ThreadPriority.BelowNormal;
                    thread.Start();
                }
            }
            return null;
        }

        // Takes tasks from the queue until it is empty
        private static void Work() {
            while (true) {
                KeyValuePair<string, SymmetryTask> item;
                lock (gate) {
                    if (queue.Count == 0) {
                        workers--;
                        return;
                    }
                    item = queue.Dequeue();
                }
                GlyphBitmap form = item.Value.Start;
                try {
                    form = Improve(item.Value);
                } finally {
                    Store(item.Key, form);
                }
            }
        }

        // Copies all finished forms, for the program that writes the stored table
        internal static Dictionary<string, GlyphBitmap> CopyForms() {
            lock (gate) {
                return new Dictionary<string, GlyphBitmap>(ready);
            }
        }

        // Keeps a finished form and tells the end of the work
        private static void Store(string key, GlyphBitmap form) {
            bool last;
            lock (gate) {
                ready[key] = form;
                waiting.Remove(key);
                open--;
                last = open == 0;
                Monitor.PulseAll(gate);
            }
            EventHandler handler = Finished;
            if (last && handler != null) {
                handler(null, EventArgs.Empty);
            }
        }

        // Searches with all axes of the drawing; a character with a horizontal axis is also tried without it
        private static GlyphBitmap Improve(SymmetryTask task) {
            double before = task.Measure(task.Start);
            double best;
            GlyphBitmap form = Search(task, task.Axes, out best);
            if ((task.Axes & (SymmetryLayer.TopBottom | SymmetryLayer.HalfTurn)) != 0) {
                double other;
                GlyphBitmap free = Search(task, task.Axes & SymmetryLayer.LeftRight, out other);
                // Letters give up the horizontal axis earlier than signs, because their height is fixed
                if (other < best - (task.IsLetter ? 0.5 : 2.5)) {
                    form = free;
                    best = other;
                }
            }
            return best < before - SmallestGain ? form : task.Start;
        }

        // Repeats the search and keeps the best form
        private static GlyphBitmap Search(SymmetryTask task, int axes, out double best) {
            GlyphBitmap winner = null;
            best = double.MaxValue;
            for (int i = 0; i < Searches; i++) {
                double energy;
                GlyphBitmap form = Anneal(task, axes, 12345 + i, out energy);
                if (energy < best - 1e-9) {
                    best = energy;
                    winner = form;
                }
            }
            return winner;
        }

        // Simulated annealing: every round flips one pixel and its mirror pixels
        private static GlyphBitmap Anneal(SymmetryTask task, int axes, int seed, out double best) {
            Random random = new Random(seed);
            GlyphBitmap current = task.Mirror(task.Start, axes);
            GlyphBitmap winner = new GlyphBitmap(current, current.Columns);
            double energy = task.Measure(current);
            best = energy;
            int[] rows = new int[8];
            int[] columns = new int[8];
            for (int i = 0; i < Rounds; i++) {
                double heat = StartHeat * Math.Pow(CoolingRest, i / (double)Rounds);
                rows[0] = random.Next(task.FirstRow, task.LastRow + 1);
                columns[0] = random.Next(task.FirstColumn, task.LastColumn + 1);
                int count = task.FindTwins(axes, rows, columns);
                if (count == 0) {
                    continue;
                }
                bool value = !current.Pixels[rows[0], columns[0]];
                for (int k = 0; k < count; k++) {
                    current.Pixels[rows[k], columns[k]] = value;
                }
                double next = task.Measure(current);
                if (next <= energy || random.NextDouble() < Math.Exp((energy - next) / heat)) {
                    energy = next;
                    if (energy < best - 1e-9) {
                        best = energy;
                        winner = new GlyphBitmap(current, current.Columns);
                    }
                } else {
                    for (int k = 0; k < count; k++) {
                        current.Pixels[rows[k], columns[k]] = !value;
                    }
                }
            }
            return winner;
        }
    }
}
