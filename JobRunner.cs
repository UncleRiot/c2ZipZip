using C2ZipZip.Core;

namespace C2ZipZip;

public sealed class ActiveRun(RunRecord record, RunRecord result, CancellationTokenSource cancel)
{
    public RunRecord Record => record;
    public RunContext Context { get; } = new(cancel.Token);
    public void Cancel() => cancel.Cancel();

    /// <summary>Copies the live values into the history entry shown in the lists.</summary>
    public void Sync()
    {
        record.Type = result.Type;
        record.Compression = result.Compression;
        record.Files = Context.Progress.Files;
        record.Bytes = Context.Progress.Bytes;
        record.TotalBytes = Context.Progress.TotalBytes;
        record.KeptBytes = Context.Progress.KeptBytes;
    }
}

// ANCHOR JOB_RUNNER: one job at a time, further ones wait. Owns the history. UI thread only.
public sealed class JobRunner
{
    // Either a backup of the job or a restore; both wait in the same queue, so they never touch a set together.
    private sealed record Request(Guid Id, StorageTarget Storage, JobDefinition? Job = null, RunType Type = default, bool KeepIncremental = false, RestoreJob? Restore = null, bool Cloud = false);

    private readonly HistoryStore _store;
    private readonly AppSettings _settings;
    private readonly string _catalogFolder;
    private readonly AppFolders _folders;
    private readonly List<Request> _queue = [];
    private Request? _running;
    private Task _worker = Task.CompletedTask;

    public JobRunner(HistoryStore store, AppSettings settings, AppFolders folders)
    {
        _store = store;
        _settings = settings;
        _folders = folders;
        _catalogFolder = AppFolders.Resolve(folders.Catalog);
        LogFolder = AppFolders.Resolve(folders.Logs);
        History = store.Load(out _);
        // Entries still "running" belong to a run that ended with the program.
        foreach (var record in History.Where(r => r.Status == RunStatus.Running).ToList())
        {
            record.Status = RunStatus.Failed;
            record.Ended = record.Started;
            WriteLog(record, new RunProgress(), [new(MessageKind.Error, L.Text("LogInterrupted"))]);
            Save();
        }
        Prune();
    }

