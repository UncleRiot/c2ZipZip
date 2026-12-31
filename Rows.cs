using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

internal static class Images
{
    public static ImageSource Get(string key) => (ImageSource)Application.Current.FindResource(key);
    public static ImageSource? Status(RunStatus? status) => status is null ? null : Get("IconStatus" + status);
    public static ImageSource Symbol(StorageSymbol symbol) => Get(symbol switch { StorageSymbol.Disk => "IconDrive", StorageSymbol.Cloud => "IconCloud", _ => "IconFolder" });
    public static ImageSource? Symbol(StorageTarget? storage) => storage is null ? null : Symbol(storage.ShownSymbol());
    public static ImageSource Symbol(StorageTarget storage, SyncState state) =>
        storage.ShownSymbol() == StorageSymbol.Cloud && state != SyncState.None ? Get("IconCloud" + state) : Symbol(storage.ShownSymbol());
}

/// <summary>Row whose values are read live; Refresh() updates the list without rebuilding it.</summary>
public abstract class Row : INotifyPropertyChanged
{
    public void Refresh() => PropertyChanged?.Invoke(this, new(string.Empty));
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>A job, or below it its full, incremental or mirror part.</summary>
public sealed class JobRow(JobDefinition job, RunType? type, StorageTarget? storage, bool expanded, JobRunner runner, AppSettings settings, UploadTask? upload = null,
    Func<(RunStatus Status, string Text)?>? gate = null) : Row
{
    // ANCHOR GREEN_GATE: the job itself is green only with a confirmed upload and a passed verify.
    private (RunStatus Status, string Text)? Gate => !Running && !runner.IsQueued(job.Id) && Upload is null ? gate?.Invoke() : null;

    public JobDefinition Job => job;
    public RunType? Type => type;
    public StorageTarget? Target => storage;
    public bool IsParent => type is null;
    public string Expander => expanded ? "▾" : "▸";
    public Visibility ExpanderVisibility => IsParent ? Visibility.Visible : Visibility.Hidden;
    public Thickness Indent => new(IsParent ? 0 : 18, 0, 0, 0);
    public string Name => type is { } part ? job.PartName(part) : job.Name;
    public ImageSource Icon => Images.Get(type switch { null => "IconJob", RunType.Incremental => "IconIncremental", _ => "IconFull" });
    public string Storage => storage?.Name ?? "—";
    public ImageSource? StorageIcon => Images.Symbol(storage);
    // The job itself says what kind of backup it makes; one compressed part is enough to count as compressed.
    public string JobType => L.Text(type is not null ? "JobType" + type
        : job.Mirror ? "JobTypeMirrorJob"
        : job.Full.Compression != Compression.Off || job.Incremental.Compression != Compression.Off ? "JobTypeCompressed"
        : "JobTypeBackup");

    // The parent row speaks for both parts.
    private RunRecord? Run => runner.Last(job.Id, type);
    private bool Running => runner.IsRunning(job.Id) && (IsParent || runner.Current?.Record.Type == type);

    // The job itself also speaks for an upload that is not finished yet.
    private UploadTask? Upload => upload is { Complete: false } && !Running && !runner.IsQueued(job.Id) ? upload : null;

    /// <summary>Drives the row colour; null while waiting or never run.</summary>
    public RunStatus? StatusKey => Running ? RunStatus.Running : runner.IsQueued(job.Id) ? null
        : Upload is { } task ? (task.State is UploadState.Missing or UploadState.Failed ? RunStatus.Failed : RunStatus.Running) : Gate?.Status ?? Run?.Status;
    public ImageSource? StatusIcon => runner.IsQueued(job.Id) && !Running ? Images.Get("IconStatusQueued") : Images.Status(StatusKey);
    public string State => Running ? L.Text("JobStateRunning") : runner.IsQueued(job.Id) ? L.Text("JobStateQueued")
        : Upload is { } task ? L.Text("UploadState" + task.State) : IsParent ? "" : L.Text("JobStateReady");
    public string Status =>
        Running ? L.Text("StatusRunning")
        : Upload is { } task ? Texts.UploadStatus(task)
        : Gate is { } open ? open.Text : Run is { } run ? L.Text("Status" + run.Status) : IsParent ? "" : L.Text("JobStatusNever");
    public string Rate => Running ? Texts.Speed(runner.Current!.Record.Rate) : Upload is { } task ? Texts.Speed(task.BytesPerSecond) : "";
    // ANCHOR ROW_PROGRESS: what is done, how far that is, and the whole; all but the whole only while something runs.
    public string Processed => Running ? Ui.Size(runner.Current!.Record.Bytes) : Upload is { } task ? Ui.Size(task.DoneBytes) : "";
    public string Percent => Running ? runner.Current!.Record.Percent is { } percent ? $"{percent:0} %" : ""
        : Upload is { Running: false } task ? $"{task.Percent} %" : "";
    public string Bytes => Running ? runner.Current!.Record.TotalBytes is { } total ? Ui.Size(total) : ""
        : Upload is { } task ? Ui.Size(task.TotalBytes) : Run is { } run ? Ui.Size(run.Bytes) : "";
    public string Started => Run?.Started.ToString("g") ?? "";
    public string Schedule => IsParent ? "" : L.Text("ScheduleNone");
    private DateTime? Backup => runner.LastBackup(job.Id, type);
    public string LastBackup => Backup?.ToString("g") ?? (IsParent ? L.Text("LastBackupNever") : "");
    public DateTime LastBackupTime => Backup ?? DateTime.MinValue;
    // ANCHOR OVERDUE: only the job itself turns red, not its full and incremental rows.
    public bool Overdue => IsParent && settings.OverdueDays > 0 && !Running
        && (Backup is not { } last || DateTime.Now - last > TimeSpan.FromDays(settings.OverdueDays));
    public string Selections => string.Join(", ", job.Rules.Where(r => r.Kind == RuleKind.Include).Select(r => r.Path));
    public string Retention => type switch { null => "", RunType.Mirror => Texts.Versions(job), { } part => Ui.Keep(job.StageOf(part)) };
}

public class HistoryRow(RunRecord record, StorageTarget? target = null) : Row
{
    public RunRecord Record => record;
    public virtual string Name => record.Verify ? record.JobName : record.Name.Length > 0 ? record.Name : JobDefinition.AutoPartName(record.JobName, record.Type);
    public virtual ImageSource Icon => Images.Get(record.Restore is not null ? "IconRestore" : record.Verify ? "IconVerify" : record.Type == RunType.Incremental ? "IconIncremental" : "IconFull");
    public string Storage => record.StorageName;
    public ImageSource? StorageIcon => Images.Symbol(target);
    public virtual string JobType => L.Text(record.TypeKey);
    public virtual RunStatus StatusKey => record.Status;
    public virtual ImageSource? StatusIcon => Images.Status(record.Status);
    public virtual string Status => L.Text((record.Verify ? "VerifyRecord" : "Status") + record.Status);
    public virtual string Percent => !record.Verify && record.Percent is { } percent ? $"{percent:0} %" : "";
    public virtual DateTime Started => record.Started;
    public virtual DateTime Sort => record.Ended ?? DateTime.MaxValue;
    public virtual string StartText => record.Started.ToString("g");
    public virtual string EndText => record.Ended?.ToString("g") ?? "";
    public virtual string Elapsed => record.Elapsed.ToString(@"hh\:mm\:ss");
    public virtual string Bytes => Ui.Size(record.Bytes);
    public virtual string Rate => record.Rate > 0 ? Ui.Size((long)record.Rate) + "/s" : "";
    public virtual string Selections => record.Selections;
    public virtual string Method => record.Verify || record.Restore is not null ? "" : L.Text("Compression" + record.Compression);
}

/// <summary>A restore on hold, waiting or running. Same columns as <see cref="JobRow"/>.</summary>
public sealed class RestoreRow(RestoreJob restore, StorageTarget? storage, JobRunner runner) : Row
{
    private RunRecord? Live => runner.IsRunning(restore.Id) ? runner.Current?.Record : null;

