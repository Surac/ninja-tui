// What a progress bar reads from a running job. The program's own job object implements it (ninja: Xasm.Work.Progress).
namespace NjTui {

    /// <summary>A job's progress as the text UI shows it.</summary>
    public interface IJobProgress {
        string Phase { get; }           // what the job does now
        long Done { get; }              // units done in the current phase
        long Total { get; }             // units of the current phase (0: unknown)
        bool CancelRequested { get; }   // the user asked the job to stop
    }
}