    /// <summary>Removes what is older than the logs are kept.</summary>
    public void Prune()
    {
        var old = LogCleanup.Expired(History, _settings.LogDays, DateTime.Now);
        if (old.Count == 0) return;
        foreach (var record in old)
        {
            History.Remove(record);
            try { if (record.LogFile.Length > 0) File.Delete(LogPath(record)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Save();
    }

    public List<RunRecord> History { get; }
    public string LogFolder { get; }

    // Old entries hold a full path to a place that may have moved.
    public string LogPath(RunRecord record) => Path.Combine(LogFolder, Path.GetFileName(record.LogFile));

    public ActiveRun? Current { get; private set; }
    public bool IsBusy => _running is not null;
    public string? SaveError { get; private set; }
    /// <summary>A run was queued, started or finished.</summary>
    public event Action? Changed;
    /// <summary>A backup has ended; the second value is the folder it wrote into.</summary>
    public event Action<RunRecord, RunProgress>? Finished;

    public bool IsRunning(Guid jobId) => _running?.Id == jobId;
    public bool IsQueued(Guid jobId) => _queue.Any(r => r.Id == jobId);
    /// <summary>A restore works with the sets of this job or waits for them.</summary>
    public bool IsReading(Guid jobId) => _running?.Restore?.SourceJobId == jobId || _queue.Any(r => r.Restore?.SourceJobId == jobId);
    public bool IsActive(Guid jobId) => IsRunning(jobId) || IsQueued(jobId);
    public RunRecord? Last(Guid jobId, RunType? type = null) =>
        History.LastOrDefault(r => r.JobId == jobId && (type is null || r.Type == type));

    /// <summary>The last run that brought a backup; canceled and failed runs do not count.</summary>
    public DateTime? LastBackup(Guid jobId, RunType? type = null) =>
        History.LastOrDefault(r => r.JobId == jobId && (type is null || r.Type == type) && r.Status is RunStatus.Success or RunStatus.Warnings)?.Ended;

    public void Start(JobDefinition job, StorageTarget storage, RunType type, bool keepIncremental = false, bool cloud = false)
    {
        if (IsActive(job.Id)) return;
        // Copies: editing the lists does not affect a run that is waiting or working.
        Enqueue(new(job.Id, JsonStore<StorageTarget>.Clone(storage), JsonStore<JobDefinition>.Clone(job), type, keepIncremental, Cloud: cloud));
    }

    public void Start(RestoreJob restore, StorageTarget storage, bool cloud)
    {
        if (!IsActive(restore.Id)) Enqueue(new(restore.Id, JsonStore<StorageTarget>.Clone(storage), Restore: JsonStore<RestoreJob>.Clone(restore), Cloud: cloud));
    }

    private void Enqueue(Request request)
    {
        _queue.Add(request);
        if (_running is null) _worker = WorkAsync();
        else Changed?.Invoke();
    }

    public void Cancel(Guid jobId)
    {
        _queue.RemoveAll(r => r.Id == jobId);
        if (IsRunning(jobId)) Current?.Cancel();
        Changed?.Invoke();
    }

    public Task StopAsync()
    {
        _queue.Clear();
        Current?.Cancel();
        return _worker;
    }

    public void Remove(RunRecord record)
    {
        if (record.Status == RunStatus.Running) return;
        History.Remove(record);
        try { if (record.LogFile.Length > 0) File.Delete(LogPath(record)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Save();
        Changed?.Invoke();
    }

    /// <summary>Saves entries changed from outside, e.g. the confirmed upload.</summary>
    public void Update() => Save();

    public void WriteVerify(RunRecord record, bool isNew, IReadOnlyList<RunMessage> messages)
    {
        string file = Path.Combine(LogFolder, $"{record.Started:yyyyMMdd-HHmmss}_{record.Id:N}.html");
        try
        {
            HtmlLog.WriteVerify(file, record, messages);
            record.LogFile = Path.GetFileName(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveError = ex.Message; }
        if (isNew) History.Add(record);
        Save();
        Changed?.Invoke();
    }

    public void Append(RunRecord record, IReadOnlyList<RunMessage> messages)
    {
        try { if (record.LogFile.Length > 0) HtmlLog.Append(LogPath(record), messages); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveError = ex.Message; }
        Save();
        Changed?.Invoke();
    }

    private static async Task<ShadowSession> StartShadowAsync(JobDefinition job, RunContext context)
    {
        context.Progress.Operation = L.Text("OperationShadow");
        var session = await ShadowSession.StartAsync(ShadowPaths.Volumes(job.Rules), context.Token);
        foreach (var problem in session.Problems) context.Warn(problem);
        if (session.Devices.Count > 0) context.SnapshotPath = path => ShadowPaths.Map(session.Devices, path);
        return session;
    }

    private async Task WorkAsync()
    {
        while (_queue.Count > 0)
        {
            var request = _running = _queue[0];
            _queue.RemoveAt(0);
            var (_, storage, job, type, keepIncremental, restore, cloud) = request;
            var record = job is null ? new RunRecord
            {
                JobId = restore!.Id,
                JobName = restore.Name,
                Name = restore.Name,
                StorageId = storage.Id,
                StorageName = storage.Name,
                Restore = restore,
                Status = RunStatus.Running,
                Started = DateTime.Now,
                Selections = restore.Selections(),
            }
            : new RunRecord
            {
                JobId = job.Id,
                JobName = job.Name,
                Name = job.StageOf(type).Name,
                StorageId = storage.Id,
                StorageName = storage.Name,
                Type = type,
                Compression = job.StageOf(type).Compression,
                Status = RunStatus.Running,
                Started = DateTime.Now,
                Selections = string.Join(", ", job.Rules.Where(r => r.Kind == RuleKind.Include).Select(r => r.Path)),
            };
            using var cancel = new CancellationTokenSource();
            // The engine fills a copy so the lists never read a half finished record.
            var result = JsonStore<RunRecord>.Clone(record);
            var run = Current = new ActiveRun(record, result, cancel);
            run.Context.KeepIncremental = keepIncremental;
            run.Context.Job = job;
            History.Add(record);
            Save();
            Changed?.Invoke();

            try
            {
                var staging = cloud ? new StagingOptions(_settings.Staging, _settings.StagingPercent, AppFolders.Resolve(_folders.Staging)) : null;
                if (job is null) await Task.Run(() => new RestoreEngine(_catalogFolder, staging).Run(restore!, storage, result, run.Context));
                else
                {
                    var engine = new BackupEngine(_catalogFolder, _settings.NameScheme, _settings.FolderSeparator) { Recovery = new(_settings.StorageWaitMinutes, _settings.ContinueBackups), KeepNewest = _settings.KeepNewest, Cloud = cloud };
                    using var shadow = job.Shadow ? await StartShadowAsync(job, run.Context) : null;
                    await Task.Run(() => engine.Run(job, storage, result, run.Context));
                }
            }
            catch (Exception ex)
            {
                // A programming error must not take the window down; it is reported in the log.
                result.Status = RunStatus.Failed;
                result.Ended = DateTime.Now;
                run.Context.Error(L.Text("LogFailed", ex.ToString()));
            }
            record.WrittenBytes = result.WrittenBytes;
            record.Ended = result.Ended;
            run.Sync();
            // An incremental may have become a full backup.
            if (job is not null) record.Name = job.StageOf(record.Type).Name;
            record.Status = result.Status;
            WriteLog(record, run.Context.Progress, run.Context.Messages);
            Current = null;
            _running = null;
            Save();
            if (job is not null) Finished?.Invoke(record, run.Context.Progress);
            Prune();
            Changed?.Invoke();
        }
    }

    private void WriteLog(RunRecord record, RunProgress progress, IReadOnlyList<RunMessage> messages)
    {
        string file = Path.Combine(LogFolder, $"{record.Started:yyyyMMdd-HHmmss}_{record.Id:N}.html");
        try
        {
            HtmlLog.Write(file, record, progress, messages);
            record.LogFile = Path.GetFileName(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveError = ex.Message; }
    }

    private void Save()
    {
        try { _store.Save(History); SaveError = null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveError = ex.Message; }
    }
}
