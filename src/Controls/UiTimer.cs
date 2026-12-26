// The timer of UiApp.Every and After.
using System;

namespace NjTui {

    /// <summary>A timer of UiApp.Every or After.</summary>
    public sealed class UiTimer {
        internal int Period;
        internal long Due;
        internal bool Once;
        internal Action Action;
        internal bool Busy;

        /// <summary>True once stopped (an After timer stops itself when it runs).</summary>
        public bool Stopped { get; private set; }

        /// <summary>Ends the timer.</summary>
        public void Stop() {
            Stopped = true;
        }
    }
}
