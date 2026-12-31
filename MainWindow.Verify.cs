using System.Collections.Concurrent;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>One check in progress. Verify is null if only fingerprints are taken after an upload.</summary>
public sealed class VerifyLive(VerifyJob? verify, Guid jobId)
{
    public VerifyJob? Verify => verify;
    public Guid JobId => jobId;
    public DateTime Started { get; } = DateTime.Now;
    public CancellationTokenSource Cancel { get; } = new();
    public IReadOnlyList<VerifyItem> Items { get; set; } = [];
    /// <summary>Everything on the storage, also what no level looks at.</summary>
    public IReadOnlyList<VerifyItem> All { get; set; } = [];
    /// <summary>Set for folders and drives.</summary>
    public DiskScope? Disk { get; set; }
    public bool Manual { get; set; }
    public ConcurrentQueue<(DateTime At, VerifyLine Line)> Lines { get; } = new();
    public int Percent => Items.Count == 0 ? 0 : 100 * Lines.Count / Items.Count;
    public long DoneBytes => Lines.Sum(l => l.Line.Item.Size);
    public long TotalBytes => Items.Sum(i => i.Size);
}

// ANCHOR MAIN_VERIFY: verify jobs, when they run and what the job row may claim.
public partial class MainWindow
{
    private static readonly int[] RetryMinutes = [1, 5, 15, 60];
    private VerifyStore _verifyStore = null!;
    private VerifyData _verify = new();
    private VerifyLive? _live;
    private readonly Queue<Guid> _fingerprints = new();
    private UploadWindow? _verifyWindow;

    private VerifyRow? SelectedVerify => SingleJobRow as VerifyRow;

    private void InitializeVerify(string settingsFolder)
    {
        _verifyStore = new(settingsFolder);
        _verify = _verifyStore.Load(out _);
        // Nothing starts by itself with the program: what was waiting or broke off is shown as not checked.
        foreach (var state in _verify.States)
        {
            if (state.Status == VerifyStatus.Pending) state.Status = VerifyStatus.Unchecked;
            (state.NextTry, state.Attempts, state.Manual) = (null, 0, false);
        }
        Closing += (_, _) => _live?.Cancel.Cancel();
    }

    private VerifyState StateOf(VerifyJob verify)
    {
        if (_verify.States.FirstOrDefault(s => s.VerifyId == verify.Id) is { } state) return state;
        _verify.States.Add(state = new VerifyState { VerifyId = verify.Id });
        return state;
    }

