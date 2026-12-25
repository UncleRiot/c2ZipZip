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

/// <summary>A job, or below it its full or incremental part.</summary>
public sealed class JobRow(JobDefinition job, RunType? type, StorageTarget? storage, bool expanded, JobRunner runner, AppSettings settings, UploadTask? upload = null) : Row
{
    public JobDefinition Job => job;
    public RunType? Type => type;
    public StorageTarget? Target => storage;
    public bool IsParent => type is null;
    public string Expander => expanded ? "▾" : "▸";
    public Visibility ExpanderVisibility => IsParent ? Visibility.Visible : Visibility.Hidden;
    public Thickness Indent => new(IsParent ? 0 : 18, 0, 0, 0);
    public string Name => IsParent ? job.Name : $"{job.Name}-{L.Text(type.ToString()!)}";
    public ImageSource Icon => Images.Get(type switch { null => "IconJob", RunType.Full => "IconFull", _ => "IconIncremental" });
    public string Storage => storage?.Name ?? "—";
    public ImageSource? StorageIcon => Images.Symbol(storage);
    public string JobType => L.Text(type is null ? "JobTypeBackup" : "JobType" + type);

    // The parent row speaks for both parts.
    private RunRecord? Run => runner.Last(job.Id, type);
    private bool Running => runner.IsRunning(job.Id) && (IsParent || runner.Current?.Record.Type == type);

    // The job itself also speaks for an upload that is not finished yet.
    private UploadTask? Upload => upload is { Complete: false } && !Running && !runner.IsQueued(job.Id) ? upload : null;

    /// <summary>Drives the row colour; null while waiting or never run.</summary>
    public RunStatus? StatusKey => Running ? RunStatus.Running : runner.IsQueued(job.Id) ? null
        : Upload is { } task ? (task.State is UploadState.Missing or UploadState.Failed ? RunStatus.Failed : RunStatus.Running) : Run?.Status;
    public ImageSource? StatusIcon => runner.IsQueued(job.Id) && !Running ? Images.Get("IconStatusQueued") : Images.Status(StatusKey);
    public string State => Running ? L.Text("JobStateRunning") : runner.IsQueued(job.Id) ? L.Text("JobStateQueued")
        : Upload is { } task ? L.Text("UploadState" + task.State) : IsParent ? "" : L.Text("JobStateReady");
    public string Status =>
        Running && runner.Current!.Record.Percent is { } percent ? $"{L.Text("StatusRunning")} – {percent:0} %"
        : Running ? L.Text("StatusRunning")
        : Upload is { } task ? Texts.Upload(task)
        : Run is { } run ? L.Text("Status" + run.Status) : IsParent ? "" : L.Text("JobStatusNever");
    public string Bytes => Run is { } run ? Ui.Size(run.Bytes) : "";
    public string Started => Run?.Started.ToString("g") ?? "";
    public string Schedule => IsParent ? "" : L.Text("ScheduleNone");
    private DateTime? Backup => runner.LastBackup(job.Id, type);
    public string LastBackup => Backup?.ToString("g") ?? (IsParent ? L.Text("LastBackupNever") : "");
    public DateTime LastBackupTime => Backup ?? DateTime.MinValue;
    // ANCHOR OVERDUE: only the job itself turns red, not its full and incremental rows.
    public bool Overdue => IsParent && settings.OverdueDays > 0 && !Running
        && (Backup is not { } last || DateTime.Now - last > TimeSpan.FromDays(settings.OverdueDays));
    public string Selections => string.Join(", ", job.Rules.Where(r => r.Kind == RuleKind.Include).Select(r => r.Path));
    public string Retention => type is null ? "" : Ui.Keep(type == RunType.Full ? job.Full : job.Incremental);
}

