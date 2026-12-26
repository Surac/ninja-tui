// A modal dialog for work that takes a while: a phase text, a progress bar (or a moving block while the total is
// unknown) and [ Cancel ]. The work runs on another thread and reports through the dialog; Cancel and Esc only ask the
// work to stop (CancelRequested), the dialog closes when the work returns.
using System;
using System.Threading;

namespace NjTui {

    /// <summary>Runs work on a thread behind a modal dialog with a progress bar and Cancel.</summary>
    public sealed class BusyDialog : IJobProgress {
        string _phase = "";
        long _done;
        long _total;
        volatile bool _cancel;

        /// <inheritdoc/>
        public string Phase {
            get { return _phase; }
        }

        /// <inheritdoc/>
        public long Done {
            get { return Interlocked.Read(ref _done); }
        }

        /// <inheritdoc/>
        public long Total {
            get { return Interlocked.Read(ref _total); }
        }

        /// <inheritdoc/>
        public bool CancelRequested {
            get { return _cancel; }
        }

        /// <summary>Called by the work: what it does now and how far it is (total 0: unknown).</summary>
        public void Report(string phase, long done, long total) {
            _phase = phase ?? "";
            Interlocked.Exchange(ref _done, done);
            Interlocked.Exchange(ref _total, total);
        }

        /// <summary>The dialog for a job (private: Run makes it).</summary>
        sealed class Form : Dialog {
            readonly BusyDialog _job;

            /// <summary>A dialog whose Esc asks the job to stop.</summary>
            public Form(string title, BusyDialog job) : base(title, 0, 0) {
                _job = job;
            }

            /// <summary>Esc is the same as Cancel.</summary>
            protected override bool OnEscape() {
                _job._cancel = true;
                return true;
            }
        }

        /// <summary>
        /// Runs work on a thread behind a dialog with the progress bar and Cancel; returns true when the work finished and
        /// false when it stopped after a cancel. The work calls Report and looks at CancelRequested now and then; an exception
        /// of the work is thrown again here. The UI thread keeps drawing and reading keys meanwhile.
        /// </summary>
        public static bool Run(UiApp app, string title, Action<BusyDialog> work) {
            BusyDialog job = new BusyDialog();
            Form d = new Form(title, job);
            d.HelpContext = "dialog:" + title;
            int w = Math.Min(60, Math.Max(30, app.Screen.Width - 4));
            d.Center(w, 8, app);
            d.Add(new ProgressBar(2, 2, w - 4, job));
            Button cancel = new Button(w / 2 - 6, 5, "Cancel", DialogResult.Cancelled);
            cancel.Default = true;
            cancel.Click += delegate(object sender, System.EventArgs args) { job._cancel = true; };
            d.Add(cancel);
            Exception failed = null;
            Thread t = new Thread(delegate() {
                try {
                    work(job);
                } catch (Exception ex) {
                    failed = ex;
                }
                app.Post(delegate() { d.Close(DialogResult.Ok); });
            });
            t.IsBackground = true;
            t.Start();
            app.Exec(d);
            if (d.Result != DialogResult.Ok) {                    // the program quits: the work must stop too
                job._cancel = true;
                t.Join(2000);
            }
            if (failed != null) {
                throw new InvalidOperationException("The work failed: " + failed.Message, failed);
            }
            return !job._cancel;
        }
    }
}
