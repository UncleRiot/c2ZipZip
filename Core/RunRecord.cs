using System.Text.Json.Serialization;

namespace C2ZipZip.Core;

public enum RunType { Full, Incremental }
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
    public long? TotalBytes { get; set; }
    public string Selections { get; set; } = "";
    public string LogFile { get; set; } = "";

    [JsonIgnore]
    public TimeSpan Elapsed => (Ended ?? DateTime.Now) - Started;
    [JsonIgnore]
    public double Rate => Elapsed.TotalSeconds > 0.5 ? Bytes / Elapsed.TotalSeconds : 0;
    /// <summary>Only known if the sources were counted before the run.</summary>
    [JsonIgnore]
    public double? Percent => Status is RunStatus.Success or RunStatus.Warnings ? 100
        : TotalBytes is > 0 ? Math.Min(100, 100.0 * Bytes / TotalBytes.Value) : null;
}

public sealed class HistoryStore(string? folder = null) : JsonStore<List<RunRecord>>("history.json", folder);
