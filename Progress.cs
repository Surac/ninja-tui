// Progress of a long job (assembling, linking, disassembling, dumping): the job reports, a front end shows it and may cancel.
using System;
using System.Threading;

namespace Xasm.Work {

    /// <summary>How far a job is; one object per job, the job's thread finds it in Progress.Current.</summary>
    public sealed class Progress : NjTui.IJobProgress {
        [ThreadStatic] static Progress _current;
        string _phase = "";
        long _done;
        long _total;
        volatile bool _cancel;
        long _lastReport;

        /// <summary>
        /// An optional listener of the job's reports, called at most every 100 ms and at each new phase: a tool run by
        /// the IDE writes them as progress lines (NINJA_PROGRESS=1, see ProgressLines).
        /// </summary>
        public Action<string, long, long> Report;

        /// <summary>The progress object of the job running on this thread (null: nobody watches).</summary>
        public static Progress Current {
            get { return _current; }
            set { _current = value; }
        }

        /// <summary>What the job does now, e.g. "Pass 2" or "Analyzing code".</summary>
        public string Phase {
            get { return Volatile.Read(ref _phase); }
        }

        /// <summary>Units done in the current phase.</summary>
        public long Done {
            get { return Interlocked.Read(ref _done); }
        }

        /// <summary>Units of the current phase (0: unknown).</summary>
        public long Total {
            get { return Interlocked.Read(ref _total); }
        }

        /// <summary>True once Cancel was called.</summary>
        public bool CancelRequested {
            get { return _cancel; }
        }

        /// <summary>Asks the job to stop at its next report.</summary>
        public void Cancel() {
            _cancel = true;
        }

        /// <summary>Reports a new phase with its size on this thread's job; throws OperationCanceledException when cancelled.</summary>
        public static void Begin(string phase, long total) {
            Progress p = _current;
            if (p == null) {
                return;
            }
            Volatile.Write(ref p._phase, phase);
            Interlocked.Exchange(ref p._total, total);
            Interlocked.Exchange(ref p._done, 0);
            p.Notify(true);
            if (p._cancel) {
                throw new OperationCanceledException();
            }
        }

        /// <summary>Reports the units done in the current phase on this thread's job; throws OperationCanceledException when cancelled.</summary>
        public static void Step(long done) {
            Progress p = _current;
            if (p == null) {
                return;
            }
            Interlocked.Exchange(ref p._done, done);
            p.Notify(false);
            if (p._cancel) {
                throw new OperationCanceledException();
            }
        }

        /// <summary>Calls Report when one is set and the last call is long enough ago (or force).</summary>
        void Notify(bool force) {
            Action<string, long, long> r = Report;
            if (r == null) {
                return;
            }
            long now = Environment.TickCount64;
            if (!force && now - _lastReport < 100) {
                return;
            }
            _lastReport = now;
            r(Phase, Done, Total);
        }

        /// <summary>Sets phase and counts from outside the job (the IDE, from a tool's progress lines).</summary>
        public void Set(string phase, long done, long total) {
            Volatile.Write(ref _phase, phase);
            Interlocked.Exchange(ref _total, total);
            Interlocked.Exchange(ref _done, done);
        }

        /// <summary>The marker that starts a progress line on standard error: "\u0001progress&lt;TAB&gt;phase&lt;TAB&gt;done&lt;TAB&gt;total".</summary>
        public const string LineMarker = "\u0001progress\t";

        /// <summary>In a tool process: with NINJA_PROGRESS=1 the main thread's jobs write progress lines to standard error.</summary>
        public static void ProgressLines() {
            if (Environment.GetEnvironmentVariable("NINJA_PROGRESS") != "1") {
                return;
            }
            Progress p = new Progress();
            p.Report = delegate(string phase, long done, long total) {
                Console.Error.WriteLine(LineMarker + phase.Replace('\t', ' ') + "\t" + done + "\t" + total);
            };
            Current = p;
        }

        /// <summary>Reads a progress line into this object; false when the line is no progress line.</summary>
        public bool TakeLine(string line) {
            if (!line.StartsWith(LineMarker, StringComparison.Ordinal)) {
                return false;
            }
            string[] f = line.Substring(LineMarker.Length).Split('\t');
            long done;
            long total;
            if (f.Length == 3 && long.TryParse(f[1], out done) && long.TryParse(f[2], out total)) {
                Set(f[0], done, total);
            }
            return true;
        }
    }
}
