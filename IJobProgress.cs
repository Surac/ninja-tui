// What a progress bar reads from a running job. The program's own job object implements it (ninja: Xasm.Work.Progress).
namespace NjTui {

    /// <summary>A job's progress as the text UI shows it.</summary>
    public interface IJobProgress {
        /// <summary>What the job does now.</summary>
        string Phase { get; }
        /// <summary>Units done in the current phase.</summary>
        long Done { get; }
        /// <summary>Units of the current phase (0: unknown).</summary>
        long Total { get; }
        /// <summary>The user asked the job to stop.</summary>
        bool CancelRequested { get; }
    }
}