    public RestoreJob Restore => restore;
    public StorageTarget? Target => storage;
    public string Expander => "";
    public Visibility ExpanderVisibility => Visibility.Hidden;
    public Thickness Indent => new(0);
    public string Name => restore.Name;
    public ImageSource Icon => Images.Get("IconRestore");
    public string Storage => storage?.Name ?? "—";
    public ImageSource? StorageIcon => Images.Symbol(storage);
    public string JobType => L.Text("JobTypeRestore");
    public string State => L.Text(Live is not null ? "JobStateRunning" : runner.IsQueued(restore.Id) ? "JobStateQueued" : "JobStateHeld");
    public RunStatus? StatusKey => Live is not null ? RunStatus.Running : null;
    public ImageSource? StatusIcon => Live is not null ? Images.Status(RunStatus.Running) : Images.Get(runner.IsQueued(restore.Id) ? "IconStatusQueued" : "IconStatusHeld");
    public string Status => Live is not null ? L.Text("StatusRunning") : State;
    public string Processed => Live is { } live ? Ui.Size(live.Bytes) : "";
    public string Percent => Live?.Percent is { } percent ? $"{percent:0} %" : "";
    public string Rate => Live is { } live ? Texts.Speed(live.Rate) : "";
    public string Bytes => Live?.TotalBytes is { } total ? Ui.Size(total) : "";
    public string Started => Live?.Started.ToString("g") ?? "";
    public string Schedule => L.Text("ScheduleNone");
    public string Selections => restore.Selections();
    public string Retention => "";
    public string LastBackup => "";
    public DateTime LastBackupTime => DateTime.MinValue;
    public bool Overdue => false;
}

/// <summary>Below a job: a verify job. Same columns as <see cref="JobRow"/>.</summary>
public sealed class VerifyRow(VerifyJob verify, VerifyState state, StorageTarget? storage, Func<VerifyLive?> live) : Row
{
    public VerifyJob Verify => verify;
    public string Expander => "";
    public Visibility ExpanderVisibility => Visibility.Hidden;
    public Thickness Indent => new(18, 0, 0, 0);
    public string Name => verify.Name;
    public ImageSource Icon => Images.Get("IconVerify");
    public string Storage => storage?.Name ?? "—";
    public ImageSource? StorageIcon => Images.Symbol(storage);
    public string JobType => L.Text("JobTypeVerify");
    public string State => L.Text(live() is not null ? "JobStateRunning" : state.Status == VerifyStatus.Pending ? "JobStateQueued" : "JobStateReady");
    public RunStatus? StatusKey => live() is not null ? RunStatus.Running : state.Status switch
    {
        VerifyStatus.Passed => RunStatus.Success, VerifyStatus.Failed => RunStatus.Failed, VerifyStatus.Unchecked => RunStatus.Warnings, _ => null
    };
    public ImageSource? StatusIcon => live() is null && state.Status == VerifyStatus.Pending ? Images.Get("IconStatusQueued") : Images.Status(StatusKey);
    public string Status => live() is not null ? L.Text("StatusRunning") : L.Text("VerifyStatus" + state.Status);
    public string Processed => live() is { } running ? Ui.Size(running.DoneBytes) : "";
    public string Percent => live() is { } running ? $"{running.Percent} %" : "";
    public string Rate => "";
    public string Bytes => live() is { } running ? Ui.Size(running.TotalBytes) : "";
    public string Started => state.At?.ToString("g") ?? "";
    public string Schedule => verify.AfterBackup ? L.Text("VerifyAfterBackup") : L.Text("ScheduleNone");
    public string Selections => "";
    public string Retention => "";
    public string LastBackup => "";
    public DateTime LastBackupTime => DateTime.MinValue;
    public bool Overdue => false;
}

/// <summary>Below a job: what rcloneWinLE is still uploading. Same columns as <see cref="JobRow"/>.</summary>
public sealed class UploadRow(UploadTask task, StorageTarget? storage, string name) : Row
{
    public UploadTask Task => task;
    public string Expander => "";
    public Visibility ExpanderVisibility => Visibility.Hidden;
    public Thickness Indent => new(18, 0, 0, 0);
    public string Name => name;
    public ImageSource Icon => Images.Get(task.State == UploadState.Missing ? "IconCloudError" : "IconCloudUpload");
    public string Storage => task.StorageName;
    public ImageSource? StorageIcon => Images.Symbol(storage);
    public string JobType => L.Text("Upload");
    public string State => L.Text("UploadState" + task.State);
    public RunStatus StatusKey => task.State is UploadState.Missing or UploadState.Failed ? RunStatus.Failed : RunStatus.Running;
    public ImageSource? StatusIcon => Images.Status(StatusKey);
    public string Status => Texts.UploadStatus(task);
    public string Processed => Ui.Size(task.DoneBytes);
    public string Percent => task.Running ? "" : $"{task.Percent} %";
    public string Rate => Texts.Speed(task.BytesPerSecond);
    public string Bytes => Ui.Size(task.TotalBytes);
    public string Started => task.Started.LocalDateTime.ToString("g");
    public string Schedule => "";
    public string Selections => "";
    public string Retention => "";
    public string LastBackup => "";
    public DateTime LastBackupTime => DateTime.MinValue;
    public bool Overdue => false;
}

public sealed class UploadHistoryRow(UploadTask task, RunRecord? run, StorageTarget? target) : HistoryRow(run ?? new RunRecord(), target)
{
    public UploadTask Task => task;
    private DateTimeOffset? Ended => task.Ended;
    public override string Name => task.Name.Length > 0 ? task.Name : JobDefinition.AutoUploadName(task.JobName);
    public override ImageSource Icon => Images.Get("IconCloudIdle");
    public override string JobType => L.Text("Upload");
    public override RunStatus StatusKey => RunStatus.Success;
    public override ImageSource? StatusIcon => Images.Status(RunStatus.Success);
    public override string Status => L.Text("UploadStateDone");
    public override string Percent => "100 %";
    public override DateTime Started => task.Started.LocalDateTime;
    public override DateTime Sort => (Ended ?? task.Started).LocalDateTime;
    public override string StartText => task.Started.LocalDateTime.ToString("g");
    public override string EndText => Ended?.LocalDateTime.ToString("g") ?? L.Text("UploadTimeUnknown");
    public override string Elapsed => Ended is { } end && end > task.Started ? (end - task.Started).ToString(@"hh\:mm\:ss") : "";
    public override string Bytes => Ui.Size(task.TotalBytes);
    public override string Rate => Ended is { } end && (end - task.Started).TotalSeconds > 0.5 ? Ui.Size((long)(task.TotalBytes / (end - task.Started).TotalSeconds)) + "/s" : "";
    public override string Selections => "";
    public override string Method => "";
}

public sealed class StorageRow(StorageTarget target, JobRunner runner) : Row
{
    private StorageStatus? _status;
    public StorageTarget Target => target;
    public string Name => target.Name;
    public ImageSource Icon => Images.Symbol(target, _sync.State);

