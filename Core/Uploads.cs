using System.Net;
using System.Text;
using System.Text.Json.Serialization;

namespace C2ZipZip.Core;

public enum UploadState { Waiting, Uploading, Verifying, Failed, Missing, Done }
public enum UploadEventKind { Started, Uploaded, Failed, Missing }

public sealed record UploadEvent(DateTimeOffset? At, UploadEventKind Kind, string Path);

/// <summary>One file of a run on its way into the cloud. Path: from the drive root, with '/'.</summary>
public sealed class UploadFile
{
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public bool Finished { get; set; }
    /// <summary>Null if finished while nobody can tell the time.</summary>
    public DateTimeOffset? FinishedAt { get; set; }
    public bool Missing { get; set; }
    [JsonIgnore]
    public bool Failed { get; set; }
    [JsonIgnore]
    public bool Verifying { get; set; }
    [JsonIgnore]
    public bool Active { get; set; }
    [JsonIgnore]
    public int? Percent { get; set; }
}

// ANCHOR UPLOAD_TASK: what rclone still has to upload after a run, matched against the status of
// rcloneWinLE. A file counts as uploaded only while the drive answers and no longer lists it.
public sealed class UploadTask
{
    public const int MaxEvents = 500;
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(30), ClockSlack = TimeSpan.FromMinutes(1);

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public Guid JobId { get; set; }
    public string JobName { get; set; } = "";
    public Guid StorageId { get; set; }
    public string StorageName { get; set; } = "";
    /// <summary>Drive letter with colon.</summary>
    public string Mount { get; set; } = "";
    /// <summary>The run folder, from the drive root with '/'.</summary>
    public string Folder { get; set; } = "";
    public DateTimeOffset Started { get; set; }
    public DateTimeOffset? Ended { get; set; }
    public bool Complete { get; set; }
    /// <summary>The backup is still writing; more files may follow.</summary>
    public bool Running { get; set; }
    /// <summary>When the backup stopped writing; null while it runs.</summary>
    public DateTimeOffset? Written { get; set; }
    public List<UploadFile> Files { get; set; } = [];
    public List<UploadEvent> Events { get; set; } = [];
    /// <summary>Kept when the finished files are dropped from <see cref="Files"/>.</summary>
    public int TotalFiles { get; set; }
    public long TotalBytes { get; set; }

    [JsonIgnore]
    public bool Connected { get; set; }
    [JsonIgnore]
    public long? BytesPerSecond { get; set; }

    [JsonIgnore]
    public int OpenFiles => Files.Count(f => !f.Finished);
    [JsonIgnore]
    public int MissingFiles => Files.Count(f => f.Missing);
    [JsonIgnore]
    public long DoneBytes => Complete ? TotalBytes
        : TotalBytes - Files.Where(f => !f.Finished).Sum(f => f.Size - f.Size * (f.Percent ?? 0) / 100);
    [JsonIgnore]
    public int Percent => TotalBytes > 0 ? (int)Math.Clamp(100 * DoneBytes / TotalBytes, 0, 100) : Complete ? 100 : 0;
    [JsonIgnore]
    public UploadState State => Complete ? UploadState.Done
        : MissingFiles > 0 ? UploadState.Missing
        : !Connected ? UploadState.Waiting
        : Files.Any(f => f.Failed) ? UploadState.Failed
        : Files.Any(f => !f.Finished && !f.Verifying) ? UploadState.Uploading : UploadState.Verifying;

    /// <summary>A task for the folder a run writes into; null if that is not on a drive letter.</summary>
    public static UploadTask? For(RunRecord run, string folder)
    {
        string? root = System.IO.Path.GetPathRoot(folder);
        if (root is not { Length: >= 2 } || root[1] != ':') return null;
        return new UploadTask
        {
            RunId = run.Id, JobId = run.JobId, JobName = run.JobName, StorageId = run.StorageId, StorageName = run.StorageName,
            Mount = root[..2], Folder = folder[root.Length..].Replace('\\', '/').Trim('/'), Started = run.Started, Running = true,
        };
    }

