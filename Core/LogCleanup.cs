namespace C2ZipZip.Core;

// ANCHOR LOG_CLEANUP: old history entries and their logs. The newest entry and the newest successful one of each
// part of a job stay, because the job list takes its state and date from them.
public static class LogCleanup
{
    public static List<RunRecord> Expired(IReadOnlyList<RunRecord> history, int days, DateTime now)
    {
        if (days <= 0) return [];
        var stay = history.GroupBy(r => (r.JobId, r.Type, r.Verify))
            .SelectMany(part => new[] { part.Last(), part.LastOrDefault(r => r.Status is RunStatus.Success or RunStatus.Warnings) })
            .ToHashSet();
        return history.Where(r => r.Status != RunStatus.Running && r.Started < now.AddDays(-days) && !stay.Contains(r)).ToList();
    }
}