    private StorageSync _sync = StorageSync.Unknown;
    public string? SyncText => _sync.IsKnown ? Texts.Sync(_sync) : null;
    public StorageSync Sync
    {
        set
        {
            if (value == _sync) return;
            _sync = value;
            Refresh();
        }
    }
    public string Type => L.Text("Storage" + target.ShownSymbol());
    public string State => _status is null ? "…" : L.Text("State" + _status.State);
    private bool HasSize => _status is { Free: not null, Total: > 0 };
    public double Used => HasSize ? 1 - (double)_status!.Free!.Value / _status.Total!.Value : 0;
    public string Capacity => _status is null ? "" : HasSize
        ? L.Text("CapacityText", Ui.Size(_status.Total!.Value - _status.Free!.Value), Ui.Size(_status.Total.Value))
        : L.Text("CapacityUnknown");
    public string ActiveJob => runner.Current is { } run && run.Record.StorageId == target.Id ? run.Record.JobName : "";

    public string AverageRate
    {
        get
        {
            var rates = runner.History.Where(r => !r.Verify && r.Restore is null && r.StorageId == target.Id && r.Status != RunStatus.Running && r.Rate > 0).Select(r => r.Rate).ToList();
            return rates.Count == 0 ? "" : Ui.Size((long)rates.Average()) + "/s";
        }
    }

