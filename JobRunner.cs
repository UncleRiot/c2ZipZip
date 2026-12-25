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
    }
}

// ANCHOR JOB_RUNNER: one job at a time, further ones wait. Owns the history. UI thread only.
public sealed class JobRunner
{
    private sealed record Request(JobDefinition Job, StorageTarget Storage, RunType Type, bool KeepIncremental);

    private readonly HistoryStore _store;
    private readonly AppSettings _settings;
    private readonly string _catalogFolder;
    private readonly List<Request> _queue = [];
    private Request? _running;
    private Task _worker = Task.CompletedTask;

    public JobRunner(HistoryStore store, AppSettings settings, AppFolders folders)
    {
        _store = store;
        _settings = settings;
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
    /// <summary>A run has ended; the second value is the folder it wrote into.</summary>
    public event Action<RunRecord, string>? Finished;

    public bool IsRunning(Guid jobId) => _running?.Job.Id == jobId;
    public bool IsQueued(Guid jobId) => _queue.Any(r => r.Job.Id == jobId);
    public bool IsActive(Guid jobId) => IsRunning(jobId) || IsQueued(jobId);
    public RunRecord? Last(Guid jobId, RunType? type = null) =>
        History.LastOrDefault(r => r.JobId == jobId && (type is null || r.Type == type));

    /// <summary>The last run that brought a backup; canceled and failed runs do not count.</summary>
    public DateTime? LastBackup(Guid jobId, RunType? type = null) =>
        History.LastOrDefault(r => r.JobId == jobId && (type is null || r.Type == type) && r.Status is RunStatus.Success or RunStatus.Warnings)?.Ended;

    public void Start(JobDefinition job, StorageTarget storage, RunType type, bool keepIncremental = false)
    {
        if (IsActive(job.Id)) return;
        // Copies: editing the lists does not affect a run that is waiting or working.
        _queue.Add(new(JsonStore<JobDefinition>.Clone(job), JsonStore<StorageTarget>.Clone(storage), type, keepIncremental));
        if (_running is null) _worker = WorkAsync();
        else Changed?.Invoke();
    }

    public void Cancel(Guid jobId)
    {
        _queue.RemoveAll(r => r.Job.Id == jobId);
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

    private async Task WorkAsync()
    {
        while (_queue.Count > 0)
        {
            var request = _running = _queue[0];
            _queue.RemoveAt(0);
            var (job, storage, type, keepIncremental) = request;
            var record = new RunRecord
            {
                JobId = job.Id,
                JobName = job.Name,
                StorageId = storage.Id,
                StorageName = storage.Name,
                Type = type,
                Compression = (type == RunType.Full ? job.Full : job.Incremental).Compression,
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

            var engine = new BackupEngine(_catalogFolder, _settings.NameScheme, _settings.FolderSeparator);
            try
            {
                await Task.Run(() => engine.Run(job, storage, result, run.Context));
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
            record.Status = result.Status;
            WriteLog(record, run.Context.Progress, run.Context.Messages);
            Current = null;
            _running = null;
            Save();
            Finished?.Invoke(record, run.Context.Progress.Target);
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