    private void SaveVerify()
    {
        if (ColumnLayout.Frozen) return; // after an import the file on disk counts
        try { _verifyStore.Save(_verify); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, L.Text("SaveFailed", ex.Message)); }
    }

    private bool IsCloud(StorageTarget storage)
    {
        if (storage.ShownSymbol() == StorageSymbol.Cloud) return true;
        string? root = Path.GetPathRoot(storage.Path);
        return _rclone.Enabled && root is { Length: >= 2 } &&
            _rclone.Latest?.Drives.Any(d => d.Mount.Equals(root[..2], StringComparison.OrdinalIgnoreCase)) == true;
    }

    private bool ToCloud(JobDefinition job) => _data.Storages.FirstOrDefault(s => s.Id == job.StorageId) is { } storage && IsCloud(storage);

    private void RequestVerify(VerifyJob verify, RunRecord? run, bool trusted, bool manual = false)
    {
        var state = StateOf(verify);
        // One started by hand and still waiting covers the new backup too.
        state.Manual = manual || state.Manual && state.Status == VerifyStatus.Pending;
        if (!manual && run is not null && !state.Open.Contains(run.Started)) state.Open.Add(run.Started);
        (state.Status, state.RunId, state.Trusted, state.RecordId, state.NextTry, state.Attempts) =
            (VerifyStatus.Pending, run?.Id, trusted, null, null, 0);
        SaveVerify();
    }

    // The backup is where it belongs: at once on a disk, after the confirmed upload in the cloud.
    private void AfterBackup(RunRecord run, bool trusted)
    {
        if (run.Status is not (RunStatus.Success or RunStatus.Warnings)) return;
        foreach (var verify in _data.Verifies.Where(v => v.JobId == run.JobId && v.AfterBackup)) RequestVerify(verify, run, trusted);
    }

    private void UploadConfirmed(RunRecord run)
    {
        run.Uploaded = true;
        _runner.Update();
        var waiting = _data.Verifies.Where(v => v.JobId == run.JobId && v.AfterBackup).ToList();
        // Without a verify job the fingerprints are still noted while they are fresh.
        if (waiting.Count == 0) _fingerprints.Enqueue(run.Id);
        foreach (var verify in waiting) RequestVerify(verify, run, trusted: true);
    }

    // Once a second.
    private void TickVerify()
    {
        if (_live is not null)
        {
            foreach (var row in Jobs.Items.OfType<Row>()) row.Refresh();
            _verifyWindow?.Refresh();
            return;
        }
        bool Free(Guid jobId) => !_runner.IsActive(jobId);
        foreach (var verify in _data.Verifies)
        {
            var state = StateOf(verify);
            bool due = state.Status == VerifyStatus.Pending || state.Status == VerifyStatus.Unchecked && state.NextTry <= DateTime.Now;
            if (!due || _data.Jobs.FirstOrDefault(j => j.Id == verify.JobId) is not { } job || !Free(job.Id)) continue;
            // Not before the upload of that run has ended.
            if (_uploads.Any(u => !u.Complete && u.RunId == state.RunId)) continue;
            _ = CheckAsync(new(verify, job.Id), job, state.RunId, state.Trusted);
            return;
        }
        if (_fingerprints.Count > 0 && _runner.History.FirstOrDefault(r => r.Id == _fingerprints.Peek()) is var run)
        {
            if (run is not null && !Free(run.JobId)) return;
            _fingerprints.Dequeue();
            if (run is not null && _data.Jobs.FirstOrDefault(j => j.Id == run.JobId) is { } job)
                _ = CheckAsync(new(null, job.Id), job, run.Id, trusted: true);
        }
    }

    private async Task CheckAsync(VerifyLive live, JobDefinition job, Guid? runId, bool trusted)
    {
        _live = live;
        if (live.Verify is { } started) (live.Manual, StateOf(started).Manual) = (StateOf(started).Manual, false);
        ShowJobs();
        var run = _runner.History.FirstOrDefault(r => r.Id == runId);
        var storage = _data.Storages.FirstOrDefault(s => s.Id == job.StorageId);
        string? failure = null;
        try
        {
            if (storage is null) failure = L.Text("ErrorNoStorage");
            else
            {
                string catalog = Path.Combine(AppFolders.Resolve(_folders.Catalog), job.Id + ".db");
                if (live.Verify is { } check && !IsCloud(storage))
                {
                    var state = StateOf(check);
                    List<DateTime> wanted = [.. state.Open, .. state.Broken];
                    live.Disk = await Task.Run(() => Verifier.Scope(catalog, storage.Id, live.Manual, wanted));
                    live.All = live.Items = live.Disk.Items;
                    await Task.Run(() => Verifier.LocalAsync(storage.Path, live.Items, live.Manual ? DiskCheck.Checksums : check.Disk,
                        line => live.Lines.Enqueue((DateTime.Now, line)), live.Cancel.Token));
                    Finish(live, job, storage, run, null);
                    return;
                }
                var items = await Task.Run(() => Verifier.Items(catalog, storage.Id));
                // Without a verify job the standard levels apply, without download.
                var chosen = live.Verify ?? new VerifyJob();
                live.All = items;
                live.Items = live.Verify is null ? items.Where(i => i.Run == run?.Started).ToList()
                    : IsCloud(storage) ? items.Where(i => chosen.Levels(i.Type).Any).ToList() : items;
                var known = new Dictionary<string, Fingerprint>(_verify.Files);
                void Report(VerifyLine line) => live.Lines.Enqueue((DateTime.Now, line));
                var token = live.Cancel.Token;
                if (!IsCloud(storage)) await Task.Run(() => Verifier.LocalAsync(storage.Path, live.Items, DiskCheck.Checksums, Report, token));
                else if (!_rclone.Enabled) foreach (var item in live.Items) Report(new(item, FileResult.NotChecked, "noRclone"));
                else
                {
                    var download = Verifier.Downloads(job.Id, live.Items, known, chosen.Levels);
                    await Task.Run(() => Verifier.CloudAsync(job.Id, storage.Path, live.Items,
                        (mount, folder, files, wanted, cached, t) => CheckClient.Ask(mount, folder, files, wanted, cached, t),
                        known, download, chosen.Levels, item => trusted && item.Run == run?.Started, Report, token));
                }
            }
        }
        catch (OperationCanceledException) { failure = L.Text("LogCanceled"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            failure = L.Text("LogFailed", ex.Message);
        }
        Finish(live, job, storage, run, failure);
    }

    private void Finish(VerifyLive live, JobDefinition job, StorageTarget? storage, RunRecord? run, string? failure)
    {
        var lines = live.Lines.ToList();
        foreach (var (_, line) in lines.Where(l => l.Line.Store is not null)) _verify.Files[Verifier.Key(job.Id, line.Item)] = line.Store!;
        bool broken = lines.Any(l => l.Line.Result >= FileResult.Missing);
        // A backup without any new file has nothing to check.
        var status = failure is not null ? broken ? VerifyStatus.Failed : VerifyStatus.Unchecked
            : live.Disk is { Runs.Count: > 0, Items.Count: 0 } ? VerifyStatus.Passed : Verifier.Result(lines.Select(l => l.Line).ToList());
        _live = null;
        // Closing the program leaves the check open; it starts again next time.
        if (live.Cancel.IsCancellationRequested && !IsLoaded) return;
        // A backup of this job may have expired old files meanwhile: check again instead of reporting them.
        if (lines.Any(l => l.Line.Result == FileResult.Missing) && (_runner.IsActive(job.Id) || _runner.Last(job.Id)?.Started > live.Started))
        {
            if (live.Verify is null && run is not null) _fingerprints.Enqueue(run.Id);
            if (live.Verify is { } once) StateOf(once).Manual = live.Manual;
            ShowJobs();
            return;
        }

        if (live.Verify is { } verify)
        {
            // Entries of backups that are gone are dropped. Only the cloud has any.
            if (failure is null && live.Disk is null && live.All.Count > 0)
            {
                var keys = live.All.Select(i => Verifier.Key(job.Id, i)).ToHashSet();
                foreach (var key in _verify.Files.Keys.Where(k => k.StartsWith(job.Id + "|") && !keys.Contains(k)).ToList()) _verify.Files.Remove(key);
            }
            var state = StateOf(verify);
            if (live.Disk is { } disk) state.Settle(disk.Runs, disk.Chain, lines.Select(l => l.Line).ToList(), live.Cancel.IsCancellationRequested);
            else state.Open.Clear();
            // Asked again while it ran: that request stays.
            if (state.Status == VerifyStatus.Pending && state.RunId != run?.Id) { SaveVerify(); ShowJobs(); return; }
            var record = _runner.History.FirstOrDefault(r => r.Id == state.RecordId);
            bool isNew = record is null;
            record ??= new RunRecord { Verify = true, JobId = verify.Id, Started = live.Started };
            record.JobName = verify.Name;
            record.StorageId = storage?.Id ?? default;
            record.StorageName = storage?.Name ?? "";
            record.Status = status == VerifyStatus.Passed ? RunStatus.Success
                : status == VerifyStatus.Failed ? RunStatus.Failed : RunStatus.Warnings;
            record.Ended = DateTime.Now;
            record.Files = lines.Count(l => l.Line.Result < FileResult.SizeOnly);
            record.Bytes = lines.Where(l => l.Line.Result < FileResult.SizeOnly).Sum(l => l.Line.Item.Size);
            var messages = Messages(lines);
            if (failure is not null) messages.Add(new(MessageKind.Warning, failure));
            _runner.WriteVerify(record, isNew, messages);

            (state.Status, state.At, state.RecordId) = (status, DateTime.Now, record.Id);
            bool again = !live.Cancel.IsCancellationRequested && lines.Any(l => l.Line.Result == FileResult.NotChecked);
            state.NextTry = again ? DateTime.Now.AddMinutes(RetryMinutes[Math.Min(state.Attempts, RetryMinutes.Length - 1)]) : null;
            state.Attempts = again ? state.Attempts + 1 : 0;
            state.Manual = again && live.Manual;
            if (status == VerifyStatus.Passed && run is { Uploaded: false }) { run.Uploaded = true; _runner.Update(); }
            if (status == VerifyStatus.Passed && run is not null && UploadCarrier.Of(_runner.History, run.JobId) is { Uploaded: false } written) { written.Uploaded = true; _runner.Update(); }
        }
        // Fingerprints only: a broken file must not stay unnoticed.
        else if (run is not null && lines.Any(l => l.Line.Result >= FileResult.Missing))
        {
            run.Uploaded = false;
            run.Status = RunStatus.Failed;
            _runner.Append(run, Messages(lines));
        }
        SaveVerify();
        ShowJobs();
        ShowHistory();
        _verifyWindow?.Refresh();
    }

    private static List<RunMessage> Messages(IEnumerable<(DateTime At, VerifyLine Line)> lines) => lines
        .Select(l => new RunMessage(l.Line.Result >= FileResult.Missing ? MessageKind.Error : l.Line.Result >= FileResult.SizeOnly ? MessageKind.Warning : MessageKind.Note,
            Texts.Verify(l.At, l.Line))).ToList();

    /// <summary>Why the row of a job may not show a green mark, or null.</summary>
    private (RunStatus Status, string Text)? Gate(Guid jobId)
    {
        var last = _runner.Last(jobId);
        if (last is null || last.Status is not (RunStatus.Success or RunStatus.Warnings)) return null;
        var states = _data.Verifies.Where(v => v.JobId == jobId).Select(v => (Job: v, State: StateOf(v))).ToList();
        if (states.Any(v => v.State.Status == VerifyStatus.Failed)) return (RunStatus.Failed, L.Text("GateVerifyFailed"));
        // The reason belongs into the status: without the connection nothing can ever be confirmed.
        if ((UploadCarrier.Of(_runner.History, jobId) ?? last).Uploaded == false)
            return (RunStatus.Warnings, L.Text(!_rclone.Enabled ? "GateUploadOff" : _rclone.Latest is null ? "GateUploadSilent" : "GateUploadOpen"));
        foreach (var (verify, state) in states.Where(v => v.Job.AfterBackup))
        {
            if (_live?.Verify == verify) return (RunStatus.Running, L.Text("GateVerifyRunning"));
            // Backups from before the verify job was added are not claimed by it.
            if (state.Status == VerifyStatus.Never) continue;
            if (state.Status == VerifyStatus.Pending) return (RunStatus.Running, L.Text("GateVerifyWaiting"));
            if (state.Status == VerifyStatus.Unchecked) return (RunStatus.Warnings, L.Text("GateUnchecked"));
        }
        return null;
    }

    private void NewVerify()
    {
        if (_data.Jobs.Count == 0) return;
        var jobId = SelectedJob?.Job.Id ?? SelectedVerify?.Verify.JobId ?? _data.Jobs[0].Id;
        var verify = new VerifyJob { JobId = jobId, AfterBackup = false, Disk = DiskCheck.Quick };
        var dialog = new VerifyWindow(verify, _data.Jobs, _data.Verifies, isNew: true, ToCloud) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _data.Verifies.Add(verify);
        _expanded.Add(verify.JobId);
        SaveData();
        ShowJobs();
    }

    private void EditVerify(VerifyJob verify)
    {
        if (new VerifyWindow(verify, _data.Jobs, _data.Verifies, isNew: false, ToCloud) { Owner = this }.ShowDialog() != true) return;
        SaveData();
        ShowJobs();
    }

    private void DeleteVerify(VerifyJob verify)
    {
        if (!Ui.Confirm(this, L.Text("ConfirmDeleteJob", verify.Name))) return;
        RemoveVerify(verify);
        SaveData();
        ShowJobs();
    }

    private void RemoveVerify(VerifyJob verify)
    {
        if (_live?.Verify == verify) _live.Cancel.Cancel();
        _data.Verifies.Remove(verify);
        _verify.States.RemoveAll(s => s.VerifyId == verify.Id);
        SaveVerify();
    }

    // The job dialog only knows the verify job that runs after each backup.
    private VerifyJob? AutoVerify(Guid jobId) => _data.Verifies.FirstOrDefault(v => v.JobId == jobId && v.AfterBackup);

    private void ApplyVerify(Guid jobId, string? name, VerifyLevels full, VerifyLevels incremental, DiskCheck disk)
    {
        var verify = AutoVerify(jobId);
        if (name is null) { if (verify is not null) RemoveVerify(verify); }
        else if (verify is not null) (verify.Name, verify.Full, verify.Incremental, verify.Disk) = (name, full, incremental, disk);
        else _data.Verifies.Add(new VerifyJob { JobId = jobId, Name = name, Full = full, Incremental = incremental, Disk = disk });
    }

    private void CancelVerify(VerifyJob verify)
    {
        if (!Ui.Confirm(this, L.Text("ConfirmCancel", verify.Name))) return;
        if (_live?.Verify == verify) { _live.Cancel.Cancel(); return; }
        var state = StateOf(verify);
        (state.Status, state.NextTry, state.Attempts, state.Manual) = (VerifyStatus.Unchecked, null, 0, false);
        state.Open.Clear();
        SaveVerify();
        ShowJobs();
    }

    private bool VerifyOpen(VerifyJob verify) => _live?.Verify == verify || StateOf(verify) is { Status: VerifyStatus.Pending } or { NextTry: not null };

    private void ShowVerify()
    {
        if (_live is not { Verify: { } verify } live) return;
        if (_verifyWindow is not null) { _verifyWindow.Activate(); return; }
        _verifyWindow = new UploadWindow(verify.Name, live) { Owner = this };
        _verifyWindow.Closed += (_, _) => _verifyWindow = null;
        _verifyWindow.Show();
    }
}