    public StorageStatus Status
    {
        set
        {
            _status = value;
            Refresh();
        }
    }
}

/// <summary>One day of a job in the week view; Tone names the brush of its worst run.</summary>
public sealed record WeekDay(Guid JobId, DateTime Date, string? Tone, string Tip, bool IsToday, bool IsSelected, bool Narrow, bool Bar, bool WeekStart);

public sealed class WeekRow(JobDefinition job, IReadOnlyList<WeekDay> days) : Row
{
    public JobDefinition Job => job;
    public string Name => job.Name;
    public IReadOnlyList<WeekDay> Days => days;
    public bool Bars => days.Count > 0 && days[0].Bar;
}

public sealed class SetRow(BackupSet set) : Row
{
    public BackupSet Set => set;
    public ImageSource Icon => Images.Get(set.Type == RunType.Incremental ? "IconIncremental" : "IconFull");
    public string Job => set.JobName;
    public string Method => L.Text("JobType" + set.Type) + (set.IsComplete ? "" : $" ({L.Text("Incomplete")})");
    public DateTime Started => set.Started;
    public string StartText => set.Started.ToString("g");
    public DateTime Expires => set.Expires ?? DateTime.MaxValue;
    public bool IsExpired => set.IsExpired(DateTime.Now);
    public bool IsProtected => set.Protected;
    public string CommentText => !set.Protected ? set.Comment : set.Comment.Length == 0 ? L.Text("SetKept") : $"{L.Text("SetKept")} · {set.Comment}";
    public string ExpiryText => set.Expires is not { } date ? "—" : IsExpired ? L.Text("Expired") : date.ToString("g");
    public long Bytes => set.Size;
    public string Size => Ui.Size(set.Size);
    public double Factor => set.Factor ?? 0;
    public string FactorText => set.Factor is { } factor ? Format.Factor(factor) : "—";
}

// ANCHOR SYNC_TEXT: what rcloneWinLE reports, in words; used for the symbol hint and the live window.
internal static class Texts
{
    /// <summary>How long a mirror keeps overwritten files.</summary>
    public static string Versions(JobDefinition job)
    {
        var limits = new List<string>();
        if (job.VersionDays > 0) limits.Add(L.Text("VersionsKeep", job.VersionDays));
        if (job.VersionCount > 0) limits.Add(L.Text("VersionsMax", job.VersionCount));
        return limits.Count > 0 ? string.Join(", ", limits) : L.Text("VersionsUnlimited");
    }

