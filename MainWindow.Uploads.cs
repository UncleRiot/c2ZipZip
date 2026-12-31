using System.Windows;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR MAIN_UPLOADS: follows what rcloneWinLE still uploads after a run.
public partial class MainWindow
{
    private UploadStore _uploadStore = null!;
    private readonly Dictionary<Guid, UploadWindow> _uploadWindows = [];
    private List<UploadTask> _uploads = [];
    private DateTime _uploadsSaved, _scanned;
    private bool _scanning;

    private void InitializeUploads(string settingsFolder)
    {
        _uploadStore = new(settingsFolder);
        _uploads = _uploadStore.Load(out _);
        // A backup that was running when the program ended writes no more.
        foreach (var task in _uploads.Where(u => u.Running)) { task.Running = false; task.Written = DateTimeOffset.Now; }
        _runner.Finished += OnRunFinished;
        // At the start only until it is declined once; saving a cloud job asks again.
        ContentRendered += (_, _) =>
        {
            if (ViewState.Get("RcloneOffer") != "declined" && !OfferRclone(_data.Jobs)) ViewState.Set("RcloneOffer", "declined");
        };
        Closing += (_, _) => SaveUploads();
    }

    // ANCHOR RCLONE_OFFER: a cloud job without the connection can never be confirmed, so the app says so.
    // False if the user was asked and declined.
    private bool OfferRclone(IEnumerable<JobDefinition> jobs)
    {
        if (_settings.ConnectRclone || !jobs.Any(j => _data.Storages.FirstOrDefault(s => s.Id == j.StorageId) is { } storage && IsCloud(storage))) return true;
        if (!Ui.Confirm(this, L.Text("ConfirmConnectRclone"))) return false;
        _settings.ConnectRclone = _rclone.Enabled = true;
        try { _store.Save(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, L.Text("SettingsSaveFailed", ex.Message)); }
        ShowJobs();
        return true;
    }

    // Only a drive of rcloneWinLE: it says so itself, or the storage is marked as cloud.
    private UploadTask? NewUpload(RunRecord record, string folder)
    {
        if (!_rclone.Enabled || folder.Length == 0 || _data.Storages.FirstOrDefault(s => s.Id == record.StorageId) is not { } storage) return null;
        var task = UploadTask.For(record, folder);
        if (task is null) return null;
        task.Name = _data.Jobs.FirstOrDefault(j => j.Id == task.JobId)?.UploadName ?? "";
        bool mounted = _rclone.Latest?.Drives.Any(d => d.Mount.Equals(task.Mount, StringComparison.OrdinalIgnoreCase)) == true;
        return mounted || storage.ShownSymbol() == StorageSymbol.Cloud ? task : null;
    }

    // While the backup runs, rclone already uploads; the folder is looked at every few seconds.
    private async void FollowRun()
    {
        // A restore writes nothing to the storage.
        if (_scanning || _runner.Current is not { Record.Restore: null } run || DateTime.Now - _scanned < TimeSpan.FromSeconds(5)) return;
        var task = _uploads.FirstOrDefault(u => u.RunId == run.Record.Id) ?? NewUpload(run.Record, run.Context.Progress.Target);
        if (task is null) return;
        _scanning = true;
        try
        {
            var written = run.Context.Progress.Written;
            var found = await Task.Run(() => written is null ? task.Scan() : task.Listed(written));
            if (found.Count == 0 || !task.Running) return;
            task.Add(found);
            if (!_uploads.Contains(task))
            {
                _uploads.Add(task);
                ShowJobs();
            }
        }
        // Looked at again shortly; the final look after the run reports problems.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        finally { _scanning = false; _scanned = DateTime.Now; }
    }

    private async void OnRunFinished(RunRecord record, RunProgress progress)
    {
        string folder = progress.Target;
        var storage = _data.Storages.FirstOrDefault(s => s.Id == record.StorageId);
        // Set before anything else, so that the job row never shows green in between.
        if (storage is not null && folder.Length > 0 && IsCloud(storage)) { record.Uploaded = false; _runner.Update(); }
        else AfterBackup(record, trusted: false);
        var task = _uploads.FirstOrDefault(u => u.RunId == record.Id) ?? NewUpload(record, folder);
        // Nobody can watch the upload: it stays unconfirmed, the verify job asks the cloud itself.
        if (task is null) { if (record.Uploaded == false) AfterBackup(record, trusted: false); return; }
        var written = progress.Written;
        try { task.Add(await Task.Run(() => written is null ? task.Scan() : task.Listed(written))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, ex.Message); }
        task.Running = false;
        task.Written = DateTimeOffset.Now;
        if (task.TotalFiles == 0) { if (record.Uploaded == false) UploadConfirmed(record); return; }
        if (!_uploads.Contains(task)) _uploads.Add(task);
        SaveUploads();
        ShowJobs();
    }

