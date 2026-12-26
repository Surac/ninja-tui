// A progress bar for dialogs: shows a job's phase, a bar and the share done; without a known size a moving block.
using System;

namespace NjTui {

    /// <summary>Phase text on the first row, the bar and the percentage on the second.</summary>
    public sealed class ProgressBar : Control {
        /// <summary>The job whose progress is shown.</summary>
        public IJobProgress Job { get; set; }
        int _tick;                      // frame counter for the moving block

        /// <summary>Bar at a position with a width; it reads the job on every draw.</summary>
        public ProgressBar(int x, int y, int w, IJobProgress job) {
            Left = x;
            Top = y;
            Width = w;
            Height = 2;
            Job = job;
            Focusable = false;
        }

        /// <summary>Draws the phase, the bar and the percentage.</summary>
        public override void Draw(Screen s) {
            Theme t = App.Theme;
            string phase = Job.Phase;
            long done = Job.Done;
            long total = Job.Total;
            if (Job.CancelRequested) {
                phase = "Cancelling...";
            }
            string pct = "";
            int barW = Width;
            if (total > 0) {
                long p = Math.Min(100, done * 100 / total);
                pct = " " + p.ToString().PadLeft(3) + "%";
                barW = Width - pct.Length;
            }
            s.Text(Bounds.X, Bounds.Y, phase.Length > Width ? phase.Substring(0, Width) : phase.PadRight(Width), t.Dialog);
            char full = s.Ascii ? '#' : '█';
            char empty = s.Ascii ? '.' : '░';
            char[] bar = new char[Math.Max(0, barW)];
            if (total > 0) {
                long fill = Math.Min(barW, done * barW / total);
                for (int i = 0; i < bar.Length; i++) {
                    bar[i] = i < fill ? full : empty;
                }
            } else {
                _tick++;
                int block = Math.Max(1, barW / 6);
                int span = Math.Max(1, barW - block);
                int pos = _tick % (2 * span);
                if (pos >= span) {
                    pos = 2 * span - pos;
                }
                for (int i = 0; i < bar.Length; i++) {
                    bar[i] = i >= pos && i < pos + block ? full : empty;
                }
            }
            s.Text(Bounds.X, Bounds.Y + 1, new string(bar) + pct, t.Dialog);
        }
    }
}