public class HistoryRow(RunRecord record, StorageTarget? target = null) : Row
{
    public RunRecord Record => record;
    public virtual string Name => $"{record.JobName}-{L.Text(record.Type.ToString())}";
    public virtual ImageSource Icon => Images.Get(record.Type == RunType.Full ? "IconFull" : "IconIncremental");
    public string Storage => record.StorageName;
    public ImageSource? StorageIcon => Images.Symbol(target);
    public virtual string JobType => L.Text("JobType" + record.Type);
    public virtual RunStatus StatusKey => record.Status;
    public virtual ImageSource? StatusIcon => Images.Status(record.Status);
    public virtual string Status => L.Text("Status" + record.Status);
    public virtual string Percent => record.Percent is { } percent ? $"{percent:0} %" : "";
    public virtual DateTime Started => record.Started;
    public virtual DateTime Sort => record.Ended ?? DateTime.MaxValue;
    public virtual string StartText => record.Started.ToString("g");
    public virtual string EndText => record.Ended?.ToString("g") ?? "";
    public virtual string Elapsed => record.Elapsed.ToString(@"hh\:mm\:ss");
    public virtual string Bytes => Ui.Size(record.Bytes);
    public virtual string Rate => record.Rate > 0 ? Ui.Size((long)record.Rate) + "/s" : "";
    public virtual string Selections => record.Selections;
    public virtual string Method => L.Text("Compression" + record.Compression);
}

/// <summary>Below a job: what rcloneWinLE is still uploading. Same columns as <see cref="JobRow"/>.</summary>
public sealed class UploadRow(UploadTask task, StorageTarget? storage) : Row
{
    public UploadTask Task => task;
    public string Expander => "";
    public Visibility ExpanderVisibility => Visibility.Hidden;
    public Thickness Indent => new(18, 0, 0, 0);
    public string Name => $"{task.JobName} – {L.Text("Upload")}";
    public ImageSource Icon => Images.Get(task.State == UploadState.Missing ? "IconCloudError" : "IconCloudUpload");
    public string Storage => task.StorageName;
    public ImageSource? StorageIcon => Images.Symbol(storage);
    public string JobType => L.Text("Upload");
    public string State => L.Text("UploadState" + task.State);
    public RunStatus StatusKey => task.State is UploadState.Missing or UploadState.Failed ? RunStatus.Failed : RunStatus.Running;
    public ImageSource? StatusIcon => Images.Status(StatusKey);
    public string Status => Texts.Upload(task);
    public string Bytes => Ui.Size(task.DoneBytes);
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
    public override string Name => $"{task.JobName} – {L.Text("Upload")}";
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
            var rates = runner.History.Where(r => r.StorageId == target.Id && r.Status != RunStatus.Running && r.Rate > 0).Select(r => r.Rate).ToList();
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

public sealed class SetRow(BackupSet set) : Row
{
    public BackupSet Set => set;
    public ImageSource Icon => Images.Get(set.Type == RunType.Full ? "IconFull" : "IconIncremental");
    public string Job => set.JobName;
    public string Method => L.Text("JobType" + set.Type) + (set.IsComplete ? "" : $" ({L.Text("Incomplete")})");
    public DateTime Started => set.Started;
    public string StartText => set.Started.ToString("g");
    public DateTime Expires => set.Expires ?? DateTime.MaxValue;
    public bool IsExpired => set.IsExpired(DateTime.Now);
    public string ExpiryText => set.Expires is not { } date ? "—" : IsExpired ? L.Text("Expired") : date.ToString("g");
    public long Bytes => set.Size;
    public string Size => Ui.Size(set.Size);
    public double Factor => set.Factor ?? 0;
    public string FactorText => set.Factor is { } factor ? Format.Factor(factor) : "—";
}

// ANCHOR SYNC_TEXT: what rcloneWinLE reports, in words; used for the symbol hint and the live window.
internal static class Texts
{
    public static string Upload(UploadTask task)
    {
        string text = L.Text("UploadState" + task.State);
        if (task.State == UploadState.Missing) return $"{text}: {task.MissingFiles:N0}";
        if (task.Complete) return text;
        if (task.Running) return $"{text} – {L.Text("UploadSoFar", Ui.Size(task.DoneBytes), Ui.Size(task.TotalBytes))}";
        return $"{text} – {task.Percent} %"
            + (task.BytesPerSecond is > 0 and var rate ? " · " + Ui.Size(rate) + "/s" : "");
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