    private void SaveUploads()
    {
        if (ColumnLayout.Frozen) return; // after an import the file on disk counts
        try { _uploadStore.Save(_uploads); _uploadsSaved = DateTime.Now; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, L.Text("SaveFailed", ex.Message)); }
    }

    // Once a second, with the storage symbols.
    private void TrackUploads()
    {
        FollowRun();
        var message = _rclone.Latest;
        bool changed = false, finished = false;
        foreach (var task in _uploads.Where(u => !u.Complete).ToList())
        {
            if (!_rclone.Enabled) { task.Connected = false; continue; }
            changed |= task.Update(message, DateTimeOffset.Now);
            if (!task.Complete) continue;
            finished = true;
            AddToLog(task);
            if (_runner.History.FirstOrDefault(r => r.Id == task.RunId) is { } uploaded) UploadConfirmed(uploaded);
        }
        // Many small files finish one by one; the list is not written for each of them.
        if (finished || changed && DateTime.Now - _uploadsSaved > TimeSpan.FromSeconds(10)) SaveUploads();
        if (finished) { ShowJobs(); ShowHistory(); }
        else foreach (var row in Jobs.Items.OfType<Row>()) row.Refresh();
        foreach (var window in _uploadWindows.Values) window.Refresh();
    }

    private void AddToLog(UploadTask task)
    {
        if (_runner.History.FirstOrDefault(r => r.Id == task.RunId) is not { LogFile.Length: > 0 } run) return;
        try { task.AppendTo(_runner.LogPath(run)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, ex.Message); }
    }

    // The open uploads the selected row speaks for; one that is still being written ends with its backup.
    private List<UploadTask> OpenUploads()
    {
        var chosen = SingleJobRow switch
        {
            UploadRow row => [row.Task],
            JobRow { IsParent: true } job => _uploads.Where(u => u.JobId == job.Job.Id),
            _ => [],
        };
        return chosen.Where(u => !u.Complete && !u.Running).ToList();
    }

    // ANCHOR CANCEL_UPLOAD: a hanging upload is no longer followed. Nothing is deleted, and the run stays unconfirmed.
    private void CancelUploads(IReadOnlyList<UploadTask> tasks)
    {
        if (tasks.Count == 0 || !Ui.Confirm(this, L.Text("ConfirmCancelUpload", tasks[0].JobName))) return;
        // It may have finished while the question was open.
        foreach (var task in tasks.Where(t => !t.Complete))
        {
            if (!_uploads.Remove(task)) continue;
            if (_uploadWindows.TryGetValue(task.Id, out var window)) window.Close();
            if (_runner.History.FirstOrDefault(r => r.Id == task.RunId) is { } run)
                _runner.Append(run, [new(MessageKind.Warning, L.Text("LogUploadAbandoned", task.Percent))]);
        }
        SaveUploads();
        ShowJobs();
        ShowHistory();
    }

    private void DropUpload(UploadTask task)
    {
        _uploads.Remove(task);
        if (_uploadWindows.TryGetValue(task.Id, out var window)) window.Close();
    }

    private void RemoveUpload(UploadTask task, System.Windows.Window? owner = null)
    {
        if (task.Running || !Ui.Confirm(owner ?? this, L.Text("ConfirmRemoveUpload", task.JobName))) return;
        DropUpload(task);
        SaveUploads();
        ShowJobs();
        ShowHistory();
    }

    private void ShowUpload(UploadTask task)
    {
        if (_uploadWindows.TryGetValue(task.Id, out var open)) { open.Activate(); return; }
        var window = new UploadWindow(task) { Owner = this };
        _uploadWindows[task.Id] = window;
        window.Closed += (_, _) => _uploadWindows.Remove(task.Id);
        window.Show();
    }
}