    // ANCHOR ROW_STATUS: a status cell names the state only; amounts, percent and speed have their own columns.
    public static string UploadStatus(UploadTask task) => task.State == UploadState.Missing
        ? $"{L.Text("UploadState" + task.State)}: {task.MissingFiles:N0}" : L.Text("UploadState" + task.State);

    public static string Speed(double? bytes) => bytes is > 0 and var rate ? Ui.Size((long)rate) + "/s" : "";

    public static string Upload(UploadTask task)
    {
        string text = L.Text("UploadState" + task.State);
        if (task.State == UploadState.Missing) return $"{text}: {task.MissingFiles:N0}";
        if (task.Complete) return text;
        if (task.Running) return $"{text} – {L.Text("UploadSoFar", Ui.Size(task.DoneBytes), Ui.Size(task.TotalBytes))}";
        return $"{text} – {task.Percent} %"
            + (task.BytesPerSecond is > 0 and var rate ? " · " + Ui.Size(rate) + "/s" : "");
    }

    public static string Verify(DateTime at, VerifyLine line) =>
        $"{at:T}  {line.Item.Folder}\\{line.Item.Name.Replace('/', '\\')}  ·  {Ui.Size(line.Item.Size)}  ·  {L.Text("VerifyResult" + line.Result)}"
        + line.Error switch
        {
            null => "",
            "needsUpdate" or "cache" or "noRclone" or "unreachable" or "notConnected" or "offline" or "rclone" or "download" => $" ({L.Text("VerifyError_" + line.Error)})",
            var other => $" ({other})",
        }
        + Steps(line);

    // What each chosen level found, so the result can be followed.
    private static string Steps(VerifyLine line)
    {
        var steps = new (string Name, string? Outcome)[] { ("StepHash", line.HashStep), ("StepCache", line.CacheStep), ("StepDownload", line.DownloadStep) }
            .Where(s => s.Outcome is not null).Select(s => $"{L.Text(s.Name)}: {L.Text("Step_" + s.Outcome)}").ToList();
        return steps.Count == 0 ? "" : $"  [{string.Join(" · ", steps)}]";
    }

    public static string Sync(StorageSync sync)
    {
        var parts = new List<string>();
        if (sync.State == SyncState.Mounting) parts.Add(L.Text("SyncMounting"));
        else if (sync.State == SyncState.Error) { if (sync.Failed > 0) parts.Add(L.Text("SyncFailed", sync.Failed)); else if (sync.Missing == 0) parts.Add(L.Text("SyncError")); }
        if (sync.Missing > 0) parts.Add(L.Text("SyncMissing", sync.Missing, sync.MissingNames));
        if (sync.Open > 0) parts.Add(L.Text("SyncOpen", sync.Open));
        if (sync.Verifying > 0) parts.Add(L.Text("SyncVerifying", sync.Verifying));
        if (sync.Percent is { } percent) parts.Add($"{percent} %");
        if (sync.BytesPerSecond is > 0 and var rate) parts.Add(Ui.Size(rate) + "/s");
        if (parts.Count == 0) parts.Add(L.Text(sync.State switch
        {
            SyncState.Idle => sync.Verifies ? "SyncChecked" : "SyncIdle", SyncState.Download => "SyncDownload", SyncState.Upload => "SyncRunning", _ => "SyncUnknown"
        }));
        if (sync.NoResume) parts.Add(L.Text("SyncNoResume"));
        return "rcloneWinLE: " + string.Join(" · ", parts);
    }
}
