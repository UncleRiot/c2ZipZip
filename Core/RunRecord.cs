using System.Text.Json.Serialization;

namespace C2ZipZip.Core;

public enum RunType { Full, Incremental, Mirror }
public enum RunStatus { Running, Success, Warnings, Failed, Canceled }

/// <summary>One entry of the job history. The files of a run live in the catalog, not here.</summary>
public sealed class RunRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobId { get; set; }
    public string JobName { get; set; } = "";
    public Guid StorageId { get; set; }
    public string StorageName { get; set; } = "";
    public RunType Type { get; set; }
    public Compression Compression { get; set; }
    public RunStatus Status { get; set; }
    public DateTime Started { get; set; }
    public DateTime? Ended { get; set; }
    public long Files { get; set; }
    public long Bytes { get; set; }
    public long WrittenBytes { get; set; }
    /// <summary>With what was taken over from a run that broke off (KeptBytes); Bytes is only the work of this run.</summary>
    public long? TotalBytes { get; set; }
    public long KeptBytes { get; set; }
    public string Selections { get; set; } = "";
    public string LogFile { get; set; } = "";
    /// <summary>Cloud target: the upload is confirmed. Null for other targets.</summary>
    public bool? Uploaded { get; set; }
    /// <summary>A verify run; JobId is then the verify job.</summary>
    public bool Verify { get; set; }
    /// <summary>A restore with its settings, so it can be set up again; JobId is then its own id.</summary>
    public RestoreJob? Restore { get; set; }
    /// <summary>Own name of the job part when it ran; empty: named after the job.</summary>
    public string Name { get; set; } = "";

    /// <summary>Language key of what ran.</summary>
    [JsonIgnore]
    public string TypeKey => Restore is not null ? "JobTypeRestore" : Verify ? "JobTypeVerify" : "JobType" + Type;
    [JsonIgnore]
    public TimeSpan Elapsed => (Ended ?? DateTime.Now) - Started;
    [JsonIgnore]
    public double Rate => Elapsed.TotalSeconds > 0.5 ? Bytes / Elapsed.TotalSeconds : 0;
    /// <summary>Only known if the sources were counted before the run.</summary>
    [JsonIgnore]
    public double? Percent => Status is RunStatus.Success or RunStatus.Warnings ? 100
        : TotalBytes is > 0 ? Math.Min(100, 100.0 * (KeptBytes + Bytes) / TotalBytes.Value) : null;
    /// <summary>At the speed so far; null if it cannot be told.</summary>
    [JsonIgnore]
    public TimeSpan? Remaining => TotalBytes is > 0 && Rate > 0 ? TimeSpan.FromSeconds(Math.Max(0, TotalBytes.Value - KeptBytes - Bytes) / Rate) : null;
}

// ANCHOR UPLOAD_CARRIER: a run that wrote nothing has nothing to upload, so the confirmation of a job
// is that of its last run that did write.
public static class UploadCarrier
{
    public static RunRecord? Of(IEnumerable<RunRecord> history, Guid jobId) =>
        history.LastOrDefault(r => r.JobId == jobId && !r.Verify && r.Restore is null && r.WrittenBytes > 0);
}

// ANCHOR DAY_STATUS: the colour of a day in the calendar is its worst result; what still runs does not count.
public static class DayStatus
{
    public static RunStatus? Of(IEnumerable<RunStatus> results)
    {
        var ended = results.Where(r => r != RunStatus.Running).ToList();
        return ended.Count == 0 ? null : ended.Contains(RunStatus.Failed) ? RunStatus.Failed
            : ended.Any(r => r != RunStatus.Success) ? RunStatus.Warnings : RunStatus.Success;
    }
}

public sealed class HistoryStore(string? folder = null) : JsonStore<List<RunRecord>>("history.json", folder);