    /// <summary>The files in the run folder with their sizes. Safe to call on a worker thread.</summary>
    public List<(string Path, long Size)> Scan()
    {
        string folder = Mount + '\\' + Folder.Replace('/', '\\');
        if (!Directory.Exists(folder)) return [];
        return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => (f.FullName[(Mount.Length + 1)..].Replace('\\', '/'), f.Length)).ToList();
    }

    public void Add(IReadOnlyList<(string Path, long Size)> found)
    {
        var known = Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        foreach (var (path, size) in found)
            if (!known.TryGetValue(path, out var file)) Files.Add(new UploadFile { Path = path, Size = size });
            else if (!file.Finished) file.Size = size;
        TotalFiles = Files.Count;
        TotalBytes = Files.Sum(f => f.Size);
    }

    /// <returns>True if something worth saving changed.</returns>
    public bool Update(FeedMessage? message, DateTimeOffset now)
    {
        if (Complete) return false;
        var drive = message?.Drives.FirstOrDefault(d => d.Mount.Equals(Mount, StringComparison.OrdinalIgnoreCase));
        Connected = drive is { Connected: true, Known: true };
        BytesPerSecond = Connected ? drive!.BytesPerSecond : null;
        if (drive is null) return false;

        var pending = new Dictionary<string, FeedUpload>(StringComparer.OrdinalIgnoreCase);
        foreach (var upload in drive.Uploads) pending.TryAdd(upload.Path, upload);
        var done = new Dictionary<string, FeedDone>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in (drive.Done ?? []).Where(d => d.At >= Started - ClockSlack)) done[entry.Path] = entry;

        bool changed = false;
        foreach (var file in Files.Where(f => !f.Finished))
        {
            done.TryGetValue(file.Path, out var log);
            if (pending.TryGetValue(file.Path, out var open))
            {
                if (open.Phase == "active" && !file.Active) changed |= Add(now, UploadEventKind.Started, file.Path);
                if (open.Phase == "failed" && !file.Failed) changed |= Add(log?.At ?? now, UploadEventKind.Failed, file.Path);
                if (open.Phase == "missing" && !file.Missing) changed |= Add(now, UploadEventKind.Missing, file.Path);
                file.Active = open.Phase == "active";
                file.Failed = open.Phase == "failed";
                file.Verifying = open.Phase == "verify";
                file.Missing = open.Phase == "missing";
                file.Percent = file.Active ? open.Percent : file.Verifying ? 100 : null;
                continue;
            }
            // Not listed: finished if the drive can say so. Right after the run it may not be queued yet.
            if (Running ? log is not { Ok: true } : !Connected || drive.Truncated || (log is not { Ok: true } && now - (Written ?? Started) < Settle)) continue;
            file.Finished = true;
            file.FinishedAt = log is { Ok: true } ? log.At : null;
            file.Active = file.Failed = file.Verifying = file.Missing = false;
            file.Percent = null;
            Add(file.FinishedAt, UploadEventKind.Uploaded, file.Path);
            changed = true;
        }
        if (!Running && Files.All(f => f.Finished))
        {
            // An unknown time among them makes the end unknown.
            Ended = Files.All(f => f.FinishedAt is not null) ? Files.Max(f => f.FinishedAt) : null;
            Complete = true;
            Files = [];
            changed = true;
        }
        return changed;
    }

    /// <summary>A path without the run folder in front of it.</summary>
    public string Short(string path) =>
        Folder.Length > 0 && path.StartsWith(Folder + "/", StringComparison.OrdinalIgnoreCase) ? path[(Folder.Length + 1)..] : path;

    private bool Add(DateTimeOffset? at, UploadEventKind kind, string path)
    {
        Events.Add(new(at, kind, path));
        if (Events.Count > MaxEvents) Events.RemoveRange(0, Events.Count - MaxEvents);
        return true;
    }

    /// <summary>Appends the upload to the log of its run.</summary>
    public void AppendTo(string logFile)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder($"<h2>{E(L.Text("LogUpload"))}</h2>\n<table>\n");
        void Row(string key, string value) => html.Append($"<tr><td>{E(L.Text(key))}</td><td>{E(value)}</td></tr>\n");
        Row("ColumnStartTime", Started.LocalDateTime.ToString("G"));
        Row("ColumnEndTime", Ended?.LocalDateTime.ToString("G") ?? L.Text("UploadTimeUnknown"));
        Row("LogDuration", Ended is { } end ? Format.Duration(end > Started ? end - Started : TimeSpan.Zero) : L.Text("UploadTimeUnknown"));
        Row("LogUploadFiles", TotalFiles.ToString("N0"));
        Row("LogUploadBytes", Format.Size(TotalBytes));
        html.Append("</table>\n");
        var missing = Files.Where(f => f.Missing).ToList();
        if (missing.Count > 0)
        {
            html.Append($"<p class=\"Error\">{E(L.Text("LogUploadMissing", missing.Count))}</p>\n<ul>\n");
            foreach (var file in missing) html.Append($"<li class=\"Error\">{E(file.Path)}</li>\n");
            html.Append("</ul>\n");
        }
        File.AppendAllText(logFile, html.ToString());
    }
}

public sealed class UploadStore(string? folder = null) : JsonStore<List<UploadTask>>("uploads.json", folder);
